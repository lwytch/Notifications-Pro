using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace NotificationsPro.Helpers;

/// <summary>
/// Shared window chrome helpers for DWM dark titlebar theming, Windows 11 corner
/// rounding in standard Window mode, and true rounded RectangleGeometry clipping
/// in borderless Popup mode.
/// </summary>
public static class WindowChromeHelper
{
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeLegacy = 19;
    private const int DwmWindowCornerPreference = 33;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;
    private const int DWMWCP_ROUNDSMALL = 3;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    /// <summary>
    /// Determines whether a native title bar should use dark chrome for the given background hex color.
    /// Uses WCAG contrast against white vs black for consistent behavior across Dark, Light, High Contrast, and Custom themes.
    /// </summary>
    public static bool ShouldUseDarkTitleBar(string? backgroundHex)
    {
        var hex = string.IsNullOrWhiteSpace(backgroundHex) ? "#111111" : backgroundHex;
        return ContrastHelper.GetContrastRatio("#FFFFFF", hex)
            >= ContrastHelper.GetContrastRatio("#000000", hex);
    }

    /// <summary>
    /// Resolves the effective window background hex from an explicit hex override or current Application WindowBgBrush.
    /// </summary>
    public static string ResolveEffectiveBackgroundHex(string? explicitBackgroundHex = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitBackgroundHex))
            return explicitBackgroundHex;

        if (System.Windows.Application.Current?.Resources["WindowBgBrush"] is SolidColorBrush bgBrush)
        {
            MediaColor c = bgBrush.Color;
            return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        }

        return "#111111";
    }

    /// <summary>
    /// Applies DWM immersive dark mode and Windows 11 rounded corner preference to a standard (non-popup) window.
    /// </summary>
    public static void ApplyWindowedChrome(Window window, string? backgroundHex, double configuredCornerRadius)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            var effectiveBg = ResolveEffectiveBackgroundHex(backgroundHex);
            var enabled = ShouldUseDarkTitleBar(effectiveBg) ? 1 : 0;
            var size = Marshal.SizeOf<int>();

            if (DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref enabled, size) != 0)
            {
                DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkModeLegacy, ref enabled, size);
            }

            var cornerPref = configuredCornerRadius <= 0 ? DWMWCP_DONOTROUND
                           : configuredCornerRadius <= 6 ? DWMWCP_ROUNDSMALL
                           : DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DwmWindowCornerPreference, ref cornerPref, size);
        }
        catch
        {
            // Non-critical visual enhancement on older Windows builds.
        }
    }

    /// <summary>
    /// Applies an explicit rounded RectangleGeometry clip to the inner content element of a borderless Popup window
    /// so opaque children (headers, footers, banners) never paint square corners past the Border CornerRadius.
    /// </summary>
    public static void UpdateRoundedClip(FrameworkElement? contentElement, Border? rootBorder, bool isPopupShellMode)
    {
        if (contentElement == null || rootBorder == null)
            return;

        var width = contentElement.ActualWidth;
        var height = contentElement.ActualHeight;
        if (width <= 0 || height <= 0)
            return;

        if (!isPopupShellMode || rootBorder.CornerRadius.TopLeft <= 0)
        {
            contentElement.Clip = null;
            return;
        }

        var radius = Math.Max(0, rootBorder.CornerRadius.TopLeft - rootBorder.BorderThickness.Left);
        var geometry = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        geometry.Freeze();
        contentElement.Clip = geometry;
    }
}
