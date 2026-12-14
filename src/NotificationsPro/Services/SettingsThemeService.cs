using System.Windows;
using System.Windows.Media;
using NotificationsPro.Helpers;
using NotificationsPro.Models;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;

namespace NotificationsPro.Services;

/// <summary>
/// Updates Application.Current.Resources at runtime so that DynamicResource references
/// in the settings window (and other UI) pick up the current theme colors.
/// </summary>
public static class SettingsThemeService
{
    private const string ModeWindowsDark = "Windows Dark";
    private const string ModeWindowsLight = "Windows Light";
    private const string ModeHighContrast = "High Contrast";
    private const string ModeSystem = "System";
    private const string ModeCustom = "Custom";

    private static readonly string[] WindowsDarkDefaults =
    {
        "#111111", "#1C1C1C", "#262626", "#303030",
        "#F3F3F3", "#C7C7C7", "#8A8A8A",
        "#0078D4", "#353535"
    };

    private static readonly string[] WindowsLightDefaults =
    {
        "#F0F0F5", "#FFFFFF", "#E2E2EC", "#D4D4E0",
        "#1A1A2E", "#4A4A60", "#7A7A90",
        "#5B5FD6", "#B8B8CC"
    };

    private static readonly string[] HighContrastDefaults =
    {
        "#000000", "#000000", "#101010", "#1A1A1A",
        "#FFFFFF", "#FFFF00", "#BFBFBF",
        "#00FFFF", "#FFFFFF"
    };

    /// <summary>
    /// Apply settings window theme colors to Application.Resources.
    /// DynamicResource references throughout the app will pick up these changes.
    /// </summary>
    public static void ApplySettingsTheme(AppSettings settings)
    {
        if (System.Windows.Application.Current == null)
            return;

        var resources = System.Windows.Application.Current.Resources;
        var mode = NormalizeThemeMode(settings.SettingsThemeMode);

        string[] colors;
        if (mode == ModeSystem)
        {
            colors = IsSystemLightTheme() ? WindowsLightDefaults : WindowsDarkDefaults;
        }
        else if (mode == ModeWindowsLight)
        {
            colors = WindowsLightDefaults;
        }
        else if (mode == ModeWindowsDark)
        {
            colors = WindowsDarkDefaults;
        }
        else if (mode == ModeHighContrast)
        {
            colors = HighContrastDefaults;
        }
        else
        {
            // Custom UI palette from AppSettings.
            colors = new[]
            {
                settings.SettingsWindowBg, settings.SettingsWindowSurface,
                settings.SettingsWindowSurfaceLight, settings.SettingsWindowSurfaceHover,
                settings.SettingsWindowText, settings.SettingsWindowTextSecondary,
                settings.SettingsWindowTextMuted,
                settings.SettingsWindowAccent, settings.SettingsWindowBorder,
            };
        }

        var bgAlpha = (byte)Math.Clamp(settings.SettingsWindowOpacity * 255.0, 0, 255);
        SetBrush(resources, "WindowBgBrush", WithAlpha(colors[0], bgAlpha));
        var surfaceAlpha = (byte)Math.Clamp(settings.SettingsSurfaceOpacity * 255.0, 0, 255);
        SetBrush(resources, "SurfaceBgBrush", WithAlpha(colors[1], surfaceAlpha));
        SetBrush(resources, "SurfaceLightBrush", WithAlpha(colors[2], surfaceAlpha));
        SetBrush(resources, "SurfaceHoverBrush", WithAlpha(colors[3], surfaceAlpha));
        var elementAlpha = (byte)Math.Clamp(settings.SettingsElementOpacity * 255.0, 0, 255);
        SetBrush(resources, "TextPrimaryBrush", colors[4]);
        SetBrush(resources, "TextSecondaryBrush", colors[5]);
        SetBrush(resources, "TextMutedBrush", colors[6]);
        SetBrush(resources, "AccentBrush", WithAlpha(colors[7], elementAlpha));
        SetBrush(resources, "BorderBrush", WithAlpha(colors[8], elementAlpha));

        // Derived brushes
        SetBrush(resources, "AccentHoverBrush", WithAlpha(LightenColor(colors[7], 0.15), elementAlpha));
        SetBrush(resources, "AccentMutedBrush", WithAlpha(colors[7], (byte)Math.Clamp(elementAlpha * 0.2, 0, 255)));
        SetBrush(resources, "BorderLightBrush", WithAlpha(LightenColor(colors[8], 0.1), elementAlpha));
        SetBrush(resources, "PrimaryButtonForegroundBrush", GetReadableTextColor(colors[7]));
        SetBrush(resources, "FocusIndicatorBrush", GetReadableTextColor(colors[0]));

        // Theme-aware semantic status brushes (WCAG AA contrast on Dark, Light, High Contrast, and Custom surfaces)
        var isHighContrast = string.Equals(mode, ModeHighContrast, StringComparison.OrdinalIgnoreCase);
        var semantic = GetSemanticStatusColors(colors[1], isHighContrast);
        SetBrush(resources, "SuccessBrush", semantic.Success);
        SetBrush(resources, "WarningBrush", semantic.Warning);
        SetBrush(resources, "ErrorBrush", semantic.Error);
        SetBrush(resources, "SuccessMutedBrush", semantic.SuccessMuted);
        SetBrush(resources, "WarningMutedBrush", semantic.WarningMuted);
        SetBrush(resources, "ErrorMutedBrush", semantic.ErrorMuted);
    }

    public readonly record struct SemanticStatusColors(
        string Success,
        string Warning,
        string Error,
        string SuccessMuted,
        string WarningMuted,
        string ErrorMuted);

    /// <summary>
    /// Computes WCAG-accessible semantic status colors (Success, Warning, Error + subtle muted tints)
    /// matched to the active surface background luminance and High Contrast mode.
    /// </summary>
    public static SemanticStatusColors GetSemanticStatusColors(string surfaceBgHex, bool isHighContrast = false)
    {
        if (isHighContrast)
        {
            return new SemanticStatusColors(
                Success: "#00FF00",
                Warning: "#FFFF00",
                Error: "#FF5555",
                SuccessMuted: "#3300FF00",
                WarningMuted: "#33FFFF00",
                ErrorMuted: "#33FF5555");
        }

        var isLightSurface = IsLightColor(surfaceBgHex);
        if (isLightSurface)
        {
            return new SemanticStatusColors(
                Success: "#0B6632",
                Warning: "#7D5100",
                Error: "#B42318",
                SuccessMuted: "#1F0B6632",
                WarningMuted: "#247D5100",
                ErrorMuted: "#1FB42318");
        }

        return new SemanticStatusColors(
            Success: "#5FE09D",
            Warning: "#F5B942",
            Error: "#FF6B6B",
            SuccessMuted: "#285FE09D",
            WarningMuted: "#28F5B942",
            ErrorMuted: "#28FF6B6B");
    }

    /// <summary>
    /// Resolves the 9-channel UI palette [WindowBg, SurfaceBg, SurfaceLight, SurfaceHover,
    /// TextPrimary, TextSecondary, TextMuted, Accent, Border] for the given AppSettings.
    /// Used by both WPF DynamicResources and the WinForms system tray menu renderer.
    /// </summary>
    public static string[] ResolvePaletteColors(AppSettings settings)
    {
        var mode = NormalizeThemeMode(settings.SettingsThemeMode);
        if (mode == ModeSystem)
            return IsSystemLightTheme() ? (string[])WindowsLightDefaults.Clone() : (string[])WindowsDarkDefaults.Clone();
        if (mode == ModeWindowsLight)
            return (string[])WindowsLightDefaults.Clone();
        if (mode == ModeWindowsDark)
            return (string[])WindowsDarkDefaults.Clone();
        if (mode == ModeHighContrast)
            return (string[])HighContrastDefaults.Clone();

        return new[]
        {
            settings.SettingsWindowBg, settings.SettingsWindowSurface,
            settings.SettingsWindowSurfaceLight, settings.SettingsWindowSurfaceHover,
            settings.SettingsWindowText, settings.SettingsWindowTextSecondary,
            settings.SettingsWindowTextMuted,
            settings.SettingsWindowAccent, settings.SettingsWindowBorder,
        };
    }

    private static bool IsLightColor(string hex)
    {
        try
        {
            var rgb = ParseToRgbHex(hex);
            return ContrastHelper.GetContrastRatio("#000000", rgb)
                >= ContrastHelper.GetContrastRatio("#FFFFFF", rgb);
        }
        catch
        {
            return false;
        }
    }

    public static string NormalizeThemeMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
            return ModeWindowsDark;

        var trimmed = mode.Trim();

        // Back-compat with earlier values.
        if (trimmed.Equals("Dark", StringComparison.OrdinalIgnoreCase))
            return ModeWindowsDark;
        if (trimmed.Equals("Light", StringComparison.OrdinalIgnoreCase))
            return "Light";

        if (trimmed.Equals(ModeWindowsDark, StringComparison.OrdinalIgnoreCase))
            return ModeWindowsDark;
        if (trimmed.Equals(ModeWindowsLight, StringComparison.OrdinalIgnoreCase))
            return ModeWindowsLight;
        if (trimmed.Equals(ModeHighContrast, StringComparison.OrdinalIgnoreCase))
            return ModeHighContrast;
        if (trimmed.Equals(ModeSystem, StringComparison.OrdinalIgnoreCase))
            return ModeSystem;
        if (trimmed.Equals(ModeCustom, StringComparison.OrdinalIgnoreCase))
            return ModeCustom;

        // Unknown values are treated as named theme selections where
        // SettingsWindow* color channels are already populated.
        return trimmed;
    }

    public static bool TryGetPresetColors(string? mode, out string[] colors)
    {
        var normalized = NormalizeThemeMode(mode);
        if (normalized == ModeWindowsDark)
        {
            colors = (string[])WindowsDarkDefaults.Clone();
            return true;
        }

        if (normalized == ModeWindowsLight)
        {
            colors = (string[])WindowsLightDefaults.Clone();
            return true;
        }

        if (normalized == ModeHighContrast)
        {
            colors = (string[])HighContrastDefaults.Clone();
            return true;
        }

        if (normalized == ModeSystem)
        {
            colors = IsSystemLightTheme()
                ? (string[])WindowsLightDefaults.Clone()
                : (string[])WindowsDarkDefaults.Clone();
            return true;
        }

        colors = Array.Empty<string>();
        return false;
    }

    public static string ResolveThemeModeForLoadedSettings(AppSettings settings)
    {
        var normalized = NormalizeThemeMode(settings.SettingsThemeMode);
        if (string.Equals(normalized, ModeCustom, StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, ModeSystem, StringComparison.OrdinalIgnoreCase))
            return normalized;

        if (TryGetPresetColors(normalized, out var presetColors)
            && !MatchesSettingsWindowPalette(settings, presetColors))
        {
            return ModeCustom;
        }

        return normalized;
    }

    private static bool MatchesSettingsWindowPalette(AppSettings settings, IReadOnlyList<string> presetColors)
    {
        if (presetColors.Count < 9)
            return false;

        return HexEquals(settings.SettingsWindowBg, presetColors[0])
            && HexEquals(settings.SettingsWindowSurface, presetColors[1])
            && HexEquals(settings.SettingsWindowSurfaceLight, presetColors[2])
            && HexEquals(settings.SettingsWindowSurfaceHover, presetColors[3])
            && HexEquals(settings.SettingsWindowText, presetColors[4])
            && HexEquals(settings.SettingsWindowTextSecondary, presetColors[5])
            && HexEquals(settings.SettingsWindowTextMuted, presetColors[6])
            && HexEquals(settings.SettingsWindowAccent, presetColors[7])
            && HexEquals(settings.SettingsWindowBorder, presetColors[8]);
    }

    private static bool HexEquals(string? left, string? right)
    {
        return string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static void SetBrush(ResourceDictionary resources, string key, string hex)
    {
        try
        {
            var color = (MediaColor)MediaColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[key] = brush;
        }
        catch { /* Keep existing brush on parse failure */ }
    }

    private static string LightenColor(string hex, double factor)
    {
        try
        {
            var c = (MediaColor)MediaColorConverter.ConvertFromString(hex);
            var r = (byte)Math.Min(255, c.R + (255 - c.R) * factor);
            var g = (byte)Math.Min(255, c.G + (255 - c.G) * factor);
            var b = (byte)Math.Min(255, c.B + (255 - c.B) * factor);
            return $"#{c.A:X2}{r:X2}{g:X2}{b:X2}";
        }
        catch { return hex; }
    }

    private static string WithAlpha(string hex, byte alpha)
    {
        try
        {
            var c = (MediaColor)MediaColorConverter.ConvertFromString(hex);
            return $"#{alpha:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
        }
        catch { return hex; }
    }

    private static string GetReadableTextColor(string backgroundHex)
    {
        try
        {
            var bg = ParseToRgbHex(backgroundHex);
            var whiteRatio = ContrastHelper.GetContrastRatio("#FFFFFF", bg);
            var blackRatio = ContrastHelper.GetContrastRatio("#000000", bg);
            return blackRatio >= whiteRatio ? "#000000" : "#FFFFFF";
        }
        catch
        {
            return "#FFFFFF";
        }
    }

    private static string ParseToRgbHex(string hex)
    {
        var c = (MediaColor)MediaColorConverter.ConvertFromString(hex);
        return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    private static bool IsSystemLightTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
                return value == 1;
        }
        catch { /* Registry unavailable */ }
        return false; // Default to dark
    }
}
