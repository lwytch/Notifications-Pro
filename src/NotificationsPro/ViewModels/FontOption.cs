namespace NotificationsPro.ViewModels;

public sealed class FontOption
{
    public string DisplayName { get; }
    public string FontValue { get; }

    public FontOption(string displayName, string fontValue)
    {
        DisplayName = displayName;
        FontValue = fontValue;
    }

    public override string ToString() => DisplayName;
}
