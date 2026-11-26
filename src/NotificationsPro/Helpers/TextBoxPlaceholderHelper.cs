using System.Windows;

namespace NotificationsPro.Helpers;

public static class TextBoxPlaceholderHelper
{
    public static readonly DependencyProperty PlaceholderProperty =
        DependencyProperty.RegisterAttached(
            "Placeholder",
            typeof(string),
            typeof(TextBoxPlaceholderHelper),
            new PropertyMetadata(string.Empty));

    public static string GetPlaceholder(DependencyObject element)
        => (string)element.GetValue(PlaceholderProperty);

    public static void SetPlaceholder(DependencyObject element, string value)
        => element.SetValue(PlaceholderProperty, value);
}
