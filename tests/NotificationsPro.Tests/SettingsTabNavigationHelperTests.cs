using System.Collections;
using System.Windows.Controls;
using NotificationsPro.Helpers;

namespace NotificationsPro.Tests;

public class SettingsTabNavigationHelperTests
{
    [Fact]
    public void FindTabIndexByHeader_MatchesNestedHeaderText_IgnoringCase()
    {
        StaThreadTestHelper.Run(() =>
        {
            IList tabItems = new List<object>
            {
                new TabItem { Header = "Appearance" },
                new TabItem
                {
                    Header = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            new Border { Width = 8, Height = 8 },
                            new TextBlock { Text = "Filtering" }
                        }
                    }
                },
                new TabItem { Header = new TextBlock { Text = "Profiles" } }
            };

            var index = SettingsTabNavigationHelper.FindTabIndexByHeader(tabItems, "filtering");

            Assert.Equal(1, index);
        });
    }

    [Fact]
    public void FindTabIndexByHeader_ReturnsMinusOne_WhenHeaderDoesNotExist()
    {
        StaThreadTestHelper.Run(() =>
        {
            IList tabItems = new List<object>
            {
                new TabItem { Header = "Appearance" },
                new TabItem { Header = "Behavior" }
            };

            var index = SettingsTabNavigationHelper.FindTabIndexByHeader(tabItems, "System");

            Assert.Equal(-1, index);
        });
    }

    [Fact]
    public void FindTabIndexByHeader_MatchesAccessTextMnemonicHeaders()
    {
        StaThreadTestHelper.Run(() =>
        {
            IList tabItems = new List<object>
            {
                new TabItem
                {
                    Header = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children = { new AccessText { Text = "_Appearance" } }
                    }
                },
                new TabItem
                {
                    Header = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children = { new AccessText { Text = "Settings _Window" } }
                    }
                },
                new TabItem
                {
                    Header = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children = { new AccessText { Text = "A_ccessibility" } }
                    }
                }
            };

            Assert.Equal(0, SettingsTabNavigationHelper.FindTabIndexByHeader(tabItems, "Appearance"));
            Assert.Equal(1, SettingsTabNavigationHelper.FindTabIndexByHeader(tabItems, "Settings Window"));
            Assert.Equal(2, SettingsTabNavigationHelper.FindTabIndexByHeader(tabItems, "Accessibility"));
            var settingsWindowTab = Assert.IsType<TabItem>(tabItems[1]);
            Assert.Equal("Settings Window", SettingsTabNavigationHelper.GetHeaderText(settingsWindowTab.Header));
        });
    }
}
