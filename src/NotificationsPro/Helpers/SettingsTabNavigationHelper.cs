using System.Collections;
using System.Text;
using System.Windows.Controls;

namespace NotificationsPro.Helpers;

public static class SettingsTabNavigationHelper
{
    public static int FindTabIndexByHeader(IList tabItems, string tabHeader)
    {
        if (tabItems == null || string.IsNullOrWhiteSpace(tabHeader))
            return -1;

        var normalizedTarget = UnescapeAccessText(tabHeader.Trim());

        for (var i = 0; i < tabItems.Count; i++)
        {
            if (tabItems[i] is TabItem tab)
            {
                var headerText = GetHeaderText(tab.Header);
                if (string.Equals(headerText, tabHeader, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(headerText, normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
        }

        return -1;
    }

    public static string? GetHeaderText(object? header)
    {
        switch (header)
        {
            case TabItem tab:
                return GetHeaderText(tab.Header);

            case string text:
                return text;

            case AccessText accessText:
                return UnescapeAccessText(accessText.Text);

            case TextBlock textBlock:
                return textBlock.Text;

            case ContentControl contentControl:
                return GetHeaderText(contentControl.Content);

            case System.Windows.Controls.Panel panel:
                foreach (var child in panel.Children)
                {
                    var text = GetHeaderText(child);
                    if (!string.IsNullOrWhiteSpace(text))
                        return text;
                }
                break;
        }

        return null;
    }

    internal static string UnescapeAccessText(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '_')
            {
                if (i + 1 < text.Length && text[i + 1] == '_')
                {
                    sb.Append('_');
                    i++;
                }

                continue;
            }

            sb.Append(text[i]);
        }

        return sb.ToString();
    }
}
