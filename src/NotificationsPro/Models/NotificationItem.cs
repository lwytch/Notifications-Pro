using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using NotificationsPro.Helpers;

namespace NotificationsPro.Models;

/// <summary>
/// In-memory-only notification data. Never serialized or persisted.
/// Discarded from memory after display expires.
/// </summary>
public class NotificationItem : INotifyPropertyChanged
{
    public string AppName { get; }
    public string Title { get; }
    public string Body { get; }
    public DateTime ReceivedAt { get; }

    private bool _isExpiring;
    public bool IsExpiring
    {
        get => _isExpiring;
        set
        {
            if (_isExpiring == value)
                return;

            _isExpiring = value;
            OnPropertyChanged();
        }
    }

    public string RelativeTimeText
    {
        get
        {
            var elapsed = DateTime.Now - ReceivedAt;
            if (elapsed.TotalSeconds < 10) return "just now";
            if (elapsed.TotalSeconds < 60) return $"{(int)elapsed.TotalSeconds}s ago";
            if (elapsed.TotalMinutes < 60) return $"{(int)elapsed.TotalMinutes}m ago";
            return $"{(int)elapsed.TotalHours}h ago";
        }
    }

    private bool _isHighlighted;
    public bool IsHighlighted
    {
        get => _isHighlighted;
        set
        {
            if (_isHighlighted == value)
                return;

            _isHighlighted = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Per-notification highlight color (hex). Empty means fall back to the global HighlightColor.</summary>
    private string _highlightColor = string.Empty;
    public string HighlightColor
    {
        get => _highlightColor;
        set
        {
            var normalized = value ?? string.Empty;
            if (string.Equals(_highlightColor, normalized, StringComparison.Ordinal))
                return;

            _highlightColor = normalized;
            OnPropertyChanged();
        }
    }

    private string _highlightAnimation = HighlightAnimationHelper.None;
    public string HighlightAnimation
    {
        get => _highlightAnimation;
        set
        {
            var normalized = HighlightAnimationHelper.Normalize(value);
            if (string.Equals(_highlightAnimation, normalized, StringComparison.Ordinal))
                return;

            _highlightAnimation = normalized;
            OnPropertyChanged();
        }
    }

    private double _highlightOverlayOpacity = 0.25;
    public double HighlightOverlayOpacity
    {
        get => _highlightOverlayOpacity;
        set
        {
            var normalized = double.IsNaN(value) ? 0.25 : Math.Clamp(value, 0.05, 0.80);
            if (Math.Abs(_highlightOverlayOpacity - normalized) < 0.0001)
                return;

            _highlightOverlayOpacity = normalized;
            OnPropertyChanged();
        }
    }

    private Thickness _highlightCardBorderThickness = new(1);
    public Thickness HighlightCardBorderThickness
    {
        get => _highlightCardBorderThickness;
        set
        {
            if (_highlightCardBorderThickness.Equals(value))
                return;

            _highlightCardBorderThickness = value;
            OnPropertyChanged();
        }
    }

    private string _backgroundImageMode = Helpers.CardBackgroundModeHelper.Solid;
    public string BackgroundImageMode
    {
        get => _backgroundImageMode;
        set
        {
            var normalized = value ?? Helpers.CardBackgroundModeHelper.Solid;
            if (string.Equals(_backgroundImageMode, normalized, StringComparison.Ordinal))
                return;

            _backgroundImageMode = normalized;
            OnPropertyChanged();
        }
    }

    private string _backgroundImagePath = string.Empty;
    public string BackgroundImagePath
    {
        get => _backgroundImagePath;
        set
        {
            var normalized = value ?? string.Empty;
            if (string.Equals(_backgroundImagePath, normalized, StringComparison.Ordinal))
                return;

            _backgroundImagePath = normalized;
            OnPropertyChanged();
        }
    }

    private double _backgroundImageOpacity = 0.45;
    public double BackgroundImageOpacity
    {
        get => _backgroundImageOpacity;
        set
        {
            if (Math.Abs(_backgroundImageOpacity - value) < 0.0001)
                return;

            _backgroundImageOpacity = value;
            OnPropertyChanged();
        }
    }

    private double _backgroundImageHueDegrees;
    public double BackgroundImageHueDegrees
    {
        get => _backgroundImageHueDegrees;
        set
        {
            if (Math.Abs(_backgroundImageHueDegrees - value) < 0.0001)
                return;

            _backgroundImageHueDegrees = value;
            OnPropertyChanged();
        }
    }

    private double _backgroundImageBrightness = 1.0;
    public double BackgroundImageBrightness
    {
        get => _backgroundImageBrightness;
        set
        {
            if (Math.Abs(_backgroundImageBrightness - value) < 0.0001)
                return;

            _backgroundImageBrightness = value;
            OnPropertyChanged();
        }
    }

    private double _backgroundImageSaturation = 1.0;
    public double BackgroundImageSaturation
    {
        get => _backgroundImageSaturation;
        set
        {
            if (Math.Abs(_backgroundImageSaturation - value) < 0.0001)
                return;

            _backgroundImageSaturation = value;
            OnPropertyChanged();
        }
    }

    private double _backgroundImageContrast = 1.0;
    public double BackgroundImageContrast
    {
        get => _backgroundImageContrast;
        set
        {
            if (Math.Abs(_backgroundImageContrast - value) < 0.0001)
                return;

            _backgroundImageContrast = value;
            OnPropertyChanged();
        }
    }

    private bool _backgroundImageBlackAndWhite;
    public bool BackgroundImageBlackAndWhite
    {
        get => _backgroundImageBlackAndWhite;
        set
        {
            if (_backgroundImageBlackAndWhite == value)
                return;

            _backgroundImageBlackAndWhite = value;
            OnPropertyChanged();
        }
    }

    private string _backgroundImageFitMode = "Fill Card";
    public string BackgroundImageFitMode
    {
        get => _backgroundImageFitMode;
        set
        {
            var normalized = value ?? "Fill Card";
            if (string.Equals(_backgroundImageFitMode, normalized, StringComparison.Ordinal))
                return;

            _backgroundImageFitMode = normalized;
            OnPropertyChanged();
        }
    }

    private string _backgroundImagePlacement = "Inside Padding";
    public string BackgroundImagePlacement
    {
        get => _backgroundImagePlacement;
        set
        {
            var normalized = value ?? "Inside Padding";
            if (string.Equals(_backgroundImagePlacement, normalized, StringComparison.Ordinal))
                return;

            _backgroundImagePlacement = normalized;
            OnPropertyChanged();
        }
    }

    private string _backgroundImageVerticalFocus = Helpers.ImageVerticalFocusHelper.Center;
    public string BackgroundImageVerticalFocus
    {
        get => _backgroundImageVerticalFocus;
        set
        {
            var normalized = value ?? Helpers.ImageVerticalFocusHelper.Center;
            if (string.Equals(_backgroundImageVerticalFocus, normalized, StringComparison.Ordinal))
                return;

            _backgroundImageVerticalFocus = normalized;
            OnPropertyChanged();
        }
    }

    public bool? ReadAloudEnabledOverride { get; set; }
    public string ReadAloudModeOverride { get; set; } = string.Empty;
    public bool IsLocalPreview { get; set; }

    internal string? PreviewHighlightColorOverride { get; set; }
    internal string? PreviewHighlightAnimationOverride { get; set; }
    internal double? PreviewHighlightOverlayOpacityOverride { get; set; }
    internal string? PreviewHighlightBorderModeOverride { get; set; }
    internal double? PreviewHighlightBorderThicknessOverride { get; set; }

    public void NotifyTimestampChanged() => OnPropertyChanged(nameof(RelativeTimeText));

    public NotificationItem(string appName, string title, string body)
    {
        AppName = appName ?? string.Empty;
        Title = title ?? string.Empty;
        Body = body ?? string.Empty;
        ReceivedAt = DateTime.Now;
    }

    public NotificationItem(string title, string body)
        : this(string.Empty, title, body)
    {
    }

    public bool IsDuplicateOf(string appName, string title, string body, TimeSpan window)
    {
        return AppName == appName
            && Title == title
            && Body == body
            && (DateTime.Now - ReceivedAt) < window;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
