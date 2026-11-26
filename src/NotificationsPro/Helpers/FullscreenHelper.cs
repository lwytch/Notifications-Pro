using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using WinForms = System.Windows.Forms;

namespace NotificationsPro.Helpers;

/// <summary>
/// Detects whether a fullscreen application is currently running in the foreground.
/// Used by Presentation Mode to auto-enable DND.
/// </summary>
public static class FullscreenHelper
{
    private static readonly Dictionary<string, string[]> FriendlyProcessAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PowerPoint"] = new[] { "POWERPNT", "PowerPoint" },
        ["Microsoft Teams"] = new[] { "ms-teams", "Teams", "Microsoft Teams" },
        ["Teams"] = new[] { "ms-teams", "Teams" },
        ["Zoom"] = new[] { "Zoom" }
    };

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    /// <summary>
    /// Returns the process name of the foreground app if it is running fullscreen,
    /// or null if no fullscreen app is detected.
    /// </summary>
    public static string? GetFullscreenAppName()
    {
        var info = GetFullscreenWindowInfo();
        return info?.ProcessName;
    }

    private static (string ProcessName, string WindowTitle)? GetFullscreenWindowInfo()
    {
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return null;

            if (!GetWindowRect(hwnd, out var rect)) return null;

            var screen = WinForms.Screen.FromHandle(hwnd);
            if (!IsRectFullscreenOnMonitor(rect.Left, rect.Top, rect.Right, rect.Bottom, screen.Bounds))
                return null;

            GetWindowThreadProcessId(hwnd, out var processId);
            if (processId == 0) return null;

            using var process = Process.GetProcessById((int)processId);
            var processName = process.ProcessName;
            var windowTitle = ReadWindowTitle(hwnd);
            return (processName, windowTitle);
        }
        catch
        {
            return null;
        }
    }

    internal static bool IsRectFullscreenOnMonitor(int left, int top, int right, int bottom, System.Drawing.Rectangle monitorBounds)
    {
        var windowWidth = right - left;
        var windowHeight = bottom - top;
        const int tolerance = 2;

        return Math.Abs(left - monitorBounds.Left) <= tolerance
            && Math.Abs(top - monitorBounds.Top) <= tolerance
            && windowWidth >= monitorBounds.Width - tolerance
            && windowHeight >= monitorBounds.Height - tolerance;
    }

    private static string ReadWindowTitle(IntPtr hwnd)
    {
        try
        {
            var length = GetWindowTextLength(hwnd);
            if (length <= 0)
                return string.Empty;

            var sb = new StringBuilder(Math.Min(length + 1, 512));
            return GetWindowText(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Checks if the foreground fullscreen app matches any of the configured presentation app names
    /// (by executable process name, known Windows process alias, or foreground window title).
    /// </summary>
    public static bool IsPresentationAppFullscreen(IEnumerable<string> presentationApps)
    {
        var info = GetFullscreenWindowInfo();
        if (info == null) return false;

        return MatchesPresentationApp(info.Value.ProcessName, info.Value.WindowTitle, presentationApps);
    }

    internal static bool MatchesPresentationApp(string? processName, string? windowTitle, IEnumerable<string> presentationApps)
    {
        var normalizedProcess = processName?.Trim() ?? string.Empty;
        var normalizedTitle = windowTitle?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(normalizedProcess) && string.IsNullOrEmpty(normalizedTitle))
            return false;

        foreach (var app in presentationApps)
        {
            var trimmed = app?.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
                continue;

            if (!string.IsNullOrEmpty(normalizedProcess)
                && normalizedProcess.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(normalizedTitle)
                && normalizedTitle.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (FriendlyProcessAliases.TryGetValue(trimmed, out var aliases))
            {
                foreach (var alias in aliases)
                {
                    if ((!string.IsNullOrEmpty(normalizedProcess) && normalizedProcess.Contains(alias, StringComparison.OrdinalIgnoreCase))
                        || (!string.IsNullOrEmpty(normalizedTitle) && normalizedTitle.Contains(alias, StringComparison.OrdinalIgnoreCase)))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }
}
