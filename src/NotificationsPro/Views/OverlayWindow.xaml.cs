using System.ComponentModel;
using System.Collections.Specialized;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.IO;
using System.Threading.Tasks;
using NotificationsPro.Helpers;
using NotificationsPro.Models;
using NotificationsPro.Services;
using NotificationsPro.ViewModels;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace NotificationsPro.Views;

public partial class OverlayWindow : Window
{
    private readonly SettingsManager _settingsManager;
    private readonly BackgroundImageService _backgroundImageService = new();
    private HwndSource? _hwndSource;
    private bool _hookInstalled;
    private bool _isInternalMove;
    private bool _anchorToRightEdge;
    private bool _anchorToBottomEdge;
    private bool _ncMouseDownTracked;
    private bool _dragOccurredSinceMouseDown;
    private bool _isHoveringOverlay;
    private DispatcherTimer? _hoverCheckTimer;
    private DispatcherTimer? _hudHideTimer;
    private bool _isDirectResizing;
    private bool _directResizeAffectsHeight;
    private bool _isInWin32MoveSizeLoop;
    private int _dragStartMonitorIndex;
    private Drawing.Size? _snapGrabOffset;
    private bool _fitPassPending;
    private ContextMenu? _activeContextMenu;
    private NotifyCollectionChangedEventHandler? _visibleNotificationsChangedHandler;
    private Drawing.Point _dragStartCursorPhysical;
    private double _dragStartLeft;
    private double _dragStartTop;
    private double _dragStartWidth;
    private double _dragStartHeight;
    private double _dragActiveWidth;
    private double _dragActiveHeight;
    private Rect _dragWorkArea;
    private (double ScaleX, double ScaleY) _dragScale = (1.0, 1.0);
    private string _lastHighlightVisualSignature = string.Empty;

    // Win32 messages
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int WM_NCLBUTTONUP = 0x00A2;
    private const int WM_NCLBUTTONDBLCLK = 0x00A3;
    private const int WM_NCRBUTTONDOWN = 0x00A4;
    private const int WM_NCRBUTTONUP = 0x00A5;
    private const int WM_NCMOUSEMOVE = 0x00A0;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int WM_MOVING = 0x0216;
    private const int WM_ENTERSIZEMOVE = 0x0231;
    private const int WM_EXITSIZEMOVE = 0x0232;
    private const int HTCLIENT = 1;
    private const int HTTRANSPARENT = -1;
    private const int HTCAPTION = 2;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const double OverlayMargin = 16;
    private const double OuterContentMargin = 8;

    [StructLayout(LayoutKind.Sequential)]
    private struct Win32Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int nIndex, int dwNewLong);

    public event Action<bool>? ResizeModeChanged;
    public bool IsResizeModeActive => DataContext is OverlayViewModel vm && vm.IsResizeModeActive;

    public OverlayWindow(OverlayViewModel viewModel, SettingsManager settingsManager)
    {
        InitializeComponent();
        DataContext = viewModel;
        _settingsManager = settingsManager;

        // SourceInitialized fires when the HWND is created — the EARLIEST point
        // we can install the Win32 hook. Loaded fires AFTER the window is shown.
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        LocationChanged += OnLocationChanged;
        SizeChanged += OnSizeChanged;
        PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
        PreviewMouseRightButtonUp += OnPreviewMouseRightButtonUp;
        PreviewMouseWheel += OnPreviewMouseWheel;
        PreviewKeyDown += OnPreviewKeyDown;
        MouseMove += (_, _) => NotifyOverlayHoverActive();
    }

    public void SetResizeMode(bool enabled)
    {
        if (DataContext is not OverlayViewModel vm)
            return;

        var target = enabled && vm.CanEnableResizeMode;
        if (vm.IsResizeModeActive == target)
        {
            if (target)
                UpdateResizeModeBarText();
            return;
        }

        vm.IsResizeModeActive = target;
        if (target)
        {
            UpdateResizeModeBarText();
        }
        else if (!_isDirectResizing)
        {
            ResizeGuideBorder.Visibility = Visibility.Collapsed;
        }

        ResizeModeChanged?.Invoke(vm.IsResizeModeActive);
    }

    public void ToggleResizeMode()
    {
        SetResizeMode(!IsResizeModeActive);
    }

    private void OnExitResizeModeClick(object sender, RoutedEventArgs e)
    {
        SetResizeMode(false);
        e.Handled = true;
    }

    private void OnCloseSearchBarClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is OverlayViewModel vm)
        {
            vm.SearchText = string.Empty;
            vm.IsSearchVisible = false;
        }
        e.Handled = true;
    }

    private void OnCardAccentSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is Border accentBorder && accentBorder.Child is FrameworkElement cardContent)
        {
            WindowChromeHelper.UpdateCardRoundedClip(cardContent, accentBorder);
        }
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape)
        {
            if (IsResizeModeActive)
            {
                SetResizeMode(false);
                e.Handled = true;
            }
            else if (DataContext is OverlayViewModel vm && vm.IsSearchVisible)
            {
                vm.SearchText = string.Empty;
                vm.IsSearchVisible = false;
                e.Handled = true;
            }
        }
    }

    private void UpdateResizeModeBarText(double? liveWidth = null, double? liveHeight = null)
    {
        if (ResizeModeBarText == null)
            return;

        var width = Math.Round(liveWidth ?? ResolveDimension(ActualWidth, Width, MinWidth, _settingsManager.Settings.OverlayWidth));
        var height = Math.Round(liveHeight ?? ResolveDimension(ActualHeight, Height, 120, _settingsManager.Settings.OverlayMaxHeight));
        var verticalOuterMargin = GetVerticalOuterMargin(_settingsManager.Settings);
        var est = OverlayFitCalculator.EstimateCardCapacity(Math.Max(120, height - verticalOuterMargin), _settingsManager.Settings);
        var unit = est == 1 ? "card" : "cards";
        ResizeModeBarText.Text = $"{width:0} × {height:0}px · ~{est} {unit}";
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        EnsureWindowHook();
    }

    private void EnsureWindowHook()
    {
        if (_hookInstalled) return;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        _hwndSource = HwndSource.FromHwnd(hwnd);
        if (_hwndSource == null) return;

        _hwndSource.AddHook(WndProc);
        _hookInstalled = true;
    }

    /// <summary>
    /// Win32 message hook. Empty interior space has rendered alpha = 0 so Windows natively
    /// passes clicks straight through to desktop/apps underneath. Solid interactive controls
    /// (resize grips, scrollbar, search box) return HTCLIENT, while notification cards, the
    /// idle placeholder, overflow badge, and chroma-key surfaces return HTCAPTION so dragging
    /// moves the overlay and right-clicking opens the overlay context menu.
    /// </summary>
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_NCHITTEST:
                if (_settingsManager.Settings.ClickThrough)
                {
                    handled = true;
                    return (IntPtr)HTTRANSPARENT;
                }

                if (IsInteractiveClientElementHit(lParam))
                {
                    handled = true;
                    return (IntPtr)HTCLIENT;
                }

                handled = true;
                return (IntPtr)HTCAPTION;

            case WM_ENTERSIZEMOVE:
                _snapGrabOffset = null;
                _isInWin32MoveSizeLoop = true;
                _dragStartMonitorIndex = _settingsManager.Settings.MonitorIndex;
                break;

            case WM_MOVING:
                HandleWin32Moving(lParam);
                break;

            case WM_EXITSIZEMOVE:
                if (_isInWin32MoveSizeLoop)
                {
                    _isInWin32MoveSizeLoop = false;
                    FinalizeWin32MoveSize();
                }
                break;

            case WM_NCLBUTTONDBLCLK:
                // Prevent maximize on double-click
                handled = true;
                return IntPtr.Zero;

            case WM_NCLBUTTONDOWN:
                _ncMouseDownTracked = true;
                _dragOccurredSinceMouseDown = false;
                break;

            case WM_NCLBUTTONUP:
                if (_ncMouseDownTracked && !_dragOccurredSinceMouseDown)
                {
                    var clickScreenPoint = GetScreenPointFromLParam(lParam);
                    if (IsOverflowBadgeHit(clickScreenPoint))
                    {
                        HandleOverflowBadgeClick();
                        handled = true;
                        _ncMouseDownTracked = false;
                        return IntPtr.Zero;
                    }

                    var clickItem = FindNotificationAtScreenPoint(clickScreenPoint);
                    if (clickItem != null && DataContext is OverlayViewModel clickVm)
                    {
                        clickVm.Queue.DismissNotification(clickItem);
                        handled = true;
                        _ncMouseDownTracked = false;
                        return IntPtr.Zero;
                    }
                }
                _ncMouseDownTracked = false;
                break;

            case WM_NCRBUTTONDOWN:
                // Suppress default non-client right-button handling so WM_NCRBUTTONUP cleanly opens our menu.
                handled = true;
                return IntPtr.Zero;

            case WM_NCRBUTTONUP:
                ShowCardContextMenu(GetScreenPointFromLParam(lParam));
                handled = true;
                return IntPtr.Zero;

            case WM_NCMOUSEMOVE:
                NotifyOverlayHoverActive();
                break;

            case WM_MOUSEWHEEL:
                if (TryPointFromScreen(GetScreenPointFromLParam(lParam), out var wheelPoint)
                    && TryHandleOverlayMouseWheel(wheelPoint, GetWheelDeltaFromWParam(wParam)))
                {
                    handled = true;
                    return IntPtr.Zero;
                }
                break;
        }

        return IntPtr.Zero;
    }

    private void HandleWin32Moving(IntPtr lParam)
    {
        if (lParam == IntPtr.Zero || _isInternalMove || _isDirectResizing)
            return;

        if (!_settingsManager.Settings.SnapToEdges || _settingsManager.Settings.FullscreenOverlayMode)
            return;

        try
        {
            var rect = Marshal.PtrToStructure<Win32Rect>(lParam);
            var physWidth = rect.Right - rect.Left;
            var physHeight = rect.Bottom - rect.Top;
            if (physWidth <= 0 || physHeight <= 0)
                return;

            var windowPhysical = new Drawing.Rectangle(rect.Left, rect.Top, physWidth, physHeight);
            // Use the free drag position to select the monitor before applying edge snapping.
            if (_isInWin32MoveSizeLoop && WinForms.Control.MouseButtons.HasFlag(WinForms.MouseButtons.Left))
            {
                windowPhysical = DpiCoordinateHelper.GetUnsnappedDragRect(
                    windowPhysical, WinForms.Cursor.Position, ref _snapGrabOffset);
            }

            var targetScreen = WinForms.Screen.FromRectangle(windowPhysical);
            var (scaleX, scaleY) = DpiCoordinateHelper.GetVisualScale(this);

            var snappedPhysical = DpiCoordinateHelper.SnapPhysicalWindowRectToWorkArea(
                windowPhysical,
                targetScreen.WorkingArea,
                scaleX,
                scaleY,
                _settingsManager.Settings.SnapDistance);

            if (snappedPhysical.Left != rect.Left || snappedPhysical.Top != rect.Top)
            {
                rect.Left = snappedPhysical.Left;
                rect.Top = snappedPhysical.Top;
                rect.Right = snappedPhysical.Left + physWidth;
                rect.Bottom = snappedPhysical.Top + physHeight;
                Marshal.StructureToPtr(rect, lParam, fDeleteOld: false);
            }
        }
        catch
        {
            // Keep default Win32 move behavior if coordinate conversion fails.
        }
    }

    private void FinalizeWin32MoveSize()
    {
        if (_isInternalMove || _settingsManager.Settings.FullscreenOverlayMode)
            return;

        UpdateEdgeAnchors();
        _settingsManager.Settings.OverlayLeft = Left;
        _settingsManager.Settings.OverlayTop = Top;
        var currentMonitor = GetCurrentMonitorIndex();
        _settingsManager.Settings.MonitorIndex = currentMonitor;

        if (currentMonitor != _dragStartMonitorIndex)
        {
            ApplyWindowSizingMode(_settingsManager.Settings);
            ApplyEffectiveMaxHeight(_settingsManager.Settings);
            TryApplySingleLineAutoFullWidth(_settingsManager.Settings);
            ClampToCurrentWorkArea();
            UpdateEdgeAnchors();
            ScheduleMeasuredFitPass();
            _settingsManager.Settings.OverlayLeft = Left;
            _settingsManager.Settings.OverlayTop = Top;
        }
    }

    private void HandleOverflowBadgeClick()
    {
        if (DataContext is not OverlayViewModel vm || !vm.Queue.HasOverflow)
            return;

        var currentLimit = Math.Max(1, _settingsManager.Settings.MaxVisibleNotifications);
        var suggestedLimit = Math.Min(AppSettings.MaxVisibleNotificationsUpperBound, currentLimit + vm.Queue.OverflowCount);

        if (suggestedLimit > currentLimit)
        {
            var result = System.Windows.MessageBox.Show(
                $"{vm.Queue.OverflowCount} notification(s) were not shown because the visible limit is currently {currentLimit}.\n\n" +
                "The scrollbar only helps when the currently visible cards exceed the overlay height. Notifications beyond the visible limit are discarded immediately for privacy, so they cannot be expanded later.\n\n" +
                $"Increase the visible limit to {suggestedLimit} for future notifications?",
                "Overflow Summary",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (result != MessageBoxResult.Yes)
                return;

            var updated = _settingsManager.Settings.Clone();
            updated.MaxVisibleNotifications = suggestedLimit;
            _settingsManager.Apply(updated);
            return;
        }

        System.Windows.MessageBox.Show(
            $"{vm.Queue.OverflowCount} notification(s) were not shown while the overlay was already at its maximum retained limit of {AppSettings.MaxVisibleNotificationsUpperBound}.\n\n" +
            "The scrollbar only helps when the currently visible cards exceed the overlay height. Notifications beyond the visible limit are discarded immediately for privacy, so they cannot be expanded later.",
            "Overflow Summary",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Some systems do not yield a valid HwndSource during SourceInitialized.
        EnsureWindowHook();

        var settings = _settingsManager.Settings;

        if (settings.OverlayLeft == null || settings.OverlayTop == null)
        {
            var workArea = GetWorkAreaForMonitorIndex(settings.MonitorIndex);
            var pos = SnapHelper.GetDefaultPosition(Width, ActualHeight, workArea);
            Left = pos.X;
            Top = pos.Y;
        }
        else
        {
            Left = settings.OverlayLeft.Value;
            Top = settings.OverlayTop.Value;
        }

        ApplyWindowSizingMode(settings);
        ApplyFullscreenOverlayMode(settings);

        if (!settings.FullscreenOverlayMode)
        {
            ApplyEffectiveMaxHeight(settings);
            TryApplySingleLineAutoFullWidth(settings);
            ClampToCurrentWorkArea();
            UpdateEdgeAnchors();
            UpdateContentVerticalAlignment(settings);
        }
        else
        {
            ApplyEffectiveMaxHeight(settings);
            UpdateContentVerticalAlignment(settings);
        }

        UpdateClickThrough(settings.ClickThrough);

        // Force a synchronous layout pass so fullscreen/height settings applied above
        // take effect immediately rather than waiting for the next render frame.
        InvalidateMeasure();
        InvalidateArrange();
        UpdateLayout();
        UpdateScrollbarOverflowState();
        _lastHighlightVisualSignature = BuildHighlightVisualSignature(settings);

        _settingsManager.SettingsChanged += OnSettingsChanged;
        if (DataContext is OverlayViewModel loadedVm)
        {
            _visibleNotificationsChangedHandler = OnVisibleNotificationsChanged;
            ((INotifyCollectionChanged)loadedVm.Queue.VisibleNotifications).CollectionChanged += _visibleNotificationsChangedHandler;
            ScheduleMeasuredFitPass();
        }
    }

    private void OnPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // Fallback if Win32 hook was not attached for any reason.
        if (_hookInstalled || _settingsManager.Settings.ClickThrough) return;
        if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        if (IsInteractiveClientElementHit(e.GetPosition(this))) return;

        try
        {
            DragMove();
            e.Handled = true;
        }
        catch
        {
            // DragMove can throw when mouse state changes mid-drag.
        }
    }

    private void OnPreviewMouseRightButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_settingsManager.Settings.ClickThrough)
            return;

        // Preserve the native Cut/Copy/Paste context menu inside the search TextBox.
        if (e.OriginalSource is DependencyObject source)
        {
            DependencyObject? current = source;
            while (current != null)
            {
                if (current is System.Windows.Controls.Primitives.TextBoxBase)
                    return;
                current = VisualTreeHelper.GetParent(current);
            }
        }

        try
        {
            var localPoint = e.GetPosition(this);
            var screenPoint = PointToScreen(localPoint);
            ShowCardContextMenu(screenPoint);
            e.Handled = true;
        }
        catch
        {
            // Ignore if visual source is not yet attached.
        }
    }

    private void OnPreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (TryHandleOverlayMouseWheel(e.GetPosition(this), e.Delta))
            e.Handled = true;
    }

    private void OnSettingsChanged()
    {
        Dispatcher.Invoke(() =>
        {
            var settings = _settingsManager.Settings;
            UpdateClickThrough(settings.ClickThrough);
            ApplyWindowSizingMode(settings);
            ApplyFullscreenOverlayMode(settings);

            if (!settings.FullscreenOverlayMode)
            {
                ApplyEffectiveMaxHeight(settings);
                TryApplySingleLineAutoFullWidth(settings);
                TryApplyStoredPosition(settings);
                ClampToCurrentWorkArea();
                UpdateEdgeAnchors();
                UpdateContentVerticalAlignment(settings);
            }
            else
            {
                ApplyEffectiveMaxHeight(settings);
                UpdateContentVerticalAlignment(settings);
            }

            InvalidateMeasure();
            InvalidateArrange();
            UpdateLayout();
            UpdateScrollbarOverflowState();
            ScheduleMeasuredFitPass();

            var highlightVisualSignature = BuildHighlightVisualSignature(settings);
            if (!string.Equals(_lastHighlightVisualSignature, highlightVisualSignature, StringComparison.Ordinal))
            {
                _lastHighlightVisualSignature = highlightVisualSignature;
                SyncVisibleHighlightAnimations();
            }

            UpdateVisibleCardRoundedClips();

            if (DataContext is OverlayViewModel syncVm)
            {
                if (syncVm.IsResizeModeActive)
                    UpdateResizeModeBarText();
                ResizeModeChanged?.Invoke(syncVm.IsResizeModeActive);
            }
        });
    }

    private void OnNotificationScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        UpdateScrollbarOverflowState();
    }

    private void UpdateScrollbarOverflowState()
    {
        if (DataContext is not OverlayViewModel vm)
            return;

        var hasScrollableOverflow = NotificationScrollViewer.ScrollableHeight > 0.5;
        vm.SetScrollableOverflow(hasScrollableOverflow);
        UpdateContentVerticalAlignment(_settingsManager.Settings);
    }

    private void SyncVisibleHighlightAnimations()
    {
        if (DataContext is not OverlayViewModel vm)
            return;

        foreach (var card in FindNotificationCards())
            ApplyCurrentHighlightVisualState(card, vm);
    }

    private void UpdateVisibleCardRoundedClips()
    {
        foreach (var card in FindNotificationCards())
        {
            var accentBorder = FindNamedDescendant<Border>(card, "AccentBorder");
            if (accentBorder?.Child is FrameworkElement cardContent)
                WindowChromeHelper.UpdateCardRoundedClip(cardContent, accentBorder);
        }
    }

    private void ApplyWindowSizingMode(AppSettings settings)
    {
        if (settings.ObsFixedWindowMode)
        {
            var obsWidth = Math.Clamp(settings.ObsFixedWidth, 200, 7680);
            var obsHeight = Math.Clamp(settings.ObsFixedHeight, 200, 4320);
            _isInternalMove = true;
            SizeToContent = SizeToContent.Manual;
            MaxHeight = obsHeight;
            SetCurrentValue(WidthProperty, obsWidth);
            Height = obsHeight;
            _isInternalMove = false;
        }
        else if (OverlayHeightModeHelper.IsFixed(settings.OverlayHeightMode))
        {
            var workArea = GetCurrentWorkArea();
            var screenMax = Math.Max(200, workArea.Height - (OverlayMargin * 2));
            var targetHeight = settings.AutoFitMonitorHeight
                ? screenMax
                : Math.Min(Math.Max(200, settings.OverlayMaxHeight), screenMax);

            _isInternalMove = true;
            SizeToContent = SizeToContent.Manual;
            if (!settings.FullscreenOverlayMode)
                SetCurrentValue(WidthProperty, Math.Clamp(settings.OverlayWidth, 220, 7680));
            MaxHeight = screenMax;
            Height = targetHeight;
            _isInternalMove = false;
        }
        else
        {
            _isInternalMove = true;
            SizeToContent = SizeToContent.Height;
            if (!settings.FullscreenOverlayMode)
                SetCurrentValue(WidthProperty, Math.Clamp(settings.OverlayWidth, 220, 7680));
            ClearValue(HeightProperty);
            _isInternalMove = false;
        }
    }

    private void UpdateContentVerticalAlignment(AppSettings settings)
    {
        var hasScrollableOverflow = NotificationScrollViewer.ScrollableHeight > 0.5;
        var shouldAlignBottom = !hasScrollableOverflow
            && !settings.FullscreenOverlayMode
            && !settings.ObsFixedWindowMode
            && OverlayHeightModeHelper.IsFixed(settings.OverlayHeightMode)
            && _anchorToBottomEdge;

        var align = shouldAlignBottom ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        NotificationScrollViewer.VerticalContentAlignment = align;
        NotificationStackPanel.VerticalAlignment = align;
    }

    private void OnVisibleNotificationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdateScrollbarOverflowState));
        if (e.Action == NotifyCollectionChangedAction.Add || e.Action == NotifyCollectionChangedAction.Reset)
            ScheduleMeasuredFitPass();
    }

    private void ScheduleMeasuredFitPass()
    {
        if (_fitPassPending || _isDirectResizing)
            return;

        var settings = _settingsManager.Settings;
        if (!settings.AutoFitNotificationCount || settings.FullscreenOverlayMode || settings.ReplaceMode)
            return;

        _fitPassPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            _fitPassPending = false;
            RunMeasuredFitPass();
        }));
    }

    private void RunMeasuredFitPass()
    {
        if (_isDirectResizing || _isHoveringOverlay)
            return;

        if (DataContext is not OverlayViewModel vm)
            return;

        var settings = _settingsManager.Settings;
        if (!settings.AutoFitNotificationCount || settings.FullscreenOverlayMode || settings.ReplaceMode)
            return;

        // Do not trim the underlying notification queue while the user is actively filtering via Search.
        if (!string.IsNullOrWhiteSpace(vm.SearchText))
            return;

        var visibleItems = vm.Queue.VisibleNotifications;
        if (visibleItems.Count <= 1)
            return;

        UpdateLayout();

        // In Fixed Size / OBS Fixed mode (SizeToContent.Manual), ViewportHeight is the exact fixed frame height.
        // In Auto-Fit Content mode (SizeToContent.Height), ViewportHeight is only the current shrunken content height,
        // so we must measure against NotificationScrollViewer.MaxHeight (the allowed height budget).
        var availableHeight = SizeToContent == SizeToContent.Manual && NotificationScrollViewer.ViewportHeight > 1
            ? NotificationScrollViewer.ViewportHeight
            : NotificationScrollViewer.MaxHeight;
        if (!double.IsFinite(availableHeight) || availableHeight <= 0)
            return;

        if (SearchBarBorder.Visibility == Visibility.Visible && SearchBarBorder.ActualHeight > 0)
            availableHeight = Math.Max(48, availableHeight - (SearchBarBorder.ActualHeight + 4));

        var overflowBadgeAlreadyVisible = OverflowBadge.Visibility == Visibility.Visible && OverflowBadge.ActualHeight > 0;
        if (overflowBadgeAlreadyVisible)
            availableHeight = Math.Max(48, availableHeight - (OverflowBadge.ActualHeight + 4));

        var renderedHeights = MeasureRenderedCardHeights(visibleItems, settings);
        var rollOldest = OverlayHeightModeHelper.IsRollOldest(settings.FitOverflowMode);
        var fittingCount = OverlayFitCalculator.CalculateFittingCount(
            renderedHeights,
            availableHeight,
            settings.NewestOnTop,
            reserveOverflowBadgeOnTrim: !rollOldest && !overflowBadgeAlreadyVisible);

        if (fittingCount < visibleItems.Count)
        {
            vm.Queue.EnforceMeasuredFitLimit(fittingCount, rollOldest);
            UpdateLayout();
            UpdateScrollbarOverflowState();
        }
    }

    private List<double> MeasureRenderedCardHeights(IReadOnlyList<NotificationItem> visibleItems, AppSettings settings)
    {
        var fallbackHeight = OverlayFitCalculator.EstimateCardHeight(settings);
        var heights = new List<double>(visibleItems.Count);

        if (!settings.GroupByApp)
        {
            foreach (var item in visibleItems)
            {
                if (NotificationItemsControl.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement container
                    && container.ActualHeight > 1)
                {
                    heights.Add(container.ActualHeight);
                }
                else
                {
                    heights.Add(fallbackHeight);
                }
            }

            return heights;
        }

        // When GroupByApp is active, match rendered card borders directly and include group header overhead.
        var cardMap = new Dictionary<NotificationItem, double>();
        foreach (var card in FindNotificationCards())
        {
            if (card.DataContext is NotificationItem item && card.ActualHeight > 1)
                cardMap[item] = card.ActualHeight + card.Margin.Top + card.Margin.Bottom;
        }

        var seenGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        const double groupHeaderAllowance = 42.0;

        foreach (var item in visibleItems)
        {
            var h = cardMap.TryGetValue(item, out var measured) ? measured : fallbackHeight;
            var groupKey = item.AppName ?? string.Empty;
            if (seenGroups.Add(groupKey))
                h += groupHeaderAllowance;
            heights.Add(h);
        }

        return heights;
    }

    private bool _wasFullscreen;

    private double _preFullscreenLeft;
    private double _preFullscreenTop;
    private double _preFullscreenWidth;

    private void ApplyFullscreenOverlayMode(AppSettings settings)
    {
        if (settings.FullscreenOverlayMode)
        {
            // Save previous position for restore if entering fullscreen for the first time
            if (!_wasFullscreen)
            {
                _preFullscreenLeft = Left;
                _preFullscreenTop = Top;
                _preFullscreenWidth = ActualWidth > 0 ? ActualWidth : settings.OverlayWidth;
            }

            // Use the selected monitor index converted into WPF DIPs for HiDPI accuracy
            var screens = WinForms.Screen.AllScreens;
            if (screens.Length == 0)
                return;
            var idx = Math.Clamp(settings.SelectedMonitorIndex, 0, screens.Length - 1);
            var workArea = DpiCoordinateHelper.GetBoundsDip(screens[idx], this);

            SizeToContent = SizeToContent.Manual;
            Left = workArea.Left;
            Top = workArea.Top;
            SetCurrentValue(WidthProperty, workArea.Width);
            MaxHeight = workArea.Height; // Must be set before Height to remove any prior constraint
            Height = workArea.Height;
            _wasFullscreen = true;

            var fullscreenImageBrush = TryCreateFullscreenBackgroundBrush(settings);
            if (fullscreenImageBrush != null)
            {
                Background = fullscreenImageBrush;
            }
            else
            {
                // Apply fullscreen background color with opacity
                try
                {
                    var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(settings.FullscreenOverlayColor);
                    color.A = (byte)(settings.FullscreenOverlayOpacity * 255);
                    Background = new SolidColorBrush(color);
                }
                catch
                {
                    Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(
                        (byte)(settings.FullscreenOverlayOpacity * 255), 0, 0, 0));
                }
            }
        }
        else if (_wasFullscreen)
        {
            _wasFullscreen = false;
            Background = System.Windows.Media.Brushes.Transparent;
            // Restore previous size and position
            _isInternalMove = true;
            SetCurrentValue(WidthProperty, _preFullscreenWidth);
            Left = _preFullscreenLeft;
            Top = _preFullscreenTop;
            _isInternalMove = false;
            if (!settings.ObsFixedWindowMode && !OverlayHeightModeHelper.IsFixed(settings.OverlayHeightMode))
            {
                SizeToContent = SizeToContent.Height;
                ClearValue(HeightProperty);
            }
        }
    }

    private System.Windows.Media.Brush? TryCreateFullscreenBackgroundBrush(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.FullscreenOverlayImagePath))
            return null;

        try
        {
            var bitmap = _backgroundImageService.ResolveBackgroundImage(
                settings.FullscreenOverlayImagePath,
                settings.FullscreenOverlayImageHueDegrees,
                settings.FullscreenOverlayImageBrightness,
                settings.FullscreenOverlayImageSaturation,
                settings.FullscreenOverlayImageContrast,
                settings.FullscreenOverlayImageBlackAndWhite,
                decodePixelWidth: 1920);

            if (bitmap == null)
                return null;

            var brush = new ImageBrush(bitmap)
            {
                Stretch = CardBackgroundImageFitModeHelper.ToStretch(settings.FullscreenOverlayImageFitMode),
                AlignmentX = AlignmentX.Center,
                AlignmentY = ImageVerticalFocusHelper.ToVerticalAlignment(settings.FullscreenOverlayImageVerticalFocus) switch
                {
                    VerticalAlignment.Top => AlignmentY.Top,
                    VerticalAlignment.Bottom => AlignmentY.Bottom,
                    _ => AlignmentY.Center
                },
                Opacity = Math.Clamp(settings.FullscreenOverlayOpacity, 0.1, 1.0)
            };
            brush.Freeze();
            return brush;
        }
        catch
        {
            return null;
        }
    }

    public void UpdateClickThrough(bool enabled)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        var style = GetWindowLong(hwnd, GWL_EXSTYLE);
        if (enabled)
            SetWindowLong(hwnd, GWL_EXSTYLE, style | WS_EX_TRANSPARENT);
        else
            SetWindowLong(hwnd, GWL_EXSTYLE, style & ~WS_EX_TRANSPARENT);
    }

    private void OnLocationChanged(object? sender, EventArgs e)
    {
        if (_isInternalMove)
            return;

        if (_settingsManager.Settings.FullscreenOverlayMode)
            return;

        if (_ncMouseDownTracked)
            _dragOccurredSinceMouseDown = true;

        // During a live Win32 HTCAPTION drag loop, WM_MOVING handles edge snapping cleanly
        // without calling SetWindowPos recursively inside LocationChanged.
        if (_isInWin32MoveSizeLoop)
        {
            _settingsManager.Settings.OverlayLeft = Left;
            _settingsManager.Settings.OverlayTop = Top;
            return;
        }

        var previousMonitor = _settingsManager.Settings.MonitorIndex;

        if (_settingsManager.Settings.SnapToEdges)
        {
            var workArea = GetCurrentWorkArea();
            var snapped = SnapHelper.SnapToEdges(
                Left, Top, ActualWidth, ActualHeight,
                workArea, _settingsManager.Settings.SnapDistance);

            if (Math.Abs(snapped.X - Left) > 0.5 || Math.Abs(snapped.Y - Top) > 0.5)
            {
                _isInternalMove = true;
                LocationChanged -= OnLocationChanged;
                Left = snapped.X;
                Top = snapped.Y;
                LocationChanged += OnLocationChanged;
                _isInternalMove = false;
            }
        }

        UpdateEdgeAnchors();
        _settingsManager.Settings.OverlayLeft = Left;
        _settingsManager.Settings.OverlayTop = Top;
        var currentMonitor = GetCurrentMonitorIndex();
        _settingsManager.Settings.MonitorIndex = currentMonitor;

        if (currentMonitor != previousMonitor)
        {
            ApplyEffectiveMaxHeight(_settingsManager.Settings);
            TryApplySingleLineAutoFullWidth(_settingsManager.Settings);
            ClampToCurrentWorkArea();
            UpdateEdgeAnchors();
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_isInternalMove || !IsLoaded)
            return;

        if (_settingsManager.Settings.FullscreenOverlayMode)
            return;

        // A shell maximize must never become the preferred manual card width.
        if (WindowState == WindowState.Normal && !_settingsManager.Settings.ObsFixedWindowMode && ActualWidth > 0)
        {
            _settingsManager.Settings.OverlayWidth = ActualWidth;
            if (!(_settingsManager.Settings.SingleLineMode && _settingsManager.Settings.SingleLineAutoFullWidth))
                _settingsManager.Settings.LastManualOverlayWidth = ActualWidth;
        }

        var workArea = GetCurrentWorkArea();
        var targetLeft = Left;
        var targetTop = Top;
        var threshold = Math.Max(8, _settingsManager.Settings.SnapDistance + 4);
        var previousWidth = ResolveDimension(e.PreviousSize.Width, ActualWidth, MinWidth, 380);
        var previousHeight = ResolveDimension(e.PreviousSize.Height, ActualHeight, MinHeight, 120);
        var leftGapBefore = Left - workArea.Left;
        var rightGapBefore = workArea.Right - (Left + previousWidth);
        var topGapBefore = Top - workArea.Top;
        var bottomGapBefore = workArea.Bottom - (Top + previousHeight);
        var nearLeftBefore = leftGapBefore <= threshold;
        var nearRightBefore = rightGapBefore <= threshold;
        var nearTopBefore = topGapBefore <= threshold;
        var nearBottomBefore = bottomGapBefore <= threshold;
        var shouldAnchorRight = EdgeAnchorHelper.ShouldPreserveFarEdgeDuringResize(
            _anchorToRightEdge,
            nearLeftBefore,
            nearRightBefore);
        var shouldAnchorBottom = EdgeAnchorHelper.ShouldPreserveFarEdgeDuringResize(
            _anchorToBottomEdge,
            nearTopBefore,
            nearBottomBefore);

        if (shouldAnchorRight)
        {
            var rightOffset = Math.Max(0, rightGapBefore);
            targetLeft = workArea.Right - rightOffset - ActualWidth;
        }

        if (shouldAnchorBottom)
        {
            var bottomOffset = Math.Max(0, bottomGapBefore);
            targetTop = workArea.Bottom - bottomOffset - ActualHeight;
        }

        targetLeft = ClampToWorkAreaX(targetLeft, workArea);
        targetTop = ClampToWorkAreaY(targetTop, workArea);

        if (_settingsManager.Settings.SnapToEdges)
        {
            var snapped = SnapHelper.SnapToEdges(
                targetLeft, targetTop, ActualWidth, ActualHeight,
                workArea, _settingsManager.Settings.SnapDistance);
            targetLeft = snapped.X;
            targetTop = snapped.Y;
        }

        if (Math.Abs(targetLeft - Left) > 0.5 || Math.Abs(targetTop - Top) > 0.5)
        {
            _isInternalMove = true;
            Left = targetLeft;
            Top = targetTop;
            _isInternalMove = false;
        }

        _settingsManager.Settings.OverlayLeft = Left;
        _settingsManager.Settings.OverlayTop = Top;
        _settingsManager.Settings.MonitorIndex = GetCurrentMonitorIndex();
        UpdateEdgeAnchors();
    }

    private void UpdateEdgeAnchors()
    {
        var workArea = GetCurrentWorkArea();
        var threshold = Math.Max(8, _settingsManager.Settings.SnapDistance + 4);

        var leftGap = Left - workArea.Left;
        var rightGap = workArea.Right - (Left + ActualWidth);
        var topGap = Top - workArea.Top;
        var bottomGap = workArea.Bottom - (Top + ActualHeight);

        var nearLeft = leftGap <= threshold;
        var nearRight = rightGap <= threshold;
        var nearTop = topGap <= threshold;
        var nearBottom = bottomGap <= threshold;

        _anchorToRightEdge = EdgeAnchorHelper.ResolveFarEdgeAnchor(_anchorToRightEdge, nearLeft, nearRight);
        _anchorToBottomEdge = EdgeAnchorHelper.ResolveFarEdgeAnchor(_anchorToBottomEdge, nearTop, nearBottom);
        UpdateContentVerticalAlignment(_settingsManager.Settings);
    }

    private async void OnCardLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Border card) return;
        if (DataContext is not OverlayViewModel vm) return;
        OnCardUnloaded(card, e);
        if (card.DataContext is NotificationItem observedItem)
        {
            EventHandler<PropertyChangedEventArgs> handler = (_, args) =>
            {
                if (args.PropertyName == nameof(NotificationItem.IsExpiring) && observedItem.IsExpiring && card.IsLoaded)
                    PlayExitAnimation(card, vm);
            };
            card.Tag = (observedItem, handler);
            PropertyChangedEventManager.AddHandler(observedItem, handler, nameof(NotificationItem.IsExpiring));
        }
        if (card.DataContext is NotificationItem { IsExpiring: true })
        {
            PlayExitAnimation(card, vm);
            return;
        }
        var durationMs = vm.AnimationDurationMs;
        PlayEntranceAnimation(card, vm);

        if (card.DataContext is NotificationItem item && item.IsHighlighted)
        {
            var delay = vm.AnimationsEnabled
                && NotificationAnimationStyleHelper.ShouldDelayHighlight(vm.NotificationAnimationStyle)
                && durationMs > 0
                ? TimeSpan.FromMilliseconds(durationMs)
                : TimeSpan.Zero;
            await PlayHighlightAnimationAsync(card, vm, delay);
        }
    }

    private void OnCardUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is Border card && card.Tag is ValueTuple<NotificationItem, EventHandler<PropertyChangedEventArgs>> subscription)
        {
            PropertyChangedEventManager.RemoveHandler(subscription.Item1, subscription.Item2, nameof(NotificationItem.IsExpiring));
            card.Tag = null;
        }
    }

    /// <summary>Expiry honours the selected style/direction and the queue's removal duration.</summary>
    internal static Storyboard? PlayExitAnimation(Border card, OverlayViewModel vm)
    {
        var (scale, translate) = EnsureMutableCardTransforms(card);
        // Preserve an in-flight entrance/highlight pose so short-lived cards do not jump.
        var opacity = card.Opacity;
        var scaleX = scale.ScaleX;
        var scaleY = scale.ScaleY;
        var x = translate.X;
        var y = translate.Y;
        ResetCardTransforms(scale, translate);
        card.BeginAnimation(UIElement.OpacityProperty, null);
        card.Opacity = opacity;
        scale.ScaleX = scaleX;
        scale.ScaleY = scaleY;
        translate.X = x;
        translate.Y = y;

        if (!vm.AnimationsEnabled || vm.EffectiveExitAnimationDurationMs <= 0)
        {
            card.Opacity = 0;
            return null;
        }

        var storyboard = new Storyboard();
        var duration = new Duration(TimeSpan.FromMilliseconds(vm.EffectiveExitAnimationDurationMs));
        var motionEasing = CreateEntranceEasing(vm.EffectiveExitAnimationEasing);
        if (motionEasing is EasingFunctionBase exitEasing)
            exitEasing.EasingMode = EasingMode.EaseIn;
        var fadeEasing = CreateFadeEasing(vm.EffectiveExitAnimationEasing);
        if (fadeEasing is EasingFunctionBase exitFadeEasing)
            exitFadeEasing.EasingMode = EasingMode.EaseIn;

        void AddAnimation(DependencyObject target, DependencyProperty property, AnimationTimeline animation)
        {
            Storyboard.SetTarget(animation, target);
            Storyboard.SetTargetProperty(animation, new PropertyPath(property));
            storyboard.Children.Add(animation);
            // Animate the live mutable transform directly; storyboard targeting can clone
            // template Freezables and leave the card's actual transform unchanged.
            if (target is UIElement element)
                element.BeginAnimation(property, animation);
            else if (target is Animatable animatable)
                animatable.BeginAnimation(property, animation);
        }

        var style = NotificationAnimationStyleHelper.Normalize(vm.EffectiveExitAnimationStyle);
        if (style != NotificationAnimationStyleHelper.Slide)
            AddAnimation(card, UIElement.OpacityProperty,
                new DoubleAnimation(opacity, 0, duration) { EasingFunction = fadeEasing });

        if (NotificationAnimationStyleHelper.UsesDirection(style))
        {
            var offset = GetDirectionalOffset(card, vm, style == NotificationAnimationStyleHelper.DriftFade ? 0.28 : 1.0, vm.EffectiveExitSlideDirection);
            AddAnimation(translate, TranslateTransform.XProperty,
                new DoubleAnimation(x, offset.X, duration) { EasingFunction = motionEasing });
            AddAnimation(translate, TranslateTransform.YProperty,
                new DoubleAnimation(y, offset.Y, duration) { EasingFunction = motionEasing });
        }
        else if (style == NotificationAnimationStyleHelper.ZoomFade)
        {
            AddAnimation(scale, ScaleTransform.ScaleXProperty,
                new DoubleAnimation(scaleX, 0.84, duration) { EasingFunction = motionEasing });
            AddAnimation(scale, ScaleTransform.ScaleYProperty,
                new DoubleAnimation(scaleY, 0.84, duration) { EasingFunction = motionEasing });
        }
        else if (style == NotificationAnimationStyleHelper.Pop)
        {
            DoubleAnimationUsingKeyFrames PopScale(double from)
            {
                var animation = new DoubleAnimationUsingKeyFrames { Duration = duration };
                animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                animation.KeyFrames.Add(new EasingDoubleKeyFrame(1.05,
                    KeyTime.FromPercent(0.3), motionEasing));
                animation.KeyFrames.Add(new EasingDoubleKeyFrame(0.88,
                    KeyTime.FromPercent(1.0), motionEasing));
                return animation;
            }
            AddAnimation(scale, ScaleTransform.ScaleXProperty, PopScale(scaleX));
            AddAnimation(scale, ScaleTransform.ScaleYProperty, PopScale(scaleY));
        }

        return storyboard;
    }

    internal static void PlayEntranceAnimation(Border card, OverlayViewModel vm)
    {
        var (scale, translate) = EnsureMutableCardTransforms(card);
        ResetCardTransforms(scale, translate);
        card.BeginAnimation(UIElement.OpacityProperty, null);
        card.Opacity = 1;

        if (!vm.AnimationsEnabled || vm.AnimationDurationMs <= 0)
            return;

        var style = NotificationAnimationStyleHelper.Normalize(vm.NotificationAnimationStyle);
        var motionEasing = CreateEntranceEasing(vm.AnimationEasing);
        var fadeEasing = CreateFadeEasing(vm.AnimationEasing);
        var motionDuration = new Duration(TimeSpan.FromMilliseconds(vm.AnimationDurationMs));
        var fadeDuration = new Duration(TimeSpan.FromMilliseconds(vm.AnimationDurationMs * 0.75));

        switch (style)
        {
            case NotificationAnimationStyleHelper.Slide:
                StartDirectionalTranslation(card, vm, translate, 1.0, motionDuration, motionEasing);
                return;

            case NotificationAnimationStyleHelper.Fade:
                card.Opacity = 0;
                card.BeginAnimation(
                    UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, fadeDuration) { EasingFunction = fadeEasing });
                return;

            case NotificationAnimationStyleHelper.DriftFade:
                card.Opacity = 0;
                card.BeginAnimation(
                    UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, fadeDuration) { EasingFunction = fadeEasing });
                StartDirectionalTranslation(card, vm, translate, 0.28, motionDuration, motionEasing);
                return;

            case NotificationAnimationStyleHelper.ZoomFade:
                card.Opacity = 0;
                card.BeginAnimation(
                    UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, fadeDuration) { EasingFunction = fadeEasing });
                scale.ScaleX = 0.84;
                scale.ScaleY = 0.84;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                    new DoubleAnimation(0.84, 1.0, motionDuration) { EasingFunction = motionEasing });
                scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                    new DoubleAnimation(0.84, 1.0, motionDuration) { EasingFunction = motionEasing });
                return;

            case NotificationAnimationStyleHelper.Pop:
                card.Opacity = 0;
                card.BeginAnimation(
                    UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(vm.AnimationDurationMs * 0.55))) { EasingFunction = fadeEasing });

                var normalizedEasing = AnimationEasingHelper.Normalize(vm.AnimationEasing);
                if (normalizedEasing == AnimationEasingHelper.Bounce || normalizedEasing == AnimationEasingHelper.Elastic)
                {
                    scale.ScaleX = 0.82;
                    scale.ScaleY = 0.82;
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                        new DoubleAnimation(0.82, 1.0, motionDuration) { EasingFunction = motionEasing });
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                        new DoubleAnimation(0.82, 1.0, motionDuration) { EasingFunction = motionEasing });
                }
                else
                {
                    var popScale = new DoubleAnimationUsingKeyFrames
                    {
                        Duration = motionDuration.TimeSpan
                    };
                    popScale.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.88, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    popScale.KeyFrames.Add(new EasingDoubleKeyFrame(1.05, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(vm.AnimationDurationMs * 0.58)), motionEasing));
                    popScale.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(motionDuration.TimeSpan), motionEasing));
                    scale.ScaleX = 0.88;
                    scale.ScaleY = 0.88;
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, popScale);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, popScale.Clone());
                }
                return;

            default:
                card.Opacity = 0;
                card.BeginAnimation(
                    UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, fadeDuration) { EasingFunction = fadeEasing });
                StartDirectionalTranslation(card, vm, translate, 1.0, motionDuration, motionEasing);
                return;
        }
    }

    private static void StartDirectionalTranslation(
        Border card,
        OverlayViewModel vm,
        TranslateTransform transform,
        double distanceFactor,
        Duration motionDuration,
        IEasingFunction? easing)
    {
        var offset = GetDirectionalOffset(card, vm, distanceFactor);
        if (Math.Abs(offset.X) > 0.001)
        {
            transform.X = offset.X;
            transform.BeginAnimation(
                TranslateTransform.XProperty,
                new DoubleAnimation(offset.X, 0, motionDuration) { EasingFunction = easing });
        }

        if (Math.Abs(offset.Y) > 0.001)
        {
            transform.Y = offset.Y;
            transform.BeginAnimation(
                TranslateTransform.YProperty,
                new DoubleAnimation(offset.Y, 0, motionDuration) { EasingFunction = easing });
        }
    }

    internal static Vector GetDirectionalOffset(Border card, OverlayViewModel vm, double factor, string? directionOverride = null)
    {
        var widthBasis = card.ActualWidth > 1 ? card.ActualWidth : vm.EffectiveOverlayWidth;
        var heightBasis = card.ActualHeight > 1
            ? card.ActualHeight
            : (card.DesiredSize.Height > 1 ? card.DesiredSize.Height : 96);
        var horizontalDistance = Math.Max(widthBasis + 36, 120) * factor;
        var verticalDistance = Math.Max(heightBasis + 36, 120) * factor;
        var direction = (directionOverride ?? vm.SlideInDirection)?.Trim();

        return direction switch
        {
            "Right" => new Vector(horizontalDistance, 0),
            "Top" => new Vector(0, -verticalDistance),
            "Bottom" => new Vector(0, verticalDistance),
            _ => new Vector(-horizontalDistance, 0)
        };
    }

    private static (ScaleTransform Scale, TranslateTransform Translate) EnsureMutableCardTransforms(Border card)
    {
        TransformGroup group;
        if (card.RenderTransform is TransformGroup existingGroup)
        {
            group = existingGroup.IsFrozen ? existingGroup.CloneCurrentValue() : existingGroup;
        }
        else
        {
            group = new TransformGroup();
            if (card.RenderTransform is ScaleTransform existingScale)
                group.Children.Add(existingScale.IsFrozen ? existingScale.CloneCurrentValue() : existingScale);
            else
                group.Children.Add(new ScaleTransform(1, 1));

            if (card.RenderTransform is TranslateTransform existingTranslate)
                group.Children.Add(existingTranslate.IsFrozen ? existingTranslate.CloneCurrentValue() : existingTranslate);
            else
                group.Children.Add(new TranslateTransform());
        }

        var scale = group.Children.OfType<ScaleTransform>().FirstOrDefault();
        if (scale == null)
        {
            scale = new ScaleTransform(1, 1);
            group.Children.Insert(0, scale);
        }

        var translate = group.Children.OfType<TranslateTransform>().FirstOrDefault();
        if (translate == null)
        {
            translate = new TranslateTransform();
            group.Children.Add(translate);
        }

        if (!ReferenceEquals(card.RenderTransform, group))
            card.RenderTransform = group;

        return (scale, translate);
    }

    private static void ResetCardTransforms(ScaleTransform scale, TranslateTransform translate)
    {
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        scale.ScaleX = 1;
        scale.ScaleY = 1;
        translate.BeginAnimation(TranslateTransform.XProperty, null);
        translate.BeginAnimation(TranslateTransform.YProperty, null);
        translate.X = 0;
        translate.Y = 0;
    }

    internal static IEasingFunction? CreateEntranceEasing(string easingMode)
    {
        return AnimationEasingHelper.Normalize(easingMode) switch
        {
            AnimationEasingHelper.Bounce => new BounceEase
            {
                EasingMode = EasingMode.EaseOut,
                Bounces = 2,
                Bounciness = 2.2
            },
            AnimationEasingHelper.Elastic => new ElasticEase
            {
                EasingMode = EasingMode.EaseOut,
                Oscillations = 1,
                Springiness = 5
            },
            AnimationEasingHelper.Linear => null,
            _ => new CubicEase { EasingMode = EasingMode.EaseOut }
        };
    }

    /// <summary>
    /// Opacity fades should never use Bounce or Elastic easing (which makes cards blink/flicker);
    /// reserve playful Bounce/Elastic curves for spatial slide and scale motion.
    /// </summary>
    internal static IEasingFunction? CreateFadeEasing(string easingMode)
    {
        return AnimationEasingHelper.Normalize(easingMode) == AnimationEasingHelper.Linear
            ? null
            : new CubicEase { EasingMode = EasingMode.EaseOut };
    }

    private static async Task PlayHighlightAnimationAsync(Border card, OverlayViewModel vm, TimeSpan delay)
    {
        if (card.DataContext is not NotificationItem item)
            return;

        var highlightAnimation = HighlightAnimationHelper.Normalize(item.HighlightAnimation);
        if (!vm.AnimationsEnabled || highlightAnimation == HighlightAnimationHelper.None)
            return;

        if (delay > TimeSpan.Zero)
            await Task.Delay(delay);

        if (!card.IsLoaded || item.IsExpiring)
            return;

        switch (highlightAnimation)
        {
            case HighlightAnimationHelper.Flash:
            {
                var overlay = FindNamedDescendant<Border>(card, "HighlightOverlay");
                if (overlay == null)
                    return;

                var baseOpacity = Math.Clamp(item.HighlightOverlayOpacity, 0.05, 0.80);
                var flash = new DoubleAnimationUsingKeyFrames
                {
                    Duration = TimeSpan.FromMilliseconds(540)
                };
                flash.KeyFrames.Add(new DiscreteDoubleKeyFrame(baseOpacity, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                flash.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90))));
                flash.KeyFrames.Add(new EasingDoubleKeyFrame(baseOpacity, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180))));
                flash.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(270))));
                flash.KeyFrames.Add(new EasingDoubleKeyFrame(baseOpacity, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(360))));
                flash.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(450))));
                flash.KeyFrames.Add(new EasingDoubleKeyFrame(baseOpacity, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(540))));
                flash.Completed += (_, _) => overlay.Opacity = baseOpacity;
                overlay.BeginAnimation(UIElement.OpacityProperty, flash);
                break;
            }

            case HighlightAnimationHelper.Pulse:
            {
                var overlay = FindNamedDescendant<Border>(card, "HighlightOverlay");
                if (overlay == null)
                    return;

                var baseOpacity = Math.Clamp(item.HighlightOverlayOpacity, 0.05, 0.80);
                overlay.BeginAnimation(
                    UIElement.OpacityProperty,
                    new DoubleAnimation
                    {
                        From = Math.Max(0.02, baseOpacity * 0.45),
                        To = baseOpacity,
                        Duration = TimeSpan.FromMilliseconds(700),
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever
                    });
                break;
            }

            case HighlightAnimationHelper.Shake:
            {
                var transform = EnsureMutableCardTransforms(card).Translate;
                var shake = new DoubleAnimationUsingKeyFrames
                {
                    Duration = TimeSpan.FromMilliseconds(360)
                };
                shake.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                shake.KeyFrames.Add(new EasingDoubleKeyFrame(-10, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(50))));
                shake.KeyFrames.Add(new EasingDoubleKeyFrame(10, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100))));
                shake.KeyFrames.Add(new EasingDoubleKeyFrame(-8, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150))));
                shake.KeyFrames.Add(new EasingDoubleKeyFrame(8, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210))));
                shake.KeyFrames.Add(new EasingDoubleKeyFrame(-4, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(270))));
                shake.KeyFrames.Add(new EasingDoubleKeyFrame(4, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))));
                shake.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(360))));
                transform.BeginAnimation(TranslateTransform.XProperty, shake);
                break;
            }
        }
    }

    private static void ApplyCurrentHighlightVisualState(Border card, OverlayViewModel vm)
    {
        if (card.DataContext is not NotificationItem item)
            return;

        ResetHighlightAnimations(card, item.IsHighlighted);
        if (item.IsHighlighted)
            _ = PlayHighlightAnimationAsync(card, vm, TimeSpan.Zero);
    }

    private static void ResetHighlightAnimations(Border card, bool isHighlighted)
    {
        var overlay = FindNamedDescendant<Border>(card, "HighlightOverlay");
        if (overlay != null)
        {
            overlay.BeginAnimation(UIElement.OpacityProperty, null);
            if (card.DataContext is NotificationItem item)
                overlay.Opacity = isHighlighted ? Math.Clamp(item.HighlightOverlayOpacity, 0.05, 0.80) : 0;
            else
                overlay.Opacity = 0;
        }

        if (isHighlighted)
        {
            var (scale, translate) = EnsureMutableCardTransforms(card);
            ResetCardTransforms(scale, translate);
        }
    }

    private IEnumerable<Border> FindNotificationCards()
    {
        return FindDescendants<Border>(NotificationItemsControl)
            .Where(card => string.Equals(card.Name, "Card", StringComparison.Ordinal)
                && card.DataContext is NotificationItem);
    }

    private static T? FindNamedDescendant<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        var childCount = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < childCount; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match && string.Equals(match.Name, name, StringComparison.Ordinal))
                return match;

            var nested = FindNamedDescendant<T>(child, name);
            if (nested != null)
                return nested;
        }

        return null;
    }

    private static IEnumerable<T> FindDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        var childCount = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < childCount; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                yield return match;

            foreach (var nested in FindDescendants<T>(child))
                yield return nested;
        }
    }

    private static string BuildHighlightVisualSignature(AppSettings settings)
    {
        var builder = new StringBuilder();
        builder.Append(settings.AnimationsEnabled)
            .Append('|').Append(settings.HighlightColor)
            .Append('|').Append(settings.HighlightAnimation)
            .Append('|').Append(settings.HighlightBorderMode)
            .Append('|').Append(settings.HighlightOverlayOpacity.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))
            .Append('|').Append(settings.HighlightBorderThickness.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));

        foreach (var rule in settings.HighlightRules)
        {
            builder.Append("|rule:")
                .Append(rule.Keyword)
                .Append(':').Append(rule.Color)
                .Append(':').Append(rule.IsRegex)
                .Append(':').Append(rule.Scope)
                .Append(':').Append(rule.AppFilter)
                .Append(':').Append(rule.Animation)
                .Append(':').Append(rule.BorderMode)
                .Append(':').Append(rule.OverlayOpacity?.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty)
                .Append(':').Append(rule.BorderThickness?.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);
        }

        foreach (var keyword in settings.HighlightKeywords)
        {
            builder.Append("|legacy:")
                .Append(keyword)
                .Append(':').Append(settings.HighlightKeywordRegexFlags.TryGetValue(keyword, out var isRegex) && isRegex)
                .Append(':').Append(settings.PerKeywordColors.TryGetValue(keyword, out var keywordColor) ? keywordColor : string.Empty);
        }

        return builder.ToString();
    }

    private bool TryPointFromScreen(System.Windows.Point screenPoint, out System.Windows.Point localPoint)
    {
        try
        {
            if (PresentationSource.FromVisual(this) != null)
            {
                localPoint = PointFromScreen(screenPoint);
                return true;
            }
        }
        catch
        {
            // Ignore when visual source is detached during startup/shutdown.
        }

        localPoint = default;
        return false;
    }

    private NotificationItem? FindNotificationAtScreenPoint(System.Windows.Point screenPoint)
    {
        return TryPointFromScreen(screenPoint, out var point)
            ? FindNotificationAtPoint(point)
            : null;
    }

    internal NotificationItem? FindNotificationAtPoint(System.Windows.Point point)
    {
        var hit = HitTestVisibleVisual(point);
        if (hit == null) return null;

        DependencyObject? current = hit;
        while (current != null)
        {
            if (current is FrameworkElement fe && fe.DataContext is NotificationItem item)
                return item;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private bool IsOverflowBadgeHit(System.Windows.Point screenPoint)
    {
        if (!TryPointFromScreen(screenPoint, out var point))
            return false;

        var hit = HitTestVisibleVisual(point);
        if (hit == null)
            return false;

        DependencyObject? current = hit;
        while (current != null)
        {
            if (current is FrameworkElement fe && (ReferenceEquals(fe, OverflowBadge) || fe.Name == "OverflowBadge"))
                return true;

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private bool IsInteractiveClientElementHit(IntPtr lParam)
    {
        return TryPointFromScreen(GetScreenPointFromLParam(lParam), out var point)
            && IsInteractiveClientElementHit(point);
    }

    private DependencyObject? HitTestVisibleVisual(System.Windows.Point point)
    {
        DependencyObject? hit = null;
        VisualTreeHelper.HitTest(
            this,
            candidate => candidate is UIElement ui && (!ui.IsVisible || !ui.IsHitTestVisible)
                ? HitTestFilterBehavior.ContinueSkipSelfAndChildren
                : HitTestFilterBehavior.Continue,
            result =>
            {
                hit = result.VisualHit;
                return HitTestResultBehavior.Stop;
            },
            new PointHitTestParameters(point));
        return hit;
    }

    internal bool IsHitOnRenderedOverlayElement(System.Windows.Point localPoint)
    {
        var hit = HitTestVisibleVisual(localPoint);
        if (hit == null)
            return false;

        // ScrollViewer.HitTestCore returns itself even over empty alpha=0 space; treat hits that
        // fall through to the empty scroll viewport/content grid/window shell as empty space.
        if (ReferenceEquals(hit, NotificationScrollViewer)
            || ReferenceEquals(hit, OverlayContentGrid)
            || ReferenceEquals(hit, this)
            || hit is ScrollContentPresenter)
        {
            return false;
        }

        // Also ignore hits on the internal template Grid of NotificationScrollViewer when nothing
        // inside the scroll area (cards, scrollbar, search bar, overflow badge) was actually hit.
        if (hit is Grid grid && ReferenceEquals(grid.TemplatedParent, NotificationScrollViewer))
            return false;

        return true;
    }

    internal int ResolveNonClientHitTestForPoint(System.Windows.Point point)
    {
        if (_settingsManager.Settings.ClickThrough)
            return HTTRANSPARENT;

        if (IsInteractiveClientElementHit(point))
            return HTCLIENT;

        return HTCAPTION;
    }

    private bool IsInteractiveClientElementHit(System.Windows.Point point)
    {
        var hit = HitTestVisibleVisual(point);
        if (hit == null)
            return false;

        DependencyObject? current = hit;
        while (current != null)
        {
            if (current is System.Windows.Controls.Primitives.ScrollBar
                || current is System.Windows.Controls.Primitives.Thumb
                || current is System.Windows.Controls.Primitives.Track
                || current is System.Windows.Controls.Primitives.ButtonBase
                || current is System.Windows.Controls.Primitives.TextBoxBase)
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    internal bool TryHandleOverlayMouseWheel(System.Windows.Point point, int wheelDelta)
    {
        if (wheelDelta == 0)
            return false;

        // Ctrl + Mouse Wheel scales notification card size directly on the overlay
        if ((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0)
        {
            AdjustCardScale(wheelDelta > 0 ? 1 : -1);
            return true;
        }

        if (NotificationScrollViewer.ScrollableHeight <= 0.5)
            return false;

        if (!IsPointWithinElement(point, NotificationScrollViewer))
            return false;

        var offsetDelta = OverlayMouseWheelHelper.CalculateVerticalOffsetDelta(
            wheelDelta,
            SystemParameters.WheelScrollLines,
            NotificationScrollViewer.ViewportHeight);
        if (Math.Abs(offsetDelta) <= 0.01)
            return false;

        var targetOffset = Math.Clamp(
            NotificationScrollViewer.VerticalOffset + offsetDelta,
            0,
            NotificationScrollViewer.ScrollableHeight);
        if (Math.Abs(targetOffset - NotificationScrollViewer.VerticalOffset) <= 0.01)
            return false;

        NotificationScrollViewer.ScrollToVerticalOffset(targetOffset);
        UpdateScrollbarOverflowState();
        return true;
    }

    private void AdjustCardScale(int stepDirection)
    {
        var updated = _settingsManager.Settings.Clone();
        if (!OverlayCardScaleHelper.ApplyScaleStep(updated, stepDirection))
        {
            ShowOverlayHud($"Card Size: {OverlayCardScaleHelper.GetScalePercentage(updated)}% (limit)");
            return;
        }

        _settingsManager.Apply(updated);
        ShowOverlayHud($"Card Size: {OverlayCardScaleHelper.GetScalePercentage(updated)}% ({updated.FontSize:0}px)");
    }

    private void ApplyCardDensityFromOverlay(string preset)
    {
        var updated = _settingsManager.Settings.Clone();
        if (!OverlayCardScaleHelper.ApplyDensityPreset(updated, preset))
            return;

        _settingsManager.Apply(updated);
        ShowOverlayHud($"Card Size: {preset}");
    }

    private void ResetCardScaleFromOverlay()
    {
        var updated = _settingsManager.Settings.Clone();
        OverlayCardScaleHelper.ResetCardScale(updated);
        _settingsManager.Apply(updated);
        ShowOverlayHud("Card Size: 100% (Default)");
    }

    private void MatchScreenHeightFromOverlay()
    {
        var workArea = GetCurrentWorkArea();
        var updated = _settingsManager.Settings.Clone();
        updated.AutoFitMonitorHeight = true;
        if (workArea.Height > 0)
            updated.OverlayMaxHeight = Math.Clamp(Math.Round(workArea.Height), 200, 4320);

        _settingsManager.Apply(updated);
        ShowOverlayHud("Overlay Height: Match Screen");
    }

    private void ResetOverlayPositionAndSize()
    {
        var workArea = GetCurrentWorkArea();
        var updated = _settingsManager.Settings.Clone();
        const double defaultWidth = 380;
        updated.OverlayWidth = defaultWidth;
        updated.LastManualOverlayWidth = defaultWidth;
        updated.OverlayHeightMode = OverlayHeightModeHelper.Auto;
        updated.AutoFitMonitorHeight = true;
        updated.AutoFitNotificationCount = false;
        if (workArea.Height > 0)
            updated.OverlayMaxHeight = Math.Clamp(Math.Round(workArea.Height), 200, 4320);

        var pos = SnapHelper.GetDefaultPosition(defaultWidth, ActualHeight, workArea);
        updated.OverlayLeft = pos.X;
        updated.OverlayTop = pos.Y;
        updated.MonitorIndex = GetCurrentMonitorIndex();

        _settingsManager.Apply(updated);
        ShowOverlayHud("Overlay Position & Size Reset");
    }

    private void ShowOverlayHud(string message, int durationMs = 1200)
    {
        OverlayHudText.Text = message;
        OverlayHudPill.Visibility = Visibility.Visible;

        _hudHideTimer?.Stop();
        if (durationMs <= 0)
            return;

        _hudHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(durationMs) };
        _hudHideTimer.Tick += (_, _) =>
        {
            _hudHideTimer?.Stop();
            if (!_isDirectResizing)
                OverlayHudPill.Visibility = Visibility.Collapsed;
        };
        _hudHideTimer.Start();
    }

    private void NotifyOverlayHoverActive()
    {
        if (!_isHoveringOverlay)
        {
            _isHoveringOverlay = true;
            if (DataContext is OverlayViewModel hoverVm)
                hoverVm.Queue.PauseAllTimers();
        }

        ResetHoverCheckTimer();
    }

    private void OnResizeThumbDragStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is not Thumb thumb || thumb.Tag is not string direction)
            return;
        if (!IsResizeModeActive
            || !_settingsManager.Settings.AllowManualResize
            || _settingsManager.Settings.ClickThrough
            || _settingsManager.Settings.FullscreenOverlayMode
            || _settingsManager.Settings.ObsFixedWindowMode)
            return;

        _isDirectResizing = true;
        _directResizeAffectsHeight = direction.Contains('T') || direction.Contains('B');
        _dragStartCursorPhysical = WinForms.Cursor.Position;
        _dragStartLeft = Left;
        _dragStartTop = Top;
        _dragStartWidth = ResolveDimension(ActualWidth, Width, MinWidth, 380);
        _dragStartHeight = ResolveDimension(ActualHeight, Height, 120, 200);
        _dragActiveWidth = _dragStartWidth;
        _dragActiveHeight = _dragStartHeight;
        _dragWorkArea = GetCurrentWorkArea();
        _dragScale = DpiCoordinateHelper.GetVisualScale(this);

        NotifyOverlayHoverActive();

        if (_directResizeAffectsHeight)
        {
            var maxScreenHeight = Math.Max(200, _dragWorkArea.Height - (OverlayMargin * 2));
            var verticalOuterMargin = GetVerticalOuterMargin(_settingsManager.Settings);
            _isInternalMove = true;
            SizeToContent = SizeToContent.Manual;
            MaxHeight = maxScreenHeight;
            Height = Math.Clamp(_dragStartHeight, 200, maxScreenHeight);
            NotificationScrollViewer.MaxHeight = Math.Max(120, Height - verticalOuterMargin);
            _isInternalMove = false;
            ResizeGuideBorder.Visibility = Visibility.Visible;
            UpdateResizeModeBarText(_dragStartWidth, Height);
            if (!IsResizeModeActive)
            {
                var est = OverlayFitCalculator.EstimateCardCapacity(Math.Max(120, Height - verticalOuterMargin), _settingsManager.Settings);
                ShowOverlayHud($"{_dragStartWidth:0} × {Height:0}px · ~{est} {(est == 1 ? "card" : "cards")}", durationMs: 0);
            }
        }
        else
        {
            UpdateResizeModeBarText(_dragStartWidth, _dragStartHeight);
            if (!IsResizeModeActive)
                ShowOverlayHud($"Width: {_dragStartWidth:0}px", durationMs: 0);
        }
    }

    private void OnResizeThumbDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!_isDirectResizing || sender is not Thumb thumb || thumb.Tag is not string direction)
            return;

        var cursor = WinForms.Cursor.Position;
        var totalDx = (cursor.X - _dragStartCursorPhysical.X) / Math.Max(0.5, _dragScale.ScaleX);
        var totalDy = (cursor.Y - _dragStartCursorPhysical.Y) / Math.Max(0.5, _dragScale.ScaleY);

        var maxWidth = Math.Clamp(_dragWorkArea.Width + 16, 220, 7680);
        var maxHeight = Math.Max(200, _dragWorkArea.Height - (OverlayMargin * 2));

        var newWidth = _dragStartWidth;
        var newLeft = _dragStartLeft;
        var newHeight = _dragStartHeight;
        var newTop = _dragStartTop;

        if (direction.Contains('R'))
        {
            newWidth = Math.Clamp(_dragStartWidth + totalDx, 220, maxWidth);
        }
        else if (direction.Contains('L'))
        {
            newWidth = Math.Clamp(_dragStartWidth - totalDx, 220, maxWidth);
            newLeft = (_dragStartLeft + _dragStartWidth) - newWidth;
        }

        if (direction.Contains('B'))
        {
            newHeight = Math.Clamp(_dragStartHeight + totalDy, 200, maxHeight);
        }
        else if (direction.Contains('T'))
        {
            newHeight = Math.Clamp(_dragStartHeight - totalDy, 200, maxHeight);
            newTop = (_dragStartTop + _dragStartHeight) - newHeight;
        }

        // Keep dragged window cleanly within monitor work area
        var minLeft = _dragWorkArea.Left - 8;
        var maxLeft = Math.Max(minLeft, _dragWorkArea.Right - newWidth + 8);
        newLeft = Math.Clamp(newLeft, minLeft, maxLeft);

        var minTop = _dragWorkArea.Top - 8;
        var maxTop = Math.Max(minTop, _dragWorkArea.Bottom - newHeight + 24);
        newTop = Math.Clamp(newTop, minTop, maxTop);

        _dragActiveWidth = newWidth;
        _dragActiveHeight = newHeight;

        var verticalOuterMargin = GetVerticalOuterMargin(_settingsManager.Settings);
        _isInternalMove = true;
        SetCurrentValue(WidthProperty, newWidth);
        Left = newLeft;
        if (_directResizeAffectsHeight)
        {
            Top = newTop;
            Height = newHeight;
            NotificationScrollViewer.MaxHeight = Math.Max(120, newHeight - verticalOuterMargin);
        }
        _isInternalMove = false;

        if (_directResizeAffectsHeight)
        {
            UpdateResizeModeBarText(newWidth, newHeight);
            if (!IsResizeModeActive)
            {
                var est = OverlayFitCalculator.EstimateCardCapacity(Math.Max(120, newHeight - verticalOuterMargin), _settingsManager.Settings);
                ShowOverlayHud($"{newWidth:0} × {newHeight:0}px · ~{est} {(est == 1 ? "card" : "cards")}", durationMs: 0);
            }
        }
        else
        {
            UpdateResizeModeBarText(newWidth, _dragActiveHeight);
            if (!IsResizeModeActive)
                ShowOverlayHud($"Width: {newWidth:0}px", durationMs: 0);
        }
    }

    private void OnResizeThumbDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (!_isDirectResizing)
            return;

        var affectedHeight = _directResizeAffectsHeight;
        var finalWidth = Math.Clamp(Math.Round(_dragActiveWidth), 220, 7680);
        var finalHeight = Math.Clamp(Math.Round(_dragActiveHeight), 200, 4320);

        _isDirectResizing = false;
        _directResizeAffectsHeight = false;
        ResizeGuideBorder.Visibility = Visibility.Collapsed;

        var updated = _settingsManager.Settings.Clone();
        updated.OverlayWidth = finalWidth;
        if (!(updated.SingleLineMode && updated.SingleLineAutoFullWidth))
            updated.LastManualOverlayWidth = finalWidth;

        if (affectedHeight)
        {
            // Keep the exact frame height the user dragged to (no snap-back!)
            updated.OverlayHeightMode = OverlayHeightModeHelper.Fixed;
            updated.AutoFitMonitorHeight = false;
            updated.OverlayMaxHeight = finalHeight;
        }

        updated.OverlayLeft = Left;
        updated.OverlayTop = Top;
        updated.MonitorIndex = GetCurrentMonitorIndex();

        _settingsManager.Apply(updated);
        UpdateResizeModeBarText(finalWidth, affectedHeight ? finalHeight : null);

        if (affectedHeight)
        {
            var est = OverlayFitCalculator.EstimateCardCapacity(Math.Max(120, finalHeight - GetVerticalOuterMargin(updated)), updated);
            ShowOverlayHud($"Fixed: {finalWidth:0} × {finalHeight:0}px (~{est} {(est == 1 ? "card" : "cards")})", durationMs: 1400);
        }
        else
        {
            ShowOverlayHud($"Saved Width: {finalWidth:0}px", durationMs: 1100);
        }
    }

    private bool IsPointWithinElement(System.Windows.Point point, DependencyObject targetElement)
    {
        var hit = HitTestVisibleVisual(point);
        if (hit == null)
            return false;

        DependencyObject? current = hit;
        while (current != null)
        {
            if (ReferenceEquals(current, targetElement))
                return true;

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private void ShowCardContextMenu(System.Windows.Point screenPoint)
    {
        if (!TryPointFromScreen(screenPoint, out var point))
            return;

        var item = FindNotificationAtPoint(point);

        var menu = new ContextMenu();
        ApplyOverlayContextMenuTheme(menu);

        var settings = _settingsManager.Settings;
        var hasVisibleCards = DataContext is OverlayViewModel countVm && countVm.Queue.VisibleNotifications.Count > 0;
        var isPaused = (DataContext is OverlayViewModel pauseStateVm && pauseStateVm.Queue.IsPaused)
            || settings.NotificationsPaused;

        // 1. Card-specific actions (only when right-clicking a notification card)
        if (item != null)
        {
            var dismissMenuItem = new MenuItem { Header = "Dismiss Notification" };
            dismissMenuItem.Click += (_, _) =>
            {
                if (DataContext is OverlayViewModel dismissVm)
                    dismissVm.Queue.DismissNotification(item);
            };
            menu.Items.Add(dismissMenuItem);

            var copyMenuItem = new MenuItem
            {
                Header = "Copy Notification Text",
                ToolTip = "Copies this notification's text to the Windows clipboard."
            };
            copyMenuItem.Click += (_, _) =>
            {
                var parts = new[] { item.AppName, item.Title, item.Body }
                    .Where(s => !string.IsNullOrWhiteSpace(s));
                var text = string.Join("\n", parts);
                if (!string.IsNullOrEmpty(text))
                    SafeClipboardHelper.TrySetText(text);
            };
            menu.Items.Add(copyMenuItem);

            if (!string.IsNullOrWhiteSpace(item.AppName))
            {
                var escapedAppName = item.AppName.Replace("_", "__");
                var isMuted = DataContext is OverlayViewModel muteCheckVm && muteCheckVm.Queue.IsAppMuted(item.AppName);
                var muteMenuItem = new MenuItem { Header = isMuted ? $"Unmute {escapedAppName}" : $"Mute {escapedAppName}" };
                muteMenuItem.Click += (_, _) =>
                {
                    if (DataContext is not OverlayViewModel muteVm) return;
                    if (isMuted)
                        muteVm.Queue.UnmuteApp(item.AppName);
                    else
                        muteVm.Queue.MuteApp(item.AppName);
                };
                menu.Items.Add(muteMenuItem);

                var settingsForAppMenuItem = new MenuItem { Header = $"App Settings ({escapedAppName})..." };
                settingsForAppMenuItem.Click += (_, _) =>
                {
                    if (System.Windows.Application.Current is App app)
                        app.ShowSettingsForApp(item.AppName);
                };
                menu.Items.Add(settingsForAppMenuItem);
            }

            menu.Items.Add(new Separator());
        }

        // 2. Feed / queue controls
        var pauseMenuItem = new MenuItem
        {
            Header = isPaused ? "Resume Notifications" : "Pause Notifications",
            IsChecked = isPaused
        };
        pauseMenuItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is App app)
                app.TogglePauseFromOverlay();
        };
        menu.Items.Add(pauseMenuItem);

        if (DataContext is OverlayViewModel searchVm)
        {
            var searchMenuItem = new MenuItem { Header = searchVm.IsSearchVisible ? "Hide Search Bar" : "Search Notifications..." };
            searchMenuItem.Click += (_, _) =>
            {
                if (DataContext is OverlayViewModel svm)
                {
                    svm.IsSearchVisible = !svm.IsSearchVisible;
                    if (svm.IsSearchVisible)
                    {
                        Dispatcher.BeginInvoke(() =>
                        {
                            SearchBox?.Focus();
                        }, System.Windows.Threading.DispatcherPriority.Input);
                    }
                }
            };
            menu.Items.Add(searchMenuItem);
        }

        var copyAllMenuItem = new MenuItem
        {
            Header = "Copy All Visible",
            IsEnabled = hasVisibleCards,
            ToolTip = "Copies all visible notification text to the Windows clipboard."
        };
        copyAllMenuItem.Click += (_, _) =>
        {
            if (DataContext is OverlayViewModel copyAllVm)
            {
                var notifications = copyAllVm.Queue.VisibleNotifications.ToList();
                if (notifications.Count == 0) return;
                var lines = notifications.Select(n =>
                {
                    var parts = new[] { n.AppName, n.Title, n.Body }
                        .Where(s => !string.IsNullOrWhiteSpace(s));
                    return string.Join(" — ", parts);
                });
                SafeClipboardHelper.TrySetText(string.Join("\n", lines));
            }
        };
        menu.Items.Add(copyAllMenuItem);

        var clearMenuItem = new MenuItem
        {
            Header = "Clear All Notifications",
            IsEnabled = hasVisibleCards
        };
        clearMenuItem.Click += (_, _) =>
        {
            if (DataContext is OverlayViewModel clearVm)
                clearVm.Queue.ClearAll();
        };
        menu.Items.Add(clearMenuItem);

        menu.Items.Add(new Separator());

        // 3. Explicit Resize Mode toggle + Overlay Size submenu
        var canResize = DataContext is OverlayViewModel resizeCheckVm && resizeCheckVm.CanEnableResizeMode;
        var resizeOverlayItem = new MenuItem
        {
            Header = IsResizeModeActive ? "Done Resizing Overlay" : "Resize Overlay",
            IsChecked = IsResizeModeActive,
            IsEnabled = canResize || IsResizeModeActive,
            ToolTip = canResize
                ? "Show or hide the overlay resize frame and edge/corner handles. Press Esc or click Done when finished."
                : "Enable Allow Manual Resize in Settings → Overlay (and disable Click-Through, Fullscreen, or OBS Fixed Mode) to resize the overlay."
        };
        resizeOverlayItem.Click += (_, _) => ToggleResizeMode();
        menu.Items.Add(resizeOverlayItem);

        // Overlay Size submenu (Fixed vs Auto, Auto-Fit Count, Overflow Mode, Match Screen, Reset)
        var overlaySizeMenu = new MenuItem { Header = "Overlay Size" };

        var isFixedHeight = OverlayHeightModeHelper.IsFixed(settings.OverlayHeightMode);
        var fixedModeItem = new MenuItem
        {
            Header = "Fixed Size (Keep Frame)",
            IsChecked = isFixedHeight,
            ToolTip = "Keep the overlay at your exact dragged height without snapping back. Empty interior space passes clicks through."
        };
        fixedModeItem.Click += (_, _) => SetOverlayHeightModeFromOverlay(OverlayHeightModeHelper.Fixed);
        overlaySizeMenu.Items.Add(fixedModeItem);

        var autoModeItem = new MenuItem
        {
            Header = "Auto-Fit Content (Shrink & Grow)",
            IsChecked = !isFixedHeight,
            ToolTip = "Shrink tightly around active notifications and grow up to your height limit."
        };
        autoModeItem.Click += (_, _) => SetOverlayHeightModeFromOverlay(OverlayHeightModeHelper.Auto);
        overlaySizeMenu.Items.Add(autoModeItem);

        overlaySizeMenu.Items.Add(new Separator());

        var scrollOverflowItem = new MenuItem
        {
            Header = "When Full: Scrollable Stack",
            IsChecked = !settings.AutoFitNotificationCount,
            ToolTip = "Keep up to Retained Notifications inside the overlay height and scroll through them with the scrollbar or mouse wheel."
        };
        scrollOverflowItem.Click += (_, _) => SetScrollableOverflowModeFromOverlay();
        overlaySizeMenu.Items.Add(scrollOverflowItem);

        var isRollOldest = OverlayHeightModeHelper.IsRollOldest(settings.FitOverflowMode);
        var rollOldestItem = new MenuItem
        {
            Header = "When Full: Auto-Fit (Replace Oldest)",
            IsChecked = settings.AutoFitNotificationCount && isRollOldest,
            ToolTip = "Display only as many complete notifications as fit inside the overlay height without scrolling; newest replaces oldest."
        };
        rollOldestItem.Click += (_, _) => SetFitOverflowModeFromOverlay(OverlayHeightModeHelper.RollOldest);
        overlaySizeMenu.Items.Add(rollOldestItem);

        var countOverflowItem = new MenuItem
        {
            Header = "When Full: Auto-Fit (Count Overflow)",
            IsChecked = settings.AutoFitNotificationCount && !isRollOldest,
            ToolTip = "Display only as many complete notifications as fit inside the overlay height without scrolling; extras increment +N not shown."
        };
        countOverflowItem.Click += (_, _) => SetFitOverflowModeFromOverlay(OverlayHeightModeHelper.CountOverflow);
        overlaySizeMenu.Items.Add(countOverflowItem);

        overlaySizeMenu.Items.Add(new Separator());

        var matchHeightItem = new MenuItem
        {
            Header = "Match Screen Height",
            IsChecked = settings.AutoFitMonitorHeight
        };
        matchHeightItem.Click += (_, _) => MatchScreenHeightFromOverlay();
        overlaySizeMenu.Items.Add(matchHeightItem);

        var resetOverlayItem = new MenuItem { Header = "Reset Position & Size" };
        resetOverlayItem.Click += (_, _) => ResetOverlayPositionAndSize();
        overlaySizeMenu.Items.Add(resetOverlayItem);
        menu.Items.Add(overlaySizeMenu);

        // 4. Card Size submenu
        var cardSizeMenu = new MenuItem { Header = "Card Size" };
        var largerItem = new MenuItem { Header = "Larger", InputGestureText = "Ctrl+Scroll ↑" };
        largerItem.Click += (_, _) => AdjustCardScale(1);
        cardSizeMenu.Items.Add(largerItem);

        var smallerItem = new MenuItem { Header = "Smaller", InputGestureText = "Ctrl+Scroll ↓" };
        smallerItem.Click += (_, _) => AdjustCardScale(-1);
        cardSizeMenu.Items.Add(smallerItem);

        cardSizeMenu.Items.Add(new Separator());
        var currentDensity = settings.DensityPreset;
        foreach (var preset in new[] { "Compact", "Comfortable", "Spacious" })
        {
            var capturedPreset = preset;
            var presetItem = new MenuItem
            {
                Header = preset,
                IsChecked = string.Equals(currentDensity, preset, StringComparison.OrdinalIgnoreCase)
            };
            presetItem.Click += (_, _) => ApplyCardDensityFromOverlay(capturedPreset);
            cardSizeMenu.Items.Add(presetItem);
        }

        cardSizeMenu.Items.Add(new Separator());
        var resetCardSizeItem = new MenuItem { Header = "Reset Card Size" };
        resetCardSizeItem.Click += (_, _) => ResetCardScaleFromOverlay();
        cardSizeMenu.Items.Add(resetCardSizeItem);
        menu.Items.Add(cardSizeMenu);

        // 5. Quick Position submenu
        var positionMenu = new MenuItem { Header = "Position" };
        foreach (var (label, corner) in new[]
        {
            ("Top Left", "top-left"),
            ("Top Right", "top-right"),
            ("Bottom Left", "bottom-left"),
            ("Bottom Right", "bottom-right")
        })
        {
            var capturedCorner = corner;
            var posItem = new MenuItem { Header = label };
            posItem.Click += (_, _) => SnapOverlayToCornerFromMenu(capturedCorner);
            positionMenu.Items.Add(posItem);
        }
        menu.Items.Add(positionMenu);

        menu.Items.Add(new Separator());

        // 6. Quick Utility Actions
        var sendTestItem = new MenuItem { Header = "Send Test Notification" };
        sendTestItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is App app)
                app.SendTestNotificationFromOverlay();
        };
        menu.Items.Add(sendTestItem);

        var clickThroughItem = new MenuItem
        {
            Header = "Click-Through Mode",
            IsChecked = settings.ClickThrough,
            ToolTip = "Let mouse clicks pass straight through the overlay. Disable again from the tray menu or Settings → Behavior."
        };
        clickThroughItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is App app)
                app.ToggleClickThroughFromOverlay();
        };
        menu.Items.Add(clickThroughItem);

        var openSettingsItem = new MenuItem { Header = "Open Settings..." };
        openSettingsItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is App app)
                app.ShowSettingsWindow();
        };
        menu.Items.Add(openSettingsItem);

        _activeContextMenu = menu;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activeContextMenu, menu))
                _activeContextMenu = null;
        };

        menu.PlacementTarget = this;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.RelativePoint;
        menu.HorizontalOffset = point.X;
        menu.VerticalOffset = point.Y;
        menu.IsOpen = true;
    }

    private void SetOverlayHeightModeFromOverlay(string mode)
    {
        var normalized = OverlayHeightModeHelper.NormalizeHeightMode(mode);
        var updated = _settingsManager.Settings.Clone();
        updated.OverlayHeightMode = normalized;

        if (OverlayHeightModeHelper.IsFixed(normalized) && updated.AutoFitMonitorHeight)
        {
            var workArea = GetCurrentWorkArea();
            var defaultFixedHeight = Math.Clamp(Math.Round(Math.Min(workArea.Height - 32, Math.Max(ActualHeight, 520))), 200, 4320);
            updated.AutoFitMonitorHeight = false;
            updated.OverlayMaxHeight = defaultFixedHeight;
        }

        _settingsManager.Apply(updated);
        ShowOverlayHud(OverlayHeightModeHelper.IsFixed(normalized) ? "Height Mode: Fixed Size" : "Height Mode: Auto-Fit Content");
    }

    private void SetScrollableOverflowModeFromOverlay()
    {
        var updated = _settingsManager.Settings.Clone();
        updated.AutoFitNotificationCount = false;
        updated.OverlayScrollbarVisible = true;
        _settingsManager.Apply(updated);
        ShowOverlayHud("When Full: Scrollable Stack");
    }

    private void SetFitOverflowModeFromOverlay(string mode)
    {
        var normalized = OverlayHeightModeHelper.NormalizeFitOverflowMode(mode);
        var updated = _settingsManager.Settings.Clone();
        updated.AutoFitNotificationCount = true;
        updated.FitOverflowMode = normalized;
        _settingsManager.Apply(updated);
        ShowOverlayHud($"When Full: Auto-Fit ({normalized})");
    }

    private void SnapOverlayToCornerFromMenu(string corner)
    {
        var workArea = GetCurrentWorkArea();
        var targetWidth = ResolveDimension(ActualWidth, Width, MinWidth, 380);
        var targetHeight = ResolveDimension(ActualHeight, Height, 120, 200);

        double targetLeft = workArea.Right - targetWidth - 16;
        double targetTop = workArea.Top + 16;

        switch (corner)
        {
            case "top-left":
                targetLeft = workArea.Left + 16;
                targetTop = workArea.Top + 16;
                break;
            case "top-right":
                targetLeft = workArea.Right - targetWidth - 16;
                targetTop = workArea.Top + 16;
                break;
            case "bottom-left":
                targetLeft = workArea.Left + 16;
                targetTop = workArea.Bottom - targetHeight - 16;
                break;
            case "bottom-right":
                targetLeft = workArea.Right - targetWidth - 16;
                targetTop = workArea.Bottom - targetHeight - 16;
                break;
        }

        var updated = _settingsManager.Settings.Clone();
        updated.OverlayLeft = Math.Max(workArea.Left - 8, Math.Min(targetLeft, workArea.Right - targetWidth + 8));
        updated.OverlayTop = Math.Max(workArea.Top - 8, Math.Min(targetTop, workArea.Bottom - targetHeight + 24));
        updated.MonitorIndex = GetCurrentMonitorIndex();
        _settingsManager.Apply(updated);
    }

    private void ApplyOverlayContextMenuTheme(ContextMenu menu)
    {
        if (DataContext is not OverlayViewModel themeVm)
            return;

        try
        {
            var bgHex = ContrastHelper.NormalizeOpaqueHex(themeVm.BackgroundColor, "#202020");
            var fgHex = ContrastHelper.EnsureReadableForeground(themeVm.TextColor, bgHex);
            var hoverHex = ContrastHelper.ComputeHoverHex(bgHex);
            var borderHex = ContrastHelper.NormalizeOpaqueHex(themeVm.BorderColor, "#3A3A3A");
            var accentHex = ContrastHelper.EnsureReadableForeground(
                ContrastHelper.NormalizeOpaqueHex(themeVm.AccentColor, "#0078D4"), bgHex);

            // Ensure border stays visible even if user configured a border matching the background
            if (string.Equals(borderHex, bgHex, StringComparison.OrdinalIgnoreCase))
                borderHex = hoverHex;

            var bgBrush = CreateFrozenBrush(bgHex);
            var fgBrush = CreateFrozenBrush(fgHex);
            var hoverBrush = CreateFrozenBrush(hoverHex);
            var borderBrush = CreateFrozenBrush(borderHex);
            var accentBrush = CreateFrozenBrush(accentHex);

            var mutedColor = fgBrush.Color;
            var mutedBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(165, mutedColor.R, mutedColor.G, mutedColor.B));
            mutedBrush.Freeze();

            menu.Resources["SurfaceBgBrush"] = bgBrush;
            menu.Resources["SurfaceHoverBrush"] = hoverBrush;
            menu.Resources["TextPrimaryBrush"] = fgBrush;
            menu.Resources["TextMutedBrush"] = mutedBrush;
            menu.Resources["BorderBrush"] = borderBrush;
            menu.Resources["AccentBrush"] = accentBrush;

            menu.Background = bgBrush;
            menu.Foreground = fgBrush;
            menu.BorderBrush = borderBrush;
        }
        catch
        {
            // Fall back to app-level themed ContextMenu resources from Theme.xaml.
        }
    }

    private static SolidColorBrush CreateFrozenBrush(string hex)
    {
        var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private void ResetHoverCheckTimer()
    {
        if (_hoverCheckTimer != null) return;
        _hoverCheckTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _hoverCheckTimer.Tick += OnHoverCheckTick;
        _hoverCheckTimer.Start();
    }

    private void OnHoverCheckTick(object? sender, EventArgs e)
    {
        if (_isDirectResizing
            || _activeContextMenu?.IsOpen == true
            || System.Windows.Input.Mouse.Captured != null)
        {
            return;
        }

        bool isCursorInside;
        try
        {
            var cursorPos = WinForms.Cursor.Position;
            if (TryPointFromScreen(new System.Windows.Point(cursorPos.X, cursorPos.Y), out var localPoint))
            {
                isCursorInside = localPoint.X >= 0 && localPoint.Y >= 0
                    && localPoint.X <= ActualWidth && localPoint.Y <= ActualHeight;

                // In Fixed Size mode (without Resize Mode / chroma key / fullscreen / OBS fixed), empty interior
                // space is natively click-through (alpha = 0). End hover once the pointer moves off rendered cards
                // (or the active scrollbar column) so notifications keep expiring normally while working underneath.
                var settings = _settingsManager.Settings;
                if (isCursorInside
                    && !IsResizeModeActive
                    && OverlayHeightModeHelper.IsFixed(settings.OverlayHeightMode)
                    && !settings.ChromaKeyEnabled
                    && !settings.FullscreenOverlayMode
                    && !settings.ObsFixedWindowMode)
                {
                    var onScrollbarColumn = DataContext is OverlayViewModel scrollVm
                        && scrollVm.ScrollbarVisibility == System.Windows.Controls.ScrollBarVisibility.Visible
                        && localPoint.X >= ActualWidth - (scrollVm.OuterMargin + scrollVm.OverlayScrollbarWidth + scrollVm.OverlayScrollbarContentGap + 6);
                    isCursorInside = onScrollbarColumn || IsHitOnRenderedOverlayElement(localPoint);
                }
            }
            else
            {
                isCursorInside = false;
            }
        }
        catch
        {
            isCursorInside = false;
        }

        if (!isCursorInside)
        {
            _hoverCheckTimer?.Stop();
            _hoverCheckTimer = null;
            _isHoveringOverlay = false;
            if (DataContext is OverlayViewModel vm)
                vm.Queue.ResumeAllTimers();
            ScheduleMeasuredFitPass();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        SetResizeMode(false);
        _hoverCheckTimer?.Stop();
        _hoverCheckTimer = null;
        _hudHideTimer?.Stop();
        _hudHideTimer = null;
        if (_activeContextMenu != null)
        {
            _activeContextMenu.IsOpen = false;
            _activeContextMenu = null;
        }

        if (_hookInstalled && _hwndSource != null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hookInstalled = false;
        }

        _settingsManager.SettingsChanged -= OnSettingsChanged;
        if (DataContext is OverlayViewModel vm)
        {
            if (_visibleNotificationsChangedHandler != null)
            {
                ((INotifyCollectionChanged)vm.Queue.VisibleNotifications).CollectionChanged -= _visibleNotificationsChangedHandler;
                _visibleNotificationsChangedHandler = null;
            }
            vm.Cleanup();
        }
        _settingsManager.Save();
        base.OnClosed(e);
    }

    private Rect GetCurrentWorkArea()
    {
        if (_settingsManager.Settings.FullscreenOverlayMode)
            return GetMonitorBoundsForIndex(_settingsManager.Settings.SelectedMonitorIndex);

        var width = ResolveDimension(ActualWidth, Width, MinWidth, 380);
        var height = ResolveDimension(ActualHeight, Height, MinHeight, 120);
        return GetWorkAreaForBounds(Left, Top, width, height);
    }

    private Rect GetWorkAreaForMonitorIndex(int index)
    {
        var screens = WinForms.Screen.AllScreens;
        if (screens.Length == 0)
            return SystemParameters.WorkArea;

        var screen = (index < 0 || index >= screens.Length)
            ? (WinForms.Screen.PrimaryScreen ?? screens[0])
            : screens[index];

        return DpiCoordinateHelper.GetWorkAreaDip(screen, this);
    }

    private Rect GetWorkAreaForBounds(double left, double top, double width, double height)
    {
        var screen = DpiCoordinateHelper.GetScreenFromDipRect(left, top, Math.Max(1, width), Math.Max(1, height), this);
        return DpiCoordinateHelper.GetWorkAreaDip(screen, this);
    }

    private Rect GetMonitorBoundsForIndex(int index)
    {
        var screens = WinForms.Screen.AllScreens;
        if (screens.Length == 0)
            return SystemParameters.WorkArea;

        var screen = (index < 0 || index >= screens.Length)
            ? (WinForms.Screen.PrimaryScreen ?? screens[0])
            : screens[index];

        return DpiCoordinateHelper.GetBoundsDip(screen, this);
    }

    private int GetCurrentMonitorIndex()
    {
        var width = ResolveDimension(ActualWidth, Width, MinWidth, 380);
        var height = ResolveDimension(ActualHeight, Height, MinHeight, 120);
        var current = DpiCoordinateHelper.GetScreenFromDipRect(Left, Top, width, height, this);
        var screens = WinForms.Screen.AllScreens;
        for (var i = 0; i < screens.Length; i++)
        {
            if (screens[i].DeviceName == current.DeviceName)
                return i;
        }

        return 0;
    }

    private void ClampToCurrentWorkArea()
    {
        if (_settingsManager.Settings.FullscreenOverlayMode)
            return;

        var workArea = GetCurrentWorkArea();
        var targetLeft = ClampToWorkAreaX(Left, workArea);
        var targetTop = ClampToWorkAreaY(Top, workArea);

        if (Math.Abs(targetLeft - Left) <= 0.5 && Math.Abs(targetTop - Top) <= 0.5)
            return;

        _isInternalMove = true;
        Left = targetLeft;
        Top = targetTop;
        _isInternalMove = false;
    }

    private double ClampToWorkAreaX(double left, Rect workArea)
    {
        var maxLeft = workArea.Right - ActualWidth + 8;
        var minLeft = workArea.Left - 8;
        if (maxLeft < minLeft)
            maxLeft = minLeft;
        return Math.Max(minLeft, Math.Min(left, maxLeft));
    }

    private double ClampToWorkAreaY(double top, Rect workArea)
    {
        var maxTop = workArea.Bottom - ActualHeight + 24;
        var minTop = workArea.Top - 8;
        if (maxTop < minTop)
            maxTop = minTop;
        return Math.Max(minTop, Math.Min(top, maxTop));
    }

    private static Rect ToRect(Drawing.Rectangle rect)
    {
        return new Rect(rect.Left, rect.Top, rect.Width, rect.Height);
    }

    private static double ResolveDimension(double actual, double configured, double minimum, double fallback)
    {
        if (actual > 0 && !double.IsNaN(actual))
            return actual;

        if (!double.IsNaN(configured) && configured > 0)
            return Math.Max(configured, minimum > 0 ? minimum : 1);

        if (!double.IsNaN(minimum) && minimum > 0)
            return minimum;

        return fallback;
    }

    private static int SafeRoundToInt(double value, int fallback = 0)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return fallback;

        return (int)Math.Round(value);
    }

    private static System.Windows.Point GetScreenPointFromLParam(IntPtr lParam)
    {
        var screenX = unchecked((short)(lParam.ToInt64() & 0xFFFF));
        var screenY = unchecked((short)((lParam.ToInt64() >> 16) & 0xFFFF));
        return new System.Windows.Point(screenX, screenY);
    }

    private static int GetWheelDeltaFromWParam(IntPtr wParam)
    {
        return unchecked((short)((wParam.ToInt64() >> 16) & 0xFFFF));
    }

    private static double GetVerticalOuterMargin(AppSettings settings)
        => Math.Max(OuterContentMargin, Math.Max(0, settings.OuterMargin) * 2);

    private void ApplyEffectiveMaxHeight(AppSettings settings)
    {
        var verticalOuterMargin = GetVerticalOuterMargin(settings);

        if (settings.FullscreenOverlayMode)
        {
            var monitorBounds = GetMonitorBoundsForIndex(settings.SelectedMonitorIndex);
            var maxHeight = Math.Max(120, monitorBounds.Height);
            if (Math.Abs(MaxHeight - maxHeight) > 0.5)
                MaxHeight = maxHeight;

            if (Math.Abs(NotificationScrollViewer.MaxHeight - maxHeight) > 0.5)
                NotificationScrollViewer.MaxHeight = maxHeight;
            return;
        }

        if (settings.ObsFixedWindowMode)
        {
            var obsHeight = Math.Clamp(settings.ObsFixedHeight, 200, 4320);
            var obsScrollMax = Math.Max(120, obsHeight - verticalOuterMargin);
            if (Math.Abs(MaxHeight - obsHeight) > 0.5)
                MaxHeight = obsHeight;

            if (Math.Abs(NotificationScrollViewer.MaxHeight - obsScrollMax) > 0.5)
                NotificationScrollViewer.MaxHeight = obsScrollMax;
            return;
        }

        var workArea = GetCurrentWorkArea();
        var screenMax = Math.Max(200, workArea.Height - (OverlayMargin * 2));
        var effectiveMax = settings.AutoFitMonitorHeight
            ? screenMax
            : Math.Min(Math.Max(200, settings.OverlayMaxHeight), screenMax);
        var scrollViewerMax = Math.Max(120, effectiveMax - verticalOuterMargin);

        if (Math.Abs(MaxHeight - effectiveMax) > 0.5)
            MaxHeight = effectiveMax;

        if (Math.Abs(NotificationScrollViewer.MaxHeight - scrollViewerMax) > 0.5)
            NotificationScrollViewer.MaxHeight = scrollViewerMax;
    }

    private void TryApplyStoredPosition(AppSettings settings)
    {
        if (settings.OverlayLeft is not double targetLeft || settings.OverlayTop is not double targetTop)
            return;

        if (Math.Abs(targetLeft - Left) <= 0.5 && Math.Abs(targetTop - Top) <= 0.5)
            return;

        _isInternalMove = true;
        Left = targetLeft;
        Top = targetTop;
        _isInternalMove = false;
    }

    private void TryApplySingleLineAutoFullWidth(AppSettings settings)
    {
        if (!settings.SingleLineMode || !settings.SingleLineAutoFullWidth)
            return;

        if (settings.LastManualOverlayWidth <= 0)
            settings.LastManualOverlayWidth = Math.Max(MinWidth, settings.OverlayWidth);

        var workArea = GetCurrentWorkArea();
        var targetWidth = Math.Max(MinWidth, workArea.Width + 16);
        var targetLeft = workArea.Left - 8;

        var widthChanged = Math.Abs(targetWidth - Width) > 0.5;
        var leftChanged = Math.Abs(targetLeft - Left) > 0.5;
        if (!widthChanged && !leftChanged)
            return;

        _isInternalMove = true;
        SetCurrentValue(WidthProperty, targetWidth);
        Left = targetLeft;
        _isInternalMove = false;

        settings.OverlayWidth = targetWidth;
        settings.OverlayLeft = targetLeft;
    }
}
