using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Application = System.Windows.Application;
using NotificationsPro.Helpers;
using NotificationsPro.Models;
using NotificationsPro.Services;
using NotificationsPro.ViewModels;
using NotificationsPro.Views;
using Windows.ApplicationModel;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace NotificationsPro;

public partial class App : Application
{
    private const string SingleInstanceMutexName = "Local\\NotificationsPro_SingleInstance";
    private const string CliPipeName = "NotificationsPro_CliPipe_v1";

    private Mutex? _singleInstanceMutex;
    private CancellationTokenSource? _cliPipeCts;
    private WinForms.NotifyIcon? _trayIcon;
    private OverlayWindow? _overlayWindow;
    private SettingsWindow? _settingsWindow;
    private QueueManager? _queueManager;
    private SettingsManager? _settingsManager;
    private OverlayViewModel? _overlayViewModel;
    private SettingsViewModel? _settingsViewModel;

    private NotificationListener? _notificationListener;
    private HotkeyManager? _hotkeyManager;
    private string _lastHotkeySignature = string.Empty;
    private SpokenNotificationService? _spokenNotificationService;
    private (bool IsPaused, int BadgeBucket)? _lastTrayIconState;
    private bool _highContrastOverrideActive;
    private bool _cleanedUp;

    private WinForms.ContextMenuStrip? _trayContextMenu;
    private WinForms.ToolStripMenuItem? _showHideItem;
    private WinForms.ToolStripMenuItem? _pauseResumeItem;
    private WinForms.ToolStripMenuItem? _clickThroughItem;
    private WinForms.ToolStripMenuItem? _resizeOverlayItem;
    private WinForms.ToolStripMenuItem? _alwaysOnTopItem;
    private WinForms.ToolStripMenuItem? _clearAllItem;
    private WinForms.ToolStripMenuItem? _statusItem;
    private WinForms.ToolStripMenuItem? _accessDetailItem;
    private WinForms.ToolStripMenuItem? _grantAccessItem;
    private WinForms.ToolStripMenuItem? _focusModeItem;
    private WinForms.ToolStripMenuItem? _quickMuteItem;
    private WinForms.ToolStripMenuItem? _themeSwitchItem;
    private WinForms.ToolStripMenuItem? _profileSwitchItem;
    private string? _lastAppliedProfileName;
    private ProfileManager? _profileManager;
    private DispatcherTimer? _focusTimer;
    private DateTime _focusEndTime;
    private ThemeManager? _themeManager;
    private DispatcherTimer? _presentationTimer;
    private bool _presentationDndActive;
    private DispatcherTimer? _themeScheduleTimer;
    private string? _lastScheduledTheme;
    private System.ComponentModel.PropertyChangedEventHandler? _highContrastHandler;
    private bool _suppressSettingsWindowAutoRefresh;
    private bool _pendingSettingsWindowBulkRefresh;
    private WelcomeSetupWindow? _welcomeSetupWindow;

    // Unpackaged desktop apps need an explicit AppUserModelID so the OS can
    // identify them in Privacy > Notifications and grant listener access.
    [DllImport("shell32.dll", SetLastError = true)]
    private static extern void SetCurrentProcessExplicitAppUserModelID(
        [MarshalAs(UnmanagedType.LPWStr)] string appId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private enum TaskbarEdge
    {
        Bottom,
        Top,
        Left,
        Right
    }

    private static bool HasPackageIdentity() => PackageIdentityHelper.HasPackageIdentity();

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Enforce single instance and forward CLI arguments to the running tray instance.
        bool createdNew;
        try
        {
            _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out createdNew);
        }
        catch
        {
            createdNew = true;
        }

        if (!createdNew)
        {
            var forwardedArgs = e.Args.Length > 0 ? e.Args : new[] { "--show-settings" };
            TryForwardCliArgumentsToRunningInstance(forwardedArgs);
            _singleInstanceMutex?.Dispose();
            _singleInstanceMutex = null;
            Shutdown();
            return;
        }

        // Global exception handlers — show error details instead of silently closing
        DispatcherUnhandledException += (_, args) =>
        {
            System.Windows.MessageBox.Show(
                SafeErrorDialogHelper.BuildErrorMessage(
                    "Notifications Pro hit an unexpected UI error",
                    args.Exception,
                    "If the app becomes unstable, restart it"),
                "Notifications Pro Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                try
                {
                    var message = SafeErrorDialogHelper.BuildErrorMessage(
                        "Notifications Pro hit an unexpected error",
                        ex,
                        "Restart the app before using it again");
                    if (Dispatcher.CheckAccess())
                    {
                        System.Windows.MessageBox.Show(message, "Notifications Pro Fatal Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                    else
                    {
                        Dispatcher.BeginInvoke(() =>
                            System.Windows.MessageBox.Show(message, "Notifications Pro Fatal Error", MessageBoxButton.OK, MessageBoxImage.Error));
                    }
                }
                catch { }
            }
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            args.SetObserved();
        };

        StartCliPipeServer();

        // Only unpackaged desktop runs need an explicit AUMID. In the MSIX build
        // Windows already provides package identity, and overriding it creates a
        // second notification identity that can break listener permissions.
        if (!HasPackageIdentity())
            SetCurrentProcessExplicitAppUserModelID("NotificationsPro.App");

        _settingsManager = new SettingsManager();
        _settingsManager.Load();
        _themeManager = new ThemeManager();
        _profileManager = new ProfileManager();

        // Sync the packaged StartupTask with the saved setting
        SyncStartupTaskState();

        _queueManager = new QueueManager(_settingsManager);
        _spokenNotificationService = new SpokenNotificationService(_queueManager, _settingsManager, Dispatcher);

        _notificationListener = new NotificationListener(_queueManager, Dispatcher, _settingsManager);
        _notificationListener.StatusChanged += UpdateStatusItem;

        _overlayViewModel = new OverlayViewModel(_queueManager, _settingsManager);
        _settingsViewModel = new SettingsViewModel(_settingsManager, _queueManager);
        _settingsViewModel.ConfigureRetryNotificationAccess(() =>
            _notificationListener?.RetryAccessAsync() ?? Task.CompletedTask);
        _settingsViewModel.ConfigureRefreshSettingsWindow(RefreshSettingsWindowAfterBulkApply);
        _settingsViewModel.ConfigureSettingsWindowBulkApplyState(SetSettingsWindowBulkApplyState);
        _settingsViewModel.ConfigureToggleOverlayResizeMode(ToggleResizeModeFromUi);
        _settingsViewModel.ConfigureOpenFirstTimeSetup(() =>
            ShowFirstTimeSetup(isRerun: _settingsManager?.Settings.HasCompletedFirstRunSetup == true));
        _settingsViewModel.ConfigureOpenSettingsTab(ShowSettingsOnTab);
        UpdateSettingsDiagnostics();

        // Play notification sounds
        _queueManager.NotificationAdded += appName =>
            Services.SoundService.PlaySound(appName, _settingsManager.Settings);

        // Update tray icon badge and Clear All availability when notification count changes
        ((System.Collections.Specialized.INotifyCollectionChanged)_queueManager.VisibleNotifications)
            .CollectionChanged += (_, _) => Dispatcher.InvokeAsync(() =>
            {
                UpdateTrayIcon();
                if (_clearAllItem != null)
                    _clearAllItem.Enabled = (_queueManager?.VisibleNotifications.Count ?? 0) > 0;
            });

        SetupTrayIcon();

        // Apply settings window theme preset/custom palette + sync tray context menu theme.
        var initialThemeSettings = GetEffectiveRuntimeSettings();
        Services.SettingsThemeService.ApplySettingsTheme(initialThemeSettings);
        ApplyTrayMenuTheme(initialThemeSettings);
        _settingsManager.SettingsChanged += () =>
        {
            var effective = GetEffectiveRuntimeSettings();
            Services.SettingsThemeService.ApplySettingsTheme(effective);
            ApplyTrayMenuTheme(effective);
        };
        _settingsManager.SettingsChanged += RefreshOpenSettingsWindowFromCurrentSettings;

        // Apply High Contrast theme if active and respected (runtime override without clobbering saved theme)
        ApplyHighContrastIfNeeded();
        _settingsManager.SettingsChanged += ApplyHighContrastIfNeeded;
        _highContrastHandler = (_, args) =>
        {
            if (args.PropertyName == nameof(SystemParameters.HighContrast))
                Dispatcher.Invoke(ApplyHighContrastIfNeeded);
        };
        SystemParameters.StaticPropertyChanged += _highContrastHandler;

        if (_settingsManager.Settings.OverlayVisible)
            ShowOverlay();

        // Register global hotkeys using a dedicated hidden message window so hotkeys work
        // even while the overlay is hidden, and only re-register when hotkey settings change.
        _settingsManager.SettingsChanged += RefreshHotkeys;
        RefreshHotkeys();

        // Presentation mode: poll for fullscreen apps every 3 seconds
        _presentationTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _presentationTimer.Tick += OnPresentationTimerTick;
        _presentationTimer.Start();

        // Theme schedule: check every 60 seconds for time-based theme switching
        _themeScheduleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _themeScheduleTimer.Tick += OnThemeScheduleTimerTick;
        _themeScheduleTimer.Start();
        OnThemeScheduleTimerTick(null, EventArgs.Empty);

        // On a brand-new install, defer all notification capture until the user explicitly
        // chooses their capture route and completes First-Time Setup (nothing fires unless enabled).
        if (!_settingsManager.Settings.HasCompletedFirstRunSetup)
        {
            _notificationListener.PauseForFirstRunSetup();
            ShowFirstTimeSetup(isRerun: false);
        }
        else
        {
            await _notificationListener.InitializeAsync();
        }

        // Process CLI arguments after startup initialization
        ProcessCliArguments(e.Args);
    }

    private void ProcessCliArguments(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i].ToLowerInvariant();
            switch (arg)
            {
                case "--pause":
                    _queueManager?.Pause();
                    UpdateMenuLabels();
                    break;
                case "--resume":
                    ClearFocusModeTimer();
                    _queueManager?.Resume();
                    UpdateMenuLabels();
                    break;
                case "--theme" when i + 1 < args.Length:
                    ApplyThemeByName(args[++i]);
                    break;
                case "--send-test":
                    _settingsViewModel?.PreviewNotificationCommand.Execute(null);
                    break;
                case "--hide":
                    HideOverlay();
                    break;
                case "--show":
                    ShowOverlay();
                    break;
                case "--show-settings":
                    ShowSettings();
                    break;
                case "--first-run-setup":
                    ShowFirstTimeSetup(isRerun: _settingsManager?.Settings.HasCompletedFirstRunSetup == true);
                    break;
            }
        }
    }

    private static void TryForwardCliArgumentsToRunningInstance(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", CliPipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(1500);
            using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: false);
            foreach (var arg in args)
            {
                if (!string.IsNullOrWhiteSpace(arg))
                    writer.WriteLine(arg.Replace("\r", string.Empty).Replace("\n", string.Empty));
            }
            writer.Flush();
        }
        catch
        {
            // Running instance may be exiting; ignore cleanly.
        }
    }

    private void StartCliPipeServer()
    {
        _cliPipeCts?.Cancel();
        _cliPipeCts = new CancellationTokenSource();
        var token = _cliPipeCts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        CliPipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(token);

                    using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                    var received = new List<string>();
                    while (received.Count < 16)
                    {
                        var line = await reader.ReadLineAsync(token);
                        if (line == null)
                            break;
                        if (!string.IsNullOrWhiteSpace(line))
                            received.Add(line.Trim());
                    }

                    if (received.Count > 0)
                    {
                        var argsToApply = received.ToArray();
                        _ = Dispatcher.InvokeAsync(() => ProcessCliArguments(argsToApply));
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    try { await Task.Delay(250, token); } catch { break; }
                }
            }
        }, token);
    }

    private void ApplyThemeByName(string themeName)
    {
        var normalizedName = string.Equals(themeName?.Trim(), "Windows Light", StringComparison.OrdinalIgnoreCase)
            ? "Light"
            : themeName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedName))
            return;

        var theme = ThemePreset.BuiltInThemes
            .FirstOrDefault(t => t.Name.Equals(normalizedName, StringComparison.OrdinalIgnoreCase));
        if (theme == null && _themeManager != null)
            theme = _themeManager.LoadCustomThemes()
                .FirstOrDefault(t => t.Name.Equals(normalizedName, StringComparison.OrdinalIgnoreCase));
        if (theme != null)
            ApplyThemeFromTray(theme);
    }

    private void OnThemeScheduleTimerTick(object? sender, EventArgs e)
    {
        if (_settingsManager == null)
            return;

        if (!_settingsManager.Settings.ThemeScheduleEnabled)
        {
            _lastScheduledTheme = null;
            return;
        }

        var settings = _settingsManager.Settings;
        if (!TimeSpan.TryParse(settings.DayStartTime, out var dayStart) ||
            !TimeSpan.TryParse(settings.NightStartTime, out var nightStart))
            return;

        var now = DateTime.Now.TimeOfDay;
        var isDaytime = dayStart < nightStart
            ? now >= dayStart && now < nightStart
            : now >= dayStart || now < nightStart;

        var targetTheme = isDaytime ? settings.DayThemeName : settings.NightThemeName;
        if (string.Equals(targetTheme, _lastScheduledTheme, StringComparison.OrdinalIgnoreCase))
            return;

        _lastScheduledTheme = targetTheme;
        ApplyThemeByName(targetTheme);
    }

    private async void SyncStartupTaskState()
    {
        try
        {
            if (_settingsManager == null) return;
            var shouldStart = _settingsManager.Settings.StartWithWindows;
            var isRegistered = await StartupHelper.IsStartupEnabledAsync();

            if (shouldStart && !isRegistered)
                await StartupHelper.EnableStartupAsync();
            else if (!shouldStart && isRegistered)
                await StartupHelper.DisableStartupAsync();
        }
        catch
        {
            // Non-critical startup task sync failure (e.g. unpackaged dev runs).
        }
    }

    private AppSettings GetEffectiveRuntimeSettings()
    {
        var current = _settingsManager!.Settings;
        if (!_highContrastOverrideActive)
            return current;

        var hcTheme = ThemePreset.BuiltInThemes.FirstOrDefault(t => t.Name == "High Contrast");
        if (hcTheme == null)
            return current;

        var effective = current.Clone();
        hcTheme.ApplyOverlayTo(effective);
        if (effective.LinkOverlayThemeAndUiTheme)
        {
            hcTheme.ApplySettingsWindowTo(effective);
            effective.SettingsThemeMode = hcTheme.Name;
        }
        else
        {
            CopySettingsUiTheme(current, effective);
        }
        return effective;
    }

    private void ApplyHighContrastIfNeeded()
    {
        if (_settingsManager == null) return;

        var shouldUseHighContrast = _settingsManager.Settings.RespectHighContrast && SystemParameters.HighContrast;
        var changed = shouldUseHighContrast != _highContrastOverrideActive;
        _highContrastOverrideActive = shouldUseHighContrast;
        if (!changed && !_highContrastOverrideActive)
            return;

        var effective = GetEffectiveRuntimeSettings();
        _overlayViewModel?.ApplySettings(effective);
        Services.SettingsThemeService.ApplySettingsTheme(effective);
        ApplyTrayMenuTheme(effective);
    }

    private void RefreshHotkeys()
    {
        if (_settingsManager == null)
            return;

        var s = _settingsManager.Settings;
        var signature = s.GlobalHotkeysEnabled
            ? $"1|{s.HotkeyToggleOverlay}|{s.HotkeyDismissAll}|{s.HotkeyToggleDnd}"
            : "0";

        if (string.Equals(signature, _lastHotkeySignature, StringComparison.Ordinal))
            return;

        _lastHotkeySignature = signature;
        _hotkeyManager?.Dispose();
        _hotkeyManager = null;

        if (!s.GlobalHotkeysEnabled)
        {
            UpdateSettingsDiagnostics();
            return;
        }

        _hotkeyManager = new HotkeyManager();
        _hotkeyManager.ToggleOverlayRequested += () => Dispatcher.Invoke(ToggleOverlay);
        _hotkeyManager.DismissAllRequested += () => Dispatcher.Invoke(() => _queueManager?.ClearAll());
        _hotkeyManager.ToggleDndRequested += () => Dispatcher.Invoke(TogglePause);

        _hotkeyManager.Register(s.HotkeyToggleOverlay, s.HotkeyDismissAll, s.HotkeyToggleDnd);
        UpdateSettingsDiagnostics();
    }

    private void SetupTrayIcon()
    {
        var icon = IconHelper.CreateTrayIcon();

        _showHideItem = new WinForms.ToolStripMenuItem("Hide Overlay", null, (_, _) => ToggleOverlay());
        _pauseResumeItem = new WinForms.ToolStripMenuItem("Pause Notifications", null, (_, _) => TogglePause());
        _clickThroughItem = new WinForms.ToolStripMenuItem("Click-Through Mode", null, (_, _) => ToggleClickThrough());
        _resizeOverlayItem = new WinForms.ToolStripMenuItem("Resize Overlay", null, (_, _) => ToggleResizeModeFromUi());
        _alwaysOnTopItem = new WinForms.ToolStripMenuItem("Always on Top", null, (_, _) => ToggleAlwaysOnTop());
        _clearAllItem = new WinForms.ToolStripMenuItem("Clear All Notifications", null, (_, _) => _queueManager?.ClearAll());

        var contextMenu = new WinForms.ContextMenuStrip();
        _trayContextMenu = contextMenu;
        ApplyTrayMenuTheme(GetEffectiveRuntimeSettings());

        _statusItem = new WinForms.ToolStripMenuItem("Capture: Checking...") { Enabled = false };
        _accessDetailItem = new WinForms.ToolStripMenuItem("Status: Initializing...") { Enabled = false };
        _grantAccessItem = new WinForms.ToolStripMenuItem("Open Windows Privacy → Notifications...", null, (_, _) => OpenNotificationSettings())
        {
            Visible = true
        };
        var openWindowsDndItem = new WinForms.ToolStripMenuItem("Open Windows Do Not Disturb Settings...", null, (_, _) => OpenWindowsNotificationsSettings());
        var retryAccessItem = new WinForms.ToolStripMenuItem("Retry Access Check", null, async (_, _) =>
        {
            try
            {
                if (_notificationListener != null)
                    await _notificationListener.RetryAccessAsync();
            }
            catch
            {
                // Status message already surfaces failures safely.
            }
        });
        var runFirstTimeSetupItem = new WinForms.ToolStripMenuItem(
            "Run First-Time Setup...",
            null,
            (_, _) => ShowFirstTimeSetup(isRerun: _settingsManager?.Settings.HasCompletedFirstRunSetup == true));
        var openSystemSettingsItem = new WinForms.ToolStripMenuItem("Open System Settings...", null, (_, _) => ShowSettingsOnTab("System"));

        var notificationAccessMenu = new WinForms.ToolStripMenuItem("Notification Access");
        notificationAccessMenu.DropDownItems.Add(_accessDetailItem);
        notificationAccessMenu.DropDownItems.Add(new WinForms.ToolStripSeparator());
        notificationAccessMenu.DropDownItems.Add(_grantAccessItem);
        notificationAccessMenu.DropDownItems.Add(openWindowsDndItem);
        notificationAccessMenu.DropDownItems.Add(retryAccessItem);
        notificationAccessMenu.DropDownItems.Add(new WinForms.ToolStripSeparator());
        notificationAccessMenu.DropDownItems.Add(runFirstTimeSetupItem);
        notificationAccessMenu.DropDownItems.Add(openSystemSettingsItem);

        contextMenu.Items.Add(_statusItem);
        contextMenu.Items.Add(notificationAccessMenu);
        contextMenu.Items.Add(new WinForms.ToolStripSeparator());
        contextMenu.Items.Add(_showHideItem);
        contextMenu.Items.Add(_pauseResumeItem);
        contextMenu.Items.Add(_alwaysOnTopItem);
        contextMenu.Items.Add(_clickThroughItem);
        contextMenu.Items.Add(_resizeOverlayItem);
        contextMenu.Items.Add(new WinForms.ToolStripSeparator());

        // Focus mode submenu
        _focusModeItem = new WinForms.ToolStripMenuItem("Focus Mode");
        _focusModeItem.DropDownItems.Add("Focus for 15 min", null, (_, _) => StartFocusMode(15));
        _focusModeItem.DropDownItems.Add("Focus for 30 min", null, (_, _) => StartFocusMode(30));
        _focusModeItem.DropDownItems.Add("Focus for 60 min", null, (_, _) => StartFocusMode(60));
        _focusModeItem.DropDownItems.Add(new WinForms.ToolStripSeparator());
        _focusModeItem.DropDownItems.Add("Cancel Focus", null, (_, _) => CancelFocusMode());
        contextMenu.Items.Add(_focusModeItem);

        // Quick mute submenu — populated dynamically when opened
        _quickMuteItem = new WinForms.ToolStripMenuItem("Quick Mute App");
        contextMenu.Items.Add(_quickMuteItem);

        // Theme quick-switch submenu — populated dynamically when opened
        _themeSwitchItem = new WinForms.ToolStripMenuItem("Switch Theme");
        contextMenu.Items.Add(_themeSwitchItem);

        // Profile quick-switch submenu — populated dynamically when opened
        _profileSwitchItem = new WinForms.ToolStripMenuItem("Switch Profile");
        contextMenu.Items.Add(_profileSwitchItem);

        contextMenu.Opening += OnTrayMenuOpening;

        contextMenu.Items.Add(new WinForms.ToolStripSeparator());
        contextMenu.Items.Add(_clearAllItem);
        contextMenu.Items.Add(new WinForms.ToolStripSeparator());
        contextMenu.Items.Add("Copy Session Archive to Clipboard", null, (_, _) => ViewSessionArchive());
        contextMenu.Items.Add("Open Settings...", null, (_, _) => ShowSettings());
        contextMenu.Items.Add("About Notifications Pro", null, (_, _) => ShowAboutDialog());
        contextMenu.Items.Add(new WinForms.ToolStripSeparator());
        contextMenu.Items.Add("Quit", null, (_, _) => QuitApp());

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = icon,
            Text = "Notifications Pro",
            ContextMenuStrip = contextMenu,
            Visible = true
        };

        _trayIcon.DoubleClick += (_, _) => ShowSettings();
        UpdateMenuLabels();
    }

    private void ShowOverlay()
    {
        if (_overlayWindow == null || !_overlayWindow.IsLoaded)
        {
            // OverlayWindow.OnClosed cleans up its OverlayViewModel; recreate a fresh ViewModel
            // whenever a new OverlayWindow instance is created so closed/Alt+F4 overlays recover cleanly.
            _overlayViewModel?.Cleanup();
            _overlayViewModel = new OverlayViewModel(_queueManager!, _settingsManager!);
            if (_highContrastOverrideActive)
                _overlayViewModel.ApplySettings(GetEffectiveRuntimeSettings());
            if (_overlayWindow != null)
                _overlayWindow.ResizeModeChanged -= OnOverlayResizeModeChanged;
            _overlayWindow = new OverlayWindow(_overlayViewModel, _settingsManager!);
            _overlayWindow.ResizeModeChanged += OnOverlayResizeModeChanged;
        }
        _overlayWindow.Show();
        _settingsManager!.Settings.OverlayVisible = true;
        UpdateMenuLabels();

        // Hotkeys need a valid HWND — try registering now that the window is shown
        if (_hotkeyManager == null && _settingsManager.Settings.GlobalHotkeysEnabled)
            RefreshHotkeys();
    }

    private void HideOverlay()
    {
        _overlayWindow?.SetResizeMode(false);
        _overlayWindow?.Hide();
        _settingsManager!.Settings.OverlayVisible = false;
        UpdateMenuLabels();
    }

    private void ToggleResizeModeFromUi()
    {
        if (_settingsManager == null)
            return;

        if (_overlayWindow == null || !_overlayWindow.IsVisible)
            ShowOverlay();

        _overlayWindow?.ToggleResizeMode();
        UpdateMenuLabels();
    }

    private void OnOverlayResizeModeChanged(bool isActive)
    {
        _settingsViewModel?.UpdateOverlayResizeModeState(isActive);
        UpdateMenuLabels();
    }

    private void ToggleOverlay()
    {
        if (_overlayWindow?.IsVisible == true)
            HideOverlay();
        else
            ShowOverlay();
    }

    private void TogglePause()
    {
        if (_queueManager!.IsPaused)
        {
            ClearFocusModeTimer();
            _queueManager.Resume();
        }
        else
        {
            _queueManager.Pause();
        }

        UpdateMenuLabels();
    }

    private void ToggleClickThrough()
    {
        if (_settingsManager == null) return;

        var updated = _settingsManager.Settings.Clone();
        updated.ClickThrough = !updated.ClickThrough;
        _settingsManager.Apply(updated);
        UpdateMenuLabels();
    }

    private void ToggleAlwaysOnTop()
    {
        if (_settingsManager == null) return;

        var updated = _settingsManager.Settings.Clone();
        updated.AlwaysOnTop = !updated.AlwaysOnTop;
        _settingsManager.Apply(updated);
        UpdateMenuLabels();
    }

    private void UpdateMenuLabels()
    {
        var hotkeysOn = _settingsManager?.Settings.GlobalHotkeysEnabled == true;
        var s = _settingsManager?.Settings;

        if (_showHideItem != null)
        {
            _showHideItem.Text = _overlayWindow?.IsVisible == true ? "Hide Overlay" : "Show Overlay";
            _showHideItem.ShortcutKeyDisplayString = hotkeysOn && s != null && !string.IsNullOrWhiteSpace(s.HotkeyToggleOverlay)
                ? s.HotkeyToggleOverlay
                : string.Empty;
        }

        var isPaused = _queueManager?.IsPaused == true;
        if (_pauseResumeItem != null)
        {
            _pauseResumeItem.Text = isPaused ? "Resume Notifications" : "Pause Notifications";
            _pauseResumeItem.ShortcutKeyDisplayString = hotkeysOn && s != null && !string.IsNullOrWhiteSpace(s.HotkeyToggleDnd)
                ? s.HotkeyToggleDnd
                : string.Empty;
            _pauseResumeItem.Checked = isPaused;
        }

        if (_clickThroughItem != null)
        {
            var isClickThrough = _settingsManager?.Settings.ClickThrough == true;
            _clickThroughItem.Text = "Click-Through Mode";
            _clickThroughItem.Checked = isClickThrough;
        }

        if (_clearAllItem != null)
        {
            _clearAllItem.Enabled = (_queueManager?.VisibleNotifications.Count ?? 0) > 0;
            _clearAllItem.ShortcutKeyDisplayString = hotkeysOn && s != null && !string.IsNullOrWhiteSpace(s.HotkeyDismissAll)
                ? s.HotkeyDismissAll
                : string.Empty;
        }

        if (_resizeOverlayItem != null)
        {
            var isResizeActive = _overlayWindow?.IsResizeModeActive == true;
            var canResize = s != null
                && s.AllowManualResize
                && !s.ClickThrough
                && !s.FullscreenOverlayMode
                && !s.ObsFixedWindowMode;
            _resizeOverlayItem.Text = isResizeActive ? "Done Resizing Overlay" : "Resize Overlay";
            _resizeOverlayItem.Checked = isResizeActive;
            _resizeOverlayItem.Enabled = canResize || isResizeActive;
        }

        if (_alwaysOnTopItem != null)
        {
            var isOnTop = _settingsManager?.Settings.AlwaysOnTop == true;
            _alwaysOnTopItem.Text = "Always on Top";
            _alwaysOnTopItem.Checked = isOnTop;
        }

        if (_focusModeItem != null && _focusTimer == null)
            _focusModeItem.Text = "Focus Mode";

        UpdateTrayIcon();
    }

    private void UpdateTrayIcon()
    {
        if (_trayIcon == null) return;

        var isPaused = _queueManager?.IsPaused == true;
        var visibleCount = _queueManager?.VisibleNotifications.Count ?? 0;
        var badgeBucket = isPaused ? -1 : Math.Min(visibleCount, 10);
        var nextState = (isPaused, badgeBucket);

        if (_lastTrayIconState.HasValue && _lastTrayIconState.Value == nextState)
            return;

        _lastTrayIconState = nextState;

        Drawing.Icon newIcon;
        if (isPaused)
            newIcon = IconHelper.CreateDimmedTrayIcon();
        else if (visibleCount > 0)
            newIcon = IconHelper.CreateBadgedTrayIcon(visibleCount);
        else
            newIcon = IconHelper.CreateTrayIcon();

        var oldIcon = _trayIcon.Icon;
        _trayIcon.Icon = newIcon;
        oldIcon?.Dispose();
    }

    public void ShowSettingsWindow()
    {
        ShowSettings();
    }

    public void SendTestNotificationFromOverlay()
    {
        _settingsViewModel?.PreviewNotificationCommand.Execute(null);
    }

    public void TogglePauseFromOverlay()
    {
        TogglePause();
    }

    public void ToggleClickThroughFromOverlay()
    {
        ToggleClickThrough();
    }

    private void ShowSettingsOnTab(string tabHeader)
    {
        EnsureSettingsWindow();
        _settingsWindow!.Show();
        _settingsWindow.Activate();
        _settingsWindow.NavigateToTab(tabHeader);
    }

    private void ShowSettings()
    {
        EnsureSettingsWindow();

        _settingsWindow!.Show();
        _settingsWindow.Activate();
    }

    private void EnsureSettingsWindow()
    {
        if (_settingsWindow != null && _settingsWindow.IsLoaded)
            return;

        _settingsViewModel ??= new SettingsViewModel(_settingsManager!, _queueManager!);
        _settingsViewModel.ConfigureRetryNotificationAccess(() =>
            _notificationListener?.RetryAccessAsync() ?? Task.CompletedTask);
        _settingsViewModel.ConfigureRefreshSettingsWindow(RefreshSettingsWindowAfterBulkApply);
        _settingsViewModel.ConfigureSettingsWindowBulkApplyState(SetSettingsWindowBulkApplyState);
        _settingsViewModel.ConfigureToggleOverlayResizeMode(ToggleResizeModeFromUi);
        _settingsViewModel.ConfigureOpenFirstTimeSetup(() =>
            ShowFirstTimeSetup(isRerun: _settingsManager?.Settings.HasCompletedFirstRunSetup == true));
        _settingsViewModel.ConfigureOpenSettingsTab(ShowSettingsOnTab);
        UpdateSettingsDiagnostics();
        _settingsWindow = new SettingsWindow(_settingsViewModel, _settingsManager);
        _settingsWindow.Closed += OnSettingsWindowClosed;
        InitializeSettingsWindowShell(_settingsWindow, _settingsManager!.Settings, repositionPopup: true);
    }

    private void OnSettingsWindowClosed(object? sender, EventArgs e)
    {
        if (sender is SettingsWindow window)
            window.Deactivated -= OnSettingsWindowDeactivated;

        if (ReferenceEquals(sender, _settingsWindow))
            _settingsWindow = null;
    }

    private void InitializeSettingsWindowShell(SettingsWindow window, AppSettings settings, bool repositionPopup)
    {
        var popupMode = string.Equals(settings.SettingsDisplayMode, "Popup", StringComparison.OrdinalIgnoreCase);
        if (popupMode)
        {
            window.WindowStyle = WindowStyle.None;
            window.ResizeMode = ResizeMode.NoResize;
            window.ShowInTaskbar = false;
            window.AllowsTransparency = true;
            window.Background = System.Windows.Media.Brushes.Transparent;
            window.WindowStartupLocation = WindowStartupLocation.Manual;

            if (repositionPopup)
            {
                var expectedWidth = GetExpectedPopupSettingsWindowWidth(window, settings);
                var expectedHeight = GetExpectedSettingsWindowHeight(window, 740.0);
                var popupBounds = CalculateSettingsPopupBounds(
                    expectedWidth,
                    expectedHeight,
                    settings.SettingsWindowLeft,
                    settings.SettingsWindowTop);
                window.Left = popupBounds.Left;
                window.Top = popupBounds.Top;
            }
        }
        else
        {
            window.WindowStyle = WindowStyle.SingleBorderWindow;
            window.ResizeMode = ResizeMode.CanResize;
            window.ShowInTaskbar = true;
            window.SetResourceReference(Window.BackgroundProperty, "WindowBgBrush");
            if (TryApplyStoredSettingsWindowPosition(window, settings))
            {
                window.WindowStartupLocation = WindowStartupLocation.Manual;
            }
            else
            {
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }

        ApplySettingsWindowRuntimeState(window, settings, repositionPopup && popupMode);
    }

    private void ApplySettingsWindowRuntimeState(SettingsWindow window, AppSettings settings, bool repositionPopup)
    {
        var popupMode = string.Equals(settings.SettingsDisplayMode, "Popup", StringComparison.OrdinalIgnoreCase);

        if (popupMode && repositionPopup)
        {
            var expectedWidth = GetExpectedPopupSettingsWindowWidth(window, settings);
            var expectedHeight = GetExpectedSettingsWindowHeight(window, 740.0);
            var popupBounds = CalculateSettingsPopupBounds(
                expectedWidth,
                expectedHeight,
                settings.SettingsWindowLeft,
                settings.SettingsWindowTop);
            window.Left = popupBounds.Left;
            window.Top = popupBounds.Top;
        }

        window.Deactivated -= OnSettingsWindowDeactivated;
        if (popupMode && settings.PopupAutoClose)
            window.Deactivated += OnSettingsWindowDeactivated;

        window.RefreshChromeFromCurrentSettings();
    }

    private void RefreshOpenSettingsWindowFromCurrentSettings()
    {
        if (_suppressSettingsWindowAutoRefresh || _settingsManager == null)
            return;

        var settings = _settingsManager.Settings;
        _settingsViewModel?.SyncOverlayMetricsFromSettings(settings);

        if (_settingsWindow == null)
            return;

        if (_settingsWindow.IsLoaded)
        {
            var desiredPopup = string.Equals(settings.SettingsDisplayMode, "Popup", StringComparison.OrdinalIgnoreCase);
            if (_settingsWindow.IsPopupShellMode != desiredPopup)
            {
                RecreateSettingsWindow();
                return;
            }
        }

        ApplySettingsWindowRuntimeState(_settingsWindow, settings, repositionPopup: false);
    }

    private void RefreshSettingsWindowAfterBulkApply()
    {
        if (_settingsWindow == null || _settingsManager == null)
            return;

        if (_pendingSettingsWindowBulkRefresh)
            return;

        var settings = _settingsManager.Settings;
        if (string.Equals(settings.SettingsDisplayMode, "Popup", StringComparison.OrdinalIgnoreCase))
        {
            _pendingSettingsWindowBulkRefresh = true;
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                _pendingSettingsWindowBulkRefresh = false;
                if (_settingsWindow == null || _settingsManager == null)
                    return;

                if (string.Equals(_settingsManager.Settings.SettingsDisplayMode, "Popup", StringComparison.OrdinalIgnoreCase))
                    RecreateSettingsWindow();
                else
                    RefreshOpenSettingsWindowFromCurrentSettings();
            }));
            return;
        }

        RefreshOpenSettingsWindowFromCurrentSettings();
    }

    private void SetSettingsWindowBulkApplyState(bool isBulkApplying)
    {
        _suppressSettingsWindowAutoRefresh = isBulkApplying;
    }

    private void RecreateSettingsWindow()
    {
        if (_settingsWindow == null || _settingsManager == null || _settingsViewModel == null)
            return;

        var previousWindow = _settingsWindow;
        var selectedTabHeader = previousWindow.GetSelectedTabHeader();
        var wasVisible = previousWindow.IsVisible;

        previousWindow.Deactivated -= OnSettingsWindowDeactivated;
        previousWindow.Closed -= OnSettingsWindowClosed;
        _settingsWindow = null;
        previousWindow.Close();

        EnsureSettingsWindow();

        if (!string.IsNullOrWhiteSpace(selectedTabHeader))
            _settingsWindow?.NavigateToTab(selectedTabHeader);

        if (wasVisible)
        {
            _settingsWindow?.Show();
            _settingsWindow?.Activate();
        }
    }

    public static Rect CalculateSettingsPopupBounds(double requestedWidth, double requestedHeight, double? preferredLeft = null, double? preferredTop = null)
    {
        var workArea = GetSettingsWindowWorkArea(preferredLeft, preferredTop);
        return SettingsWindowPlacementHelper.CreatePopupBounds(
            requestedWidth,
            requestedHeight,
            workArea,
            preferredLeft,
            preferredTop);
    }

    private static bool TryApplyStoredSettingsWindowPosition(SettingsWindow window, AppSettings settings)
    {
        if (!SettingsWindowPlacementHelper.HasStoredPosition(settings.SettingsWindowLeft, settings.SettingsWindowTop))
            return false;

        var expectedWidth = GetExpectedWindowedSettingsWindowWidth(window, settings);
        var expectedHeight = GetExpectedSettingsWindowHeight(window, 740.0);
        var workArea = GetSettingsWindowWorkArea(settings.SettingsWindowLeft, settings.SettingsWindowTop);
        var bounds = SettingsWindowPlacementHelper.ClampBoundsToWorkArea(
            new Rect(settings.SettingsWindowLeft!.Value, settings.SettingsWindowTop!.Value, expectedWidth, expectedHeight),
            workArea);

        window.Left = bounds.Left;
        window.Top = bounds.Top;
        return true;
    }

    private static double GetExpectedPopupSettingsWindowWidth(SettingsWindow window, AppSettings settings)
    {
        return double.IsNaN(window.Width)
            ? (settings.CompactSettingsWindow ? 620.0 : 780.0)
            : window.Width;
    }

    private static double GetExpectedWindowedSettingsWindowWidth(SettingsWindow window, AppSettings settings)
    {
        return double.IsNaN(window.Width)
            ? (settings.CompactSettingsWindow ? 620.0 : 780.0)
            : window.Width;
    }

    private static double GetExpectedSettingsWindowHeight(SettingsWindow window, double fallback)
    {
        return double.IsNaN(window.Height) ? fallback : window.Height;
    }

    private static Rect GetSettingsWindowWorkArea(double? preferredLeft = null, double? preferredTop = null)
    {
        var screens = WinForms.Screen.AllScreens;
        if (screens.Length == 0)
            return SystemParameters.WorkArea;

        WinForms.Screen screen;
        if (SettingsWindowPlacementHelper.HasStoredPosition(preferredLeft, preferredTop))
        {
            screen = DpiCoordinateHelper.GetScreenFromDipPoint(preferredLeft!.Value, preferredTop!.Value);
        }
        else
        {
            screen = WinForms.Screen.PrimaryScreen ?? screens[0];
        }

        return DpiCoordinateHelper.GetWorkAreaDip(screen);
    }

    private void OnSettingsWindowDeactivated(object? sender, EventArgs e)
    {
        if (_settingsWindow != null && _settingsManager?.Settings.PopupAutoClose == true
            && _settingsManager.Settings.SettingsDisplayMode == "Popup")
        {
            _settingsWindow.Close();
        }
    }

    private void UpdateStatusItem()
    {
        Dispatcher.Invoke(() =>
        {
            if (_statusItem != null && _notificationListener != null)
            {
                var mode = _notificationListener.ListenerMode;
                _statusItem.Text = mode switch
                {
                    "WinRT" => "● Capture: Direct WinRT",
                    "Accessibility" => "◐ Capture: Accessibility",
                    "Stopped" => "○ Capture: Stopped (WinRT Only)",
                    "Setup" => "○ Capture: Setup Required",
                    _ => "… Capture: Checking Access"
                };
            }

            if (_accessDetailItem != null && _notificationListener != null)
            {
                var detail = _notificationListener.StatusMessage;
                if (detail.Length > 72)
                    detail = detail[..69] + "...";
                _accessDetailItem.Text = detail;
            }

            if (_grantAccessItem != null)
            {
                // Always show — even when API says "Allowed", the user may need
                // to toggle notification access in Windows Settings for it to work
                _grantAccessItem.Visible = true;
            }

            if (_trayIcon != null && _notificationListener != null)
            {
                // Show diagnostic status in tooltip (visible on hover)
                // NotifyIcon.Text max is 127 chars
                var mode = _notificationListener.ListenerMode;
                var isPaused = _queueManager?.IsPaused == true;
                var pausedSuffix = isPaused ? " | Paused" : string.Empty;
                var clickThroughSuffix = _settingsManager?.Settings.ClickThrough == true
                    ? " | Click-through" : string.Empty;
                var modeHeadline = mode switch
                {
                    "Stopped" => "Capture stopped (WinRT Only)",
                    "Setup" => "Setup incomplete — open First-Time Setup",
                    "Initializing" => "Checking Windows notification access",
                    _ => $"Listening via {mode}"
                };
                var tooltip = $"Notifications Pro — {modeHeadline}{pausedSuffix}{clickThroughSuffix}\n{_notificationListener.StatusMessage}";
                if (tooltip.Length > 127) tooltip = tooltip[..127];
                _trayIcon.Text = tooltip;
            }

            UpdateSettingsDiagnostics();
            UpdateMenuLabels();
        });
    }

    private void UpdateSettingsDiagnostics()
    {
        if (_settingsViewModel == null)
            return;

        if (_notificationListener != null)
        {
            _settingsViewModel.UpdateNotificationAccessStatus(
                _notificationListener.IsAccessGranted,
                _notificationListener.ListenerMode,
                _notificationListener.StatusMessage);
        }
        else
        {
            _settingsViewModel.UpdateNotificationAccessStatus(
                false,
                "Initializing",
                "Notification listener not initialized.");
        }

        _settingsViewModel.UpdateHotkeyRegistrationError(_hotkeyManager?.RegistrationError);
    }

    private void OpenNotificationSettings()
    {
        try
        {
            // Privacy > Notifications — where apps get ACCESS to read notifications.
            // NOT ms-settings:notifications, which is System > Notifications (configuration).
            Process.Start(new ProcessStartInfo("ms-settings:privacy-notifications") { UseShellExecute = true });
        }
        catch { }
    }

    private void ShowFirstTimeSetup(bool isRerun)
    {
        if (_settingsManager == null || _queueManager == null)
            return;

        if (_welcomeSetupWindow != null)
        {
            if (_welcomeSetupWindow.WindowState == WindowState.Minimized)
                _welcomeSetupWindow.WindowState = WindowState.Normal;
            _welcomeSetupWindow.Activate();
            return;
        }

        _settingsViewModel?.FlushPendingSaveIfNeeded();

        var vm = new WelcomeSetupViewModel(
            _settingsManager,
            _queueManager,
            isRerun: isRerun,
            requestAccessAsync: CheckWinRtAccessForSetupAsync,
            openWindowsPrivacySettings: OpenNotificationSettings);

        var window = new WelcomeSetupWindow(vm);
        InitializeWelcomeSetupWindowShell(window, _settingsManager.Settings);
        _welcomeSetupWindow = window;
        window.Closed += async (_, _) =>
        {
            _welcomeSetupWindow = null;

            if (vm.Completed)
            {
                SyncStartupTaskState();
                _settingsViewModel?.ReloadFromCurrentSettings();
                _settingsViewModel?.RefreshMutedAppEntries();
                if (_notificationListener != null)
                {
                    try
                    {
                        await _notificationListener.RetryAccessAsync();
                    }
                    catch
                    {
                        // Status is surfaced cleanly via NotificationListener.StatusChanged.
                    }
                }
                ShowPostSetupConfirmationCard();
            }
            else if (!isRerun && _settingsManager?.Settings.HasCompletedFirstRunSetup != true)
            {
                _notificationListener?.PauseForFirstRunSetup();
            }
        };

        window.Show();
        window.Activate();
    }

    private static void InitializeWelcomeSetupWindowShell(WelcomeSetupWindow window, AppSettings settings)
    {
        var popupMode = string.Equals(settings.SettingsDisplayMode, "Popup", StringComparison.OrdinalIgnoreCase);
        if (popupMode)
        {
            window.WindowStyle = WindowStyle.None;
            window.ResizeMode = ResizeMode.NoResize;
            window.ShowInTaskbar = true;
            window.AllowsTransparency = true;
            window.Background = System.Windows.Media.Brushes.Transparent;
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        else
        {
            window.WindowStyle = WindowStyle.SingleBorderWindow;
            window.ResizeMode = ResizeMode.CanResize;
            window.ShowInTaskbar = true;
            window.AllowsTransparency = false;
            window.SetResourceReference(Window.BackgroundProperty, "WindowBgBrush");
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
    }

    private static async Task<(bool Granted, string StatusText, string Tone)> CheckWinRtAccessForSetupAsync()
    {
        try
        {
            var status = await global::Windows.UI.Notifications.Management.UserNotificationListener.Current.RequestAccessAsync();
            return status switch
            {
                global::Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Allowed => (
                    true,
                    "Windows Notification Access is Allowed — Direct WinRT capture is ready.",
                    "Success"),
                global::Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Denied => (
                    false,
                    "Windows Notification Access is Denied. Click 'Open Windows Privacy → Notifications' to allow Notifications Pro, or choose Auto / Accessibility above.",
                    "Error"),
                _ => (
                    false,
                    $"Windows returned '{status}'. If Notifications Pro is installed as MSIX, toggle it on in Windows Privacy → Notifications and re-check.",
                    "Warning")
            };
        }
        catch (Exception ex)
        {
            var hint = PackageIdentityHelper.HasPackageIdentity()
                ? "Open Windows Privacy → Notifications to review permissions."
                : "Direct WinRT access requires the installed MSIX package.";
            return (false, $"WinRT check unavailable ({ex.GetType().Name}). {hint}", "Warning");
        }
    }

    private void ShowPostSetupConfirmationCard()
    {
        if (_queueManager == null || _notificationListener == null)
            return;

        if (_settingsManager?.Settings.OverlayVisible == true)
            ShowOverlay();

        var mode = _notificationListener.ListenerMode;
        if (string.Equals(mode, "WinRT", StringComparison.OrdinalIgnoreCase))
        {
            _queueManager.AddPreviewNotification(
                "Notifications Pro",
                "Setup Complete — Direct WinRT Active",
                "Real Windows notifications will appear here. Drag to move, left-click to dismiss, or right-click for quick actions.");
        }
        else if (string.Equals(mode, "Accessibility", StringComparison.OrdinalIgnoreCase))
        {
            _queueManager.AddPreviewNotification(
                "Notifications Pro",
                "Setup Complete — Accessibility Mode Active",
                "Capturing visible Windows popups via Accessibility. Drag to move, left-click to dismiss, or right-click the tray icon for Settings.");
        }
        else
        {
            _queueManager.AddPreviewNotification(
                "Notifications Pro",
                "Capture Paused — WinRT Only Mode",
                "Setup saved, but capture is intentionally stopped until Windows Notification Access is granted (Accessibility fallback is disabled). Open Settings → System or right-click the tray icon to allow access, then click Retry Access Check.");
        }
    }

    private void OpenWindowsNotificationsSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:notifications") { UseShellExecute = true });
        }
        catch { }
    }

    private void StartFocusMode(int minutes)
    {
        if (_queueManager == null) return;
        _queueManager.Pause();
        _focusEndTime = DateTime.Now.AddMinutes(minutes);

        _focusTimer?.Stop();
        _focusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _focusTimer.Tick += OnFocusTimerTick;
        _focusTimer.Start();
        UpdateMenuLabels();
    }

    private void ClearFocusModeTimer()
    {
        _focusTimer?.Stop();
        _focusTimer = null;
        if (_focusModeItem != null)
            _focusModeItem.Text = "Focus Mode";
    }

    private void CancelFocusMode()
    {
        ClearFocusModeTimer();
        _queueManager?.Resume();
        UpdateMenuLabels();
    }

    private void OnFocusTimerTick(object? sender, EventArgs e)
    {
        if (_queueManager?.IsPaused != true)
        {
            ClearFocusModeTimer();
            UpdateMenuLabels();
            return;
        }

        var remaining = _focusEndTime - DateTime.Now;
        if (remaining <= TimeSpan.Zero)
        {
            CancelFocusMode();
            return;
        }

        if (_focusModeItem != null)
            _focusModeItem.Text = $"Focus Mode ({remaining.Minutes}:{remaining.Seconds:D2} left)";
    }

    private void OnPresentationTimerTick(object? sender, EventArgs e)
    {
        if (_settingsManager == null || _queueManager == null) return;
        if (!_settingsManager.Settings.PresentationModeEnabled)
        {
            if (_presentationDndActive)
            {
                _presentationDndActive = false;
                if (_queueManager.IsPaused && _focusTimer == null)
                {
                    _queueManager.Resume();
                    UpdateMenuLabels();
                }
            }
            return;
        }

        var isFullscreen = FullscreenHelper.IsPresentationAppFullscreen(
            _settingsManager.Settings.PresentationApps);

        if (isFullscreen && !_presentationDndActive)
        {
            // Only let presentation mode own pause/resume if notifications were not
            // already paused manually or via Focus Mode.
            if (!_queueManager.IsPaused)
            {
                _presentationDndActive = true;
                _queueManager.Pause();
                UpdateMenuLabels();
            }
        }
        else if (!isFullscreen && _presentationDndActive)
        {
            _presentationDndActive = false;
            if (_queueManager.IsPaused && _focusTimer == null)
            {
                _queueManager.Resume();
                UpdateMenuLabels();
            }
        }
    }

    private void OnTrayMenuOpening(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        UpdateMenuLabels();
        PopulateQuickMuteMenu();
        PopulateThemeSwitchMenu();
        PopulateProfileSwitchMenu();
    }

    private void PopulateQuickMuteMenu()
    {
        if (_quickMuteItem == null || _queueManager == null) return;

        _quickMuteItem.DropDownItems.Clear();
        var apps = _queueManager.SeenAppNames.OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
        if (apps.Count == 0)
        {
            _quickMuteItem.DropDownItems.Add(new WinForms.ToolStripMenuItem("No apps seen yet") { Enabled = false });
            return;
        }

        foreach (var app in apps)
        {
            var isMuted = _queueManager.IsAppMuted(app);
            var escapedApp = app.Replace("&", "&&");
            var label = isMuted ? $"Unmute {escapedApp}" : $"Mute {escapedApp}";
            var capturedApp = app;
            _quickMuteItem.DropDownItems.Add(label, null, (_, _) =>
            {
                if (_queueManager.IsAppMuted(capturedApp))
                    _queueManager.UnmuteApp(capturedApp);
                else
                    _queueManager.MuteApp(capturedApp);
            });
        }
    }

    private void PopulateThemeSwitchMenu()
    {
        if (_themeSwitchItem == null || _settingsManager == null || _themeManager == null) return;

        _themeSwitchItem.DropDownItems.Clear();
        var current = _settingsManager.Settings;

        foreach (var theme in ThemePreset.BuiltInThemes)
        {
            var captured = theme;
            var item = new WinForms.ToolStripMenuItem(theme.Name.Replace("&", "&&"), null, (_, _) => ApplyThemeFromTray(captured))
            {
                Checked = IsOverlayThemeMatching(theme, current)
            };
            _themeSwitchItem.DropDownItems.Add(item);
        }

        var customThemes = _themeManager.LoadCustomThemes();
        if (customThemes.Count > 0)
        {
            _themeSwitchItem.DropDownItems.Add(new WinForms.ToolStripSeparator());
            foreach (var theme in customThemes)
            {
                var captured = theme;
                var item = new WinForms.ToolStripMenuItem(theme.Name.Replace("&", "&&"), null, (_, _) => ApplyThemeFromTray(captured))
                {
                    Checked = IsOverlayThemeMatching(theme, current)
                };
                _themeSwitchItem.DropDownItems.Add(item);
            }
        }
    }

    private static bool IsOverlayThemeMatching(ThemePreset theme, AppSettings current)
    {
        return string.Equals(theme.BackgroundColor, current.BackgroundColor, StringComparison.OrdinalIgnoreCase)
            && string.Equals(theme.TextColor, current.TextColor, StringComparison.OrdinalIgnoreCase)
            && string.Equals(theme.TitleColor, current.TitleColor, StringComparison.OrdinalIgnoreCase)
            && string.Equals(theme.AccentColor, current.AccentColor, StringComparison.OrdinalIgnoreCase)
            && string.Equals(theme.BorderColor, current.BorderColor, StringComparison.OrdinalIgnoreCase);
    }

    private void PopulateProfileSwitchMenu()
    {
        if (_profileSwitchItem == null || _profileManager == null || _settingsManager == null) return;

        _profileSwitchItem.DropDownItems.Clear();
        var profiles = _profileManager.GetProfileNames();
        if (profiles.Count == 0)
        {
            _profileSwitchItem.DropDownItems.Add(new WinForms.ToolStripMenuItem("No saved profiles") { Enabled = false });
            return;
        }
        foreach (var name in profiles)
        {
            var captured = name;
            var item = new WinForms.ToolStripMenuItem(name.Replace("&", "&&"), null, (_, _) => ApplyProfileFromTray(captured))
            {
                Checked = string.Equals(name, _lastAppliedProfileName, StringComparison.OrdinalIgnoreCase)
            };
            _profileSwitchItem.DropDownItems.Add(item);
        }
    }

    private void ApplyProfileFromTray(string profileName)
    {
        if (_profileManager == null || _settingsManager == null) return;
        var profile = _profileManager.LoadProfile(profileName);
        if (profile != null)
        {
            _lastAppliedProfileName = profileName;
            SetSettingsWindowBulkApplyState(true);
            try
            {
                profile.SettingsThemeMode = SettingsThemeService.ResolveThemeModeForLoadedSettings(profile);
                _settingsManager.Apply(profile);
                _settingsViewModel?.ReloadFromCurrentSettings();
                _settingsViewModel?.SyncResolvedSettingsThemeState();
            }
            finally
            {
                SetSettingsWindowBulkApplyState(false);
            }

            RefreshSettingsWindowAfterBulkApply();
        }
    }

    private void ApplyThemeFromTray(ThemePreset theme)
    {
        if (_settingsManager == null) return;
        var current = _settingsManager.Settings;
        var updated = current.Clone();
        theme.ApplyOverlayTo(updated);
        if (updated.LinkOverlayThemeAndUiTheme)
        {
            theme.ApplySettingsWindowTo(updated);
            updated.SettingsThemeMode = theme.Name;
        }
        else
        {
            // Keep settings-window palette unchanged when themes are unlinked.
            CopySettingsUiTheme(current, updated);
        }
        _settingsManager.Apply(updated);
        _settingsViewModel?.ReloadFromCurrentSettings();
    }

    private static void CopySettingsUiTheme(AppSettings source, AppSettings target)
    {
        target.SettingsThemeMode = source.SettingsThemeMode;
        target.SettingsWindowBg = source.SettingsWindowBg;
        target.SettingsWindowSurface = source.SettingsWindowSurface;
        target.SettingsWindowSurfaceLight = source.SettingsWindowSurfaceLight;
        target.SettingsWindowSurfaceHover = source.SettingsWindowSurfaceHover;
        target.SettingsWindowText = source.SettingsWindowText;
        target.SettingsWindowTextSecondary = source.SettingsWindowTextSecondary;
        target.SettingsWindowTextMuted = source.SettingsWindowTextMuted;
        target.SettingsWindowAccent = source.SettingsWindowAccent;
        target.SettingsWindowBorder = source.SettingsWindowBorder;
        target.SettingsWindowOpacity = source.SettingsWindowOpacity;
        target.SettingsSurfaceOpacity = source.SettingsSurfaceOpacity;
        target.SettingsElementOpacity = source.SettingsElementOpacity;
        target.SettingsWindowCornerRadius = source.SettingsWindowCornerRadius;
    }

    public void ShowSettingsForApp(string appName)
    {
        ShowSettings();
        if (_settingsViewModel != null && !string.IsNullOrWhiteSpace(appName))
        {
            _settingsViewModel.ShowOnlyModifiedAppOverrides = false;
            _settingsViewModel.AppOverridesFilterText = appName.Trim();
        }
        if (_settingsWindow != null)
        {
            _settingsWindow.NavigateToTab("Apps");
        }
    }

    private void ViewSessionArchive()
    {
        if (_queueManager == null) return;
        var archive = _queueManager.SessionArchive;
        if (archive.Count == 0)
        {
            System.Windows.MessageBox.Show(
                "No archived notifications yet.\n\nEnable Session Archive in Settings → System to keep captured notifications in memory for the current app session.",
                "Session Archive", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var lines = archive
            .AsEnumerable().Reverse()
            .Select(a =>
            {
                var elapsed = DateTime.Now - a.ReceivedAt;
                var timeStr = elapsed.TotalMinutes < 1 ? "just now"
                    : elapsed.TotalMinutes < 60 ? $"{(int)elapsed.TotalMinutes}m ago"
                    : $"{(int)elapsed.TotalHours}h ago";
                var parts = new[] { a.AppName, a.Title, a.Body }
                    .Where(s => !string.IsNullOrWhiteSpace(s));
                return $"[{timeStr}] {string.Join(" — ", parts)}";
            });
        var text = string.Join("\n", lines);
        if (!SafeClipboardHelper.TrySetText(text))
        {
            System.Windows.MessageBox.Show(
                "Could not copy the Session Archive because another app is currently holding the Windows clipboard. Please try again in a moment.",
                "Session Archive", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        System.Windows.MessageBox.Show(
            $"{archive.Count} archived notification(s) copied to clipboard.\n\nNotifications Pro keeps the archive in RAM only and clears it when the app closes. Copying it here also hands the text to the Windows clipboard, which clipboard history or other clipboard tools may retain.",
            "Session Archive", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ShowAboutDialog()
    {
        var versionStr = GetCurrentVersionString();
        var packageIdentity = GetCurrentPackageIdentity();
        var installPath = GetCurrentInstallPath();
        var listenerMode = _notificationListener?.ListenerMode ?? "Unknown";
        var listenerStatus = _notificationListener?.StatusMessage ?? "No listener status available";

        System.Windows.MessageBox.Show(
            $"Notifications Pro v{versionStr}\n\n" +
            $"A Windows tray app that mirrors toast notifications\ninto a customizable always-on-top overlay.\n\n" +
            $"Package: {packageIdentity}\n" +
            $"Listener: {listenerMode}\n" +
            $"Status: {listenerStatus}\n" +
            $"Install Path: {installPath}\n" +
            $".NET {Environment.Version}\n\n" +
            $"License: GPL v3\n" +
            $"GitHub: github.com/lwytch/Notifications-Pro",
            "About Notifications Pro",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private static string GetCurrentVersionString()
    {
        try
        {
            var version = Package.Current.Id.Version;
            return $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}";
        }
        catch
        {
            var assemblyVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            return assemblyVersion?.ToString(4) ?? "1.0.0.0";
        }
    }

    private static string GetCurrentPackageIdentity()
    {
        try
        {
            return Package.Current.Id.FullName;
        }
        catch
        {
            return "Unpackaged / developer run";
        }
    }

    private static string GetCurrentInstallPath()
    {
        try
        {
            return Package.Current.InstalledLocation.Path;
        }
        catch
        {
            return AppContext.BaseDirectory.TrimEnd(System.IO.Path.DirectorySeparatorChar);
        }
    }

    private void CleanupRuntimeResources()
    {
        if (_cleanedUp)
            return;

        _cleanedUp = true;
        _cliPipeCts?.Cancel();
        _cliPipeCts?.Dispose();
        _cliPipeCts = null;

        _presentationTimer?.Stop();
        _focusTimer?.Stop();
        _themeScheduleTimer?.Stop();
        if (_highContrastHandler != null)
        {
            SystemParameters.StaticPropertyChanged -= _highContrastHandler;
            _highContrastHandler = null;
        }
        _settingsViewModel?.FlushPendingSaveIfNeeded();
        _spokenNotificationService?.Dispose();
        _hotkeyManager?.Dispose();
        _notificationListener?.Dispose();
        _queueManager?.ClearAll();
        _settingsManager?.Save();
        _trayIcon?.Dispose();
        try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;
    }

    private void QuitApp()
    {
        CleanupRuntimeResources();
        _overlayWindow?.Close();
        _settingsWindow?.Close();
        Shutdown();
    }

    private void ApplyTrayMenuTheme(AppSettings settings)
    {
        if (_trayContextMenu == null)
            return;

        var palette = Services.SettingsThemeService.ResolvePaletteColors(settings);
        var colors = new ThemedTrayMenuColors(palette);
        _trayContextMenu.BackColor = colors.ToolStripDropDownBackground;
        _trayContextMenu.ForeColor = colors.PrimaryTextColor;
        _trayContextMenu.Renderer = new ThemedTrayMenuRenderer(colors);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        CleanupRuntimeResources();
        base.OnExit(e);
    }
}

/// <summary>
/// Theme-aware renderer for the WinForms system tray context menu.
/// Follows Dark, Light, High Contrast, System, and Custom UI palettes and renders disabled items in muted text.
/// </summary>
internal sealed class ThemedTrayMenuRenderer : WinForms.ToolStripProfessionalRenderer
{
    private readonly ThemedTrayMenuColors _colors;

    public ThemedTrayMenuRenderer(ThemedTrayMenuColors colors) : base(colors)
    {
        _colors = colors;
    }

    protected override void OnRenderItemText(WinForms.ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? _colors.PrimaryTextColor : _colors.MutedTextColor;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(WinForms.ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item is { Enabled: false } ? _colors.MutedTextColor : _colors.SecondaryTextColor;
        base.OnRenderArrow(e);
    }
}

internal sealed class ThemedTrayMenuColors : WinForms.ProfessionalColorTable
{
    private readonly Drawing.Color _bg;
    private readonly Drawing.Color _hover;
    private readonly Drawing.Color _pressed;
    private readonly Drawing.Color _border;

    public Drawing.Color PrimaryTextColor { get; }
    public Drawing.Color SecondaryTextColor { get; }
    public Drawing.Color MutedTextColor { get; }

    public ThemedTrayMenuColors(string[] palette)
    {
        // Palette channels: [0]=WindowBg, [1]=SurfaceBg, [2]=SurfaceLight, [3]=SurfaceHover,
        // [4]=TextPrimary, [5]=TextSecondary, [6]=TextMuted, [7]=Accent, [8]=Border
        _bg = ParseHex(palette.Length > 1 ? palette[1] : "#1C1C1C", Drawing.Color.FromArgb(28, 28, 28));
        _hover = ParseHex(palette.Length > 3 ? palette[3] : "#303030", Drawing.Color.FromArgb(48, 48, 48));
        _pressed = ParseHex(palette.Length > 2 ? palette[2] : "#262626", Drawing.Color.FromArgb(38, 38, 38));
        _border = ParseHex(palette.Length > 8 ? palette[8] : "#353535", Drawing.Color.FromArgb(65, 65, 65));
        PrimaryTextColor = ParseHex(palette.Length > 4 ? palette[4] : "#F3F3F3", Drawing.Color.FromArgb(243, 243, 243));
        SecondaryTextColor = ParseHex(palette.Length > 5 ? palette[5] : "#C7C7C7", Drawing.Color.FromArgb(199, 199, 199));
        MutedTextColor = ParseHex(palette.Length > 6 ? palette[6] : "#8A8A8A", Drawing.Color.FromArgb(138, 138, 138));
    }

    public override Drawing.Color MenuItemSelected => _hover;
    public override Drawing.Color MenuItemBorder => _border;
    public override Drawing.Color MenuBorder => _border;
    public override Drawing.Color MenuItemSelectedGradientBegin => _hover;
    public override Drawing.Color MenuItemSelectedGradientEnd => _hover;
    public override Drawing.Color MenuItemPressedGradientBegin => _pressed;
    public override Drawing.Color MenuItemPressedGradientEnd => _pressed;
    public override Drawing.Color ToolStripDropDownBackground => _bg;
    public override Drawing.Color ImageMarginGradientBegin => _bg;
    public override Drawing.Color ImageMarginGradientMiddle => _bg;
    public override Drawing.Color ImageMarginGradientEnd => _bg;
    public override Drawing.Color SeparatorDark => _border;
    public override Drawing.Color SeparatorLight => _border;

    private static Drawing.Color ParseHex(string? hex, Drawing.Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;
        try
        {
            var normalized = ContrastHelper.NormalizeOpaqueHex(hex, "#1C1C1C");
            return Drawing.ColorTranslator.FromHtml(normalized);
        }
        catch
        {
            return fallback;
        }
    }
}
