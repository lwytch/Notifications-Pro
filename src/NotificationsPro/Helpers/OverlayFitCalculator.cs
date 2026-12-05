using NotificationsPro.Models;

namespace NotificationsPro.Helpers;

/// <summary>
/// Estimates and measures how many whole notification cards fit inside a given overlay height.
/// Used for live drag-resize capacity HUD readouts and exact post-layout fit enforcement.
/// </summary>
public static class OverlayFitCalculator
{
    public const double OverflowBadgeReservedHeight = 44.0;
    private const double FitRoundingTolerancePx = 1.5;

    /// <summary>
    /// Estimates the typical height (in DIPs, including CardGap) of a single card under current typography settings.
    /// </summary>
    public static double EstimateCardHeight(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var padding = Math.Clamp(settings.Padding, 0, 64);
        var cardGap = Math.Clamp(settings.CardGap, 0, 48);
        var lineSpacing = Math.Clamp(settings.LineSpacing, 0.8, 3.0);
        var borderAllowance = settings.ShowBorder ? Math.Clamp(settings.BorderThickness, 0, 12) * 2.0 : 0.0;

        double contentHeight;
        if (settings.SingleLineMode)
        {
            var largestFont = Math.Max(settings.ShowAppName ? settings.AppNameFontSize : 0,
                Math.Max(settings.ShowNotificationTitle ? settings.TitleFontSize : 0,
                    Math.Max(settings.ShowNotificationBody ? settings.FontSize : 0, settings.ShowTimestamp ? settings.TimestampFontSize : 0)));
            var bodyLine = Math.Clamp(largestFont, 6, 72) * lineSpacing;
            var lines = settings.SingleLineWrapText
                ? Math.Clamp(Math.Min(2, settings.SingleLineMaxLines), 1, 10)
                : 1;
            contentHeight = bodyLine * lines;
        }
        else
        {
            contentHeight = 0;
            if (settings.ShowAppName)
                contentHeight += (Math.Clamp(settings.AppNameFontSize, 6, 72) * lineSpacing) + 4.0;
            if (settings.ShowNotificationTitle)
                contentHeight += (Math.Clamp(settings.TitleFontSize, 6, 72) * lineSpacing) + 4.0;
            if (settings.ShowNotificationBody)
            {
                var typicalBodyLines = settings.LimitTextLines
                    ? Math.Min(2, Math.Max(1, settings.MaxBodyLines))
                    : 2;
                contentHeight += Math.Clamp(settings.FontSize, 6, 72) * lineSpacing * typicalBodyLines;
            }
            if (settings.ShowTimestamp)
                contentHeight += (Math.Clamp(settings.TimestampFontSize, 8, 32) * 1.35) + 4.0;

            if (contentHeight <= 0)
                contentHeight = Math.Clamp(settings.FontSize, 6, 72) * lineSpacing;
        }

        if (settings.ShowNotificationIcons)
            contentHeight = Math.Max(contentHeight, Math.Clamp(settings.IconSize, 16, 48));

        return Math.Max(48.0, contentHeight + (padding * 2.0) + borderAllowance + cardGap);
    }

    /// <summary>
    /// Estimates how many typical cards fit inside <paramref name="availableHeight"/> (in DIPs).
    /// Always returns at least 1.
    /// </summary>
    public static int EstimateCardCapacity(double availableHeight, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!double.IsFinite(availableHeight) || availableHeight <= 0)
            return 1;

        var estimatedCardHeight = EstimateCardHeight(settings);
        var cardGap = Math.Clamp(settings.CardGap, 0, 48);
        var count = (int)Math.Floor((availableHeight + cardGap + FitRoundingTolerancePx) / estimatedCardHeight);
        return Math.Max(1, count);
    }

    /// <summary>
    /// Given real rendered heights of visible notification containers in display order,
    /// returns the exact maximum number of whole notifications that fit inside <paramref name="availableHeight"/>.
    /// Always returns at least 1 when at least 1 card exists so oversized single cards are never dropped.
    /// </summary>
    public static int CalculateFittingCount(
        IReadOnlyList<double> renderedCardHeightsInDisplayOrder,
        double availableHeight,
        bool newestOnTop,
        bool reserveOverflowBadgeOnTrim)
    {
        ArgumentNullException.ThrowIfNull(renderedCardHeightsInDisplayOrder);

        var totalCards = renderedCardHeightsInDisplayOrder.Count;
        if (totalCards <= 1 || !double.IsFinite(availableHeight) || availableHeight <= 0)
            return totalCards;

        // First check if all cards fit without needing any trim or overflow badge.
        var totalHeight = 0.0;
        for (var i = 0; i < totalCards; i++)
            totalHeight += Math.Max(0.0, renderedCardHeightsInDisplayOrder[i]);

        if (totalHeight <= availableHeight + FitRoundingTolerancePx)
            return totalCards;

        var effectiveBudget = reserveOverflowBadgeOnTrim
            ? Math.Max(48.0, availableHeight - OverflowBadgeReservedHeight)
            : availableHeight;

        // In RollOldest mode (or when counting overflow), keep as many complete cards as fit
        // starting from the kept end:
        // - RollOldest keeps newest cards (index 0..k when newestOnTop, or n-1..n-k when !newestOnTop)
        // - CountOverflow keeps existing/oldest cards (index n-1..n-k when newestOnTop, or 0..k when !newestOnTop)
        // We scan from the prioritized end so the exact kept cards are measured accurately.
        var keepFromStart = reserveOverflowBadgeOnTrim ? !newestOnTop : newestOnTop;

        var usedHeight = 0.0;
        var fitting = 0;

        if (keepFromStart)
        {
            for (var i = 0; i < totalCards; i++)
            {
                var h = Math.Max(0.0, renderedCardHeightsInDisplayOrder[i]);
                if (fitting == 0 || usedHeight + h <= effectiveBudget + FitRoundingTolerancePx)
                {
                    usedHeight += h;
                    fitting++;
                }
                else
                {
                    break;
                }
            }
        }
        else
        {
            for (var i = totalCards - 1; i >= 0; i--)
            {
                var h = Math.Max(0.0, renderedCardHeightsInDisplayOrder[i]);
                if (fitting == 0 || usedHeight + h <= effectiveBudget + FitRoundingTolerancePx)
                {
                    usedHeight += h;
                    fitting++;
                }
                else
                {
                    break;
                }
            }
        }

        return Math.Max(1, fitting);
    }
}
