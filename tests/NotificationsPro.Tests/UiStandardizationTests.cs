using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NotificationsPro.Converters;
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

            // Normal Auto-Fit idle card has zero trailing CardGap
            vm.CardGap = 12;
            Assert.Equal(new Thickness(0), vm.IdleCardMargin);

            // Empty Auto-Fit Resize Mode reserves bottom clearance so ResizeModeBar never overlaps the waiting card
            vm.OverlayHeightMode = OverlayHeightModeHelper.Auto;
            vm.AllowManualResize = true;
            vm.ClickThrough = false;
            vm.IsResizeModeActive = true;
            Assert.Equal(VerticalAlignment.Top, vm.IdleCardVerticalAlignment);
            Assert.Equal(new Thickness(0, 0, 0, 56), vm.IdleCardMargin);

            // Entering Fixed Size + Resize Mode centers the idle card with zero margin
            vm.OverlayHeightMode = OverlayHeightModeHelper.Fixed;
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

    [Fact]
    public void NotificationStackedFieldMarginConverter_All16VisibilityCombinations_NeverDoublesOrTrailsGap()
    {
        var converter = new NotificationStackedFieldMarginConverter();
        var zero = new Thickness(0);
        var gap = new Thickness(0, 4, 0, 0);

        for (var mask = 0; mask < 16; mask++)
        {
            var showApp = (mask & 1) != 0;
            var showTitle = (mask & 2) != 0;
            var showBody = (mask & 4) != 0;
            var showTimestamp = (mask & 8) != 0;

            var app = "Slack";
            var title = "Deployment ready";
            var body = "Build #42 succeeded";

            var titleMargin = Assert.IsType<Thickness>(converter.Convert(
                new object[] { showApp, app }, typeof(Thickness), null!, CultureInfo.InvariantCulture));
            var bodyMargin = Assert.IsType<Thickness>(converter.Convert(
                new object[] { showApp, app, showTitle, title }, typeof(Thickness), null!, CultureInfo.InvariantCulture));
            var tsMargin = Assert.IsType<Thickness>(converter.Convert(
                new object[] { showApp, app, showTitle, title, showBody, body }, typeof(Thickness), null!, CultureInfo.InvariantCulture));

            // Title only adds a top gap when App is visible and non-empty
            Assert.Equal(showApp ? gap : zero, titleMargin);
            // Body only adds a top gap when App or Title is visible and non-empty
            Assert.Equal((showApp || showTitle) ? gap : zero, bodyMargin);
            // Timestamp only adds a top gap when any earlier field is visible and non-empty
            Assert.Equal((showApp || showTitle || showBody) ? gap : zero, tsMargin);

            // Never adds bottom margin that could double up or trail at the bottom of a card
            Assert.Equal(0, titleMargin.Bottom);
            Assert.Equal(0, bodyMargin.Bottom);
            Assert.Equal(0, tsMargin.Bottom);

            // Unused variable check to confirm all 4 fields participate cleanly
            if (showTimestamp && !showApp && !showTitle && !showBody)
                Assert.Equal(zero, tsMargin);
        }

        // Whitespace-only earlier fields do not count as visible content
        var marginWithBlankApp = Assert.IsType<Thickness>(converter.Convert(
            new object[] { true, "   " }, typeof(Thickness), null!, CultureInfo.InvariantCulture));
        Assert.Equal(zero, marginWithBlankApp);
    }

    [Fact]
    public void OverlayViewModel_AlignmentAndConcentricRadiusProperties_ComputeCorrectly()
    {
        StaThreadTestHelper.Run(() =>
        {
            var settingsManager = new SettingsManager(_tempDir);
            var queueManager = new QueueManager(settingsManager);
            var vm = new OverlayViewModel(queueManager, settingsManager);

            // Concentric inner corner radius subtracts BorderThickness only when ShowBorder is active
            vm.CornerRadius = 12;
            vm.BorderThickness = 2;
            vm.ShowBorder = false;
            Assert.Equal(12, vm.InnerCornerRadius);

            vm.ShowBorder = true;
            Assert.Equal(10, vm.InnerCornerRadius);

            vm.BorderThickness = 20;
            Assert.Equal(0, vm.InnerCornerRadius);

            // NegativeCardGapMargin compensates for CardGap inside grouped containers
            vm.CardGap = 10;
            Assert.Equal(new Thickness(0, 0, 0, -10), vm.NegativeCardGapMargin);

            // GroupHeaderCountFontSize scales with AppNameFontSize rather than Body FontSize
            vm.AppNameFontSize = 18;
            vm.FontSize = 11;
            Assert.Equal(16, vm.GroupHeaderCountFontSize);
            vm.AppNameFontSize = 10;
            Assert.Equal(10, vm.GroupHeaderCountFontSize);

            // OverflowHorizontalAlignment follows TextAlignment
            vm.TextAlignment = "Left";
            Assert.Equal(System.Windows.HorizontalAlignment.Left, vm.OverflowHorizontalAlignment);
            vm.TextAlignment = "Center";
            Assert.Equal(System.Windows.HorizontalAlignment.Center, vm.OverflowHorizontalAlignment);
            vm.TextAlignment = "Right";
            Assert.Equal(System.Windows.HorizontalAlignment.Right, vm.OverflowHorizontalAlignment);

            // Single-line compact mode icon centering predicate
            vm.SingleLineMode = false;
            vm.SingleLineWrapText = false;
            Assert.False(vm.IsSingleLineCompactMode);
            vm.SingleLineMode = true;
            Assert.True(vm.IsSingleLineCompactMode);
            vm.SingleLineWrapText = true;
            Assert.False(vm.IsSingleLineCompactMode);

            // BannerLineHeight stays strictly positive even if all fields are toggled off
            vm.ShowAppName = false;
            vm.ShowNotificationTitle = false;
            vm.ShowNotificationBody = false;
            vm.ShowTimestamp = false;
            Assert.True(vm.BannerLineHeight >= 1);
        });
    }

    [Fact]
    public void Converters_ColorOpacityAndOptionalTimestampFlag_WorkCorrectly()
    {
        var colorConverter = new ColorToBrushConverter();
        var brush = Assert.IsType<SolidColorBrush>(
            colorConverter.Convert("#FFFFFF", typeof(System.Windows.Media.Brush), "0.7", CultureInfo.InvariantCulture));
        Assert.Equal((byte)Math.Round(0.7 * 255.0), brush.Color.A);

        var tsConverter = new TimestampTextConverter();
        var visibleText = Assert.IsType<string>(tsConverter.Convert(
            new object[] { "2m ago", DateTime.Now, "Relative", true },
            typeof(string), null!, CultureInfo.InvariantCulture));
        Assert.Equal("2m ago", visibleText);

        var hiddenText = Assert.IsType<string>(tsConverter.Convert(
            new object[] { "2m ago", DateTime.Now, "Relative", false },
            typeof(string), null!, CultureInfo.InvariantCulture));
        Assert.Equal(string.Empty, hiddenText);
    }

    [Fact]
    public void WindowChromeHelper_UpdateCardRoundedClip_AppliesAsymmetricLeftAccentClip()
    {
        StaThreadTestHelper.Run(() =>
        {
            var content = new Grid { Width = 300, Height = 80 };
            var accentBorder = new Border
            {
                Width = 300,
                Height = 80,
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(3, 0, 0, 0),
                Child = content
            };

            accentBorder.Measure(new System.Windows.Size(300, 80));
            accentBorder.Arrange(new Rect(0, 0, 300, 80));
            accentBorder.UpdateLayout();

            WindowChromeHelper.UpdateCardRoundedClip(content, accentBorder);
            Assert.IsType<PathGeometry>(content.Clip);

            // Uniform border takes the fast RectangleGeometry path
            accentBorder.BorderThickness = new Thickness(0);
            accentBorder.UpdateLayout();
            WindowChromeHelper.UpdateCardRoundedClip(content, accentBorder);
            Assert.IsType<RectangleGeometry>(content.Clip);

            // Zero corner radius clears the clip cleanly
            accentBorder.CornerRadius = new CornerRadius(0);
            WindowChromeHelper.UpdateCardRoundedClip(content, accentBorder);
            Assert.Null(content.Clip);
        });
    }

    [Fact]
    public void ThemeTemplates_SettingsTextBoxAndComboBox_AlignTextAt12PxAndFitNarrowNumericInput()
    {
        StaThreadTestHelper.Run(() =>
        {
            var theme = LoadThemeDictionary();
            var host = new Grid { Width = 260, Height = 200 };
            host.Resources.MergedDictionaries.Add(theme);

            var textBox = new System.Windows.Controls.TextBox
            {
                Style = (Style)theme["SettingsTextBox"],
                Width = 240,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            TextBoxPlaceholderHelper.SetPlaceholder(textBox, "Filter apps...");

            var narrowNumeric = new System.Windows.Controls.TextBox
            {
                Style = (Style)theme["SettingsValueTextBox"],
                Width = 78,
                Text = "3840",
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 50, 0, 0)
            };

            var comboBox = new System.Windows.Controls.ComboBox
            {
                Style = (Style)theme["SettingsComboBox"],
                Width = 240,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 100, 0, 0)
            };
            comboBox.Items.Add("Relative");
            comboBox.SelectedIndex = 0;

            host.Children.Add(textBox);
            host.Children.Add(narrowNumeric);
            host.Children.Add(comboBox);

            host.Measure(new System.Windows.Size(260, 200));
            host.Arrange(new Rect(0, 0, 260, 200));
            host.UpdateLayout();

            var placeholder = Assert.IsType<TextBlock>(textBox.Template.FindName("PlaceholderText", textBox));
            var contentHost = Assert.IsType<ScrollViewer>(textBox.Template.FindName("PART_ContentHost", textBox));
            var comboContent = Assert.IsType<ContentPresenter>(comboBox.Template.FindName("ContentSite", comboBox));

            var placeholderX = placeholder.TransformToAncestor(textBox).Transform(new System.Windows.Point(0, 0)).X + placeholder.Padding.Left;
            var contentHostX = contentHost.TransformToAncestor(textBox).Transform(new System.Windows.Point(0, 0)).X + textBox.Padding.Left + 2; // +2px WPF TextBoxView caret inset
            var comboContentX = comboContent.TransformToAncestor(comboBox).Transform(new System.Windows.Point(0, 0)).X;

            Assert.InRange(placeholderX, 11.5, 12.5);
            Assert.InRange(contentHostX, 11.5, 12.5);
            Assert.InRange(comboContentX, 11.5, 12.5);
            Assert.True(Math.Abs(placeholderX - contentHostX) <= 0.5, $"Placeholder ({placeholderX}) should match caret start ({contentHostX})");
            Assert.True(Math.Abs(contentHostX - comboContentX) <= 0.5, $"TextBox ({contentHostX}) should align with ComboBox ({comboContentX})");

            // Narrow 78px numeric input must comfortably fit 4-digit numbers like "3840" without clipping
            var narrowHost = Assert.IsType<ScrollViewer>(narrowNumeric.Template.FindName("PART_ContentHost", narrowNumeric));
            Assert.True(narrowHost.ViewportWidth >= 50, $"Expected narrow numeric viewport >= 50px, got {narrowHost.ViewportWidth}");
            Assert.True(narrowHost.ExtentWidth <= narrowHost.ViewportWidth + 0.5,
                $"4-digit input '3840' clipped: ExtentWidth={narrowHost.ExtentWidth}, ViewportWidth={narrowHost.ViewportWidth}");
        });
    }

    [Fact]
    public void ThemeTemplates_SettingsCheckBox_WrapsLongLabelInsideNarrowWidth()
    {
        StaThreadTestHelper.Run(() =>
        {
            var theme = LoadThemeDictionary();
            var host = new Grid { Width = 150 };
            host.Resources.MergedDictionaries.Add(theme);

            var checkBox = new System.Windows.Controls.CheckBox
            {
                Style = (Style)theme["SettingsCheckBox"],
                Content = "Break through Pause & Quiet Hours"
            };
            host.Children.Add(checkBox);

            host.Measure(new System.Windows.Size(150, double.PositiveInfinity));
            host.Arrange(new Rect(0, 0, 150, checkBox.DesiredSize.Height));
            host.UpdateLayout();

            Assert.True(checkBox.DesiredSize.Width <= 150.5, $"CheckBox overflowed 150px constraint: DesiredWidth={checkBox.DesiredSize.Width}");
            Assert.True(checkBox.DesiredSize.Height >= 28, $"Long CheckBox label failed to wrap onto multiple lines: DesiredHeight={checkBox.DesiredSize.Height}");
        });
    }

    private static ResourceDictionary LoadThemeDictionary()
    {
        var uri = new Uri("/NotificationsPro;component/Resources/Theme.xaml", UriKind.Relative);
        return (ResourceDictionary)System.Windows.Application.LoadComponent(uri);
    }
}
