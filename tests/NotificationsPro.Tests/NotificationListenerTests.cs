using NotificationsPro.Services;

namespace NotificationsPro.Tests;

public class NotificationListenerTests
{
    [Fact]
    public void SplitCombinedBrowserToasts_SplitsTwoChromeNotifications()
    {
        var texts = new[]
        {
            "Google Chrome",
            "Reddit",
            "r/dotnet",
            "New comment",
            "Google Chrome",
            "X",
            "@user posted",
            "A short post body"
        };

        var split = NotificationListener.SplitCombinedBrowserToasts(texts);

        Assert.Equal(2, split.Count);
        Assert.Equal("Reddit", split[0].AppName);
        Assert.Equal("r/dotnet", split[0].Title);
        Assert.Contains("New comment", split[0].Body);
        Assert.Equal("X", split[1].AppName);
        Assert.Equal("@user posted", split[1].Title);
        Assert.Contains("A short post body", split[1].Body);
    }

    [Fact]
    public void SplitCombinedBrowserToasts_ReturnsEmpty_ForSingleNotification()
    {
        var texts = new[]
        {
            "Google Chrome",
            "Reddit",
            "New message"
        };

        var split = NotificationListener.SplitCombinedBrowserToasts(texts);

        Assert.Empty(split);
    }

    [Fact]
    public void SplitCombinedBrowserToasts_ReturnsEmpty_ForNonBrowserMarker()
    {
        var texts = new[]
        {
            "AppName",
            "One",
            "Body one",
            "AppName",
            "Two",
            "Body two"
        };

        var split = NotificationListener.SplitCombinedBrowserToasts(texts);

        Assert.Empty(split);
    }

    [Theory]
    [InlineData("Notifications Pro")]
    [InlineData("NotificationsPro")]
    public void ShouldIgnoreCapturedNotification_ReturnsTrue_ForSelfNotifications(string appName)
    {
        Assert.True(NotificationListener.ShouldIgnoreCapturedNotification(appName, "Startup", "Tray balloon"));
    }

    [Fact]
    public void ShouldIgnoreCapturedNotification_ReturnsFalse_ForExternalNotifications()
    {
        Assert.False(NotificationListener.ShouldIgnoreCapturedNotification("Slack", "Mention", "Hello"));
    }

    [Fact]
    public void WinRtPollInterval_AndAccessibilityDelay_AccelerateWhenToastSuppressionIsEnabled()
    {
        var suppressedPoll = NotificationListener.GetWinRtPollInterval(suppressToastPopups: true);
        var normalPoll = NotificationListener.GetWinRtPollInterval(suppressToastPopups: false);

        Assert.True(suppressedPoll <= TimeSpan.FromMilliseconds(200),
            $"Expected fast suppression polling <= 200ms, got {suppressedPoll.TotalMilliseconds:0}ms.");
        Assert.Equal(TimeSpan.FromSeconds(2), normalPoll);

        var suppressedA11yDelay = NotificationListener.GetAccessibilityExtractDelayMs(suppressToastPopups: true);
        var normalA11yDelay = NotificationListener.GetAccessibilityExtractDelayMs(suppressToastPopups: false);
        Assert.True(suppressedA11yDelay < normalA11yDelay);
        Assert.True(suppressedA11yDelay <= 150);
    }
}
