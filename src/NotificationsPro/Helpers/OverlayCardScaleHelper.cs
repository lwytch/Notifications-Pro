using NotificationsPro.Models;

namespace NotificationsPro.Helpers;

/// <summary>
/// Scales notification card typography, padding, and icon size proportionally
/// for direct mouse-wheel zooming and right-click card size controls on the overlay.
/// </summary>
public static class OverlayCardScaleHelper
{
    public const double BaselineBodyFontSize = 14.0;
    public const double MinBodyFontSize = 10.0;
    public const double MaxBodyFontSize = 36.0;

    /// <summary>
    /// Adjusts card typography, padding, and icon size up (+1) or down (-1) by one step.
    /// Returns true if any metric changed.
    /// </summary>
    public static bool ApplyScaleStep(AppSettings settings, int stepDirection)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (stepDirection == 0)
            return false;

        var direction = stepDirection > 0 ? 1 : -1;
        var currentBody = Math.Clamp(settings.FontSize, MinBodyFontSize, MaxBodyFontSize);
        var factor = direction > 0 ? 1.10 : (1.0 / 1.10);

        var nextBody = Math.Round(currentBody * factor);
        if (Math.Abs(nextBody - currentBody) < 1.0)
            nextBody = currentBody + direction;
        nextBody = Math.Clamp(nextBody, MinBodyFontSize, MaxBodyFontSize);

        var actualRatio = nextBody / Math.Max(1.0, currentBody);
        if (Math.Abs(nextBody - currentBody) < 0.01)
            return false;

        var nextTitle = Math.Clamp(Math.Round(settings.TitleFontSize * actualRatio), 11.0, 44.0);
        if (nextTitle < nextBody)
            nextTitle = Math.Min(44.0, nextBody + 1.0);

        var nextAppName = Math.Clamp(Math.Round(settings.AppNameFontSize * actualRatio), 10.0, 36.0);
        var nextTimestamp = Math.Clamp(Math.Round(settings.TimestampFontSize * actualRatio), 8.0, 28.0);
        var nextPadding = Math.Clamp(Math.Round(settings.Padding * actualRatio), 6.0, 36.0);
        var nextIconSize = Math.Clamp(Math.Round(settings.IconSize * actualRatio), 16.0, 48.0);

        var changed = Math.Abs(settings.FontSize - nextBody) > 0.01
            || Math.Abs(settings.TitleFontSize - nextTitle) > 0.01
            || Math.Abs(settings.AppNameFontSize - nextAppName) > 0.01
            || Math.Abs(settings.TimestampFontSize - nextTimestamp) > 0.01
            || Math.Abs(settings.Padding - nextPadding) > 0.01
            || Math.Abs(settings.IconSize - nextIconSize) > 0.01;

        settings.FontSize = nextBody;
        settings.TitleFontSize = nextTitle;
        settings.AppNameFontSize = nextAppName;
        settings.TimestampFontSize = nextTimestamp;
        settings.Padding = nextPadding;
        settings.IconSize = nextIconSize;
        return changed;
    }

    /// <summary>
    /// Restores card typography, padding, spacing, and icon size to Comfortable defaults.
    /// </summary>
    public static void ResetCardScale(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        settings.FontSize = 14;
        settings.AppNameFontSize = 14;
        settings.TitleFontSize = 16;
        settings.TimestampFontSize = 11;
        settings.Padding = 16;
        settings.CardGap = 8;
        settings.OuterMargin = 4;
        settings.LineSpacing = 1.5;
        settings.IconSize = 24;
        settings.DensityPreset = "Comfortable";
    }

    /// <summary>
    /// Applies a named density preset directly onto an AppSettings instance.
    /// </summary>
    public static bool ApplyDensityPreset(AppSettings settings, string preset)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(preset))
            return false;

        switch (preset.Trim())
        {
            case "Compact":
                settings.FontSize = 12;
                settings.AppNameFontSize = 11;
                settings.TitleFontSize = 13;
                settings.TimestampFontSize = 10;
                settings.Padding = 8;
                settings.CardGap = 4;
                settings.OuterMargin = 2;
                settings.LineSpacing = 1.2;
                settings.IconSize = 20;
                settings.LimitTextLines = true;
                settings.MaxAppNameLines = 1;
                settings.MaxTitleLines = 1;
                settings.MaxBodyLines = 2;
                settings.DensityPreset = "Compact";
                return true;

            case "Comfortable":
                ResetCardScale(settings);
                settings.LimitTextLines = false;
                settings.MaxAppNameLines = 2;
                settings.MaxTitleLines = 2;
                settings.MaxBodyLines = 4;
                return true;

            case "Spacious":
                settings.FontSize = 16;
                settings.AppNameFontSize = 16;
                settings.TitleFontSize = 18;
                settings.TimestampFontSize = 12;
                settings.Padding = 24;
                settings.CardGap = 12;
                settings.OuterMargin = 8;
                settings.LineSpacing = 1.8;
                settings.IconSize = 28;
                settings.LimitTextLines = false;
                settings.MaxAppNameLines = 3;
                settings.MaxTitleLines = 3;
                settings.MaxBodyLines = 6;
                settings.DensityPreset = "Spacious";
                return true;

            default:
                return false;
        }
    }

    public static int GetScalePercentage(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return (int)Math.Round((Math.Clamp(settings.FontSize, MinBodyFontSize, MaxBodyFontSize) / BaselineBodyFontSize) * 100.0);
    }
}
