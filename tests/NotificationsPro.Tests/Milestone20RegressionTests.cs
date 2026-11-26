using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotificationsPro.Helpers;
using NotificationsPro.Models;
using NotificationsPro.Services;
using NotificationsPro.ViewModels;
using NotificationsPro.Views;

namespace NotificationsPro.Tests;

public class Milestone20RegressionTests : IDisposable
{
    private readonly string _tempDir;

    public Milestone20RegressionTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "NotificationsProM20_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { }
    }

    [Fact]
    public void DpiCoordinateHelper_ConvertsPhysicalAndDipCoordinatesAccurately()
    {
        var physical = new System.Drawing.Rectangle(1920, 0, 1920, 1080);
        var dipAt150 = DpiCoordinateHelper.ScaleRectToDips(physical, 1.5, 1.5);
        Assert.Equal(1280, dipAt150.Left, 3);
        Assert.Equal(0, dipAt150.Top, 3);
        Assert.Equal(1280, dipAt150.Width, 3);
        Assert.Equal(720, dipAt150.Height, 3);

        var roundTrip = DpiCoordinateHelper.ScaleRectToPhysical(dipAt150, 1.5, 1.5);
        Assert.Equal(physical.Left, roundTrip.Left);
        Assert.Equal(physical.Top, roundTrip.Top);
        Assert.Equal(physical.Width, roundTrip.Width);
        Assert.Equal(physical.Height, roundTrip.Height);

        var physicalPoint = DpiCoordinateHelper.ScalePointToPhysical(new Point(100, 200), 2.0, 2.0);
        Assert.Equal(200, physicalPoint.X);
        Assert.Equal(400, physicalPoint.Y);
    }

    [Fact]
    public void HotkeyManager_DedicatedMessageWindow_RegistersAndDisposesCleanly()
    {
        StaThreadTestHelper.Run(() =>
        {
            using var manager = new HotkeyManager();
            manager.Register("Ctrl+Alt+F12", "Ctrl+Alt+F11", "Ctrl+Alt+F10");
            manager.Unregister();
        });
    }

    [Fact]
    public void SettingsViewModel_UndoStackBeyondFifty_PreservesChronologicalLifoOrder()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Load();
            var queueManager = new QueueManager(settingsManager);
            var viewModel = new SettingsViewModel(settingsManager, queueManager);
            var saveMethod = typeof(SettingsViewModel).GetMethod("SaveSettings", BindingFlags.Instance | BindingFlags.NonPublic)!;

            // Push 55 distinct FontSize values (11..65) to force Undo stack trimming (> MaxUndoHistory = 50).
            for (var size = 11; size <= 65; size++)
            {
                viewModel.FontSize = size;
                saveMethod.Invoke(viewModel, null);
            }

            Assert.Equal(65, viewModel.FontSize);
            Assert.True(viewModel.UndoCommand.CanExecute(null));

            viewModel.UndoCommand.Execute(null);
            Assert.Equal(64, viewModel.FontSize);

            viewModel.UndoCommand.Execute(null);
            Assert.Equal(63, viewModel.FontSize);
        });
    }

    [Fact]
    public void SettingsViewModel_DuplicateKeywordsWithDifferentAppFilters_SaveWithoutCrash_AndRoundTripBreakThroughDnd()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Load();
            var queueManager = new QueueManager(settingsManager);
            var viewModel = new SettingsViewModel(settingsManager, queueManager);
            var saveMethod = typeof(SettingsViewModel).GetMethod("SaveSettings", BindingFlags.Instance | BindingFlags.NonPublic)!;

            viewModel.NewHighlightKeyword = "urgent";
            viewModel.AddHighlightKeywordCommand.Execute(null);
            Assert.Single(viewModel.HighlightKeywordEntries);
            Assert.True(viewModel.HighlightKeywordEntries[0].IsExpanded);
            viewModel.HighlightKeywordEntries[0].AppFilter = "Teams";
            viewModel.HighlightKeywordEntries[0].Color = "#FF0000";
            viewModel.HighlightKeywordEntries[0].IsRegex = true;
            viewModel.HighlightKeywordEntries[0].BreakThroughDnd = true;

            // Adding the same keyword again now succeeds because the first rule is scoped to Teams.
            viewModel.NewHighlightKeyword = "urgent";
            viewModel.AddHighlightKeywordCommand.Execute(null);
            Assert.Equal(2, viewModel.HighlightKeywordEntries.Count);
            viewModel.HighlightKeywordEntries[1].AppFilter = "Slack";
            viewModel.HighlightKeywordEntries[1].Color = "#00FF00";
            viewModel.HighlightKeywordEntries[1].IsRegex = true;

            // Duplicate mute rules with distinct app filters must also save without ToDictionary collision.
            viewModel.NewMuteKeyword = "digest";
            viewModel.AddMuteKeywordCommand.Execute(null);
            viewModel.MuteKeywordEntries[0].AppFilter = "Outlook";
            viewModel.MuteKeywordEntries[0].IsRegex = true;

            viewModel.NewMuteKeyword = "digest";
            viewModel.AddMuteKeywordCommand.Execute(null);
            viewModel.MuteKeywordEntries[1].AppFilter = "Slack";
            viewModel.MuteKeywordEntries[1].IsRegex = true;

            // Should not throw ArgumentException from duplicate dictionary keys.
            saveMethod.Invoke(viewModel, null);

            Assert.Equal(2, settingsManager.Settings.HighlightRules.Count);
            Assert.True(settingsManager.Settings.HighlightRules[0].BreakThroughDnd);
            Assert.False(settingsManager.Settings.HighlightRules[1].BreakThroughDnd);

            // Reload in a fresh VM and verify collapsed default + BreakThroughDnd preservation.
            var reloaded = new SettingsViewModel(settingsManager, new QueueManager(settingsManager));
            Assert.Equal(2, reloaded.HighlightKeywordEntries.Count);
            Assert.False(reloaded.HighlightKeywordEntries[0].IsExpanded);
            Assert.True(reloaded.HighlightKeywordEntries[0].BreakThroughDnd);
            Assert.False(reloaded.HighlightKeywordEntries[1].BreakThroughDnd);
        });
    }

    [Fact]
    public void SettingsViewModel_DefaultDayThemeName_MatchesRealBuiltInTheme_AndFontOptionsAreFriendly()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settings = new AppSettings();
            Assert.Equal("Light", settings.DayThemeName);
            Assert.Contains(ThemePreset.BuiltInThemes, t => string.Equals(t.Name, settings.DayThemeName, StringComparison.OrdinalIgnoreCase));

            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Load();
            var viewModel = new SettingsViewModel(settingsManager, new QueueManager(settingsManager));

            Assert.Equal("Light", viewModel.DayThemeName);
            Assert.IsType<ObservableCollection<string>>(viewModel.AvailableIconPresets);
            Assert.IsType<ObservableCollection<string>>(viewModel.PerAppIconOptions);

            var openDyslexic = viewModel.AvailableFontOptions.FirstOrDefault(
                o => o.FontValue.Contains("OpenDyslexic", StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(openDyslexic);
            Assert.Equal("OpenDyslexic (Bundled)", openDyslexic!.DisplayName);
        });
    }

    [Fact]
    public void SettingsViewModel_RefreshPerAppConfig_UpdatesIncrementallyWithoutDestroyingEntries()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Load();
            var queueManager = new QueueManager(settingsManager);
            queueManager.AddNotification("Slack", "Hello", "First message");

            var viewModel = new SettingsViewModel(settingsManager, queueManager);
            var originalEntry = viewModel.PerAppConfigEntries.Single(e => e.AppName == "Slack");

            queueManager.AddNotification("Teams", "Hi", "Second message");
            viewModel.RefreshPerAppConfig();

            Assert.Equal(2, viewModel.PerAppConfigEntries.Count);
            var afterRefreshEntry = viewModel.PerAppConfigEntries.Single(e => e.AppName == "Slack");
            Assert.Same(originalEntry, afterRefreshEntry);
        });
    }

    [Fact]
    public void OverlayViewModel_GroupByAppLoadedAtStartup_ActivatesGroupingOnFirstAccess_AndContrastChecksHeaderChip()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Load();
            settingsManager.Settings.GroupByApp = true;
            settingsManager.Settings.AccentColor = "#00FFFF";
            settingsManager.Settings.HighlightBorderMode = HighlightBorderModeHelper.AccentSideOnly;
            settingsManager.Settings.HighlightBorderThickness = 4;

            var queueManager = new QueueManager(settingsManager);
            var viewModel = new OverlayViewModel(queueManager, settingsManager);

            try
            {
                Assert.Single(viewModel.NotificationsView.GroupDescriptions);
                Assert.Equal("#000000", viewModel.HeaderChipForeground);
                Assert.Equal(new Thickness(4, 0, 0, 0), viewModel.HighlightCardBorderThickness);

                viewModel.AccentColor = "#0078D4";
                Assert.Equal("#FFFFFF", viewModel.HeaderChipForeground);
            }
            finally
            {
                viewModel.Cleanup();
            }
        });
    }

    [Fact]
    public void NotificationRuleMatcher_AppFilterUsesWordBoundariesAndWildcards()
    {
        Assert.True(NotificationRuleMatcher.MatchesAppFilter("X", "X"));
        Assert.True(NotificationRuleMatcher.MatchesAppFilter("X (Twitter)", "X"));
        Assert.False(NotificationRuleMatcher.MatchesAppFilter("Codex", "X"));
        Assert.False(NotificationRuleMatcher.MatchesAppFilter("Firefox", "X"));
        Assert.False(NotificationRuleMatcher.MatchesAppFilter("Xbox", "X"));
        Assert.False(NotificationRuleMatcher.MatchesAppFilter("Microsoft Excel", "X"));

        Assert.True(NotificationRuleMatcher.MatchesAppFilter("Microsoft Teams", "Teams"));
        Assert.True(NotificationRuleMatcher.MatchesAppFilter("Outlook Mail", "*Mail*"));
        Assert.False(NotificationRuleMatcher.MatchesAppFilter("Slack", "*Mail*"));
    }

    [Fact]
    public void QueueManager_BreakThroughDndHighlight_BreaksPauseAndQuietHours_ButStillRespectsExplicitMutes()
    {
        var settingsManager = new SettingsManager(_tempDir);
        settingsManager.Settings.NotificationDuration = 60;
        settingsManager.Settings.AnimationDurationMs = 0;
        settingsManager.Settings.NotificationsPaused = true;
        settingsManager.Settings.QuietHoursEnabled = true;
        settingsManager.Settings.QuietHoursStart = "00:00";
        settingsManager.Settings.QuietHoursEnd = "23:59";
        settingsManager.Settings.HighlightRules.Add(new HighlightRuleDefinition
        {
            Keyword = "pagerduty",
            Color = "#FF0000",
            BreakThroughDnd = true
        });
        settingsManager.Settings.HighlightRules.Add(new HighlightRuleDefinition
        {
            Keyword = "info",
            Color = "#00FF00",
            BreakThroughDnd = false
        });
        settingsManager.Settings.MutedApps.Add("MutedApp");

        var queue = new QueueManager(settingsManager);

        // Normal and non-breakthrough highlights stay suppressed while paused/quiet hours.
        queue.AddNotification("Slack", "Regular update", "Nothing urgent");
        queue.AddNotification("Slack", "Info alert", "Low priority");
        Assert.Empty(queue.VisibleNotifications);

        // Breakthrough highlight rule gets through Pause + Quiet Hours and renders highlighted.
        queue.AddNotification("Ops", "PagerDuty incident", "Server down");
        Assert.Single(queue.VisibleNotifications);
        Assert.True(queue.VisibleNotifications[0].IsHighlighted);
        Assert.Equal("#FF0000", queue.VisibleNotifications[0].HighlightColor);

        // Explicit per-app mute still blocks even if a breakthrough highlight matches.
        queue.AddNotification("MutedApp", "PagerDuty incident", "Still muted");
        Assert.Single(queue.VisibleNotifications);
    }

    [Fact]
    public void QueueManager_PauseAndResumeTimers_PreservesRemainingDuration()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Settings.NotificationDuration = 10;
            settingsManager.Settings.AnimationDurationMs = 0;
            var queue = new QueueManager(settingsManager);

            queue.AddNotification("Slack", "Timer test", "Check remaining duration");
            var item = queue.VisibleNotifications[0];

            Thread.Sleep(250);
            queue.PauseAllTimers();
            var pausedRemaining = queue.GetRemainingExpiryForTesting(item);

            Assert.NotNull(pausedRemaining);
            Assert.True(pausedRemaining!.Value < TimeSpan.FromSeconds(9.9),
                $"Expected remaining time < 9.9s after 250ms elapsed, got {pausedRemaining.Value.TotalSeconds:0.00}s.");
            Assert.True(pausedRemaining.Value > TimeSpan.FromSeconds(8.0),
                $"Expected remaining time > 8.0s, got {pausedRemaining.Value.TotalSeconds:0.00}s.");

            Thread.Sleep(250);
            // While paused, remaining time must not decrease.
            Assert.Equal(pausedRemaining, queue.GetRemainingExpiryForTesting(item));

            queue.ResumeAllTimers();
            var resumedRemaining = queue.GetRemainingExpiryForTesting(item);
            Assert.NotNull(resumedRemaining);
            Assert.True(resumedRemaining!.Value <= pausedRemaining.Value + TimeSpan.FromMilliseconds(50));
        });
    }

    [Fact]
    public void FullscreenHelper_MatchesFriendlyAliasesAndWindowTitles_AndChecksMonitorContainment()
    {
        var apps = new[] { "PowerPoint", "Zoom", "Google Meet", "Microsoft Teams" };

        Assert.True(FullscreenHelper.MatchesPresentationApp("POWERPNT", "Deck.pptx - PowerPoint", apps));
        Assert.True(FullscreenHelper.MatchesPresentationApp("ms-teams", "Weekly Sync", apps));
        Assert.True(FullscreenHelper.MatchesPresentationApp("chrome", "Standup - Google Meet - Google Chrome", apps));
        Assert.True(FullscreenHelper.MatchesPresentationApp("Zoom", "Zoom Meeting", apps));
        Assert.False(FullscreenHelper.MatchesPresentationApp("notepad", "Notes.txt", apps));

        var monitor = new System.Drawing.Rectangle(1920, 0, 1920, 1080);
        Assert.True(FullscreenHelper.IsRectFullscreenOnMonitor(1920, 0, 3840, 1080, monitor));
        // Same 1920x1080 dimensions shifted halfway across monitors is NOT fullscreen on this monitor.
        Assert.False(FullscreenHelper.IsRectFullscreenOnMonitor(960, 0, 2880, 1080, monitor));
    }

    [Fact]
    public void SettingsManager_NormalizesLegacyDayTheme_ClampsExtremeValues_AndHandlesCaseDuplicateAssetKeys()
    {
        var json = """
        {
          "DayThemeName": "Windows Light",
          "FontSize": -50,
          "NotificationDuration": 99999,
          "BackgroundOpacity": 5.0,
          "PerAppIcons": {
            "Slack": "Bell",
            "slack": "Star"
          }
        }
        """;
        File.WriteAllText(Path.Combine(_tempDir, "settings.json"), json);

        var manager = new SettingsManager(_tempDir);
        manager.Load();

        Assert.Equal("Light", manager.Settings.DayThemeName);
        Assert.Equal(6, manager.Settings.FontSize);
        Assert.Equal(300, manager.Settings.NotificationDuration);
        Assert.Equal(1.0, manager.Settings.BackgroundOpacity);
        Assert.Single(manager.Settings.PerAppIcons);
        Assert.Equal("Star", manager.Settings.PerAppIcons["slack"]);
    }

    [Fact]
    public void ThemeManager_SanitizeFileName_GuardsWindowsReservedDeviceNamesAndLongNames()
    {
        var con = ThemeManager.SanitizeFileName("CON");
        Assert.NotEqual("CON", con, StringComparer.OrdinalIgnoreCase);

        var nulWithExt = ThemeManager.SanitizeFileName("nul.txt");
        Assert.NotEqual("nul.txt", nulWithExt, StringComparer.OrdinalIgnoreCase);

        var longName = ThemeManager.SanitizeFileName(new string('a', 200));
        Assert.True(longName.Length <= 80);
    }

    [Fact]
    public void IconService_RejectsExternalPathsOutsideManagedIconsDirectory()
    {
        var externalFile = Path.Combine(_tempDir, "outside.png");
        File.WriteAllBytes(externalFile, new byte[] { 0x89, 0x50, 0x4E, 0x47 });

        var service = new IconService();
        var settings = new AppSettings
        {
            ShowNotificationIcons = true,
            DefaultIconPreset = externalFile
        };

        var icon = service.ResolveIcon("Slack", settings);
        Assert.Null(icon);
    }

    [Fact]
    public void OverlayCardScaleHelper_ScalesProportionallyAppliesDensityAndResets()
    {
        var settings = new AppSettings();
        Assert.Equal(100, OverlayCardScaleHelper.GetScalePercentage(settings));

        Assert.True(OverlayCardScaleHelper.ApplyScaleStep(settings, +1));
        Assert.True(settings.FontSize > 14);
        Assert.True(settings.TitleFontSize >= settings.FontSize);
        Assert.True(OverlayCardScaleHelper.GetScalePercentage(settings) > 100);

        Assert.True(OverlayCardScaleHelper.ApplyDensityPreset(settings, "Compact"));
        Assert.Equal(12, settings.FontSize);
        Assert.Equal(8, settings.Padding);
        Assert.Equal("Compact", settings.DensityPreset);

        OverlayCardScaleHelper.ResetCardScale(settings);
        Assert.Equal(14, settings.FontSize);
        Assert.Equal(16, settings.TitleFontSize);
        Assert.Equal(16, settings.Padding);
        Assert.Equal(24, settings.IconSize);
        Assert.Equal("Comfortable", settings.DensityPreset);
    }

    [Fact]
    public void SettingsManager_AutoFitMonitorHeight_DefaultsTrueForLegacy480AndPreservesCustomHeight()
    {
        var legacy480Path = Path.Combine(_tempDir, "settings.json");
        File.WriteAllText(legacy480Path,
            """
            {
              "SettingsSchemaVersion": 5,
              "OverlayMaxHeight": 480
            }
            """);

        var sm = new SettingsManager(_tempDir);
        sm.Load();
        Assert.True(sm.Settings.AutoFitMonitorHeight);

        File.WriteAllText(legacy480Path,
            """
            {
              "SettingsSchemaVersion": 5,
              "OverlayMaxHeight": 720
            }
            """);

        sm.Load();
        Assert.False(sm.Settings.AutoFitMonitorHeight);
        Assert.Equal(720, sm.Settings.OverlayMaxHeight);

        sm.ResetToDefaults();
        Assert.True(sm.Settings.AutoFitMonitorHeight);
        Assert.Equal(380, sm.Settings.OverlayWidth);
    }

    [Fact]
    public void SettingsViewModel_NotificationAccessCardAndOverlayMetricsSyncCleanly()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Load();
            var queueManager = new QueueManager(settingsManager);
            var vm = new SettingsViewModel(settingsManager, queueManager);

            vm.UpdateNotificationAccessStatus(true, "WinRT", "WinRT — 2 captured");
            Assert.Equal("Success", vm.NotificationAccessStatusTone);
            Assert.Equal("Windows Notification Access: Active", vm.NotificationAccessStatusSummary);
            Assert.False(string.IsNullOrWhiteSpace(vm.NotificationAccessRuntimeText));

            vm.SuppressToastPopups = true;
            Assert.Contains("Do Not Disturb", vm.ToastSuppressionStatusText);

            vm.UpdateNotificationAccessStatus(false, "Accessibility", "Accessibility mode — 1 captured");
            Assert.Equal("Warning", vm.NotificationAccessStatusTone);
            Assert.Contains("Requires", vm.ToastSuppressionStatusText);

            // Adjusting OverlayMaxHeight switches off AutoFitMonitorHeight; MatchScreenHeight restores it
            vm.OverlayMaxHeight = 620;
            Assert.False(vm.AutoFitMonitorHeight);
            vm.MatchScreenHeightCommand.Execute(null);
            Assert.True(vm.AutoFitMonitorHeight);

            // Syncing live overlay metrics updates VM without resetting unrelated state
            var resized = settingsManager.Settings.Clone();
            resized.OverlayWidth = 460;
            resized.OverlayMaxHeight = 700;
            resized.AutoFitMonitorHeight = false;
            resized.FontSize = 18;
            vm.SyncOverlayMetricsFromSettings(resized);

            Assert.Equal(460, vm.OverlayWidth);
            Assert.Equal(700, vm.OverlayMaxHeight);
            Assert.False(vm.AutoFitMonitorHeight);
            Assert.Equal(18, vm.FontSize);
        });
    }

    [Fact]
    public void ContrastHelper_ContextMenuPaletteHelpers_GuaranteeReadableTextAndDistinctHover()
    {
        // White-on-white must be corrected to dark readable text
        var onWhite = ContrastHelper.EnsureReadableForeground("#FFFFFF", "#FFFFFF");
        Assert.True(ContrastHelper.GetContrastRatio(onWhite, "#FFFFFF") >= 4.5);

        // Dark-on-dark must be corrected to light readable text
        var onDark = ContrastHelper.EnsureReadableForeground("#222222", "#1C1C1C");
        Assert.True(ContrastHelper.GetContrastRatio(onDark, "#1C1C1C") >= 4.5);

        // Valid high-contrast preferred color is preserved
        Assert.Equal("#E6E6E6", ContrastHelper.EnsureReadableForeground("#E6E6E6", "#202020"));

        // Hover color lightens dark surfaces and darkens light surfaces
        var darkHover = ContrastHelper.ComputeHoverHex("#202020");
        var lightHover = ContrastHelper.ComputeHoverHex("#F5F5F5");
        Assert.NotEqual("#202020", darkHover);
        Assert.NotEqual("#F5F5F5", lightHover);
        Assert.Equal("#383838", darkHover);
        Assert.Equal("#E1E1E1", lightHover);
    }

    [Fact]
    public void OverlayFitCalculator_EstimatesCapacityAndMeasuresWholeCardsWithoutClipping()
    {
        var settings = new AppSettings();
        var estimatedCardHeight = OverlayFitCalculator.EstimateCardHeight(settings);
        Assert.True(estimatedCardHeight >= 80);
        Assert.True(OverlayFitCalculator.EstimateCardCapacity(estimatedCardHeight * 3.1, settings) >= 3);

        // Variable heights: [120, 200, 140, 150] = 610 total; budget = 360 -> only newest 2 fit (120+200=320 <= 360, +140=460 > 360)
        var heights = new double[] { 120, 200, 140, 150 };
        var rollFit = OverlayFitCalculator.CalculateFittingCount(heights, availableHeight: 360, newestOnTop: true, reserveOverflowBadgeOnTrim: false);
        Assert.Equal(2, rollFit);

        // CountOverflow reserves 44px for the +N badge -> effective budget 316 -> from oldest end [150, 140]=290 <= 316, +200=490 -> 2 fit
        var overflowFit = OverlayFitCalculator.CalculateFittingCount(heights, availableHeight: 360, newestOnTop: true, reserveOverflowBadgeOnTrim: true);
        Assert.Equal(2, overflowFit);

        // Single oversized card always keeps at least 1 card
        Assert.Equal(1, OverlayFitCalculator.CalculateFittingCount(new double[] { 500, 120 }, availableHeight: 250, newestOnTop: true, reserveOverflowBadgeOnTrim: false));

        // When all cards fit, returns full count without trimming
        Assert.Equal(3, OverlayFitCalculator.CalculateFittingCount(new double[] { 100, 100, 100 }, availableHeight: 350, newestOnTop: true, reserveOverflowBadgeOnTrim: true));
    }

    [Fact]
    public void QueueManager_EnforceMeasuredFitLimit_SupportsRollingFeedAndOverflowCounting()
    {
        var settingsManager = new SettingsManager(_tempDir);
        settingsManager.Load();
        settingsManager.Settings.NewestOnTop = true;
        settingsManager.Settings.PersistentNotifications = true;
        settingsManager.Settings.MaxVisibleNotifications = 10;

        var queue = new QueueManager(settingsManager);
        queue.AddNotification("App", "T1", "Body 1");
        queue.AddNotification("App", "T2", "Body 2");
        queue.AddNotification("App", "T3", "Body 3");
        queue.AddNotification("App", "T4", "Body 4");

        // RollOldest keeps newest 2 (T4, T3) and does not increment OverflowCount
        var rolled = queue.EnforceMeasuredFitLimit(2, rollOldest: true);
        Assert.Equal(2, rolled);
        Assert.Equal(2, queue.VisibleNotifications.Count);
        Assert.Equal("T4", queue.VisibleNotifications[0].Title);
        Assert.Equal("T3", queue.VisibleNotifications[1].Title);
        Assert.Equal(0, queue.OverflowCount);

        // Add one more and trim using CountOverflow -> keeps existing T4, T3 and counts T5 as overflow
        queue.AddNotification("App", "T5", "Body 5");
        var overflowed = queue.EnforceMeasuredFitLimit(2, rollOldest: false);
        Assert.Equal(1, overflowed);
        Assert.Equal(2, queue.VisibleNotifications.Count);
        Assert.Equal("T4", queue.VisibleNotifications[0].Title);
        Assert.Equal("T3", queue.VisibleNotifications[1].Title);
        Assert.Equal(1, queue.OverflowCount);
    }

    [Fact]
    public void OverlayHeightAndAutoFitSettings_RoundTripThroughViewModelProfilesAndExport()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Load();
            var queueManager = new QueueManager(settingsManager);
            var profileManager = new ProfileManager(Path.Combine(_tempDir, "profiles"));
            var vm = new SettingsViewModel(settingsManager, queueManager, profileManager);

            vm.OverlayHeightMode = OverlayHeightModeHelper.Fixed;
            vm.AutoFitNotificationCount = false;
            vm.FitOverflowMode = OverlayHeightModeHelper.CountOverflow;
            Assert.True(vm.IsFixedOverlayHeightMode);
            Assert.Equal("Overlay Height", vm.OverlayHeightSliderLabel);

            vm.NewProfileName = "FixedBox";
            vm.SaveProfileCommand.Execute(null);

            var loadedProfile = profileManager.LoadProfile("FixedBox");
            Assert.NotNull(loadedProfile);
            Assert.Equal(OverlayHeightModeHelper.Fixed, loadedProfile!.OverlayHeightMode);
            Assert.False(loadedProfile.AutoFitNotificationCount);
            Assert.Equal(OverlayHeightModeHelper.CountOverflow, loadedProfile.FitOverflowMode);

            var exportPath = Path.Combine(_tempDir, "export.json");
            ThemeManager.ExportSettings(loadedProfile, exportPath);
            var imported = ThemeManager.ImportSettings(exportPath);
            Assert.NotNull(imported);
            Assert.Equal(OverlayHeightModeHelper.Fixed, imported!.OverlayHeightMode);
            Assert.False(imported.AutoFitNotificationCount);
            Assert.Equal(OverlayHeightModeHelper.CountOverflow, imported.FitOverflowMode);
        });
    }

    [Fact]
    public void OverlayWindow_FixedSizeMode_EmptySpaceIsNativeAlphaZero_WhileCardsIdleAndResizeThumbsStayInteractive()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Load();
            settingsManager.Settings.OverlayHeightMode = OverlayHeightModeHelper.Fixed;
            settingsManager.Settings.AutoFitMonitorHeight = false;
            settingsManager.Settings.OverlayWidth = 380;
            settingsManager.Settings.OverlayMaxHeight = 600;
            settingsManager.Settings.AllowManualResize = true;
            settingsManager.Settings.ClickThrough = false;
            settingsManager.Settings.ChromaKeyEnabled = false;
            settingsManager.Settings.AnimationsEnabled = false;
            settingsManager.Settings.PersistentNotifications = true;
            settingsManager.Settings.OverlayLeft = 40;
            settingsManager.Settings.OverlayTop = 40;

            var queue = new QueueManager(settingsManager);
            queue.AddNotification("Slack", "Drag test", "Dragging this card must move the overlay.");
            var expectedItem = queue.VisibleNotifications[0];

            var vm = new OverlayViewModel(queue, settingsManager);
            var window = new OverlayWindow(vm, settingsManager)
            {
                ShowActivated = false
            };

            try
            {
                window.Show();
                window.UpdateLayout();

                // 1. Content Grid and ScrollViewer must have null Background (alpha = 0) so Windows natively passes clicks through empty space.
                var contentGrid = Assert.IsType<Grid>(window.FindName("OverlayContentGrid"));
                var scrollViewer = Assert.IsType<ScrollViewer>(window.FindName("NotificationScrollViewer"));
                Assert.Null(contentGrid.Background);
                Assert.Null(scrollViewer.Background);

                // Helper to sample the actual rendered alpha byte at a DIP point inside the layered window.
                byte SampleRenderedAlpha(Point dipPoint)
                {
                    var width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth));
                    var height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight));
                    var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    rtb.Render(window);
                    var px = Math.Clamp((int)Math.Round(dipPoint.X), 0, width - 1);
                    var py = Math.Clamp((int)Math.Round(dipPoint.Y), 0, height - 1);
                    var pixel = new byte[4];
                    rtb.CopyPixels(new Int32Rect(px, py, 1, 1), pixel, 4, 0);
                    return pixel[3];
                }

                // 2. Empty interior space well below the single notification card must render alpha == 0 (true OS click-through)
                // and must not register as a rendered overlay element for hover tracking.
                var emptyPoint = new Point(window.ActualWidth / 2.0, window.ActualHeight - 80);
                Assert.Equal(0, SampleRenderedAlpha(emptyPoint));
                Assert.False(window.IsHitOnRenderedOverlayElement(emptyPoint));

                // 3. Center of the visible notification card must render non-zero alpha, resolve to the NotificationItem,
                // and return HTCAPTION (2) so dragging moves the overlay, left-click dismisses, and right-click opens the menu.
                var cardCenter = new Point(window.ActualWidth / 2.0, 56);
                Assert.True(SampleRenderedAlpha(cardCenter) > 0);
                Assert.True(window.IsHitOnRenderedOverlayElement(cardCenter));
                var hitItem = window.FindNotificationAtPoint(cardCenter);
                Assert.Same(expectedItem, hitItem);
                Assert.Equal(2, window.ResolveNonClientHitTestForPoint(cardCenter)); // HTCAPTION

                // 4. Perimeter resize thumb (bottom center 5px rim) must render alpha >= 1 and return HTCLIENT (1).
                var thumbsLayer = Assert.IsType<Grid>(window.FindName("ResizeThumbsLayer"));
                Assert.Equal(1.0, thumbsLayer.Opacity, 3);
                Assert.Equal(Visibility.Visible, thumbsLayer.Visibility);
                var bottomThumbPoint = new Point(window.ActualWidth / 2.0, window.ActualHeight - 2);
                Assert.True(SampleRenderedAlpha(bottomThumbPoint) >= 1);
                Assert.True(window.IsHitOnRenderedOverlayElement(bottomThumbPoint));
                Assert.Equal(1, window.ResolveNonClientHitTestForPoint(bottomThumbPoint)); // HTCLIENT

                // 5. Visual chrome layer must stay non-interactive so it never steals clicks or blocks empty space.
                var visualsLayer = Assert.IsType<Grid>(window.FindName("ResizeChromeLayer"));
                Assert.False(visualsLayer.IsHitTestVisible);

                // 6. Clearing all notifications shows the centered IdlePlaceholderCard (alpha > 0, HTCAPTION)
                // while leaving empty space above/below at rendered alpha == 0 (native OS click-through).
                queue.ClearAll();
                window.UpdateLayout();
                var topEmptyPoint = new Point(window.ActualWidth / 2.0, 60);
                Assert.Equal(0, SampleRenderedAlpha(topEmptyPoint));
                Assert.False(window.IsHitOnRenderedOverlayElement(topEmptyPoint));
                var centerIdlePoint = new Point(window.ActualWidth / 2.0, window.ActualHeight / 2.0);
                Assert.True(SampleRenderedAlpha(centerIdlePoint) > 0);
                Assert.True(window.IsHitOnRenderedOverlayElement(centerIdlePoint));
                Assert.Equal(2, window.ResolveNonClientHitTestForPoint(centerIdlePoint)); // HTCAPTION

                // 7. Enabling ClickThrough hides resize thumbs and returns HTTRANSPARENT (-1).
                var updated = settingsManager.Settings.Clone();
                updated.ClickThrough = true;
                settingsManager.Apply(updated);
                window.UpdateLayout();
                Assert.Equal(Visibility.Collapsed, thumbsLayer.Visibility);
                Assert.Equal(-1, window.ResolveNonClientHitTestForPoint(centerIdlePoint)); // HTTRANSPARENT

                // 8. Enabling ChromaKey restores an opaque background brush on the content grid.
                var chroma = settingsManager.Settings.Clone();
                chroma.ClickThrough = false;
                chroma.ChromaKeyEnabled = true;
                chroma.ChromaKeyColor = "#00FF00";
                settingsManager.Apply(chroma);
                window.UpdateLayout();
                Assert.IsType<SolidColorBrush>(contentGrid.Background);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void DpiCoordinateHelper_MultiMonitorCrossSeamMixedDpiAndNegativeCoordinates_AlignAndSnapCleanly()
    {
        // Simulated mixed-DPI 2-monitor layout:
        // Primary 4K @ 150% (visualScale = 1.5): physical (0, 0, 3840, 2100)
        // Secondary 1080p @ 100% on the right:   physical (3840, 0, 1920, 1040)
        const double visualScale = 1.5;
        var primaryPhys = new System.Drawing.Rectangle(0, 0, 3840, 2100);
        var secondaryRightPhys = new System.Drawing.Rectangle(3840, 0, 1920, 1040);

        // 1. Both monitors converted with the window's visualScale share the exact seam with zero gap/overlap.
        var primaryDip = DpiCoordinateHelper.ScaleRectToDips(primaryPhys, visualScale, visualScale);
        var secondaryDip = DpiCoordinateHelper.ScaleRectToDips(secondaryRightPhys, visualScale, visualScale);
        Assert.Equal(primaryDip.Right, secondaryDip.Left, 3);
        Assert.Equal(5760, secondaryDip.Right * visualScale, 3);

        // 2. Dragging across the seam onto Monitor 2 detaches cleanly once past snapDistance (16 DIP = 24 phys px).
        var winW = 570; // 380 DIP * 1.5
        var winH = 900; // 600 DIP * 1.5
        var pastSeam = new System.Drawing.Rectangle(3840 + 40, 120, winW, winH);
        var detached = DpiCoordinateHelper.SnapPhysicalWindowRectToWorkArea(
            pastSeam, secondaryRightPhys, visualScale, visualScale, snapDistanceDip: 16);
        Assert.Equal(pastSeam.Left, detached.Left);
        Assert.Equal(pastSeam.Top, detached.Top);

        // 3. Approaching Monitor 2's right edge snaps cleanly to (5760 + 8*1.5) - winW = 5202 physical px.
        var nearRightEdge = new System.Drawing.Rectangle(5760 - winW + 2, 120, winW, winH);
        var snappedRight = DpiCoordinateHelper.SnapPhysicalWindowRectToWorkArea(
            nearRightEdge, secondaryRightPhys, visualScale, visualScale, snapDistanceDip: 16);
        Assert.Equal(5760 + 12 - winW, snappedRight.Left);
        Assert.Equal(winW, snappedRight.Width);
        Assert.Equal(winH, snappedRight.Height);

        // 4. Negative-coordinate secondary monitor placed to the LEFT of Primary (-1920..0) at 100% scale.
        var secondaryLeftPhys = new System.Drawing.Rectangle(-1920, 0, 1920, 1040);
        var nearNegLeftEdge = new System.Drawing.Rectangle(-1915, 100, 380, 500);
        var snappedNegLeft = DpiCoordinateHelper.SnapPhysicalWindowRectToWorkArea(
            nearNegLeftEdge, secondaryLeftPhys, visualScaleX: 1.0, visualScaleY: 1.0, snapDistanceDip: 16);
        Assert.Equal(-1928, snappedNegLeft.Left); // workArea.Left (-1920) - 8
        Assert.Equal(100, snappedNegLeft.Top);

        // Moving inside the negative-coordinate monitor stays completely free (no clamping to >= 0).
        var midNegMonitor = new System.Drawing.Rectangle(-1200, 200, 380, 500);
        var freeNeg = DpiCoordinateHelper.SnapPhysicalWindowRectToWorkArea(
            midNegMonitor, secondaryLeftPhys, visualScaleX: 1.0, visualScaleY: 1.0, snapDistanceDip: 16);
        Assert.Equal(-1200, freeNeg.Left);
        Assert.Equal(200, freeNeg.Top);
    }

    [Fact]
    public void SettingsViewModel_ExternalTogglesAndScheduleThemesAndPerAppCustomWavs_StaySynchronized()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Load();
            var customWav = Path.Combine(_tempDir, "alert.wav");
            settingsManager.Settings.PerAppSounds["Slack"] = customWav;
            settingsManager.Settings.ClickThrough = false;
            settingsManager.Settings.AlwaysOnTop = true;
            settingsManager.Settings.MaxVisibleNotifications = 10;

            var queue = new QueueManager(settingsManager);
            queue.AddNotification("Slack", "Ping", "Check sound list");
            var vm = new SettingsViewModel(settingsManager, queue);

            // Day/Night Theme Schedule list must exclude "System" and "Custom" modes.
            Assert.DoesNotContain("System", vm.AvailableScheduleThemes, StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain("Custom", vm.AvailableScheduleThemes, StringComparer.OrdinalIgnoreCase);
            Assert.Contains("Light", vm.AvailableScheduleThemes, StringComparer.OrdinalIgnoreCase);

            // Custom per-app WAV must appear in PerAppSoundOptions so per-app ComboBoxes never render blank.
            Assert.Contains(vm.PerAppSoundOptions, opt => string.Equals(opt.WavPath, customWav, StringComparison.OrdinalIgnoreCase));

            // Simulate external Tray/Overlay changes (ClickThrough, AlwaysOnTop, MaxVisibleNotifications)
            var external = settingsManager.Settings.Clone();
            external.ClickThrough = true;
            external.AlwaysOnTop = false;
            external.MaxVisibleNotifications = 25;
            settingsManager.Apply(external);
            vm.SyncOverlayMetricsFromSettings(settingsManager.Settings);

            Assert.True(vm.ClickThrough);
            Assert.False(vm.AlwaysOnTop);
            Assert.Equal(25, vm.MaxVisibleNotifications);

            // Preview notification must NOT overwrite synced external changes or pollute Undo stack when no edit is pending.
            Assert.False(vm.CanUndo);
            vm.PreviewNotificationCommand.Execute(null);
            Assert.True(settingsManager.Settings.ClickThrough);
            Assert.False(settingsManager.Settings.AlwaysOnTop);
            Assert.Equal(25, settingsManager.Settings.MaxVisibleNotifications);
            Assert.False(vm.CanUndo);
        });
    }

    [Fact]
    public void OverlayViewModel_ObsFixedWindowMode_HidesResizeHandlesAndPreservesNormalOverlayWidth()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Load();
            settingsManager.Settings.OverlayWidth = 380;
            settingsManager.Settings.ObsFixedWindowMode = true;
            settingsManager.Settings.ObsFixedWidth = 520;
            settingsManager.Settings.ObsFixedHeight = 640;
            settingsManager.Settings.OverlayMaxHeight = 300;
            settingsManager.Settings.AutoFitMonitorHeight = false;
            settingsManager.Settings.AllowManualResize = true;
            settingsManager.Settings.ClickThrough = false;
            settingsManager.Settings.AnimationsEnabled = false;
            settingsManager.Settings.OverlayLeft = 40;
            settingsManager.Settings.OverlayTop = 40;

            var queue = new QueueManager(settingsManager);
            var vm = new OverlayViewModel(queue, settingsManager);
            Assert.False(vm.ShowResizeHandles);
            Assert.Equal(Visibility.Collapsed, vm.ResizeHandlesVisibility);
            Assert.False(vm.IsFixedHeightMode);

            var window = new OverlayWindow(vm, settingsManager) { ShowActivated = false };
            try
            {
                window.Show();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                    () => { },
                    System.Windows.Threading.DispatcherPriority.Loaded);
                window.UpdateLayout();

                // OBS Fixed mode must keep its exact 520x640 size (not crushed to OverlayMaxHeight=300)
                // and must NOT overwrite the user's normal OverlayWidth=380.
                Assert.Equal(520, window.Width, 1);
                Assert.Equal(640, window.Height, 1);
                Assert.Equal(640, window.MaxHeight, 1);
                Assert.Equal(380, settingsManager.Settings.OverlayWidth, 1);

                // Disabling OBS Fixed mode must restore the user's normal 380px width cleanly.
                var off = settingsManager.Settings.Clone();
                off.ObsFixedWindowMode = false;
                settingsManager.Apply(off);
                window.UpdateLayout();
                Assert.Equal(380, window.Width, 1);
                Assert.True(vm.ShowResizeHandles);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
