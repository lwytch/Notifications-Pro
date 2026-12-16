using System.Runtime.InteropServices;
using WinForms = System.Windows.Forms;

namespace NotificationsPro.Helpers;

internal static class MonitorLabelHelper
{
    // DISPLAY_DEVICEW and DEVMODEW need their full native sizes, including unused fields.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Size = 840)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
    }

    [StructLayout(LayoutKind.Explicit, Size = 220)]
    private struct DeviceMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(172)] public int Width;
        [FieldOffset(176)] public int Height;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string device, int index, ref DisplayDevice info, int flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string device, int mode, ref DeviceMode info);

    internal static string GetLabel(WinForms.Screen screen, int index)
    {
        const int DisplayDeviceActive = 1;
        const int EnumCurrentSettings = -1;
        var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        string? name = null;
        for (var i = 0; EnumDisplayDevices(screen.DeviceName, i, ref device, 0); i++)
        {
            if ((device.StateFlags & DisplayDeviceActive) == 0)
                continue;

            name = device.DeviceString;
            break;
        }

        // Screen.Bounds can be DPI-virtualized. The current display mode uses physical pixels.
        var mode = new DeviceMode { Size = (ushort)Marshal.SizeOf<DeviceMode>() };
        if (!EnumDisplaySettings(screen.DeviceName, EnumCurrentSettings, ref mode))
            mode = default;

        return Format(index, name, mode.Width, mode.Height, screen.Primary);
    }

    internal static string Format(int index, string? name, int width, int height, bool primary)
    {
        name = name?.Trim();
        var label = $"Monitor {index + 1}";
        if (!string.IsNullOrEmpty(name) && !name.Equals("Generic PnP Monitor", StringComparison.OrdinalIgnoreCase)
            && !name.Equals("Generic Non-PnP Monitor", StringComparison.OrdinalIgnoreCase))
            label += $" – {name}";
        if (width > 0 && height > 0)
            label += $" ({width} × {height})";
        return primary ? label + " · Primary" : label;
    }
}
