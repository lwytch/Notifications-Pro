using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using NotificationsPro.Helpers;
using NotificationsPro.Services;

namespace NotificationsPro.ViewModels;

public class WelcomeSetupViewModel : INotifyPropertyChanged
{
    private readonly SettingsManager _settingsManager;
    private readonly QueueManager _queueManager;
    private readonly Func<Task<(bool Granted, string StatusText, string Tone)>>? _requestAccessAsync;
    private readonly Action? _openWindowsPrivacySettings;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<bool>? RequestClose;

    public bool IsRerun { get; }
    public bool Completed { get; private set; }
    public ImageSource TrayIconImage { get; }
    public bool IsPopupDisplayMode { get; }
    public Visibility WindowControlsVisibility => IsPopupDisplayMode ? Visibility.Visible : Visibility.Collapsed;
    public CornerRadius EffectiveCornerRadius { get; }
    public double ConfiguredCornerRadius { get; }
    public CornerRadius HeaderCornerRadius { get; }
    public CornerRadius FooterCornerRadius { get; }
    public Thickness RootBorderThickness => IsPopupDisplayMode ? new Thickness(1) : new Thickness(0);
    public Visibility RerunBannerVisibility => IsRerun ? Visibility.Visible : Visibility.Collapsed;
    public string CancelButtonText => IsRerun ? "Cancel" : "Close Without Starting";
    public string CancelButtonToolTip => IsRerun
        ? "Closes setup without changing your current settings."
        : "Closes setup without starting notification capture.";

    private int _currentStep = 1;
    public int CurrentStep
    {
        get => _currentStep;
        set
        {
            var clamped = Math.Clamp(value, 1, 3);
            if (!SetProperty(ref _currentStep, clamped))
                return;

            OnPropertyChanged(nameof(IsStep1));
            OnPropertyChanged(nameof(IsStep2));
            OnPropertyChanged(nameof(IsStep3));
            OnPropertyChanged(nameof(IsStep2OrLater));
            OnPropertyChanged(nameof(IsStep3OrLater));
            OnPropertyChanged(nameof(Step1Visibility));
            OnPropertyChanged(nameof(Step2Visibility));
            OnPropertyChanged(nameof(Step3Visibility));
            OnPropertyChanged(nameof(StepProgressText));
            OnPropertyChanged(nameof(StepHeading));
            OnPropertyChanged(nameof(StepSubtitle));
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(BackButtonVisibility));
            OnPropertyChanged(nameof(NextButtonVisibility));
            OnPropertyChanged(nameof(FinishButtonVisibility));
        }
    }

    public bool IsStep1 => CurrentStep == 1;
    public bool IsStep2 => CurrentStep == 2;
    public bool IsStep3 => CurrentStep == 3;
    public bool IsStep2OrLater => CurrentStep >= 2;
    public bool IsStep3OrLater => CurrentStep >= 3;
    public Visibility Step1Visibility => IsStep1 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step2Visibility => IsStep2 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Step3Visibility => IsStep3 ? Visibility.Visible : Visibility.Collapsed;
    public string StepProgressText => $"Step {CurrentStep} of 3";
    public string StepHeading => CurrentStep switch
    {
        1 => "Welcome to Notifications Pro",
        2 => "Choose How Notifications Are Captured",
        _ => "Privacy Exclusions & Optional Settings"
    };
    public string StepSubtitle => CurrentStep switch
    {
        1 => "Local, RAM-only notification mirroring — nothing starts until you choose.",
        2 => "Pick whether to allow only official Windows access or permit Accessibility backup.",
        _ => "Exclude sensitive apps up front and choose optional features."
    };
    public bool CanGoBack => CurrentStep > 1;
    public Visibility BackButtonVisibility => CanGoBack ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NextButtonVisibility => CurrentStep < 3 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FinishButtonVisibility => CurrentStep == 3 ? Visibility.Visible : Visibility.Collapsed;

    private string _selectedCaptureMode;
    public string SelectedCaptureMode
    {
        get => _selectedCaptureMode;
        set
        {
            var normalized = NotificationCaptureModeHelper.NormalizeMode(value);
            if (!SetProperty(ref _selectedCaptureMode, normalized))
                return;

            OnPropertyChanged(nameof(IsWinRtOnlySelected));
            OnPropertyChanged(nameof(IsAutoSelected));
            OnPropertyChanged(nameof(IsAccessibilityOnlySelected));
            OnPropertyChanged(nameof(SelectedCaptureModeSummary));
            OnPropertyChanged(nameof(IsWinRtAccessSectionVisible));
        }
    }

    public bool IsWinRtOnlySelected => string.Equals(SelectedCaptureMode, NotificationCaptureModeHelper.ModeWinRtOnly, StringComparison.OrdinalIgnoreCase);
    public bool IsAutoSelected => string.Equals(SelectedCaptureMode, NotificationCaptureModeHelper.ModeAuto, StringComparison.OrdinalIgnoreCase)
        || string.Equals(SelectedCaptureMode, NotificationCaptureModeHelper.ModeWinRt, StringComparison.OrdinalIgnoreCase);
    public bool IsAccessibilityOnlySelected => string.Equals(SelectedCaptureMode, NotificationCaptureModeHelper.ModeAccessibility, StringComparison.OrdinalIgnoreCase);
    public string SelectedCaptureModeSummary => NotificationCaptureModeHelper.GetModeDescription(SelectedCaptureMode);
    public Visibility IsWinRtAccessSectionVisible => IsAccessibilityOnlySelected ? Visibility.Collapsed : Visibility.Visible;

    private string _accessCheckStatusText = "Not checked yet — nothing requests permission until you click Request / Check Windows Access or finish setup.";
    public string AccessCheckStatusText
    {
        get => _accessCheckStatusText;
        set => SetProperty(ref _accessCheckStatusText, value);
    }

    private string _accessCheckTone = "Info";
    public string AccessCheckTone
    {
        get => _accessCheckTone;
        set => SetProperty(ref _accessCheckTone, value);
    }

    private bool _isCheckingAccess;
    public bool IsCheckingAccess
    {
        get => _isCheckingAccess;
        set
        {
            if (!SetProperty(ref _isCheckingAccess, value))
                return;
            OnPropertyChanged(nameof(CanCheckAccess));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool CanCheckAccess => !_isCheckingAccess;

    private string _newMutedAppName = string.Empty;
    public string NewMutedAppName
    {
        get => _newMutedAppName;
        set => SetProperty(ref _newMutedAppName, value);
    }

    public ObservableCollection<string> MutedApps { get; } = new();
    public Visibility MutedAppsEmptyVisibility => MutedApps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private bool _blockUnknownAppsWhenExclusionsActive;
    public bool BlockUnknownAppsWhenExclusionsActive
    {
        get => _blockUnknownAppsWhenExclusionsActive;
        set => SetProperty(ref _blockUnknownAppsWhenExclusionsActive, value);
    }

    private bool _startWithWindows;
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set => SetProperty(ref _startWithWindows, value);
    }

    private bool _suppressToastPopups;
    public bool SuppressToastPopups
    {
        get => _suppressToastPopups;
        set => SetProperty(ref _suppressToastPopups, value);
    }

    public ICommand NextStepCommand { get; }
    public ICommand PreviousStepCommand { get; }
    public ICommand GoToStepCommand { get; }
    public ICommand SelectCaptureModeCommand { get; }
    public ICommand SendSampleCardCommand { get; }
    public ICommand CheckWindowsAccessCommand { get; }
    public ICommand OpenWindowsPrivacyCommand { get; }
    public ICommand AddMutedAppCommand { get; }
    public ICommand RemoveMutedAppCommand { get; }
    public ICommand FinishSetupCommand { get; }
    public ICommand CancelSetupCommand { get; }

    public WelcomeSetupViewModel(
        SettingsManager settingsManager,
        QueueManager queueManager,
        bool isRerun = false,
        Func<Task<(bool Granted, string StatusText, string Tone)>>? requestAccessAsync = null,
        Action? openWindowsPrivacySettings = null)
    {
        _settingsManager = settingsManager;
        _queueManager = queueManager;
        IsRerun = isRerun;
        _requestAccessAsync = requestAccessAsync;
        _openWindowsPrivacySettings = openWindowsPrivacySettings;

        var current = _settingsManager.Settings;
        TrayIconImage = IconHelper.CreateTrayIconImageSource(32);
        IsPopupDisplayMode = string.Equals(current.SettingsDisplayMode, "Popup", StringComparison.OrdinalIgnoreCase);
        ConfiguredCornerRadius = Math.Clamp(current.SettingsWindowCornerRadius, 0, 48);
        var radius = IsPopupDisplayMode ? ConfiguredCornerRadius : 0;
        var innerRadius = Math.Max(0, radius - 1);
        EffectiveCornerRadius = new CornerRadius(radius);
        HeaderCornerRadius = new CornerRadius(innerRadius, innerRadius, 0, 0);
        FooterCornerRadius = new CornerRadius(0, 0, innerRadius, innerRadius);

        // Brand-new installs default to the strictest WinRT Only choice so no notifications
        // are captured until the user explicitly chooses a route and grants permission.
        _selectedCaptureMode = isRerun
            ? NotificationCaptureModeHelper.NormalizeMode(current.NotificationCaptureMode)
            : NotificationCaptureModeHelper.ModeWinRtOnly;
        _blockUnknownAppsWhenExclusionsActive = current.BlockUnknownAppsWhenExclusionsActive;
        _startWithWindows = isRerun && current.StartWithWindows;
        _suppressToastPopups = isRerun && current.SuppressToastPopups;

        foreach (var app in current.MutedApps
            .Select(a => a?.Trim() ?? string.Empty)
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(a => a, StringComparer.OrdinalIgnoreCase))
        {
            MutedApps.Add(app);
        }
        MutedApps.CollectionChanged += (_, _) => OnPropertyChanged(nameof(MutedAppsEmptyVisibility));

        NextStepCommand = new RelayCommand(_ => { if (CurrentStep < 3) CurrentStep++; });
        PreviousStepCommand = new RelayCommand(_ => { if (CurrentStep > 1) CurrentStep--; });
        GoToStepCommand = new RelayCommand(step =>
        {
            if (step is int i)
                CurrentStep = i;
            else if (step is string s && int.TryParse(s, out var parsed))
                CurrentStep = parsed;
        });
        SelectCaptureModeCommand = new RelayCommand(mode =>
        {
            if (mode is string m)
                SelectedCaptureMode = m;
        });
        SendSampleCardCommand = new RelayCommand(_ => SendSampleCard());
        CheckWindowsAccessCommand = new RelayCommand(async _ => await CheckWindowsAccessAsync(), _ => CanCheckAccess);
        OpenWindowsPrivacyCommand = new RelayCommand(_ => _openWindowsPrivacySettings?.Invoke());
        AddMutedAppCommand = new RelayCommand(_ => AddMutedApp());
        RemoveMutedAppCommand = new RelayCommand(RemoveMutedApp);
        FinishSetupCommand = new RelayCommand(_ => FinishSetup());
        CancelSetupCommand = new RelayCommand(_ => CancelSetup());
    }

    private void SendSampleCard()
    {
        _queueManager.AddPreviewNotification(
            "Notifications Pro",
            "Sample Overlay Card",
            "Live notifications will appear here once setup finishes. Drag to move, left-click to dismiss, or right-click for quick actions.");
    }

    public async Task CheckWindowsAccessAsync()
    {
        if (IsCheckingAccess || _requestAccessAsync == null)
            return;

        IsCheckingAccess = true;
        AccessCheckTone = "Info";
        AccessCheckStatusText = "Checking Windows Notification Access...";
        try
        {
            var (_, statusText, tone) = await _requestAccessAsync();
            AccessCheckStatusText = statusText;
            AccessCheckTone = tone;
        }
        catch (Exception ex)
        {
            AccessCheckTone = "Error";
            AccessCheckStatusText = $"Could not check Windows Notification Access ({ex.GetType().Name}). Open Windows Privacy → Notifications to review permissions.";
        }
        finally
        {
            IsCheckingAccess = false;
        }
    }

    private void AddMutedApp()
    {
        var app = NewMutedAppName?.Trim();
        if (string.IsNullOrWhiteSpace(app))
            return;

        if (!MutedApps.Contains(app, StringComparer.OrdinalIgnoreCase))
            MutedApps.Add(app);

        NewMutedAppName = string.Empty;
    }

    private void RemoveMutedApp(object? parameter)
    {
        if (parameter is not string app)
            return;

        var existing = MutedApps.FirstOrDefault(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
            MutedApps.Remove(existing);
    }

    public void FinishSetup()
    {
        var updated = _settingsManager.Settings.Clone();
        updated.NotificationCaptureMode = NotificationCaptureModeHelper.NormalizeMode(SelectedCaptureMode);
        updated.BlockUnknownAppsWhenExclusionsActive = BlockUnknownAppsWhenExclusionsActive;
        updated.MutedApps = MutedApps
            .Select(a => a.Trim())
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        updated.StartWithWindows = StartWithWindows;
        updated.SuppressToastPopups = SuppressToastPopups;
        updated.HasCompletedFirstRunSetup = true;
        updated.HasShownWelcome = true;
        updated.HasSeenCapturePrivacyNotice = true;

        _settingsManager.Apply(updated);
        Completed = true;
        RequestClose?.Invoke(true);
    }

    private void CancelSetup()
    {
        Completed = false;
        RequestClose?.Invoke(false);
    }

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
