using System.Windows;
using NotificationsPro.Helpers;
using NotificationsPro.ViewModels;
using WpfInput = System.Windows.Input;

namespace NotificationsPro.Views;

public partial class WelcomeSetupWindow : Window
{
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

        var configuredRadius = DataContext is WelcomeSetupViewModel vm
            ? vm.ConfiguredCornerRadius
            : 20.0;
        WindowChromeHelper.ApplyWindowedChrome(this, null, configuredRadius);
    }

    private void OnRootBorderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateRoundedClip();
    }

    private void UpdateRoundedClip()
    {
        WindowChromeHelper.UpdateRoundedClip(RootContentGrid, RootBorder, IsPopupShellMode);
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
}
