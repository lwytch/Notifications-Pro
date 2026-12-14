using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace NotificationsPro.Converters;

/// <summary>
/// Returns a top margin (4px) for stacked notification fields only when at least one
/// preceding field is enabled and non-empty, preventing doubled gaps and trailing/leading padding.
/// </summary>
public class NotificationStackedFieldMarginConverter : IMultiValueConverter
{
    private static readonly Thickness GapTop = new(0, 4, 0, 0);
    private static readonly Thickness Zero = new(0);

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values == null || values.Length < 2)
            return Zero;

        // 6-value + named target shape (used by SettingsWindow Live Preview)
        if (parameter is string targetField && values.Length >= 6)
        {
            var appVisible = values[0] is true && values[1] is string app && !string.IsNullOrWhiteSpace(app);
            var titleVisible = values[2] is true && values[3] is string title && !string.IsNullOrWhiteSpace(title);
            var bodyVisible = values[4] is true && values[5] is string body && !string.IsNullOrWhiteSpace(body);

            var hasPreceding = targetField switch
            {
                "title" => appVisible,
                "body" => appVisible || titleVisible,
                "timestamp" => appVisible || titleVisible || bodyVisible,
                _ => false
            };

            return hasPreceding ? GapTop : Zero;
        }

        // Compact shape: pairs of (bool isEnabled, string text) for all fields preceding this one
        for (var i = 0; i + 1 < values.Length; i += 2)
        {
            if (values[i] is true && values[i + 1] is string text && !string.IsNullOrWhiteSpace(text))
                return GapTop;
        }

        return Zero;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
