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

    [Fact]
    public void BuildNotificationFields_SplitsSingleMultiLinePayload_AndPreservesMultiLineBody()
    {
        // Single multi-line text element (e.g. Electron/Chromium/scripted toast) must populate both Title and Body.
        var singleMultiLine = NotificationListener.BuildNotificationFields(
            new[] { "Build finished\nAll 314 tests passed\nReady to inspect" },
            appName: "GitHub",
            assumeLeadingAppNameWhenUnknown: false);

        Assert.Equal("GitHub", singleMultiLine.AppName);
        Assert.Equal("Build finished", singleMultiLine.Title);
        Assert.Equal("All 314 tests passed\nReady to inspect", singleMultiLine.Body);

        // Multi-element payload preserves intentional line breaks inside Body.
        var multiElement = NotificationListener.BuildNotificationFields(
            new[] { "Slack", "Alice", "Line one\r\nLine two" },
            appName: "Slack",
            assumeLeadingAppNameWhenUnknown: false);

        Assert.Equal("Slack", multiElement.AppName);
        Assert.Equal("Alice", multiElement.Title);
        Assert.Equal("Line one\nLine two", multiElement.Body);
    }

    [Fact]
    public void ShouldSplitContainerTexts_RejectsSingleToastSubGroups_AndAcceptsCompleteStackedToasts()
    {
        // Single Windows 11 toast with a 1-text Header group + 2-text Content group must NOT split.
        var singleToastRoot = new[] { "Google Chrome", "@alice posted", "Check out the update" };
        var singleToastSubGroups = new IReadOnlyList<string>[]
        {
            new[] { "Google Chrome" },
            new[] { "@alice posted", "Check out the update" }
        };
        Assert.False(NotificationListener.ShouldSplitContainerTexts(singleToastRoot, singleToastSubGroups));

        // Two sub-groups that leave a sibling Body text uncovered must NOT split (prevents dropping body text).
        var uncoveredBodySubGroups = new IReadOnlyList<string>[]
        {
            new[] { "Google Chrome", "@alice posted" },
            new[] { "x.com", "2m ago" }
        };
        Assert.False(NotificationListener.ShouldSplitContainerTexts(singleToastRoot, uncoveredBodySubGroups));

        // Genuine stacked notifications (each container >= 2 texts, covering all root text) DO split.
        var stackedRoot = new[] { "Reddit", "r/dotnet", "New comment", "X", "@bob", "Reply text" };
        var stackedContainers = new IReadOnlyList<string>[]
        {
            new[] { "Reddit", "r/dotnet", "New comment" },
            new[] { "X", "@bob", "Reply text" }
        };
        Assert.True(NotificationListener.ShouldSplitContainerTexts(stackedRoot, stackedContainers));
    }
}
