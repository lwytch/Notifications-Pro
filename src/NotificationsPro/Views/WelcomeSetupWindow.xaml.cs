using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using NotificationsPro.ViewModels;
using MediaColor = System.Windows.Media.Color;
using WpfInput = System.Windows.Input;

namespace NotificationsPro.Views;

public partial class WelcomeSetupWindow : Window
{
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeLegacy = 19;
    private const int DwmWindowCornerPreference = 33;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;
    private const int DWMWCP_ROUNDSMALL = 3;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    public bool IsPopupShellMode => WindowStyle == WindowStyle.None;

    public WelcomeSetupWindow(WelcomeSetupViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.RequestClose += OnRequestClose;
        Loaded += OnLoaded;
        KeyDown += OnKeyDown;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateRoundedClip();

        if (IsPopupShellMode)
            return;

        ApplyTitleBarTheme();
    }

    private void OnRootBorderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateRoundedClip();
    }

    private void UpdateRoundedClip()
    {
        if (RootContentGrid == null || RootBorder == null)
            return;

        var width = RootContentGrid.ActualWidth;
        var height = RootContentGrid.ActualHeight;
        if (width <= 0 || height <= 0)
            return;

        if (!IsPopupShellMode || RootBorder.CornerRadius.TopLeft <= 0)
        {
            RootContentGrid.Clip = null;
            return;
        }

        // WPF Border.ClipToBounds clips to a rectangle, not CornerRadius; apply an explicit
        // rounded RectangleGeometry clip so opaque headers/footers never paint square corners.
        var radius = Math.Max(0, RootBorder.CornerRadius.TopLeft - RootBorder.BorderThickness.Left);
        var geometry = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        geometry.Freeze();
        RootContentGrid.Clip = geometry;
    }

    private void OnRequestClose(bool completed)
    {
        if (IsLoaded)
            Close();
    }

    private void OnTitleBarMouseDown(object sender, WpfInput.MouseButtonEventArgs e)
    {
        if (e.ChangedButton == WpfInput.MouseButton.Left && e.LeftButton == WpfInput.MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnKeyDown(object sender, WpfInput.KeyEventArgs e)
    {
        if (e.Key == WpfInput.Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void ApplyTitleBarTheme()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            var useDark = true;
            if (Application.Current?.Resources["WindowBgBrush"] is SolidColorBrush bgBrush)
            {
                MediaColor c = bgBrush.Color;
                var luma = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
                useDark = luma < 0.5;
            }

            var value = useDark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref value, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkModeLegacy, ref value, sizeof(int));

            var radius = RootBorder?.CornerRadius.TopLeft ?? 0;
            var cornerPref = radius <= 0 ? DWMWCP_DONOTROUND
                           : radius <= 6 ? DWMWCP_ROUNDSMALL
                           : DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DwmWindowCornerPreference, ref cornerPref, sizeof(int));
        }
        catch
        {
            // Ignore DWM styling errors on older Windows builds.
        }
    }
}
