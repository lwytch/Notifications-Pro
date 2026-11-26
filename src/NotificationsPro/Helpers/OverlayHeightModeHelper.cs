namespace NotificationsPro.Helpers;

/// <summary>
/// Normalizes overlay height behavior modes and auto-fit overflow behavior modes.
/// </summary>
public static class OverlayHeightModeHelper
{
    public const string Auto = "Auto-Fit Content";
    public const string Fixed = "Fixed Size";

    public const string RollOldest = "Replace Oldest";
    public const string CountOverflow = "Count Overflow";

    public static readonly IReadOnlyList<string> KnownHeightModes = new[]
    {
        Auto,
        Fixed
    };

    public static readonly IReadOnlyList<string> KnownFitOverflowModes = new[]
    {
        RollOldest,
        CountOverflow
    };

    public static string NormalizeHeightMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
            return Auto;

        var trimmed = mode.Trim();
        if (string.Equals(trimmed, Fixed, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "Fixed", StringComparison.OrdinalIgnoreCase))
        {
            return Fixed;
        }

        return Auto;
    }

    public static bool IsFixed(string? mode)
    {
        return string.Equals(NormalizeHeightMode(mode), Fixed, StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizeFitOverflowMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
            return RollOldest;

        var trimmed = mode.Trim();
        if (string.Equals(trimmed, CountOverflow, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "Count", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "Overflow", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "CountOverflow", StringComparison.OrdinalIgnoreCase))
        {
            return CountOverflow;
        }

        return RollOldest;
    }

    public static bool IsRollOldest(string? mode)
    {
        return string.Equals(NormalizeFitOverflowMode(mode), RollOldest, StringComparison.OrdinalIgnoreCase);
    }
}
