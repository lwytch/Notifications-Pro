using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace NotificationsPro.Helpers;

/// <summary>
/// Converts WinForms physical-pixel monitor/cursor coordinates to and from WPF DIPs
/// using per-monitor DPI so 4K/5K and mixed-DPI setups position accurately.
/// </summary>
public static class DpiCoordinateHelper
{
    private const uint MonitorDefaultToNearest = 0x00000002;
    private const int MdtEffectiveDpi = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    public static (double ScaleX, double ScaleY) GetMonitorScale(WinForms.Screen screen)
    {
        try
        {
            var center = new POINT
            {
                X = screen.Bounds.Left + (screen.Bounds.Width / 2),
                Y = screen.Bounds.Top + (screen.Bounds.Height / 2)
            };
            var hMonitor = MonitorFromPoint(center, MonitorDefaultToNearest);
            if (hMonitor != IntPtr.Zero && GetDpiForMonitor(hMonitor, MdtEffectiveDpi, out var dpiX, out var dpiY) == 0)
            {
                var scaleX = dpiX > 0 ? Math.Clamp(dpiX / 96.0, 1.0, 5.0) : 1.0;
                var scaleY = dpiY > 0 ? Math.Clamp(dpiY / 96.0, 1.0, 5.0) : 1.0;
                return (scaleX, scaleY);
            }
        }
        catch
        {
            // Fall back to 1.0 on older platforms or headless test environments.
        }

        return (1.0, 1.0);
    }

    public static (double ScaleX, double ScaleY) GetVisualScale(Visual? visual)
    {
        if (visual != null)
        {
            try
            {
                var source = PresentationSource.FromVisual(visual);
                if (source?.CompositionTarget != null)
                {
                    var m = source.CompositionTarget.TransformToDevice;
                    var sx = double.IsFinite(m.M11) && m.M11 > 0 ? m.M11 : 1.0;
                    var sy = double.IsFinite(m.M22) && m.M22 > 0 ? m.M22 : 1.0;
                    return (sx, sy);
                }
            }
            catch
            {
                // Fall back to primary monitor DPI.
            }
        }

        var primary = WinForms.Screen.PrimaryScreen;
        return primary != null ? GetMonitorScale(primary) : (1.0, 1.0);
    }

    public static Rect ScaleRectToDips(Drawing.Rectangle physicalRect, double scaleX, double scaleY)
    {
        var safeX = double.IsFinite(scaleX) && scaleX > 0 ? scaleX : 1.0;
        var safeY = double.IsFinite(scaleY) && scaleY > 0 ? scaleY : 1.0;
        return new Rect(
            physicalRect.Left / safeX,
            physicalRect.Top / safeY,
            physicalRect.Width / safeX,
            physicalRect.Height / safeY);
    }

    public static Rect ScaleRectToDips(Drawing.Rectangle physicalRect, double originScaleX, double originScaleY, double sizeScaleX, double sizeScaleY)
    {
        var safeOriginX = double.IsFinite(originScaleX) && originScaleX > 0 ? originScaleX : 1.0;
        var safeOriginY = double.IsFinite(originScaleY) && originScaleY > 0 ? originScaleY : 1.0;
        var safeSizeX = double.IsFinite(sizeScaleX) && sizeScaleX > 0 ? sizeScaleX : safeOriginX;
        var safeSizeY = double.IsFinite(sizeScaleY) && sizeScaleY > 0 ? sizeScaleY : safeOriginY;

        return new Rect(
            physicalRect.Left / safeOriginX,
            physicalRect.Top / safeOriginY,
            physicalRect.Width / safeSizeX,
            physicalRect.Height / safeSizeY);
    }

    public static Drawing.Point ScalePointToPhysical(System.Windows.Point dipPoint, double scaleX, double scaleY)
    {
        return ScalePointToPhysical(dipPoint.X, dipPoint.Y, scaleX, scaleY);
    }

    public static Drawing.Point ScalePointToPhysical(double xDip, double yDip, double scaleX, double scaleY)
    {
        var safeX = double.IsFinite(scaleX) && scaleX > 0 ? scaleX : 1.0;
        var safeY = double.IsFinite(scaleY) && scaleY > 0 ? scaleY : 1.0;
        return new Drawing.Point(
            SafeRoundToInt(xDip * safeX),
            SafeRoundToInt(yDip * safeY));
    }

    public static Drawing.Rectangle ScaleRectToPhysical(Rect dipRect, double scaleX, double scaleY)
    {
        return ScaleRectToPhysical(dipRect.Left, dipRect.Top, dipRect.Width, dipRect.Height, scaleX, scaleY);
    }

    public static Drawing.Rectangle ScaleRectToPhysical(double leftDip, double topDip, double widthDip, double heightDip, double scaleX, double scaleY)
    {
        var safeX = double.IsFinite(scaleX) && scaleX > 0 ? scaleX : 1.0;
        var safeY = double.IsFinite(scaleY) && scaleY > 0 ? scaleY : 1.0;
        return new Drawing.Rectangle(
            SafeRoundToInt(leftDip * safeX),
            SafeRoundToInt(topDip * safeY),
            Math.Max(1, SafeRoundToInt(widthDip * safeX)),
            Math.Max(1, SafeRoundToInt(heightDip * safeY)));
    }

    public static Rect GetWorkAreaDip(int monitorIndex, Visual? visual = null)
    {
        var screens = WinForms.Screen.AllScreens;
        if (screens.Length == 0)
            return SystemParameters.WorkArea;

        var screen = monitorIndex >= 0 && monitorIndex < screens.Length
            ? screens[monitorIndex]
            : (WinForms.Screen.PrimaryScreen ?? screens[0]);

        return GetWorkAreaDip(screen, visual);
    }

    public static Rect GetWorkAreaDip(WinForms.Screen screen, Visual? visual = null)
    {
        var (scaleX, scaleY) = GetVisualScale(visual);
        return ScaleRectToDips(screen.WorkingArea, scaleX, scaleY);
    }

    public static Rect GetBoundsDip(WinForms.Screen screen, Visual? visual = null)
    {
        var (scaleX, scaleY) = GetVisualScale(visual);
        return ScaleRectToDips(screen.Bounds, scaleX, scaleY);
    }

    /// <summary>
    /// Computes the snapped physical window position during a Win32 WM_MOVING drag across one or more monitors.
    /// Uses a single consistent visual DPI scale for both the window rect and target monitor work area so
    /// mixed-DPI and negative-coordinate multi-monitor seams align cleanly without clipping or sticking.
    /// </summary>
    public static Drawing.Rectangle SnapPhysicalWindowRectToWorkArea(
        Drawing.Rectangle windowPhysicalRect,
        Drawing.Rectangle targetWorkAreaPhysical,
        double visualScaleX,
        double visualScaleY,
        double snapDistanceDip)
    {
        if (windowPhysicalRect.Width <= 0 || windowPhysicalRect.Height <= 0)
            return windowPhysicalRect;

        var safeScaleX = double.IsFinite(visualScaleX) && visualScaleX > 0 ? Math.Max(0.5, visualScaleX) : 1.0;
        var safeScaleY = double.IsFinite(visualScaleY) && visualScaleY > 0 ? Math.Max(0.5, visualScaleY) : 1.0;

        var windowDip = ScaleRectToDips(windowPhysicalRect, safeScaleX, safeScaleY);
        var workAreaDip = ScaleRectToDips(targetWorkAreaPhysical, safeScaleX, safeScaleY);
        var snapped = SnapHelper.SnapToEdges(
            windowDip.Left,
            windowDip.Top,
            windowDip.Width,
            windowDip.Height,
            workAreaDip,
            snapDistanceDip);

        if (Math.Abs(snapped.X - windowDip.Left) <= 0.5 && Math.Abs(snapped.Y - windowDip.Top) <= 0.5)
            return windowPhysicalRect;

        return new Drawing.Rectangle(
            SafeRoundToInt(snapped.X * safeScaleX),
            SafeRoundToInt(snapped.Y * safeScaleY),
            windowPhysicalRect.Width,
            windowPhysicalRect.Height);
    }

    internal static Drawing.Rectangle GetUnsnappedDragRect(
        Drawing.Rectangle proposed, Drawing.Point cursor, ref Drawing.Size? grabOffset)
    {
        // Keep the original grab point even if Windows proposes the last snapped rect
        // plus a small delta. Use the current size in case the monitor DPI changed.
        grabOffset ??= new Drawing.Size(cursor.X - proposed.X, cursor.Y - proposed.Y);
        return new Drawing.Rectangle(cursor - grabOffset.Value, proposed.Size);
    }

    public static WinForms.Screen GetScreenFromDipPoint(double xDip, double yDip, Visual? visual = null)
    {
        var (scaleX, scaleY) = GetVisualScale(visual);
        var physicalPoint = ScalePointToPhysical(xDip, yDip, scaleX, scaleY);
        return WinForms.Screen.FromPoint(physicalPoint);
    }

    public static WinForms.Screen GetScreenFromDipRect(double leftDip, double topDip, double widthDip, double heightDip, Visual? visual = null)
    {
        var (scaleX, scaleY) = GetVisualScale(visual);
        var physicalRect = ScaleRectToPhysical(leftDip, topDip, widthDip, heightDip, scaleX, scaleY);
        return WinForms.Screen.FromRectangle(physicalRect);
    }

    public static double? GetPrimaryWorkAreaHeightDip()
    {
        var primary = WinForms.Screen.PrimaryScreen;
        if (primary == null)
            return null;

        return GetWorkAreaDip(primary).Height;
    }

    private static int SafeRoundToInt(double value)
    {
        if (!double.IsFinite(value))
            return 0;

        return (int)Math.Round(Math.Clamp(value, int.MinValue / 2.0, int.MaxValue / 2.0));
    }
}
