using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NotificationsPro.Helpers;
using NotificationsPro.Models;
using NotificationsPro.Services;
using NotificationsPro.ViewModels;
using NotificationsPro.Views;

namespace NotificationsPro.Tests;

public class ExitAnimationRegressionTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "NotificationsProExitAnimation_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { }
    }

    private OverlayViewModel CreateViewModel()
    {
        var manager = new SettingsManager(_tempDir);
        manager.Load();
        manager.Settings.RespectReduceMotion = false;
        manager.Settings.AnimationDurationMs = 800;
        return new OverlayViewModel(new QueueManager(manager), manager);
    }

    [Theory]
    [InlineData("Left", -1, 0)]
    [InlineData("Right", 1, 0)]
    [InlineData("Top", 0, -1)]
    [InlineData("Bottom", 0, 1)]
    public void DirectionalExit_UsesConfiguredSideDurationAndEasing(string direction, int xSign, int ySign)
    {
        StaThreadTestHelper.Run(() =>
        {
            var vm = CreateViewModel();
            try
            {
                vm.SlideInDirection = direction;
                vm.AnimationEasing = AnimationEasingHelper.Elastic;
                var card = new Border();
                var animation = Assert.IsType<Storyboard>(OverlayWindow.PlayExitAnimation(card, vm));
                var motions = animation.Children.OfType<DoubleAnimation>().Where(a => Storyboard.GetTarget(a) is TranslateTransform).ToArray();
                Assert.Equal(2, motions.Length);
                Assert.Equal(xSign, Math.Sign(motions[0].To!.Value));
                Assert.Equal(ySign, Math.Sign(motions[1].To!.Value));
                Assert.All(animation.Children, a => Assert.Equal(TimeSpan.FromMilliseconds(800), a.Duration.TimeSpan));
                Assert.All(motions, a => Assert.Equal(EasingMode.EaseIn, Assert.IsType<ElasticEase>(a.EasingFunction).EasingMode));
                var fade = animation.Children.OfType<DoubleAnimation>().Single(a => Storyboard.GetTarget(a) == card);
                Assert.IsType<CubicEase>(fade.EasingFunction);
            }
            finally { vm.Cleanup(); }
        });
    }

    [Theory]
    [InlineData(NotificationAnimationStyleHelper.Slide, false, true, false)]
    [InlineData(NotificationAnimationStyleHelper.SlideFade, true, true, false)]
    [InlineData(NotificationAnimationStyleHelper.DriftFade, true, true, false)]
    [InlineData(NotificationAnimationStyleHelper.Fade, true, false, false)]
    [InlineData(NotificationAnimationStyleHelper.ZoomFade, true, false, true)]
    [InlineData(NotificationAnimationStyleHelper.Pop, true, false, true)]
    public void ExitStyles_AnimateTheSelectedProperties(string style, bool fades, bool translates, bool scales)
    {
        StaThreadTestHelper.Run(() =>
        {
            var vm = CreateViewModel();
            try
            {
                vm.NotificationAnimationStyle = style;
                var card = new Border();
                var animation = Assert.IsType<Storyboard>(OverlayWindow.PlayExitAnimation(card, vm));
                Assert.Equal(fades, animation.Children.Any(a => Storyboard.GetTarget(a) == card));
                Assert.Equal(translates, animation.Children.Any(a => Storyboard.GetTarget(a) is TranslateTransform));
                Assert.Equal(scales, animation.Children.Any(a => Storyboard.GetTarget(a) is ScaleTransform));
                if (style == NotificationAnimationStyleHelper.DriftFade)
                {
                    var slide = animation.Children.OfType<DoubleAnimation>().First(a => Storyboard.GetTarget(a) is TranslateTransform);
                    Assert.Equal(OverlayWindow.GetDirectionalOffset(card, vm, 0.28).X, slide.To);
                }
                if (style == NotificationAnimationStyleHelper.Pop)
                    Assert.Equal(2, animation.Children.OfType<DoubleAnimationUsingKeyFrames>().Count());
            }
            finally { vm.Cleanup(); }
        });
    }

    [Fact]
    public void Exit_PreservesCurrentPose_AndDisabledMotionIsImmediate()
    {
        StaThreadTestHelper.Run(() =>
        {
            var vm = CreateViewModel();
            try
            {
                var card = new Border
                {
                    Opacity = 0.6,
                    RenderTransform = new TransformGroup { Children = { new ScaleTransform(0.9, 0.9), new TranslateTransform(-80, 4) } }
                };
                var animation = Assert.IsType<Storyboard>(OverlayWindow.PlayExitAnimation(card, vm));
                Assert.Equal(0.6, animation.Children.OfType<DoubleAnimation>().Single(a => Storyboard.GetTarget(a) == card).From);
                Assert.Equal(-80, animation.Children.OfType<DoubleAnimation>().First(a => Storyboard.GetTarget(a) is TranslateTransform).From);
                vm.AnimationsEnabled = false;
                Assert.Null(OverlayWindow.PlayExitAnimation(card, vm));
                Assert.Equal(0, card.Opacity);
                vm.AnimationsEnabled = true;
                vm.AnimationDurationMs = 0;
                Assert.Null(OverlayWindow.PlayExitAnimation(card, vm));
            }
            finally { vm.Cleanup(); }
        });
    }

    [Fact]
    public void ExpiringModel_StartsExitThroughTheActualCardTemplate()
    {
        StaThreadTestHelper.Run(() =>
        {
            var manager = new SettingsManager(_tempDir);
            manager.Load();
            manager.Settings.AnimationsEnabled = false;
            manager.Settings.RespectReduceMotion = false;
            var vm = new OverlayViewModel(new QueueManager(manager), manager);
            var source = new OverlayWindow(vm, manager);
            Window? host = null;
            try
            {
                var item = new NotificationItem("Test App", "Sample title", "Sample body");
                var template = (DataTemplate)source.Resources["NotificationCardTemplate"];
                var card = (Border)template.LoadContent();
                card.DataContext = item;
                host = new Window { Content = card, DataContext = vm, Width = 400, Height = 300, ShowActivated = false };
                host.Show();
                host.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Assert.True(card.IsLoaded);
                Assert.NotNull(card.Tag);
                vm.AnimationsEnabled = true;
                vm.NotificationAnimationStyle = NotificationAnimationStyleHelper.ZoomFade;
                item.IsExpiring = true;
                host.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Assert.True(card.HasAnimatedProperties);
                var transforms = (TransformGroup)card.RenderTransform;
                Assert.True(transforms.Children.OfType<ScaleTransform>().Single().HasAnimatedProperties);
                Assert.False(transforms.Children.OfType<TranslateTransform>().Single().HasAnimatedProperties);
            }
            finally { host?.Close(); source.Close(); vm.Cleanup(); }
        });
    }

    [Fact]
    public void ReduceMotion_UsesFadeForExpiryToo()
    {
        StaThreadTestHelper.Run(() =>
        {
            var vm = CreateViewModel();
            try
            {
                vm.IsClientAreaAnimationEnabled = () => false;
                vm.ApplySettings(new AppSettings { RespectReduceMotion = true, NotificationAnimationStyle = NotificationAnimationStyleHelper.Pop,
                    UseSeparateExitAnimation = true, ExitAnimationStyle = NotificationAnimationStyleHelper.Pop });
                var card = new Border();
                var animation = Assert.IsType<Storyboard>(OverlayWindow.PlayExitAnimation(card, vm));
                Assert.Single(animation.Children);
                Assert.Same(card, Storyboard.GetTarget(animation.Children[0]));
            }
            finally { vm.Cleanup(); }
        });
    }

    [Fact]
    public void SeparateExitSettings_RoundTripThroughViewModelProfileAndExport()
    {
        StaThreadTestHelper.Run(() =>
        {
            var manager = new SettingsManager(_tempDir);
            manager.Load();
            var vm = new SettingsViewModel(manager, new QueueManager(manager))
            {
                UseSeparateExitAnimation = true,
                NotificationAnimationStyle = NotificationAnimationStyleHelper.Fade,
                AnimationDurationMs = 0,
                ExitAnimationStyle = NotificationAnimationStyleHelper.Pop,
                ExitSlideDirection = "Bottom",
                ExitAnimationDurationMs = 725,
                ExitAnimationEasing = AnimationEasingHelper.Bounce
            };
            vm.FlushPendingSaveIfNeeded();
            var profiles = new ProfileManager(Path.Combine(_tempDir, "profiles"));
            profiles.SaveProfile("Independent", manager.Settings);
            var export = Path.Combine(_tempDir, "export.json");
            ThemeManager.ExportSettings(manager.Settings, export);
            var disk = new SettingsManager(_tempDir);
            disk.Load();
            foreach (var snapshot in new[] { disk.Settings, profiles.LoadProfile("Independent"), ThemeManager.ImportSettings(export) })
            {
                Assert.NotNull(snapshot);
                manager.Apply(snapshot!);
                var loaded = new SettingsViewModel(manager, new QueueManager(manager));
                Assert.True(loaded.UseSeparateExitAnimation);
                Assert.Equal(NotificationAnimationStyleHelper.Fade, loaded.NotificationAnimationStyle);
                Assert.Equal(0, loaded.AnimationDurationMs);
                Assert.Equal(NotificationAnimationStyleHelper.Pop, loaded.ExitAnimationStyle);
                Assert.Equal("Bottom", loaded.ExitSlideDirection);
                Assert.Equal(725, loaded.ExitAnimationDurationMs);
                Assert.Equal(AnimationEasingHelper.Bounce, loaded.ExitAnimationEasing);
                var overlay = new OverlayViewModel(new QueueManager(manager), manager);
                try
                {
                    Assert.Equal(725, overlay.EffectiveExitAnimationDurationMs);
                    var exit = Assert.IsType<Storyboard>(OverlayWindow.PlayExitAnimation(new Border(), overlay));
                    Assert.Equal(2, exit.Children.OfType<DoubleAnimationUsingKeyFrames>().Count());
                }
                finally { overlay.Cleanup(); }
            }
        });
    }

    [Fact]
    public void ExitDefaultsAndNormalization_AreSafeForLegacyAndInvalidSettings()
    {
        var settings = new AppSettings { AnimationDurationMs = 600 };
        Assert.False(settings.UseSeparateExitAnimation);
        Assert.Equal(600, NotificationAnimationStyleHelper.GetExitDurationMs(settings));
        settings.UseSeparateExitAnimation = true;
        settings.ExitAnimationDurationMs = double.PositiveInfinity;
        settings.ExitAnimationStyle = "invalid";
        settings.ExitSlideDirection = "invalid";
        settings.ExitAnimationEasing = "invalid";
        SettingsManager.NormalizeLoadedSettings(settings, true, true);
        Assert.Equal(1200, settings.ExitAnimationDurationMs);
        Assert.Equal(NotificationAnimationStyleHelper.SlideFade, settings.ExitAnimationStyle);
        Assert.Equal("Left", settings.ExitSlideDirection);
        Assert.Equal(AnimationEasingHelper.EaseOut, settings.ExitAnimationEasing);
        settings.AnimationsEnabled = false;
        Assert.Equal(0, NotificationAnimationStyleHelper.GetExitDurationMs(settings));
    }

    [Fact]
    public void QueueRemoval_UsesSeparateExitDuration_WhenEntryIsInstant()
    {
        StaThreadTestHelper.Run(() =>
        {
            var manager = new SettingsManager(_tempDir);
            manager.Load();
            manager.Settings.NotificationDuration = 0.25;
            manager.Settings.AnimationDurationMs = 0;
            manager.Settings.UseSeparateExitAnimation = true;
            manager.Settings.ExitAnimationDurationMs = 1200;
            var queue = new QueueManager(manager);
            queue.AddNotification("Test App", "Sample title", "Sample body");
            var item = Assert.Single(queue.VisibleNotifications);
            try
            {
                PumpUntil(() => item.IsExpiring);
                Assert.Contains(item, queue.VisibleNotifications);
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                PumpUntil(() => queue.VisibleNotifications.Count == 0);
                Assert.True(elapsed.ElapsedMilliseconds >= 900, "Queue removed the card before its independent exit duration elapsed.");
            }
            finally { queue.ClearAll(); }
        });
    }

    private static void PumpUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(4);
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) => { if (condition() || DateTime.UtcNow >= deadline) frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
        Assert.True(condition(), "Dispatcher condition did not complete within the timeout.");
    }
}
