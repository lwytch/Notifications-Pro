using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using System.Xml.Linq;
using NotificationsPro.Helpers;
using NotificationsPro.Models;
using NotificationsPro.Services;
using NotificationsPro.ViewModels;
using Windows.UI.Notifications.Management;

namespace NotificationsPro.Tests;

public class Issue36PrivacyAndSetupTests : IDisposable
{
    private readonly string _tempDir;

    public Issue36PrivacyAndSetupTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"NotificationsPro_Issue36_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch { }
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (captured != null)
            throw new AggregateException(captured);

        return result;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "NotificationsPro.Package", "Package.appxmanifest")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing Package.appxmanifest.");
    }

    [Fact]
    public void PackageManifest_DeclaresUserNotificationListenerBeforeRunFullTrust()
    {
        var manifestPath = Path.Combine(FindRepoRoot(), "src", "NotificationsPro.Package", "Package.appxmanifest");
        var doc = XDocument.Load(manifestPath);
        var root = doc.Root!;

        XNamespace foundation = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
        XNamespace uap3 = "http://schemas.microsoft.com/appx/manifest/uap/windows10/3";
        XNamespace rescap = "http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities";

        var ignorable = (root.Attribute("IgnorableNamespaces")?.Value ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("uap3", ignorable);

        var capabilities = root.Element(foundation + "Capabilities")!.Elements().ToList();
        var listenerIdx = capabilities.FindIndex(e =>
            e.Name == uap3 + "Capability"
            && string.Equals(e.Attribute("Name")?.Value, "userNotificationListener", StringComparison.Ordinal));
        var fullTrustIdx = capabilities.FindIndex(e =>
            e.Name == rescap + "Capability"
            && string.Equals(e.Attribute("Name")?.Value, "runFullTrust", StringComparison.Ordinal));

        Assert.True(listenerIdx >= 0, "Package.appxmanifest must declare uap3:Capability userNotificationListener.");
        Assert.True(fullTrustIdx >= 0, "Package.appxmanifest must declare rescap:Capability runFullTrust.");
        Assert.True(listenerIdx < fullTrustIdx, "uap3:Capability should precede rescap:Capability.");
    }

    [Theory]
    [InlineData("WinRT Only", NotificationCaptureModeHelper.ModeWinRtOnly, false)]
    [InlineData("winrt only", NotificationCaptureModeHelper.ModeWinRtOnly, false)]
    [InlineData("Auto", NotificationCaptureModeHelper.ModeAuto, true)]
    [InlineData("Prefer WinRT", NotificationCaptureModeHelper.ModeWinRt, true)]
    [InlineData("Force Accessibility", NotificationCaptureModeHelper.ModeAccessibility, true)]
    public void NotificationCaptureModeHelper_NormalizesWinRtOnlyAndFallbackPolicy(
        string input,
        string expectedMode,
        bool expectedAllowsFallback)
    {
        Assert.Equal(expectedMode, NotificationCaptureModeHelper.NormalizeMode(input));
        Assert.Equal(expectedAllowsFallback, NotificationCaptureModeHelper.AllowsAccessibilityFallback(input));
        Assert.False(string.IsNullOrWhiteSpace(NotificationCaptureModeHelper.GetModeDescription(input)));
    }

    [Fact]
    public void NotificationListener_WinRtOnly_StopsCleanlyWithoutAccessibilityFallback()
    {
        RunOnSta(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Settings.NotificationCaptureMode = NotificationCaptureModeHelper.ModeWinRtOnly;
            var queueManager = new QueueManager(settingsManager);
            using var listener = new NotificationListener(queueManager, Dispatcher.CurrentDispatcher, settingsManager);

            listener.PauseForFirstRunSetup();
            Assert.Equal("Setup", listener.ListenerMode);
            Assert.False(listener.IsAccessGranted);

            var deniedResult = listener.InitializeWithProviderAsync(
                () => Task.FromResult(UserNotificationListenerAccessStatus.Denied)).GetAwaiter().GetResult();
            Assert.False(deniedResult);
            Assert.Equal("Stopped", listener.ListenerMode);
            Assert.False(listener.IsAccessGranted);
            Assert.Contains("capture stopped", listener.StatusMessage, StringComparison.OrdinalIgnoreCase);

            var threwResult = listener.InitializeWithProviderAsync(
                () => Task.FromException<UserNotificationListenerAccessStatus>(new COMException("Unavailable"))).GetAwaiter().GetResult();
            Assert.False(threwResult);
            Assert.Equal("Stopped", listener.ListenerMode);
            Assert.False(listener.IsAccessGranted);

            var startedWinRt = false;
            var allowedResult = listener.InitializeWithProviderAsync(
                () => Task.FromResult(UserNotificationListenerAccessStatus.Allowed),
                startWinRtListening: () => startedWinRt = true).GetAwaiter().GetResult();
            Assert.True(allowedResult);
            Assert.True(startedWinRt);
            Assert.Equal("WinRT", listener.ListenerMode);
            Assert.True(listener.IsAccessGranted);

            // Simulate mid-session WinRT permission revocation / poll failure
            listener.HandleWinRtUnavailableOrFailed("WinRT poll failed (UnauthorizedAccessException)");
            Assert.Equal("Stopped", listener.ListenerMode);
            Assert.False(listener.IsAccessGranted);
            Assert.Contains("WinRT-only", listener.StatusMessage, StringComparison.OrdinalIgnoreCase);

            return true;
        });
    }

    [Fact]
    public void SettingsViewModel_StatusAndDiagnosticsDefaults_ReflectStoppedAndSetupCleanly()
    {
        RunOnSta(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            var queueManager = new QueueManager(settingsManager);
            var vm = new SettingsViewModel(settingsManager, queueManager);

            // Diagnostics must stay collapsed/off by default
            Assert.False(vm.IsCaptureDetailsExpanded);
            Assert.Contains(NotificationCaptureModeHelper.ModeWinRtOnly, vm.AvailableNotificationCaptureModes);

            vm.SuppressToastPopups = true;
            vm.NotificationCaptureMode = NotificationCaptureModeHelper.ModeWinRtOnly;
            vm.UpdateNotificationAccessStatus(false, "Stopped", "WinRT-only mode: WinRT access: Denied — capture stopped");

            Assert.Equal("Error", vm.NotificationAccessStatusTone);
            Assert.Equal("Stopped", vm.NotificationAccessModeBadgeText);
            Assert.Equal("Capture Stopped (WinRT Only)", vm.NotificationAccessStatusSummary);
            Assert.Contains("stopped", vm.ToastSuppressionStatusText, StringComparison.OrdinalIgnoreCase);

            vm.UpdateNotificationAccessStatus(false, "Setup", "Waiting for First-Time Setup");
            Assert.Equal("Error", vm.NotificationAccessStatusTone);
            Assert.Equal("Setup Required", vm.NotificationAccessModeBadgeText);
            Assert.Equal("First-Time Setup Incomplete", vm.NotificationAccessStatusSummary);
            Assert.Contains("First-Time Setup", vm.ToastSuppressionStatusText, StringComparison.OrdinalIgnoreCase);

            return true;
        });
    }

    [Fact]
    public void AccessibilityTwoPartAttribution_MatchesExactAndWildcardKnownAppsWithoutFalsePositives()
    {
        var knownApps = new[] { "Signal", "X", "Microsoft *" };

        var signal = NotificationListener.BuildAccessibilityFields(new[] { "Signal", "New encrypted message" }, knownApps);
        Assert.Single(signal);
        Assert.Equal("Signal", signal[0].AppName);
        Assert.Equal("New encrypted message", signal[0].Title);

        var teams = NotificationListener.BuildAccessibilityFields(new[] { "Microsoft Teams", "Meeting starts now" }, knownApps);
        Assert.Single(teams);
        Assert.Equal("Microsoft Teams", teams[0].AppName);
        Assert.Equal("Meeting starts now", teams[0].Title);

        // Short muted app name "X" must NOT misattribute "Xbox"
        var xbox = NotificationListener.BuildAccessibilityFields(new[] { "Xbox", "Achievement unlocked" }, knownApps);
        Assert.Single(xbox);
        Assert.Equal(string.Empty, xbox[0].AppName);
        Assert.Equal("Xbox", xbox[0].Title);
        Assert.Equal("Achievement unlocked", xbox[0].Body);

        // Sentence containing "Signal" must NOT misattribute as app "Signal"
        var sentence = NotificationListener.BuildAccessibilityFields(new[] { "New Signal detected", "Details" }, knownApps);
        Assert.Single(sentence);
        Assert.Equal(string.Empty, sentence[0].AppName);
    }

    [Fact]
    public void QueueManager_ExclusionsBlockBeforeDisplayArchiveOverflowAndNarration_AndAllowPreviews()
    {
        RunOnSta(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Settings.SessionArchiveEnabled = true;
            settingsManager.Settings.BlockUnknownAppsWhenExclusionsActive = true;
            settingsManager.Settings.MutedApps = new List<string> { "Signal" };

            var queueManager = new QueueManager(settingsManager);
            var addedEvents = 0;
            queueManager.NotificationAdded += _ => addedEvents++;

            // 1. Direct muted app discarded before every pipeline
            queueManager.AddNotification("Signal", "Auth Code", "123456");
            Assert.Empty(queueManager.VisibleNotifications);
            Assert.Empty(queueManager.SessionArchive);
            Assert.Equal(0, queueManager.OverflowCount);
            Assert.Empty(queueManager.SeenAppNames);
            Assert.Equal(0, addedEvents);
            Assert.True(QueueManager.ShouldExcludeNotification(settingsManager.Settings, "Signal", "Auth Code", "123456"));

            // 2. Empty appName with muted-app prefix in title discarded
            queueManager.AddNotification(string.Empty, "Signal: New message", "Body");
            Assert.Empty(queueManager.VisibleNotifications);

            // 3. Unknown appName discarded when BlockUnknownAppsWhenExclusionsActive is ON and exclusions exist
            queueManager.AddNotification(string.Empty, "Generic Title", "Generic Body");
            Assert.Empty(queueManager.VisibleNotifications);
            Assert.Empty(queueManager.SessionArchive);
            Assert.True(QueueManager.ShouldExcludeNotification(settingsManager.Settings, string.Empty, "Generic Title", "Generic Body"));

            // 4. Local preview / Test Notification / First-Run confirmation card STILL renders
            queueManager.AddPreviewNotification("Notifications Pro", "Test Notification", "Preview still works");
            Assert.Single(queueManager.VisibleNotifications);

            // 5. Turning off fail-closed allows unrelated unknown-app toasts while still blocking title-prefixed muted app
            settingsManager.Settings.BlockUnknownAppsWhenExclusionsActive = false;
            queueManager.AddNotification(string.Empty, "Signal: Still blocked", "Secret");
            Assert.Single(queueManager.VisibleNotifications);
            queueManager.AddNotification(string.Empty, "System Alert", "Battery low");
            Assert.Equal(2, queueManager.VisibleNotifications.Count);

            return true;
        });
    }

    [Fact]
    public void QueueManager_AppScopedMuteRuleTriggersUnknownAppGuard_AndNoExclusionsAllowsUnknownApps()
    {
        RunOnSta(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Settings.BlockUnknownAppsWhenExclusionsActive = true;
            settingsManager.Settings.MutedApps.Clear();
            settingsManager.Settings.MuteRules.Clear();

            var queueManager = new QueueManager(settingsManager);

            // No exclusions set -> unknown-app notifications pass through normally even with toggle ON
            queueManager.AddNotification(string.Empty, "Windows Update", "Restart scheduled");
            Assert.Single(queueManager.VisibleNotifications);

            // Adding an app-scoped mute rule engages the unknown-app exclusion guard
            settingsManager.Settings.MuteRules.Add(new MuteRuleDefinition
            {
                Keyword = "code",
                AppFilter = "Signal",
                Scope = NotificationMatchScopeHelper.TitleAndBody
            });
            queueManager.AddNotification(string.Empty, "Unknown Source", "Hello");
            Assert.Single(queueManager.VisibleNotifications);

            return true;
        });
    }

    [Fact]
    public void SettingsViewModel_AddMutedApp_PreMutesAndUpdatesEmptyFilterState()
    {
        RunOnSta(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            var queueManager = new QueueManager(settingsManager);
            var vm = new SettingsViewModel(settingsManager, queueManager);

            Assert.False(vm.HasVisibleMutedAppEntries);
            Assert.Contains("add an app above", vm.MutedAppsEmptyMessage, StringComparison.OrdinalIgnoreCase);

            vm.NewMutedAppName = "  Signal  ";
            vm.AddMutedAppCommand.Execute(null);

            Assert.Equal(string.Empty, vm.NewMutedAppName);
            Assert.Contains("Signal", settingsManager.Settings.MutedApps);
            Assert.True(vm.HasVisibleMutedAppEntries);

            vm.MutedAppsFilterText = "no-such-app";
            Assert.False(vm.HasVisibleMutedAppEntries);
            Assert.Equal("No apps match your current filter", vm.MutedAppsEmptyMessage);

            return true;
        });
    }

    [Fact]
    public void WelcomeSetupViewModel_FreshInstallAndRerunFlowsWorkWithoutBreakingExistingSettings()
    {
        RunOnSta(() =>
        {
            // Fresh install flow
            var settingsManager = new SettingsManager(_tempDir);
            var queueManager = new QueueManager(settingsManager);
            var freshVm = new WelcomeSetupViewModel(settingsManager, queueManager, isRerun: false);

            Assert.Equal(NotificationCaptureModeHelper.ModeWinRtOnly, freshVm.SelectedCaptureMode);
            Assert.True(freshVm.BlockUnknownAppsWhenExclusionsActive);
            Assert.False(freshVm.StartWithWindows);
            Assert.False(freshVm.SuppressToastPopups);
            Assert.True(freshVm.IsPopupDisplayMode);
            Assert.Equal(Visibility.Visible, freshVm.WindowControlsVisibility);
            Assert.True(freshVm.EffectiveCornerRadius.TopLeft > 0);
            Assert.Equal(1, freshVm.RootBorderThickness.Left);
            Assert.Equal(Visibility.Collapsed, freshVm.RerunBannerVisibility);
            Assert.Equal("Close Without Starting", freshVm.CancelButtonText);

            // Standard Window mode disables frameless rounded corners & custom window buttons
            settingsManager.Settings.SettingsDisplayMode = "Window";
            var windowedVm = new WelcomeSetupViewModel(settingsManager, queueManager, isRerun: false);
            Assert.False(windowedVm.IsPopupDisplayMode);
            Assert.Equal(Visibility.Collapsed, windowedVm.WindowControlsVisibility);
            Assert.Equal(0, windowedVm.EffectiveCornerRadius.TopLeft);
            Assert.Equal(0, windowedVm.RootBorderThickness.Left);
            settingsManager.Settings.SettingsDisplayMode = "Popup";

            freshVm.NextStepCommand.Execute(null);
            Assert.Equal(2, freshVm.CurrentStep);
            freshVm.NextStepCommand.Execute(null);
            Assert.Equal(3, freshVm.CurrentStep);

            freshVm.NewMutedAppName = "1Password";
            freshVm.AddMutedAppCommand.Execute(null);
            freshVm.FinishSetup();

            Assert.True(freshVm.Completed);
            Assert.True(settingsManager.Settings.HasCompletedFirstRunSetup);
            Assert.True(settingsManager.Settings.HasShownWelcome);
            Assert.True(settingsManager.Settings.HasSeenCapturePrivacyNotice);
            Assert.Equal(NotificationCaptureModeHelper.ModeWinRtOnly, settingsManager.Settings.NotificationCaptureMode);
            Assert.Contains("1Password", settingsManager.Settings.MutedApps);

            // Re-run flow preserves unrelated settings
            settingsManager.Settings.OverlayWidth = 512;
            settingsManager.Settings.BackgroundColor = "#123456";
            settingsManager.Save();

            var rerunVm = new WelcomeSetupViewModel(settingsManager, queueManager, isRerun: true);
            Assert.Equal(Visibility.Visible, rerunVm.RerunBannerVisibility);
            Assert.Equal("Cancel", rerunVm.CancelButtonText);
            rerunVm.SelectCaptureModeCommand.Execute(NotificationCaptureModeHelper.ModeAuto);
            rerunVm.FinishSetup();

            Assert.Equal(NotificationCaptureModeHelper.ModeAuto, settingsManager.Settings.NotificationCaptureMode);
            Assert.Equal(512, settingsManager.Settings.OverlayWidth);
            Assert.Equal("#123456", settingsManager.Settings.BackgroundColor);

            return true;
        });
    }

    [Fact]
    public void MigrationNormalizationAndRoundTrip_HandleNewPrivacyAndSetupFields()
    {
        // Upgrading v5 user gets HasCompletedFirstRunSetup=true without triggering setup wizard
        var upgradeSettings = new AppSettings
        {
            SettingsSchemaVersion = 5,
            HasCompletedFirstRunSetup = false,
            HasSeenCapturePrivacyNotice = false,
            NotificationCaptureMode = NotificationCaptureModeHelper.ModeAuto
        };
        var migrated = StartupSettingsMigrationHelper.Apply(upgradeSettings, 1440, hadExistingSettingsFile: true);
        Assert.True(migrated);
        Assert.True(upgradeSettings.HasCompletedFirstRunSetup);
        Assert.False(upgradeSettings.HasSeenCapturePrivacyNotice);
        Assert.Equal(NotificationCaptureModeHelper.ModeAuto, upgradeSettings.NotificationCaptureMode);
        Assert.Equal(SettingsManager.CurrentSettingsSchemaVersion, upgradeSettings.SettingsSchemaVersion);

        // Fresh install leaves HasCompletedFirstRunSetup=false
        var freshSettings = new AppSettings();
        StartupSettingsMigrationHelper.Apply(freshSettings, 1440, hadExistingSettingsFile: false);
        Assert.False(freshSettings.HasCompletedFirstRunSetup);

        // SettingsManager.NormalizeLoadedSettings normalizes CaptureMode and MutedApps
        var dirty = new AppSettings
        {
            NotificationCaptureMode = "winrt only",
            MutedApps = new List<string> { "  Signal  ", "", "   ", "signal", "Slack" }
        };
        SettingsManager.NormalizeLoadedSettings(dirty, true, true);
        Assert.Equal(NotificationCaptureModeHelper.ModeWinRtOnly, dirty.NotificationCaptureMode);
        Assert.Equal(new[] { "Signal", "Slack" }, dirty.MutedApps);

        // Profile + JSON Export/Import round-trip
        var profileDir = Path.Combine(_tempDir, "profiles");
        var exportPath = Path.Combine(_tempDir, "export.json");
        var profileManager = new ProfileManager(profileDir);
        var toSave = new AppSettings
        {
            NotificationCaptureMode = NotificationCaptureModeHelper.ModeWinRtOnly,
            BlockUnknownAppsWhenExclusionsActive = false,
            MutedApps = new List<string> { "Signal" }
        };

        profileManager.SaveProfile("StrictPrivacy", toSave);
        var loadedProfile = profileManager.LoadProfile("StrictPrivacy");
        Assert.NotNull(loadedProfile);
        Assert.Equal(NotificationCaptureModeHelper.ModeWinRtOnly, loadedProfile!.NotificationCaptureMode);
        Assert.False(loadedProfile.BlockUnknownAppsWhenExclusionsActive);
        Assert.Contains("Signal", loadedProfile.MutedApps);

        ThemeManager.ExportSettings(toSave, exportPath);
        var imported = ThemeManager.ImportSettings(exportPath);
        Assert.NotNull(imported);
        Assert.Equal(NotificationCaptureModeHelper.ModeWinRtOnly, imported!.NotificationCaptureMode);
        Assert.False(imported.BlockUnknownAppsWhenExclusionsActive);
    }
}
