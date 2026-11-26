using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using NotificationsPro.Helpers;
using NotificationsPro.Services;
using WpfInput = System.Windows.Input;
using NotificationsPro.ViewModels;
using WinForms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;

namespace NotificationsPro.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsManager? _settingsManager;
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeLegacy = 19;
    private const int DwmWindowCornerPreference = 33;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;
    private const int DWMWCP_ROUNDSMALL = 3;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    public SettingsWindow(SettingsViewModel viewModel, SettingsManager? settingsManager = null)
    {
        InitializeComponent();
        DataContext = viewModel;
        _settingsManager = settingsManager;

        Loaded += OnLoaded;
        Closing += OnClosing;
        KeyDown += OnKeyDown;
        SizeChanged += OnSizeChanged;
        LocationChanged += OnLocationChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (IsPopupDisplayMode())
            return;

        ApplyWindowedTitleBarTheme();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (DataContext is SettingsViewModel vm)
            vm.FlushPendingSaveIfNeeded();
        RememberCurrentPosition();
        _settingsManager?.Save();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsPopupDisplayMode() && IsLoaded)
        {
            var bounds = App.CalculateSettingsPopupBounds(e.NewSize.Width, e.NewSize.Height, Left, Top);
            if (Math.Abs(bounds.Left - Left) > 0.5)
                Left = bounds.Left;
            if (Math.Abs(bounds.Top - Top) > 0.5)
                Top = bounds.Top;
        }

        RememberCurrentPosition();
    }

    private void OnLocationChanged(object? sender, EventArgs e)
    {
        RememberCurrentPosition();
    }

    private double _preCompactWidth = double.NaN;

    private void OnCompactToggleClicked(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel vm)
        {
            if (vm.CompactSettingsWindow)
            {
                // Toggled TO compact. Save current width if it's explicitly set.
                var explicitWidth = ReadLocalValue(WidthProperty);
                if (explicitWidth != DependencyProperty.UnsetValue)
                {
                    _preCompactWidth = (double)explicitWidth;
                }
                ClearValue(WidthProperty);
            }
            else
            {
                // Toggled FROM compact to large.
                ClearValue(WidthProperty);
                if (!double.IsNaN(_preCompactWidth))
                {
                    Width = _preCompactWidth;
                    _preCompactWidth = double.NaN;
                }
            }
        }
        else
        {
            ClearValue(WidthProperty);
        }
    }

    private sealed class Win32WindowOwner : WinForms.IWin32Window
    {
        public IntPtr Handle { get; }
        public Win32WindowOwner(IntPtr handle) => Handle = handle;
    }

    private void OnKeyDown(object sender, WpfInput.KeyEventArgs e)
    {
        var isEditingText = e.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase;

        // Ctrl+T sends a test notification
        if (e.Key == WpfInput.Key.T && WpfInput.Keyboard.Modifiers == WpfInput.ModifierKeys.Control)
        {
            if (DataContext is SettingsViewModel vm)
                vm.PreviewNotificationCommand.Execute(null);
            e.Handled = true;
        }
        // Ctrl+Z = Undo (skip while editing text so TextBox keeps native undo)
        else if (!isEditingText && e.Key == WpfInput.Key.Z && WpfInput.Keyboard.Modifiers == WpfInput.ModifierKeys.Control)
        {
            if (DataContext is SettingsViewModel vm && vm.UndoCommand.CanExecute(null))
                vm.UndoCommand.Execute(null);
            e.Handled = true;
        }
        // Ctrl+Y = Redo
        else if (!isEditingText && e.Key == WpfInput.Key.Y && WpfInput.Keyboard.Modifiers == WpfInput.ModifierKeys.Control)
        {
            if (DataContext is SettingsViewModel vm && vm.RedoCommand.CanExecute(null))
                vm.RedoCommand.Execute(null);
            e.Handled = true;
        }
        // Escape = Close settings window
        else if (e.Key == WpfInput.Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void OnTitleBarMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton == System.Windows.Input.MouseButton.Left)
        {
            this.DragMove();
        }
    }

    private double _lastPreviewHeight;

    private void OnPreviewExpanded(object sender, RoutedEventArgs e)
    {
        if (!this.IsLoaded) return;
        
        // Wait for layout to update so ActualHeight is populated
        this.Dispatcher.InvokeAsync(() =>
        {
            if (PreviewContainer.Visibility == Visibility.Visible && PreviewContainer.ActualHeight > 0)
            {
                this.Height += PreviewContainer.ActualHeight;
                _lastPreviewHeight = PreviewContainer.ActualHeight;
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void OnPreviewCollapsed(object sender, RoutedEventArgs e)
    {
        if (!this.IsLoaded) return;
        if (_lastPreviewHeight > 0)
        {
            this.Height -= _lastPreviewHeight;
            _lastPreviewHeight = 0;
        }
    }

    private void OnPickColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string propertyName }) return;
        if (DataContext == null) return;

        var property = DataContext.GetType().GetProperty(
            propertyName,
            BindingFlags.Instance | BindingFlags.Public);
        if (property == null || property.PropertyType != typeof(string)) return;

        var currentHex = property.GetValue(DataContext) as string ?? "#FFFFFF";
        var start = ParseHex(currentHex);

        using var dialog = new WinForms.ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
            Color = System.Drawing.Color.FromArgb(start.A, start.R, start.G, start.B)
        };

        // Lightweight IWin32Window handle wrapper avoids NativeWindow WndProc subclassing leaks.
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var result = hwnd != IntPtr.Zero
            ? dialog.ShowDialog(new Win32WindowOwner(hwnd))
            : dialog.ShowDialog();
        if (result != WinForms.DialogResult.OK)
            return;

        var selected = dialog.Color;
        var hex = $"#{selected.R:X2}{selected.G:X2}{selected.B:X2}";
        property.SetValue(DataContext, hex);
    }

    private void OnPickKeywordColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { DataContext: ViewModels.KeywordHighlightEntry entry }) return;
        if (DataContext is not ViewModels.SettingsViewModel vm) return;

        var start = ParseHex(entry.Color);
        using var dialog = new WinForms.ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
            Color = System.Drawing.Color.FromArgb(start.A, start.R, start.G, start.B)
        };

        var hwnd2 = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var result = hwnd2 != IntPtr.Zero
            ? dialog.ShowDialog(new Win32WindowOwner(hwnd2))
            : dialog.ShowDialog();
        if (result != WinForms.DialogResult.OK) return;

        var selected = dialog.Color;
        entry.Color = $"#{selected.R:X2}{selected.G:X2}{selected.B:X2}";
        vm.NotifyKeywordColorChanged();
    }

    private void OnPickChromaPreset(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string propertyName, CommandParameter: string colorValue }) return;
        if (DataContext == null) return;

        var property = DataContext.GetType().GetProperty(
            propertyName,
            BindingFlags.Instance | BindingFlags.Public);
        if (property == null || property.PropertyType != typeof(string)) return;

        property.SetValue(DataContext, colorValue);
    }

    private static MediaColor ParseHex(string hex)
    {
        try
        {
            return (MediaColor)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            return System.Windows.Media.Colors.White;
        }
    }

    private void ApplyWindowedTitleBarTheme()
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            var bgHex = _settingsManager?.Settings.SettingsWindowBg ?? "#111111";
            var useDarkTitleBar = ContrastHelper.GetContrastRatio("#FFFFFF", bgHex)
                >= ContrastHelper.GetContrastRatio("#000000", bgHex);
            var enabled = useDarkTitleBar ? 1 : 0;
            var size = Marshal.SizeOf<int>();
            var result = DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref enabled, size);
            if (result != 0)
            {
                // Fallback for older Windows builds.
                DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkModeLegacy, ref enabled, size);
            }

            // Apply DWM corner preference based on settings radius
            var radius = _settingsManager?.Settings.SettingsWindowCornerRadius ?? 12;
            var cornerPref = radius <= 0 ? DWMWCP_DONOTROUND
                           : radius <= 6 ? DWMWCP_ROUNDSMALL
                           : DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DwmWindowCornerPreference, ref cornerPref, size);
        }
        catch
        {
            // Non-critical visual enhancement.
        }
    }

    public bool IsPopupShellMode => WindowStyle == WindowStyle.None;

    public string? GetSelectedTabHeader()
    {
        if (MainTabControl.SelectedItem is not TabItem tabItem)
            return null;

        var headerText = SettingsTabNavigationHelper.GetHeaderText(tabItem.Header);
        return string.IsNullOrWhiteSpace(headerText) ? null : headerText;
    }

    public void RefreshChromeFromCurrentSettings()
    {
        if (!IsLoaded || IsPopupShellMode)
            return;

        ApplyWindowedTitleBarTheme();
    }

    public void NavigateToTab(string tabHeader)
    {
        var index = SettingsTabNavigationHelper.FindTabIndexByHeader(MainTabControl.Items, tabHeader);
        if (index >= 0)
        {
            MainTabControl.SelectedIndex = index;
        }
    }

    private bool IsPopupDisplayMode()
    {
        if (_settingsManager == null)
            return WindowStyle == WindowStyle.None;

        return string.Equals(_settingsManager.Settings.SettingsDisplayMode, "Popup", StringComparison.OrdinalIgnoreCase)
               || WindowStyle == WindowStyle.None;
    }

    private void RememberCurrentPosition()
    {
        if (_settingsManager == null)
            return;

        if (!double.IsFinite(Left) || !double.IsFinite(Top))
            return;

        _settingsManager.Settings.SettingsWindowLeft = Left;
        _settingsManager.Settings.SettingsWindowTop = Top;
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnOpenBuyMeACoffeeClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://buymeacoffee.com/lwytch") { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch failures if no browser handler is registered.
        }
    }

    private void OnRequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            if (e.Uri != null
                && (string.Equals(e.Uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(e.Uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            {
                Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            }
            e.Handled = true;
        }
        catch
        {
            e.Handled = true;
        }
    }
}
