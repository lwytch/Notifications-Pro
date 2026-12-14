using System.IO;
using System.Windows;
using NotificationsPro.Helpers;
using NotificationsPro.Models;
using NotificationsPro.Services;
using NotificationsPro.ViewModels;

namespace NotificationsPro.Tests;

public class UiStandardizationTests : IDisposable
{
    private readonly string _tempDir;

    public UiStandardizationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"NotificationsPro_UiStd_{Guid.NewGuid():N}");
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

    [Theory]
    [InlineData("#1C1C1C", false)]
    [InlineData("#FFFFFF", false)]
    [InlineData("#E2E2EC", false)]
    [InlineData("#000000", true)]
    public void SettingsThemeService_GetSemanticStatusColors_MeetsWcagAA(string surfaceBgHex, bool isHighContrast)
    {
        var colors = SettingsThemeService.GetSemanticStatusColors(surfaceBgHex, isHighContrast);

        Assert.True(
            ContrastHelper.GetContrastRatio(colors.Success, surfaceBgHex) >= 4.5,
            $"Success {colors.Success} on {surfaceBgHex} should meet WCAG AA >= 4.5:1");
        Assert.True(
            ContrastHelper.GetContrastRatio(colors.Warning, surfaceBgHex) >= 4.5,
            $"Warning {colors.Warning} on {surfaceBgHex} should meet WCAG AA >= 4.5:1");
        Assert.True(
            ContrastHelper.GetContrastRatio(colors.Error, surfaceBgHex) >= 4.5,
            $"Error {colors.Error} on {surfaceBgHex} should meet WCAG AA >= 4.5:1");
        Assert.False(string.IsNullOrWhiteSpace(colors.SuccessMuted));
        Assert.False(string.IsNullOrWhiteSpace(colors.WarningMuted));
        Assert.False(string.IsNullOrWhiteSpace(colors.ErrorMuted));
    }

    [Fact]
    public void SettingsThemeService_ResolvePaletteColors_ReturnsExpectedPalettes()
    {
        var dark = SettingsThemeService.ResolvePaletteColors(new AppSettings { SettingsThemeMode = "Windows Dark" });
        var light = SettingsThemeService.ResolvePaletteColors(new AppSettings { SettingsThemeMode = "Windows Light" });
        var highContrast = SettingsThemeService.ResolvePaletteColors(new AppSettings { SettingsThemeMode = "High Contrast" });
        var custom = SettingsThemeService.ResolvePaletteColors(new AppSettings
        {
            SettingsThemeMode = "Custom",
            SettingsWindowBg = "#121314",
            SettingsWindowSurface = "#222324",
            SettingsWindowAccent = "#FF5500"
        });

        Assert.Equal(9, dark.Length);
        Assert.Equal(9, light.Length);
        Assert.Equal(9, highContrast.Length);
        Assert.Equal(9, custom.Length);

        Assert.Equal("#111111", dark[0]);
        Assert.Equal("#F0F0F5", light[0]);
        Assert.Equal("#000000", highContrast[0]);
        Assert.Equal("#121314", custom[0]);
        Assert.Equal("#222324", custom[1]);
        Assert.Equal("#FF5500", custom[7]);
    }

    [Theory]
    [InlineData("#111111", true)]
    [InlineData("#1C1C1C", true)]
    [InlineData("#000000", true)]
    [InlineData("#FFFFFF", false)]
    [InlineData("#F0F0F5", false)]
    [InlineData("#E2E2EC", false)]
    public void WindowChromeHelper_ShouldUseDarkTitleBar_MatchesBackgroundLuminance(string backgroundHex, bool expectedDark)
    {
        Assert.Equal(expectedDark, WindowChromeHelper.ShouldUseDarkTitleBar(backgroundHex));
    }

    [Fact]
    public void WelcomeSetupViewModel_TracksConfiguredCornerRadiusAndAccessCommandState()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            settingsManager.Settings.SettingsDisplayMode = "Window";
            settingsManager.Settings.SettingsWindowCornerRadius = 18;
            var queueManager = new QueueManager(settingsManager);

            var vm = new WelcomeSetupViewModel(settingsManager, queueManager, isRerun: false);

            // In standard Window mode, WPF border corner radius is 0 while DWM corner radius stays configured
            Assert.False(vm.IsPopupDisplayMode);
            Assert.Equal(0, vm.EffectiveCornerRadius.TopLeft);
            Assert.Equal(18, vm.ConfiguredCornerRadius);
            Assert.True(vm.CanCheckAccess);
            Assert.True(vm.CheckWindowsAccessCommand.CanExecute(null));
            Assert.Contains("Request / Check Windows Access", vm.AccessCheckStatusText);
        });
    }

    [Fact]
    public void SettingsViewModel_StandardizedPropertiesAndCommandStatesBehaveCorrectly()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            var queueManager = new QueueManager(settingsManager);
            var vm = new SettingsViewModel(settingsManager, queueManager);

            // SaveProfileCommand disables when profile name is empty
            vm.NewProfileName = string.Empty;
            Assert.False(vm.CanSaveProfile);
            Assert.False(vm.SaveProfileCommand.CanExecute(null));

            vm.NewProfileName = "Work Desk";
            Assert.True(vm.CanSaveProfile);
            Assert.True(vm.SaveProfileCommand.CanExecute(null));

            // IsDurationConfigurable mirrors !PersistentNotifications
            vm.PersistentNotifications = false;
            Assert.True(vm.IsDurationConfigurable);
            vm.PersistentNotifications = true;
            Assert.False(vm.IsDurationConfigurable);

            // Popup vs Window chrome properties
            vm.SettingsWindowCornerRadius = 16;
            vm.SettingsDisplayMode = "Popup";
            Assert.Equal(16, vm.EffectiveSettingsCornerRadius.TopLeft);
            Assert.Equal(1, vm.SettingsRootBorderThickness.Left);

            vm.SettingsDisplayMode = "Window";
            Assert.Equal(0, vm.EffectiveSettingsCornerRadius.TopLeft);
            Assert.Equal(0, vm.SettingsRootBorderThickness.Left);

            // Per-app empty state messaging and HasBackgroundImage
            Assert.Equal(Visibility.Visible, vm.PerAppEmptyVisibility);
            Assert.Contains("No apps seen yet", vm.PerAppEmptyMessage);

            queueManager.AddNotification("Slack", "Hello", "Test");
            vm.RefreshPerAppConfig();
            Assert.Equal(Visibility.Collapsed, vm.PerAppEmptyVisibility);

            vm.AppOverridesFilterText = "nonexistent-app-xyz";
            Assert.Equal(Visibility.Visible, vm.PerAppEmptyVisibility);
            Assert.Contains("No apps match", vm.PerAppEmptyMessage);

            var entry = new PerAppConfigEntry("Slack", "", "", "", true);
            Assert.False(entry.HasBackgroundImage);
            entry.BackgroundImagePath = "backgrounds/test.png";
            Assert.True(entry.HasBackgroundImage);
        });
    }

    [Fact]
    public void OverlayViewModel_IdleCardMarginAndHintFontSizeScaleCorrectly()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            var queueManager = new QueueManager(settingsManager);
            var vm = new OverlayViewModel(queueManager, settingsManager);

            vm.CardGap = 12;
            Assert.Equal(vm.CardMargin, vm.IdleCardMargin);

            // Entering Fixed Size + Resize Mode centers the idle card with zero margin
            vm.OverlayHeightMode = OverlayHeightModeHelper.Fixed;
            vm.AllowManualResize = true;
            vm.ClickThrough = false;
            vm.IsResizeModeActive = true;
            Assert.Equal(VerticalAlignment.Center, vm.IdleCardVerticalAlignment);
            Assert.Equal(new Thickness(0), vm.IdleCardMargin);

            // Hint font size scales proportionally and clamps within [10, 18]
            vm.IdleFontSize = 14;
            Assert.Equal(11, vm.IdleHintFontSize);
            vm.IdleFontSize = 10;
            Assert.Equal(10, vm.IdleHintFontSize);
            vm.IdleFontSize = 28;
            Assert.Equal(18, vm.IdleHintFontSize);
        });
    }
}
