using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using NotificationsPro.ViewModels;
using MediaColor = System.Windows.Media.Color;
using WpfInput = System.Windows.Input;

namespace NotificationsPro.Views;

public partial class WelcomeSetupWindow : Window
{
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeLegacy = 19;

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
        if (IsPopupShellMode)
            return;

        ApplyTitleBarTheme();
    }

    private void OnRequestClose(bool completed)
    {
        if (IsLoaded)
            Close();
    }

    private void OnTitleBarMouseDown(object sender, WpfInput.MouseButtonEventArgs e)
    {
        if (e.ChangedButton == WpfInput.MouseButton.Left)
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
            if (Application.Current?.Resources["WindowBgBrush"] is System.Windows.Media.SolidColorBrush bgBrush)
            {
                MediaColor c = bgBrush.Color;
                var luma = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
                useDark = luma < 0.5;
            }

            var value = useDark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref value, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkModeLegacy, ref value, sizeof(int));
        }
        catch
        {
            // Ignore DWM styling errors on older Windows builds.
        }
    }
}
