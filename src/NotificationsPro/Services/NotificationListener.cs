using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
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
    private volatile bool _captureStopped;
    private volatile bool _awaitingSetup;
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
    public string ListenerMode => _usingAccessibility
        ? "Accessibility"
        : (IsAccessGranted
            ? "WinRT"
            : (_awaitingSetup
                ? "Setup"
                : (_captureStopped ? "Stopped" : "Initializing")));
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

    public void PauseForFirstRunSetup()
    {
        if (_disposed)
            return;

        Stop();
        _awaitingSetup = true;
        _captureStopped = true;
        IsAccessGranted = false;
        StatusMessage = "Waiting for First-Time Setup — capture has not started yet";
        StatusChanged?.Invoke();
    }

    public Task<bool> InitializeAsync()
    {
        return InitializeWithProviderAsync(() =>
        {
            _listener = UserNotificationListener.Current;
            return _listener.RequestAccessAsync().AsTask();
        });
    }

    internal async Task<bool> InitializeWithProviderAsync(
        Func<Task<UserNotificationListenerAccessStatus>> requestAccessAsync,
        Action? startWinRtListening = null)
    {
        _configuredCaptureMode = NotificationCaptureModeHelper.NormalizeMode(_settingsManager.Settings.NotificationCaptureMode);
        _awaitingSetup = false;
        _captureStopped = false;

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
            StatusMessage = "Requesting Windows notification access...";
            StatusChanged?.Invoke();

            var accessStatus = await requestAccessAsync();
            if (_disposed || generation != Volatile.Read(ref _sessionGeneration))
                return false;

            if (accessStatus == UserNotificationListenerAccessStatus.Allowed)
            {
                IsAccessGranted = true;
                _captureStopped = false;
                StatusMessage = "Access granted — starting WinRT listener";
                StatusChanged?.Invoke();
                if (startWinRtListening != null)
                    startWinRtListening();
                else
                    StartWinRTListening();
                return true;
            }

            HandleWinRtUnavailableOrFailed($"WinRT access: {accessStatus}");
            return _usingAccessibility;
        }
        catch (Exception ex)
        {
            if (_disposed || generation != Volatile.Read(ref _sessionGeneration))
                return false;
            HandleWinRtUnavailableOrFailed($"WinRT unavailable ({ex.GetType().Name})");
            return _usingAccessibility;
        }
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
            HandleWinRtUnavailableOrFailed($"WinRT seed failed ({ex.GetType().Name})");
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
                            var excluded = QueueManager.ShouldExcludeNotification(
                                _settingsManager.Settings, fields.AppName, fields.Title, fields.Body);
                            if (!excluded)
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
                    var fields = extracted.Value;
                    var excluded = QueueManager.ShouldExcludeNotification(_settingsManager.Settings, fields.AppName, fields.Title, fields.Body);
                    if (!excluded)
                        _capturedCount++;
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
            HandleWinRtUnavailableOrFailed($"WinRT poll failed ({ex.GetType().Name})");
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
                    var fields = extracted.Value;
                    var excluded = QueueManager.ShouldExcludeNotification(_settingsManager.Settings, fields.AppName, fields.Title, fields.Body);
                    if (!excluded)
                        _capturedCount++;
                    _queueManager.AddNotification(fields.AppName, fields.Title, fields.Body);
                }
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            if (_disposed || !_isRunning || generation != Volatile.Read(ref _sessionGeneration))
                return;
            HandleWinRtUnavailableOrFailed($"WinRT access revoked ({ex.GetType().Name})");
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
            var rawTexts = ExtractWinRtRawTexts(notification.Notification.Visual);
            if (rawTexts.Count == 0) return null;

            var appName = NormalizeSingleLineText(notification.AppInfo?.DisplayInfo?.DisplayName ?? string.Empty);
            var fields = BuildNotificationFields(rawTexts, appName, assumeLeadingAppNameWhenUnknown: false);
            if (ShouldIgnoreCapturedNotification(fields.AppName, fields.Title, fields.Body))
            {
                isIgnoredSelf = true;
                return null;
            }

            // Suppress the Windows toast popup immediately once text is in RAM so the system
            // banner has the smallest possible chance to flash on screen.
            // Never suppress/remove native Windows toasts for apps or rules excluded by the user.
            var isExcluded = QueueManager.ShouldExcludeNotification(
                _settingsManager.Settings, fields.AppName, fields.Title, fields.Body);
            if (!isExcluded && _settingsManager.Settings.SuppressToastPopups && listener != null)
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

    private static List<string> ExtractWinRtRawTexts(NotificationVisual? visual)
    {
        if (visual == null)
            return new List<string>();

        var bestTexts = new List<string>();
        var genericBinding = visual.GetBinding(KnownNotificationBindings.ToastGeneric);
        if (genericBinding != null)
        {
            bestTexts = genericBinding.GetTextElements()
                .Select(t => t.Text ?? string.Empty)
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .ToList();
        }

        // Fall back to other visual bindings (e.g. ToastText02 / ToastImageAndText02 / ToastText04)
        // when ToastGeneric is absent or carries fewer text elements than another binding.
        if (bestTexts.Count < 2 && visual.Bindings != null)
        {
            foreach (var binding in visual.Bindings)
            {
                var candidateTexts = binding.GetTextElements()
                    .Select(t => t.Text ?? string.Empty)
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .ToList();
                if (candidateTexts.Count > bestTexts.Count)
                    bestTexts = candidateTexts;
            }
        }

        return bestTexts;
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

            // When multiple toasts are stacked in the same host window they appear as distinct
            // notification containers (each carrying its own title + body and collectively covering
            // all toast text). Guard against splitting internal header/body/footer groups of a
            // single Windows 11 toast, which would drop sibling body text or let ReplaceMode
            // overwrite the card with a partial fragment.
            var settingsSnapshot = _settingsManager.Settings;
            var knownAppNames = GetKnownAccessibilityAppNames(settingsSnapshot);
            var rootTexts = ExtractRawTextsFromAutomationElement(element);
            var splitContainers = FindNotificationSplitContainers(element, rootTexts);
            var allFields = new List<(string AppName, string Title, string Body)>();
            if (splitContainers.Count >= 2)
            {
                foreach (var container in splitContainers)
                    allFields.AddRange(BuildAccessibilityFields(ExtractRawTextsFromAutomationElement(container), knownAppNames));
            }
            else
            {
                allFields.AddRange(BuildAccessibilityFields(rootTexts, knownAppNames));
            }

            if (allFields.Count == 0)
                return;

            // Best-effort dismissal in accessibility mode when Suppress Toast Popups is enabled:
            // dismiss once AFTER all text from the toast host is safely in RAM, and only if at least
            // one extracted notification is not excluded by per-app mute / mute rules / unknown-app guard.
            var hasNonExcludedToast = allFields.Any(f =>
                !ShouldIgnoreCapturedNotification(f.AppName, f.Title, f.Body)
                && !QueueManager.ShouldExcludeNotification(settingsSnapshot, f.AppName, f.Title, f.Body));
            if (hasNonExcludedToast && settingsSnapshot.SuppressToastPopups)
                TryDismissAccessibilityToast(element);

            _dispatcher.InvokeAsync(() =>
            {
                foreach (var fields in allFields)
                {
                    if (ShouldIgnoreCapturedNotification(fields.AppName, fields.Title, fields.Body))
                        continue;

                    var isExcluded = QueueManager.ShouldExcludeNotification(
                        _settingsManager.Settings, fields.AppName, fields.Title, fields.Body);
                    _queueManager.AddNotification(fields.AppName, fields.Title, fields.Body);
                    if (!isExcluded)
                        _capturedCount++;
                }
                UpdateAccessibilityStatus();
            });
        }
        catch
        {
            // Automation element may have been disposed — skip
        }
    }

    /// <summary>
    /// Searches for stacked multi-toast container boundaries at depth 1 then depth 2/3.
    /// Only splits when at least 2 sibling containers each look like a complete notification
    /// (≥2 distinct text entries) AND together cover all relevant text in the host window,
    /// preventing internal layout groups inside a single Windows 11 toast from dropping body text.
    /// </summary>
    private static List<AutomationElement> FindNotificationSplitContainers(
        AutomationElement root,
        IReadOnlyList<string> rootRawTexts)
    {
        var listItemCondition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem);
        var containerCondition = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Pane),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group),
            listItemCondition);

        // Prefer explicit ListItem toast entries first when multiple stacked toasts exist.
        var listItems = TrySelectValidSplitContainers(root.FindAll(TreeScope.Descendants, listItemCondition), rootRawTexts);
        if (listItems.Count >= 2)
            return listItems;

        // Depth 1 — most common stacked layout
        var depth1Raw = root.FindAll(TreeScope.Children, containerCondition);
        var depth1Split = TrySelectValidSplitContainers(depth1Raw, rootRawTexts);
        if (depth1Split.Count >= 2)
            return depth1Split;

        var depth1WithText = FilterContainersWithRelevantText(depth1Raw);
        // Depth 2 — notifications nested inside a single intermediate pane
        if (depth1WithText.Count == 1)
        {
            var depth2Raw = depth1WithText[0].FindAll(TreeScope.Children, containerCondition);
            var depth2Split = TrySelectValidSplitContainers(depth2Raw, rootRawTexts);
            if (depth2Split.Count >= 2)
                return depth2Split;

            var depth2WithText = FilterContainersWithRelevantText(depth2Raw);
            // Depth 3 — one more level of nesting (seen on some Windows 11 builds)
            if (depth2WithText.Count == 1)
            {
                var depth3Raw = depth2WithText[0].FindAll(TreeScope.Children, containerCondition);
                var depth3Split = TrySelectValidSplitContainers(depth3Raw, rootRawTexts);
                if (depth3Split.Count >= 2)
                    return depth3Split;
            }
        }

        return new List<AutomationElement>();
    }

    private static List<AutomationElement> TrySelectValidSplitContainers(
        AutomationElementCollection candidates,
        IReadOnlyList<string> rootRawTexts)
    {
        var nonEmptyContainers = new List<AutomationElement>();
        var containerTextSets = new List<IReadOnlyList<string>>();

        foreach (AutomationElement candidate in candidates)
        {
            var texts = ExtractRawTextsFromAutomationElement(candidate);
            if (texts.Count > 0)
            {
                nonEmptyContainers.Add(candidate);
                containerTextSets.Add(texts);
            }
        }

        return ShouldSplitContainerTexts(rootRawTexts, containerTextSets)
            ? nonEmptyContainers
            : new List<AutomationElement>();
    }

    internal static bool ShouldSplitContainerTexts(
        IReadOnlyList<string> rootRawTexts,
        IReadOnlyList<IReadOnlyList<string>> containerTextSets)
    {
        if (containerTextSets.Count < 2)
            return false;

        // Every split container must resemble a complete notification (at least 2 distinct
        // non-ignored text entries, e.g. Title + Body or AppName + Title), not a single-label
        // header/footer layout group inside one toast.
        var coveredTexts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var set in containerTextSets)
        {
            var distinct = set
                .Select(NormalizeSingleLineText)
                .Where(t => !string.IsNullOrWhiteSpace(t) && !IsIgnoredUiAutomationText(t))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (distinct.Count < 2)
                return false;

            foreach (var text in distinct)
                coveredTexts.Add(text);
        }

        // Splitting must not silently drop sibling body/title text that sits outside the child containers.
        foreach (var rootText in rootRawTexts)
        {
            var normalized = NormalizeSingleLineText(rootText);
            if (string.IsNullOrWhiteSpace(normalized) || IsIgnoredUiAutomationText(normalized))
                continue;

            if (!coveredTexts.Contains(normalized))
                return false;
        }

        return true;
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
        return ExtractRawTextsFromAutomationElement(element).Count > 0;
    }

    private static List<string> ExtractRawTextsFromAutomationElement(AutomationElement element)
    {
        var texts = new List<string>();
        try
        {
            var textCondition = new PropertyCondition(
                AutomationElement.ControlTypeProperty, ControlType.Text);
            var textElements = element.FindAll(TreeScope.Descendants, textCondition);
            foreach (AutomationElement textEl in textElements)
            {
                var raw = ReadAutomationElementText(textEl);
                var singleLine = NormalizeSingleLineText(raw);
                if (!string.IsNullOrWhiteSpace(singleLine) && !IsIgnoredUiAutomationText(singleLine))
                    texts.Add(raw);
            }

            // Fallback for custom/rich toast bodies exposed via Document or Edit controls when
            // standard ControlType.Text yielded fewer than 2 entries (e.g. title only).
            if (texts.Count < 2)
            {
                var richTextCondition = new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                var richElements = element.FindAll(TreeScope.Descendants, richTextCondition);
                foreach (AutomationElement richEl in richElements)
                {
                    var raw = ReadAutomationElementText(richEl);
                    var singleLine = NormalizeSingleLineText(raw);
                    if (!string.IsNullOrWhiteSpace(singleLine) && !IsIgnoredUiAutomationText(singleLine))
                        texts.Add(raw);
                }
            }

            // Last-resort fallback: if child elements only exposed 0-1 entries, inspect the container's
            // own multi-line UIA Name (some Windows 11 toast hosts populate it with title + body).
            if (texts.Count < 2)
            {
                var rootName = element.Current.Name ?? string.Empty;
                var rootLines = SplitNormalizedLines(rootName)
                    .Where(l => !IsIgnoredUiAutomationText(l))
                    .ToList();
                if (rootLines.Count > texts.Count)
                    texts.AddRange(rootLines);
            }
        }
        catch
        {
            // Ignore stale/disposed accessibility elements.
        }

        return texts;
    }

    private static string ReadAutomationElementText(AutomationElement element)
    {
        try
        {
            var name = element.Current.Name;
            if (!string.IsNullOrWhiteSpace(name))
                return name;

            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var valueObj)
                && valueObj is ValuePattern valuePattern
                && !string.IsNullOrWhiteSpace(valuePattern.Current.Value))
            {
                return valuePattern.Current.Value;
            }

            if (element.TryGetCurrentPattern(TextPattern.Pattern, out var textObj)
                && textObj is TextPattern textPattern)
            {
                var docText = textPattern.DocumentRange?.GetText(-1);
                if (!string.IsNullOrWhiteSpace(docText))
                    return docText;
            }
        }
        catch
        {
            // Ignore transient UIA property/pattern access failures.
        }

        return string.Empty;
    }

    private List<string> GetKnownAccessibilityAppNames(Models.AppSettings settings)
    {
        var known = new List<string>(KnownBrowserHostNames);
        known.AddRange(settings.MutedApps);
        known.AddRange(_queueManager.SeenAppNames);
        known.AddRange(settings.MuteRules.Select(r => r.AppFilter).Where(f => !string.IsNullOrWhiteSpace(f)));
        known.AddRange(settings.HighlightRules.Select(r => r.AppFilter).Where(f => !string.IsNullOrWhiteSpace(f)));
        known.AddRange(settings.NarrationRules.Select(r => r.AppFilter).Where(f => !string.IsNullOrWhiteSpace(f)));
        return known
            .Select(n => n?.Trim() ?? string.Empty)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    internal static List<(string AppName, string Title, string Body)> BuildAccessibilityFields(
        IReadOnlyList<string> rawTexts,
        IEnumerable<string>? knownAppNames = null)
    {
        var results = new List<(string AppName, string Title, string Body)>();
        if (rawTexts.Count == 0)
            return results;

        // Try to split merged browser notifications from a single accessibility host
        // (e.g., simultaneous Reddit + X toasts from Chrome).
        var splitFields = SplitCombinedBrowserToasts(rawTexts);
        if (splitFields.Count >= 2)
        {
            results.AddRange(splitFields);
            return results;
        }

        var fields = BuildNotificationFields(
            rawTexts,
            appName: string.Empty,
            assumeLeadingAppNameWhenUnknown: true,
            knownAppNames: knownAppNames);
        if (!string.IsNullOrWhiteSpace(fields.Title) || !string.IsNullOrWhiteSpace(fields.Body))
            results.Add(fields);

        return results;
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
        => NormalizeSingleLineText(value);

    private static string NormalizeSingleLineText(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var normalized = value
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Replace("\t", " ", StringComparison.Ordinal)
            .Trim();
        return normalized;
    }

    private static List<string> SplitNormalizedLines(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return new List<string>();

        return value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Select(line => line.Replace("\t", " ", StringComparison.Ordinal).Trim())
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToList();
    }

    private static string NormalizeMultiLineText(string value)
    {
        var lines = SplitNormalizedLines(value);
        return lines.Count == 0 ? string.Empty : string.Join("\n", lines);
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

    internal static (string AppName, string Title, string Body) BuildNotificationFields(
        IReadOnlyList<string> texts,
        string appName,
        bool assumeLeadingAppNameWhenUnknown,
        IEnumerable<string>? knownAppNames = null)
    {
        var normalizedAppName = NormalizeSingleLineText(appName);
        var parts = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in texts)
        {
            var multiLine = NormalizeMultiLineText(raw);
            if (string.IsNullOrWhiteSpace(multiLine))
                continue;

            var singleKey = NormalizeSingleLineText(multiLine);
            if (seen.Add(singleKey))
                parts.Add(multiLine);
        }

        if (parts.Count == 0)
            return (normalizedAppName, string.Empty, string.Empty);

        // If the entire notification arrived in a single multi-line text element (common for
        // Electron/Chromium/scripted toasts), split lines so Title and Body are separated cleanly.
        if (parts.Count == 1)
        {
            var singleElementLines = SplitNormalizedLines(parts[0]);
            if (singleElementLines.Count >= 2)
                parts = singleElementLines;
        }

        if (!string.IsNullOrWhiteSpace(normalizedAppName)
            && parts.Count > 1
            && NormalizeSingleLineText(parts[0]).Equals(normalizedAppName, StringComparison.OrdinalIgnoreCase))
        {
            parts.RemoveAt(0);
        }
        else if (string.IsNullOrWhiteSpace(normalizedAppName)
                 && assumeLeadingAppNameWhenUnknown
                 && (parts.Count >= 3
                     || (parts.Count == 2 && MatchesExactOrWildcardKnownApp(NormalizeSingleLineText(parts[0]), knownAppNames))))
        {
            normalizedAppName = NormalizeSingleLineText(parts[0]);
            parts.RemoveAt(0);
        }

        if (parts.Count == 0)
            return (normalizedAppName, string.Empty, string.Empty);

        var title = NormalizeSingleLineText(parts[0]);
        var body = parts.Count > 1
            ? string.Join("\n", parts.Skip(1))
            : string.Empty;

        return (normalizedAppName, title, body);
    }

    private static bool MatchesExactOrWildcardKnownApp(string candidate, IEnumerable<string>? knownAppNames)
    {
        if (string.IsNullOrWhiteSpace(candidate) || knownAppNames == null)
            return false;

        foreach (var rawKnown in knownAppNames)
        {
            var known = rawKnown?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(known))
                continue;

            if (string.Equals(candidate, known, StringComparison.OrdinalIgnoreCase))
                return true;

            if (known.Contains('*', StringComparison.Ordinal))
            {
                var wildcardPattern = "^" + Regex.Escape(known).Replace(@"\*", ".*", StringComparison.Ordinal) + "$";
                try
                {
                    if (Regex.IsMatch(candidate, wildcardPattern, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)))
                        return true;
                }
                catch
                {
                    // Ignore invalid/timed-out wildcard pattern.
                }
            }
        }

        return false;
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
        if (_awaitingSetup)
            return;

        _dispatcher.InvokeAsync(async () => await RetryAccessAsync());
    }

    internal void HandleWinRtUnavailableOrFailed(string reason)
    {
        if (!NotificationCaptureModeHelper.AllowsAccessibilityFallback(_configuredCaptureMode))
        {
            StopWinRtWithoutFallback(reason);
            return;
        }

        SwitchToAccessibility(reason);
    }

    private void StopWinRtWithoutFallback(string reason)
    {
        _pollTimer?.Stop();
        _pollTimer = null;
        _isPolling = false;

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

        _isRunning = false;
        _usingAccessibility = false;
        IsAccessGranted = false;
        _captureStopped = true;
        StatusMessage = $"WinRT-only mode: {reason} — capture stopped";
        StatusChanged?.Invoke();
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
        _captureStopped = false;
        _awaitingSetup = false;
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
