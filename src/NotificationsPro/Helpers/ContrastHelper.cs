namespace NotificationsPro.Helpers;

/// <summary>
/// WCAG 2.1 contrast ratio calculations.
/// </summary>
public static class ContrastHelper
{
    public static double GetContrastRatio(string hexForeground, string hexBackground)
    {
        var fgLuminance = GetRelativeLuminance(hexForeground);
        var bgLuminance = GetRelativeLuminance(hexBackground);
        var lighter = Math.Max(fgLuminance, bgLuminance);
        var darker = Math.Min(fgLuminance, bgLuminance);
        return (lighter + 0.05) / (darker + 0.05);
    }

    public static string GetWcagLevel(double ratio)
    {
        if (ratio >= 7.0) return "AAA";
        if (ratio >= 4.5) return "AA";
        if (ratio >= 3.0) return "AA Large";
        return "Fail";
    }

    public static string FormatRatio(string hexForeground, string hexBackground)
    {
        try
        {
            var ratio = GetContrastRatio(hexForeground, hexBackground);
            var level = GetWcagLevel(ratio);
            return $"{ratio:F1}:1 {level}";
        }
        catch
        {
            return string.Empty;
        }
    }

    private static double GetRelativeLuminance(string hex)
    {
        var (r, g, b) = ParseHexToRgb(hex);
        var rLinear = Linearize(r / 255.0);
        var gLinear = Linearize(g / 255.0);
        var bLinear = Linearize(b / 255.0);
        return 0.2126 * rLinear + 0.7152 * gLinear + 0.0722 * bLinear;
    }

    private static double Linearize(double c)
        => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    internal static (byte R, byte G, byte B) ParseHexToRgb(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length == 8)
            hex = hex[2..];
        if (hex.Length != 6) return (255, 255, 255);
        if (!byte.TryParse(hex[..2], System.Globalization.NumberStyles.HexNumber, null, out var r) ||
            !byte.TryParse(hex[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) ||
            !byte.TryParse(hex[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
            return (255, 255, 255);
        return (r, g, b);
    }

    /// <summary>
    /// Returns <paramref name="preferredForegroundHex"/> if it achieves at least 4.5:1 contrast
    /// against <paramref name="backgroundHex"/>; otherwise selects crisp white or near-black
    /// for guaranteed readability (preventing white-on-white or black-on-black menus).
    /// </summary>
    public static string EnsureReadableForeground(string? preferredForegroundHex, string? backgroundHex)
    {
        var bg = NormalizeOpaqueHex(backgroundHex, "#202020");
        if (!string.IsNullOrWhiteSpace(preferredForegroundHex))
        {
            var preferred = NormalizeOpaqueHex(preferredForegroundHex, string.Empty);
            if (!string.IsNullOrEmpty(preferred) && GetContrastRatio(preferred, bg) >= 4.5)
                return preferred;
        }

        var whiteRatio = GetContrastRatio("#F3F3F3", bg);
        if (whiteRatio >= 4.5)
            return "#F3F3F3";

        var darkRatio = GetContrastRatio("#141414", bg);
        return darkRatio >= whiteRatio ? "#141414" : "#F3F3F3";
    }

    /// <summary>
    /// Computes a subtle, theme-appropriate hover background color for a menu surface:
    /// lightens dark surfaces and darkens light surfaces.
    /// </summary>
    public static string ComputeHoverHex(string? backgroundHex)
    {
        var bg = NormalizeOpaqueHex(backgroundHex, "#202020");
        var (r, g, b) = ParseHexToRgb(bg);
        var luminance = GetRelativeLuminance(bg);

        if (luminance < 0.35)
        {
            return $"#{Math.Min(255, r + 24):X2}{Math.Min(255, g + 24):X2}{Math.Min(255, b + 24):X2}";
        }

        return $"#{Math.Max(0, r - 20):X2}{Math.Max(0, g - 20):X2}{Math.Max(0, b - 20):X2}";
    }

    /// <summary>
    /// Strips alpha (if present) and normalizes a color hex string to #RRGGBB.
    /// </summary>
    public static string NormalizeOpaqueHex(string? hex, string fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;

        var trimmed = hex.Trim().TrimStart('#');
        if (trimmed.Length == 8)
            trimmed = trimmed[2..];
        if (trimmed.Length != 6)
            return fallback;

        if (!byte.TryParse(trimmed[..2], System.Globalization.NumberStyles.HexNumber, null, out var r) ||
            !byte.TryParse(trimmed[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) ||
            !byte.TryParse(trimmed[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
            return fallback;

        return $"#{r:X2}{g:X2}{b:X2}";
    }
}
