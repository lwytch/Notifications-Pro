using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace NotificationsPro.Converters;

/// <summary>Shows spacing only between enabled, nonempty banner fields.</summary>
public class NotificationBannerGapConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 7)
            return Visibility.Collapsed;

        var fields = new[]
        {
            values[0] is true && values[1] is string app && !string.IsNullOrWhiteSpace(app),
            values[2] is true && values[3] is string title && !string.IsNullOrWhiteSpace(title),
            values[4] is true && values[5] is string body && !string.IsNullOrWhiteSpace(body),
            values[6] is true
        };
        var index = parameter?.ToString() switch { "app" => 0, "title" => 1, "body" => 2, _ => -1 };
        return index >= 0 && fields[index] && fields.Skip(index + 1).Any(visible => visible)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
