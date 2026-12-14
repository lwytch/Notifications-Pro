using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using NotificationsPro.Converters;
using NotificationsPro.Helpers;
using NotificationsPro.Models;
using NotificationsPro.Services;
using NotificationsPro.ViewModels;
using NotificationsPro.Views;

namespace NotificationsPro.Tests;

public class OverlayControlsRegressionTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "NotificationsProOverlayControls_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { }
    }

    [Fact]
    public void IdleAndBannerSettings_RoundTripViewModelDiskProfileAndImport()
    {
        StaThreadTestHelper.Run(() =>
        {
            var manager = new SettingsManager(_tempDir);
            manager.Load();
            var vm = new SettingsViewModel(manager, new QueueManager(manager))
            {
                ShowIdlePlaceholder = false, ShowIdleHint = false,
                IdleBackgroundColor = "#123456", IdleTextColor = "#ABCDEF",
                IdleBorderColor = "#FEDCBA", IdleBorderThickness = 3,
                IdleOpacity = 0.7, IdleFontSize = 28, IdlePadding = 25,
                IdleCornerRadius = 9, SingleLineTextGap = 22,
                SingleLineMode = true, SingleLineWrapText = true
            };
            vm.FlushPendingSaveIfNeeded();

            var reloaded = new SettingsManager(_tempDir);
            reloaded.Load();
            var profileManager = new ProfileManager(Path.Combine(_tempDir, "profiles"));
            profileManager.SaveProfile("Overlay", manager.Settings);
            var exportPath = Path.Combine(_tempDir, "export.json");
            ThemeManager.ExportSettings(manager.Settings, exportPath);

            var snapshots = new[] { reloaded.Settings, profileManager.LoadProfile("Overlay"), ThemeManager.ImportSettings(exportPath) };
            foreach (var snapshot in snapshots)
            {
                Assert.NotNull(snapshot);
                // Exercise the user-facing import/load path, not just JSON serialization.
                var load = typeof(SettingsViewModel).GetMethod("ApplyImportedSettings", BindingFlags.NonPublic | BindingFlags.Instance)!;
                load.Invoke(vm, new object[] { snapshot! });
                Assert.False(vm.ShowIdlePlaceholder);
                Assert.False(vm.ShowIdleHint);
                Assert.Equal("#123456", vm.IdleBackgroundColor);
                Assert.Equal("#ABCDEF", vm.IdleTextColor);
                Assert.Equal("#FEDCBA", vm.IdleBorderColor);
                Assert.Equal(3, vm.IdleBorderThickness);
                Assert.Equal(0.7, vm.IdleOpacity);
                Assert.Equal(28, vm.IdleFontSize);
                Assert.Equal(25, vm.IdlePadding);
                Assert.Equal(9, vm.IdleCornerRadius);
                Assert.Equal(22, vm.SingleLineTextGap);
                Assert.True(vm.SingleLineMode);
                Assert.True(vm.SingleLineWrapText);
            }

            manager.ResetToDefaults();
            Assert.True(manager.Settings.ShowIdlePlaceholder);
            Assert.True(manager.Settings.ShowIdleHint);
            Assert.Equal(8, manager.Settings.SingleLineTextGap);
        });
    }

    [Fact]
    public void LegacyAndMalformedSettings_UseSafeIdleDefaultsAndBounds()
    {
        Directory.CreateDirectory(_tempDir);
        var file = Path.Combine(_tempDir, "legacy.json");
        File.WriteAllText(file, "{}");
        var legacy = ThemeManager.ImportSettings(file)!;
        Assert.True(legacy.ShowIdlePlaceholder);
        Assert.True(legacy.ShowIdleHint);
        Assert.Equal(0.42, legacy.IdleOpacity);

        var invalid = new AppSettings
        {
            IdleOpacity = double.NaN, IdleFontSize = double.PositiveInfinity,
            IdlePadding = -1, IdleCornerRadius = 1000, IdleBorderThickness = -1,
            SingleLineTextGap = 1000, IdleBackgroundColor = "invalid", IdleTextColor = null!, IdleBorderColor = ""
        };
        SettingsManager.NormalizeLoadedSettings(invalid, hasCardBackgroundMode: true, hasNotificationAnimationStyle: true, hasAutoFitMonitorHeight: true);
        Assert.Equal(0.42, invalid.IdleOpacity);
        Assert.Equal(14, invalid.IdleFontSize);
        Assert.Equal(0, invalid.IdlePadding);
        Assert.Equal(100, invalid.IdleCornerRadius);
        Assert.Equal(0, invalid.IdleBorderThickness);
        Assert.Equal(64, invalid.SingleLineTextGap);
        Assert.Equal("#202020", invalid.IdleBackgroundColor);
        Assert.Equal("#E6E6E6", invalid.IdleTextColor);
        Assert.Equal("#3A3A3A", invalid.IdleBorderColor);
    }

    [Fact]
    public void HiddenIdlePlaceholder_ReappearsOnlyForResizeOrExplicitEnable()
    {
        StaThreadTestHelper.Run(() =>
        {
            var manager = new SettingsManager(_tempDir);
            manager.Load();
            var queue = new QueueManager(manager);
            var vm = new OverlayViewModel(queue, manager);
            try
            {
                Assert.Equal(Visibility.Visible, vm.EmptyStateVisibility);
                var hidden = manager.Settings.Clone();
                hidden.ShowIdlePlaceholder = false;
                hidden.ShowIdleHint = false;
                manager.Apply(hidden);
                Assert.Equal(Visibility.Collapsed, vm.EmptyStateVisibility);
                vm.IsResizeModeActive = true;
                Assert.Equal(Visibility.Visible, vm.EmptyStateVisibility);
                Assert.Equal(Visibility.Visible, vm.IdleHintVisibility);
                vm.IsResizeModeActive = false;
                Assert.Equal(Visibility.Collapsed, vm.EmptyStateVisibility);
                Assert.Equal(Visibility.Collapsed, vm.IdleHintVisibility);
                queue.AddNotification("Test App", "Sample title", "Sample body");
                Assert.Equal(Visibility.Collapsed, vm.EmptyStateVisibility);
                queue.ClearAll();
                Assert.Equal(Visibility.Collapsed, vm.EmptyStateVisibility);
                vm.ShowIdlePlaceholder = true;
                Assert.Equal(Visibility.Visible, vm.EmptyStateVisibility);
                vm.IsResizeModeActive = true;
                vm.ClickThrough = true;
                Assert.False(vm.IsResizeModeActive);
            }
            finally { vm.Cleanup(); queue.ClearAll(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BannerTemplate_UsesFieldTypographyAndFullBody(bool wrap)
    {
        StaThreadTestHelper.Run(() =>
        {
            var manager = new SettingsManager(_tempDir);
            manager.Load();
            manager.Settings.SingleLineMode = true;
            manager.Settings.SingleLineWrapText = wrap;
            manager.Settings.RespectTextScaling = false;
            manager.Settings.AppNameFontSize = 20;
            manager.Settings.TitleFontSize = 36;
            manager.Settings.FontSize = 12;
            manager.Settings.AnimationsEnabled = false;
            var queue = new QueueManager(manager);
            var vm = new OverlayViewModel(queue, manager);
            var window = new OverlayWindow(vm, manager);
            Window? host = null;
            try
            {
                var template = (DataTemplate)window.Resources["NotificationCardTemplate"];
                var card = (FrameworkElement)template.LoadContent();
                card.DataContext = new NotificationItem("Test App", "Sample title", new string('x', 150));
                host = new Window { DataContext = vm, Content = card, Width = 700, Height = 700, ShowActivated = false };
                host.Show();
                host.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                host.UpdateLayout();
                var block = (TextBlock)card.FindName(wrap ? "SingleLineWrappedText" : "SingleLineCompactBlock");
                var runs = block.Inlines.OfType<Run>().Where(run => !string.IsNullOrWhiteSpace(run.Text)).ToArray();
                Assert.Equal(4, runs.Length);
                Assert.Equal(20, runs[0].FontSize);
                Assert.Equal(36, runs[1].FontSize);
                Assert.Equal(12, runs[2].FontSize);
                Assert.Equal(new string('x', 150), runs[2].Text);
                Assert.Equal(vm.TimestampFontSize, runs[3].FontSize);
                Assert.DoesNotContain(block.Inlines.OfType<Run>(), run => !string.IsNullOrEmpty(run.Text) && string.IsNullOrWhiteSpace(run.Text));
                Assert.Equal(36 * vm.LineSpacing, vm.BannerLineHeight);
                Assert.Equal(vm.SingleLineMaxLines * vm.BannerLineHeight, vm.SingleLineWrappedMaxHeight);
                Assert.True(OverlayFitCalculator.EstimateCardHeight(manager.Settings) >= 36 * vm.LineSpacing);
            }
            finally { host?.Close(); window.Close(); vm.Cleanup(); }
        });
    }

    [Theory]
    [InlineData(true, "Title", false, "", false, "", false, "app", false)]
    [InlineData(true, "App", false, "", true, "Body", false, "app", true)]
    [InlineData(false, "App", true, "Title", false, "", true, "title", true)]
    [InlineData(true, " ", true, "Title", true, "Body", false, "app", false)]
    [InlineData(false, "", false, "", true, "Body", false, "body", false)]
    public void BannerGaps_OnlySeparateVisibleNonemptyFields(bool showApp, string app, bool showTitle, string title,
        bool showBody, string body, bool timestamp, string segment, bool visible)
    {
        var converter = new NotificationBannerGapConverter();
        Assert.Equal(visible ? Visibility.Visible : Visibility.Collapsed, converter.Convert(
            new object[] { showApp, app, showTitle, title, showBody, body, timestamp }, typeof(Visibility), segment, CultureInfo.InvariantCulture));
    }
}
