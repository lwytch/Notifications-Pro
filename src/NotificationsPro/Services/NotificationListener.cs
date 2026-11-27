using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Threading;
using NotificationsPro.Helpers;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace NotificationsPro.Services;

/// <summary>
/// Captures Windows toast notifications and forwards app/title/body text to QueueManager.
///
/// Strategy:
///   1. Try the WinRT UserNotificationListener API (works for packaged/privileged apps)
///   2. If that fails, fall back to accessibility mode: SetWinEventHook detects new
///      toast windows, then UI Automation reads the text from them
///
/// Privacy: only notification IDs (system uint) or transient automation elements are
/// accessed. No notification content is stored beyond QueueManager's in-memory queue.
/// </summary>
public class NotificationListener : IDisposable
{
    private readonly QueueManager _queueManager;
    private readonly Dispatcher _dispatcher;
    private readonly SettingsManager _settingsManager;
    private string _configuredCaptureMode;

    // WinRT API
    private UserNotificationListener? _listener;
    private readonly object _seenIdsGate = new();
    private readonly HashSet<uint> _seenIds = new();
    private DispatcherTimer? _pollTimer;
    private bool _isPolling;

    // Accessibility fallback
    private IntPtr _winEventShowHook;
    private IntPtr _winEventNameChangeHook;
    private WinEventDelegate? _winEventDelegate; // prevent GC collection
    private DispatcherTimer? _accessibilityStatusTimer;
    private readonly object _accessibilityGate = new();
    private readonly Dictionary<IntPtr, DateTime> _recentAccessibilityCandidates = new();
    private bool _usingAccessibility;
    private int _accessibilityEventCount;
    private int _accessibilityCandidateCount;

    // Shell host process ID cache (lock-free — only accessed from dispatcher thread)
    // Avoids expensive Process.GetProcessById on every accessibility event
    private readonly Dictionary<uint, (bool IsShellHost, DateTime CachedAt)> _shellHostCache = new();
    private static readonly TimeSpan ShellHostCacheTtl = TimeSpan.FromSeconds(60);

    // Shared state
    private volatile bool _isRunning;
    private volatile bool _disposed;
    private int _sessionGeneration;
    private int _pollCount;
    private int _winrtEventCount;
    private int _capturedCount;
    private int _lastReportedCapturedCount = -1;
    private int _lastReportedSystemCount = -1;
    private DateTime _lastStatusUpdateUtc = DateTime.MinValue;

    internal static TimeSpan GetWinRtPollInterval(bool suppressToastPopups)
        => suppressToastPopups ? TimeSpan.FromMilliseconds(150) : TimeSpan.FromSeconds(2);

    internal static int GetAccessibilityExtractDelayMs(bool suppressToastPopups)
        => suppressToastPopups ? 120 : 300;

    public bool IsAccessGranted { get; private set; }
    public string ListenerMode => _usingAccessibility ? "Accessibility" : (IsAccessGranted ? "WinRT" : "Initializing");
    public string StatusMessage { get; private set; } = "Not initialized";
    public event Action? StatusChanged;

    // --- Win32 imports for accessibility fallback ---

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private const uint EVENT_OBJECT_SHOW = 0x8002;
    private const uint EVENT_OBJECT_NAMECHANGE = 0x800C;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
    private static readonly TimeSpan AccessibilityDebounceWindow = TimeSpan.FromMilliseconds(150);
    private static readonly string[] KnownBrowserHostNames =
    {
        "Google Chrome",
        "Chrome",
        "Microsoft Edge",
        "Edge",
        "Mozilla Firefox",
        "Firefox",
        "Brave",
        "Brave Browser",
        "Opera",
        "Vivaldi"
    };

    public NotificationListener(QueueManager queueManager, Dispatcher dispatcher, SettingsManager settingsManager)
    {
        _queueManager = queueManager;
        _dispatcher = dispatcher;
        _settingsManager = settingsManager;
        _configuredCaptureMode = NotificationCaptureModeHelper.NormalizeMode(_settingsManager.Settings.NotificationCaptureMode);
        _settingsManager.SettingsChanged += OnSettingsChanged;
    }

    // ========================
    //  Initialization
    // ========================

    public async Task<bool> InitializeAsync()
    {
        _configuredCaptureMode = NotificationCaptureModeHelper.NormalizeMode(_settingsManager.Settings.NotificationCaptureMode);

        if (string.Equals(_configuredCaptureMode, NotificationCaptureModeHelper.ModeAccessibility, StringComparison.OrdinalIgnoreCase))
        {
            IsAccessGranted = false;
            StatusMessage = "Capture mode is forced to accessibility";
            StatusChanged?.Invoke();
            StartAccessibilityCapture("Listening via forced accessibility mode");
            return true;
        }

        if (_disposed)
            return false;

        var generation = Volatile.Read(ref _sessionGeneration);

        // Try the WinRT API first
        try
        {
            _listener = UserNotificationListener.Current;
            var accessStatus = await _listener.RequestAccessAsync();
            if (_disposed || generation != Volatile.Read(ref _sessionGeneration))
                return false;

            if (accessStatus == UserNotificationListenerAccessStatus.Allowed)
            {
                IsAccessGranted = true;
                StatusMessage = "Access granted — starting WinRT listener";
                StatusChanged?.Invoke();
                StartWinRTListening();
                return true;
            }

            // Access denied or pending — fall through to accessibility
            StatusMessage = $"WinRT access: {accessStatus} — switching to accessibility mode";
        }
        catch (Exception ex)
        {
            if (_disposed || generation != Volatile.Read(ref _sessionGeneration))
                return false;
            StatusMessage = $"WinRT unavailable ({ex.GetType().Name}) — switching to accessibility mode";
        }

        if (_disposed || generation != Volatile.Read(ref _sessionGeneration))
            return false;

        StatusChanged?.Invoke();

        // Fall back to accessibility-based capture
        StartAccessibilityCapture();

        // Do NOT auto-retry WinRT — RequestAccessAsync can report "Allowed"
        // for unpackaged desktop apps even though the WinRT listener never
        // delivers notifications. Auto-upgrading would kill the working
        // accessibility hook and replace it with a broken WinRT path.
        // Users can manually retry via the tray menu if needed.

        return _usingAccessibility;
    }

    // ========================
    //  WinRT API approach
    // ========================

    private void StartWinRTListening()
    {
        if (_listener == null || _isRunning) return;
        _usingAccessibility = false;
        _isRunning = true;

        _listener.NotificationChanged += OnNotificationChanged;
        _ = SeedAndStartPollingAsync();
    }

    private async Task SeedAndStartPollingAsync()
    {
        if (_listener == null || _disposed || !_isRunning) return;
        var generation = Volatile.Read(ref _sessionGeneration);

        try
        {
            var notifications = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
            if (_disposed || !_isRunning || generation != Volatile.Read(ref _sessionGeneration))
                return;

            lock (_seenIdsGate)
            {
                foreach (var notification in notifications)
                    _seenIds.Add(notification.Id);
            }

            StatusMessage = $"Seeded {notifications.Count} — polling started";
            StatusChanged?.Invoke();
        }
        catch (Exception ex)
        {
            if (_disposed || !_isRunning || generation != Volatile.Read(ref _sessionGeneration))
                return;
            SwitchToAccessibility($"WinRT seed failed ({ex.GetType().Name})");
            return;
        }

        if (_disposed || !_isRunning || generation != Volatile.Read(ref _sessionGeneration))
            return;

        _pollTimer?.Stop();
        _pollTimer = new DispatcherTimer
        {
            Interval = GetWinRtPollInterval(_settingsManager.Settings.SuppressToastPopups)
        };
        _pollTimer.Tick += async (_, _) => await PollForNewNotificationsAsync();
        _pollTimer.Start();
    }

    private void OnNotificationChanged(UserNotificationListener sender, UserNotificationChangedEventArgs args)
    {
        if (_disposed || !_isRunning) return;
        if (args.ChangeKind != UserNotificationChangedKind.Added) return;
        var generation = Volatile.Read(ref _sessionGeneration);
        Interlocked.Increment(ref _winrtEventCount);

        var notificationId = args.UserNotificationId;
        lock (_seenIdsGate)
        {
            if (_seenIds.Contains(notificationId))
                return;
        }

        // Fast path: fetch the single notification synchronously on the WinRT callback thread
        // and remove it immediately when SuppressToastPopups is enabled, minimizing any flash
        // compared to dispatching to the UI thread and enumerating all notifications.
        try
        {
            var directNotification = sender.GetNotification(notificationId);
            if (directNotification != null)
            {
                if (_disposed || !_isRunning || generation != Volatile.Read(ref _sessionGeneration))
                    return;

                var extracted = TryExtractAndSuppressWinRT(directNotification, sender, out var isIgnoredSelf);
                if (isIgnoredSelf)
                {
                    lock (_seenIdsGate)
                    {
                        _seenIds.Add(notificationId);
                    }
                    return;
                }

                if (extracted.HasValue)
                {
                    bool added;
                    lock (_seenIdsGate)
                    {
                        added = _seenIds.Add(notificationId);
                    }

                    if (added)
                    {
                        var fields = extracted.Value;
                        _dispatcher.InvokeAsync(() =>
                        {
                            if (_disposed || !_isRunning || generation != Volatile.Read(ref _sessionGeneration))
                                return;
                            _capturedCount++;
                            _queueManager.AddNotification(fields.AppName, fields.Title, fields.Body);
                        });
                    }
                    return;
                }
            }
        }
        catch
        {
            // Fall through to async GetNotificationsAsync fallback below.
        }

        if (_disposed || !_isRunning || generation != Volatile.Read(ref _sessionGeneration))
            return;

        _dispatcher.InvokeAsync(async () => await ProcessNewNotificationAsync(notificationId));
    }

    private async Task PollForNewNotificationsAsync()
    {
        if (_listener == null || _disposed || !_isRunning || _isPolling) return;
        var generation = Volatile.Read(ref _sessionGeneration);
        _isPolling = true;

        try
        {
            _pollCount++;
            var notifications = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
            if (_disposed || !_isRunning || generation != Volatile.Read(ref _sessionGeneration))
                return;

            foreach (var notification in notifications)
            {
                lock (_seenIdsGate)
                {
                    if (_seenIds.Contains(notification.Id))
                        continue;
                }

                var extracted = TryExtractAndSuppressWinRT(notification, _listener, out var isIgnoredSelf);
                if (isIgnoredSelf)
                {
                    lock (_seenIdsGate)
                    {
                        _seenIds.Add(notification.Id);
                    }
                    continue;
                }

                if (!extracted.HasValue)
                    continue;

                bool isNew;
                lock (_seenIdsGate)
                {
                    isNew = _seenIds.Add(notification.Id);
                }

                if (isNew)
                {
                    _capturedCount++;
                    var fields = extracted.Value;
                    _queueManager.AddNotification(fields.AppName, fields.Title, fields.Body);
                }
            }

            // Throttle status broadcasts during fast suppression polling so UI bindings stay idle when nothing changed.
            var now = DateTime.UtcNow;
            var statusChanged = _capturedCount != _lastReportedCapturedCount
                || notifications.Count != _lastReportedSystemCount
                || (now - _lastStatusUpdateUtc) >= TimeSpan.FromSeconds(2);
            if (statusChanged)
            {
                _lastReportedCapturedCount = _capturedCount;
                _lastReportedSystemCount = notifications.Count;
                _lastStatusUpdateUtc = now;
                StatusMessage = $"WinRT — {_capturedCount} captured, {notifications.Count} in system (poll #{_pollCount}, events #{Volatile.Read(ref _winrtEventCount)})";
                StatusChanged?.Invoke();
            }

            TrimSeenIdsIfNeeded();
        }
        catch (Exception ex)
        {
            if (_disposed || !_isRunning || generation != Volatile.Read(ref _sessionGeneration))
                return;
            SwitchToAccessibility($"WinRT poll failed ({ex.GetType().Name})");
        }
        finally
        {
            _isPolling = false;
        }
    }

    private async Task ProcessNewNotificationAsync(uint notificationId)
    {
        if (_listener == null || _disposed || !_isRunning) return;
        var generation = Volatile.Read(ref _sessionGeneration);
        lock (_seenIdsGate)
        {
            if (_seenIds.Contains(notificationId))
                return;
        }

        try
        {
            var notifications = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
            if (_disposed || !_isRunning || generation != Volatile.Read(ref _sessionGeneration))
                return;
            var notification = notifications.FirstOrDefault(n => n.Id == notificationId);
            if (notification != null)
            {
                var extracted = TryExtractAndSuppressWinRT(notification, _listener, out var isIgnoredSelf);
                if (isIgnoredSelf)
                {
                    lock (_seenIdsGate)
                    {
                        _seenIds.Add(notificationId);
                    }
                    return;
                }

                if (!extracted.HasValue)
                    return;

                bool added;
                lock (_seenIdsGate)
                {
                    added = _seenIds.Add(notificationId);
                }

                if (added)
                {
                    _capturedCount++;
                    var fields = extracted.Value;
                    _queueManager.AddNotification(fields.AppName, fields.Title, fields.Body);
                }
            }
        }
        catch { }
    }

    private (string AppName, string Title, string Body)? TryExtractAndSuppressWinRT(
        UserNotification notification,
        UserNotificationListener? listener,
        out bool isIgnoredSelf)
    {
        isIgnoredSelf = false;
        try
        {
            var toastBinding = notification.Notification.Visual.GetBinding(
                KnownNotificationBindings.ToastGeneric);
            if (toastBinding == null) return null;

            var textElements = toastBinding.GetTextElements();
            var texts = textElements
                .Select(t => NormalizeText(t.Text))
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var appName = NormalizeText(notification.AppInfo?.DisplayInfo?.DisplayName ?? string.Empty);
            var fields = BuildNotificationFields(texts, appName, assumeLeadingAppNameWhenUnknown: false);
            if (ShouldIgnoreCapturedNotification(fields.AppName, fields.Title, fields.Body))
            {
                isIgnoredSelf = true;
                return null;
            }

            // Suppress the Windows toast popup immediately once text is in RAM so the system
            // banner has the smallest possible chance to flash on screen.
            if (_settingsManager.Settings.SuppressToastPopups && listener != null)
            {
                try { listener.RemoveNotification(notification.Id); } catch { }
            }

            return fields;
        }
        catch
        {
            return null;
        }
    }

    private void TrimSeenIdsIfNeeded()
    {
        lock (_seenIdsGate)
        {
            if (_seenIds.Count <= 5000) return;
            var kept = _seenIds.OrderByDescending(id => id).Take(1000).ToHashSet();
            _seenIds.Clear();
            foreach (var id in kept) _seenIds.Add(id);
        }
    }

    // ========================
    //  Accessibility fallback
    // ========================

    private void StartAccessibilityCapture(string? statusPrefix = null)
    {
        if (_disposed)
            return;

        // Release any previous WinEvent hooks before creating new ones to prevent hook leaks on rapid retries.
        if (_winEventShowHook != IntPtr.Zero)
        {
            UnhookWinEvent(_winEventShowHook);
            _winEventShowHook = IntPtr.Zero;
        }
        if (_winEventNameChangeHook != IntPtr.Zero)
        {
            UnhookWinEvent(_winEventNameChangeHook);
            _winEventNameChangeHook = IntPtr.Zero;
        }

        _usingAccessibility = true;
        IsAccessGranted = false;
        _isRunning = true;

        // Register separate hooks for SHOW and NAMECHANGE instead of the entire 0x8002..0x800C range,
        // avoiding EVENT_OBJECT_LOCATIONCHANGE / VALUECHANGE / FOCUS floods on the UI thread.
        _winEventDelegate = OnWinEvent;
        const uint hookFlags = WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS;
        _winEventShowHook = SetWinEventHook(
            EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW,
            IntPtr.Zero, _winEventDelegate,
            0, 0,
            hookFlags);
        _winEventNameChangeHook = SetWinEventHook(
            EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_NAMECHANGE,
            IntPtr.Zero, _winEventDelegate,
            0, 0,
            hookFlags);

        if (_winEventShowHook != IntPtr.Zero || _winEventNameChangeHook != IntPtr.Zero)
        {
            StartAccessibilityStatusTimer();
            UpdateAccessibilityStatus(string.IsNullOrWhiteSpace(statusPrefix)
                ? "Listening via accessibility mode"
                : statusPrefix);
        }
        else
        {
            StatusMessage = string.IsNullOrWhiteSpace(statusPrefix)
                ? "Failed to start accessibility listener"
                : $"{statusPrefix} — failed to start accessibility listener";
            StatusChanged?.Invoke();
        }
    }

    private void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (!_isRunning || hwnd == IntPtr.Zero) return;
        if (eventType != EVENT_OBJECT_SHOW && eventType != EVENT_OBJECT_NAMECHANGE) return;
        Interlocked.Increment(ref _accessibilityEventCount);

        // Toast hosting windows live under ShellExperienceHost / StartMenuExperienceHost / ShellHost.
        if (!IsShellHostWindow(hwnd)) return;

        var classNameBuilder = new StringBuilder(256);
        if (GetClassName(hwnd, classNameBuilder, classNameBuilder.Capacity) > 0)
            _lastAccessibilityClassName = classNameBuilder.ToString();

        // Keep a size-based filter to avoid scanning large host windows.
        if (!GetWindowRect(hwnd, out var rect)) return;
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width > 800 || height > 700 || width < 80 || height < 40) return;

        if (!ShouldProcessAccessibilityCandidate(hwnd)) return;
        Interlocked.Increment(ref _accessibilityCandidateCount);

        // Extract text on a background thread to avoid blocking UI.
        var capturedHwnd = hwnd;
        _ = Task.Run(() => ExtractToastViaAutomation(capturedHwnd));
    }

    private void ExtractToastViaAutomation(IntPtr hwnd)
    {
        var generation = Volatile.Read(ref _sessionGeneration);
        try
        {
            // Wait briefly for stacked notifications to render; use a shorter window when toast
            // suppression is active so captured native toasts are dismissed as quickly as possible.
            Thread.Sleep(GetAccessibilityExtractDelayMs(_settingsManager.Settings.SuppressToastPopups));

            if (_disposed || !_isRunning || generation != Volatile.Read(ref _sessionGeneration))
                return;

            var element = AutomationElement.FromHandle(hwnd);
            if (element == null) return;

            // When multiple toasts are stacked in the same host window they can appear as
            // Pane/Group/ListItem containers depending on Windows build. Search these
            // container types at several depths so simultaneous notifications (e.g. Reddit + X)
            // are captured as separate cards.
            var splitContainers = FindNotificationSplitContainers(element);
            if (splitContainers.Count >= 2)
            {
                foreach (var container in splitContainers)
                    ExtractAndDispatchFromElement(container);
            }
            else
            {
                ExtractAndDispatchFromElement(element);
            }
        }
        catch
        {
            // Automation element may have been disposed — skip
        }
    }

    /// <summary>
    /// Searches for notification container boundaries at depth 1 then depth 2/3.
    /// Returns the list of split containers when ≥2 found, or an empty list when the
    /// notification appears to be a single item.
    /// </summary>
    private static List<AutomationElement> FindNotificationSplitContainers(AutomationElement root)
    {
        var containerCondition = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Pane),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));

        // Depth 1 — most common case
        var depth1 = FilterContainersWithRelevantText(root.FindAll(TreeScope.Children, containerCondition));
        if (depth1.Count >= 2)
            return depth1;

        // Depth 2 — notifications nested inside a single intermediate pane
        if (depth1.Count == 1)
        {
            var depth2 = FilterContainersWithRelevantText(depth1[0].FindAll(TreeScope.Children, containerCondition));
            if (depth2.Count >= 2)
                return depth2;

            // Depth 3 — one more level of nesting (seen on some Windows 11 builds)
            if (depth2.Count == 1)
            {
                var depth3 = FilterContainersWithRelevantText(depth2[0].FindAll(TreeScope.Children, containerCondition));
                if (depth3.Count >= 2)
                    return depth3;
            }
        }

        return new List<AutomationElement>();
    }

    private static List<AutomationElement> FilterContainersWithRelevantText(AutomationElementCollection candidates)
    {
        var filtered = new List<AutomationElement>();
        foreach (AutomationElement candidate in candidates)
        {
            if (HasRelevantTextDescendants(candidate))
                filtered.Add(candidate);
        }
        return filtered;
    }

    private static bool HasRelevantTextDescendants(AutomationElement element)
    {
        try
        {
            var textCondition = new PropertyCondition(
                AutomationElement.ControlTypeProperty, ControlType.Text);
            var textElements = element.FindAll(TreeScope.Descendants, textCondition);
            foreach (AutomationElement textEl in textElements)
            {
                var text = NormalizeText(textEl.Current.Name);
                if (!string.IsNullOrWhiteSpace(text) && !IsIgnoredUiAutomationText(text))
                    return true;
            }
        }
        catch
        {
            // Ignore stale/disposed accessibility elements.
        }

        return false;
    }

    private void ExtractAndDispatchFromElement(AutomationElement element)
    {
        var textCondition = new PropertyCondition(
            AutomationElement.ControlTypeProperty, ControlType.Text);
        var textElements = element.FindAll(TreeScope.Descendants, textCondition);

        var texts = new List<string>();
        foreach (AutomationElement textEl in textElements)
        {
            var text = NormalizeText(textEl.Current.Name);
            if (!string.IsNullOrWhiteSpace(text) && !IsIgnoredUiAutomationText(text))
                texts.Add(text);
        }

        if (texts.Count == 0) return;

        // Try to split merged browser notifications from a single accessibility host
        // (e.g., simultaneous Reddit + X toasts from Chrome).
        var splitFields = SplitCombinedBrowserToasts(texts);
        var fieldsToDispatch = new List<(string AppName, string Title, string Body)>();

        if (splitFields.Count >= 2)
        {
            fieldsToDispatch.AddRange(splitFields);
        }
        else
        {
            var distinctTexts = texts.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var fields = BuildNotificationFields(distinctTexts, appName: string.Empty, assumeLeadingAppNameWhenUnknown: true);
            if (!string.IsNullOrWhiteSpace(fields.Title) || !string.IsNullOrWhiteSpace(fields.Body))
                fieldsToDispatch.Add(fields);
        }

        if (fieldsToDispatch.Count == 0)
            return;

        // Best-effort dismissal in accessibility mode when Suppress Toast Popups is enabled:
        // Windows has already drawn the toast before UI Automation can read it, so invoking its
        // Dismiss/Close button immediately after extraction shortens duplicate visibility.
        if (_settingsManager.Settings.SuppressToastPopups)
            TryDismissAccessibilityToast(element);

        _dispatcher.InvokeAsync(() =>
        {
            foreach (var fields in fieldsToDispatch)
            {
                if (ShouldIgnoreCapturedNotification(fields.AppName, fields.Title, fields.Body))
                    continue;

                _queueManager.AddNotification(fields.AppName, fields.Title, fields.Body);
                _capturedCount++;
            }
            UpdateAccessibilityStatus();
        });
    }

    private static void TryDismissAccessibilityToast(AutomationElement element)
    {
        try
        {
            var buttonCondition = new PropertyCondition(
                AutomationElement.ControlTypeProperty, ControlType.Button);
            var buttons = element.FindAll(TreeScope.Descendants, buttonCondition);
            foreach (AutomationElement button in buttons)
            {
                var name = NormalizeText(button.Current.Name);
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                if (name.Equals("Dismiss", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Close", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Dismiss", StringComparison.OrdinalIgnoreCase))
                {
                    if (button.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern)
                        && pattern is InvokePattern invoke)
                    {
                        invoke.Invoke();
                        return;
                    }
                }
            }

            // Fallback: some Windows 11 toast hosts expose WindowPattern.Close() directly.
            if (element.TryGetCurrentPattern(WindowPattern.Pattern, out var windowPattern)
                && windowPattern is WindowPattern window)
            {
                window.Close();
            }
        }
        catch
        {
            // Ignore stale/unsupported UIA elements — dismissal is best-effort only.
        }
    }

    internal static List<(string AppName, string Title, string Body)> SplitCombinedBrowserToasts(IReadOnlyList<string> texts)
    {
        var parts = texts
            .Select(NormalizeText)
            .Where(t => !string.IsNullOrWhiteSpace(t) && !IsIgnoredUiAutomationText(t))
            .ToList();

        if (parts.Count < 4)
            return new();

        var marker = parts[0];
        if (string.IsNullOrWhiteSpace(marker) || !IsKnownBrowserHostName(marker))
            return new();

        var markerIndexes = new List<int>();
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i].Equals(marker, StringComparison.OrdinalIgnoreCase))
                markerIndexes.Add(i);
        }

        if (markerIndexes.Count < 2 || markerIndexes[0] != 0)
            return new();

        // Reject invalid split points that would produce empty segments.
        for (var i = 1; i < markerIndexes.Count; i++)
        {
            if (markerIndexes[i] - markerIndexes[i - 1] < 2)
                return new();
        }

        markerIndexes.Add(parts.Count);

        var results = new List<(string AppName, string Title, string Body)>();
        for (var i = 0; i < markerIndexes.Count - 1; i++)
        {
            var start = markerIndexes[i];
            var end = markerIndexes[i + 1];
            var segment = parts.Skip(start).Take(end - start).ToList();
            if (segment.Count < 2)
                return new();
            if (!segment[0].Equals(marker, StringComparison.OrdinalIgnoreCase))
                return new();

            segment.RemoveAt(0); // remove browser app marker
            if (segment.Count == 0)
                return new();

            var fields = BuildNotificationFields(
                segment,
                appName: string.Empty,
                assumeLeadingAppNameWhenUnknown: true);
            var appName = string.IsNullOrWhiteSpace(fields.AppName) ? marker : fields.AppName;

            if (!string.IsNullOrWhiteSpace(fields.Title) || !string.IsNullOrWhiteSpace(fields.Body))
                results.Add((appName, fields.Title, fields.Body));
        }

        return results.Count >= 2 ? results : new();
    }

    private static bool IsKnownBrowserHostName(string value)
    {
        return KnownBrowserHostNames.Contains(value, StringComparer.OrdinalIgnoreCase);
    }

    internal static bool ShouldIgnoreCapturedNotification(string appName, string title, string body)
    {
        var normalizedAppName = NormalizeText(appName);
        if (string.IsNullOrWhiteSpace(normalizedAppName))
            return false;

        return string.Equals(normalizedAppName, "Notifications Pro", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalizedAppName, "NotificationsPro", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Checks if the window belongs to a shell host process (toast container).
    /// Uses a lock-free cache to avoid calling Process.GetProcessById on every
    /// accessibility event (hundreds/sec). Safe because OnWinEvent always runs
    /// on the dispatcher thread (WINEVENT_OUTOFCONTEXT).
    /// </summary>
    private bool IsShellHostWindow(IntPtr hwnd)
    {
        _ = GetWindowThreadProcessId(hwnd, out var processId);
        if (processId == 0) return false;

        var now = DateTime.UtcNow;

        // Check cache first (no lock needed — single-threaded access)
        if (_shellHostCache.TryGetValue(processId, out var cached) &&
            now - cached.CachedAt < ShellHostCacheTtl)
        {
            return cached.IsShellHost;
        }

        bool isShellHost;
        try
        {
            using var process = Process.GetProcessById((int)processId);
            isShellHost = process.ProcessName.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase)
                || process.ProcessName.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase)
                || process.ProcessName.Equals("ShellHost", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            isShellHost = false;
        }

        _shellHostCache[processId] = (isShellHost, now);

        // Periodic eviction to prevent unbounded growth
        if (_shellHostCache.Count > 100)
        {
            var staleKeys = _shellHostCache
                .Where(kvp => now - kvp.Value.CachedAt > ShellHostCacheTtl)
                .Select(kvp => kvp.Key).ToList();
            foreach (var key in staleKeys) _shellHostCache.Remove(key);
        }

        return isShellHost;
    }

    private bool ShouldProcessAccessibilityCandidate(IntPtr hwnd)
    {
        var now = DateTime.UtcNow;
        lock (_accessibilityGate)
        {
            if (_recentAccessibilityCandidates.TryGetValue(hwnd, out var lastSeen) &&
                now - lastSeen < AccessibilityDebounceWindow)
            {
                return false;
            }

            _recentAccessibilityCandidates[hwnd] = now;

            if (_recentAccessibilityCandidates.Count > 256)
            {
                var staleCutoff = now - TimeSpan.FromMinutes(1);
                var staleHandles = _recentAccessibilityCandidates
                    .Where(kvp => kvp.Value < staleCutoff)
                    .Select(kvp => kvp.Key)
                    .ToList();

                foreach (var staleHandle in staleHandles)
                    _recentAccessibilityCandidates.Remove(staleHandle);
            }
        }

        return true;
    }

    private void StartAccessibilityStatusTimer()
    {
        _accessibilityStatusTimer?.Stop();
        _accessibilityStatusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _accessibilityStatusTimer.Tick += OnAccessibilityStatusTick;
        _accessibilityStatusTimer.Start();
    }

    private void OnAccessibilityStatusTick(object? sender, EventArgs e)
    {
        if (!_usingAccessibility || !_isRunning) return;
        UpdateAccessibilityStatus();
    }

    private void UpdateAccessibilityStatus(string? prefix = null)
    {
        var classHint = string.Empty;
        if (_lastAccessibilityClassName != null)
            classHint = $", last class {_lastAccessibilityClassName}";

        var suffix = $"{_capturedCount} captured, {_accessibilityCandidateCount} candidates, {_accessibilityEventCount} events{classHint}";
        StatusMessage = string.IsNullOrWhiteSpace(prefix)
            ? $"Accessibility mode — {suffix}"
            : $"{prefix} — {suffix}";
        StatusChanged?.Invoke();
    }

    private string? _lastAccessibilityClassName;

    private static string NormalizeText(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var normalized = value
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Replace("\t", " ", StringComparison.Ordinal)
            .Trim();
        return normalized;
    }

    private static bool IsIgnoredUiAutomationText(string text)
    {
        return text.Equals("Dismiss", StringComparison.OrdinalIgnoreCase)
            || text.Equals("Close", StringComparison.OrdinalIgnoreCase)
            || text.Equals("Notification", StringComparison.OrdinalIgnoreCase)
            || text.Equals("Notification center", StringComparison.OrdinalIgnoreCase)
            || text.Equals("Clear all notifications", StringComparison.OrdinalIgnoreCase)
            || text.Equals("Do not disturb", StringComparison.OrdinalIgnoreCase);
    }

    private static (string AppName, string Title, string Body) BuildNotificationFields(
        IReadOnlyList<string> texts, string appName, bool assumeLeadingAppNameWhenUnknown)
    {
        var normalizedAppName = NormalizeText(appName);
        var parts = texts
            .Select(NormalizeText)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .ToList();

        if (parts.Count == 0)
            return (normalizedAppName, string.Empty, string.Empty);

        if (!string.IsNullOrWhiteSpace(normalizedAppName)
            && parts.Count > 1
            && parts[0].Equals(normalizedAppName, StringComparison.OrdinalIgnoreCase))
        {
            parts.RemoveAt(0);
        }
        else if (string.IsNullOrWhiteSpace(normalizedAppName)
                 && assumeLeadingAppNameWhenUnknown
                 && parts.Count >= 3)
        {
            normalizedAppName = parts[0];
            parts.RemoveAt(0);
        }

        if (parts.Count == 0)
            return (normalizedAppName, string.Empty, string.Empty);

        var title = parts[0];
        var body = parts.Count > 1
            ? string.Join("\n", parts.Skip(1))
            : string.Empty;

        return (normalizedAppName, title, body);
    }

    // ========================
    //  Shared
    // ========================

    private void OnSettingsChanged()
    {
        var desiredInterval = GetWinRtPollInterval(_settingsManager.Settings.SuppressToastPopups);
        if (_pollTimer != null && _pollTimer.Interval != desiredInterval)
        {
            _dispatcher.InvokeAsync(() =>
            {
                if (_pollTimer != null)
                    _pollTimer.Interval = desiredInterval;
            });
        }

        var normalizedMode = NotificationCaptureModeHelper.NormalizeMode(_settingsManager.Settings.NotificationCaptureMode);
        if (string.Equals(normalizedMode, _configuredCaptureMode, StringComparison.OrdinalIgnoreCase))
            return;

        _configuredCaptureMode = normalizedMode;
        _dispatcher.InvokeAsync(async () => await RetryAccessAsync());
    }

    private void SwitchToAccessibility(string reason)
    {
        if (_usingAccessibility)
        {
            UpdateAccessibilityStatus(reason);
            return;
        }

        _pollTimer?.Stop();
        _pollTimer = null;
        _isPolling = false;

        if (_listener != null)
            _listener.NotificationChanged -= OnNotificationChanged;

        lock (_seenIdsGate)
            _seenIds.Clear();
        _isRunning = false;
        _usingAccessibility = false;
        IsAccessGranted = false;
        StatusMessage = $"{reason} — switching to accessibility mode";
        StatusChanged?.Invoke();
        StartAccessibilityCapture(reason);
    }

    public async Task RetryAccessAsync()
    {
        if (_disposed)
            return;

        Stop();
        _pollCount = 0;
        _winrtEventCount = 0;
        _capturedCount = 0;
        _lastReportedCapturedCount = -1;
        _lastReportedSystemCount = -1;
        _lastStatusUpdateUtc = DateTime.MinValue;
        _accessibilityCandidateCount = 0;
        _accessibilityEventCount = 0;
        await InitializeAsync();
    }

    public void Stop()
    {
        Interlocked.Increment(ref _sessionGeneration);
        _isRunning = false;
        _pollTimer?.Stop();
        _pollTimer = null;
        _isPolling = false;

        if (_accessibilityStatusTimer != null)
        {
            _accessibilityStatusTimer.Tick -= OnAccessibilityStatusTick;
            _accessibilityStatusTimer.Stop();
            _accessibilityStatusTimer = null;
        }

        if (_listener != null)
            _listener.NotificationChanged -= OnNotificationChanged;

        if (_winEventShowHook != IntPtr.Zero)
        {
            UnhookWinEvent(_winEventShowHook);
            _winEventShowHook = IntPtr.Zero;
        }

        if (_winEventNameChangeHook != IntPtr.Zero)
        {
            UnhookWinEvent(_winEventNameChangeHook);
            _winEventNameChangeHook = IntPtr.Zero;
        }

        lock (_seenIdsGate)
            _seenIds.Clear();
        _shellHostCache.Clear();
        lock (_accessibilityGate)
        {
            _recentAccessibilityCandidates.Clear();
        }
        _usingAccessibility = false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _settingsManager.SettingsChanged -= OnSettingsChanged;
        Stop();
    }
}
