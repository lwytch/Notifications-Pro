namespace NotificationsPro.Helpers;

public static class NotificationCaptureModeHelper
{
    public const string ModeAuto = "Auto";
    public const string ModeWinRt = "Prefer WinRT";
    public const string ModeWinRtOnly = "WinRT Only";
    public const string ModeAccessibility = "Force Accessibility";

    public static string NormalizeMode(string? mode)
    {
        if (string.Equals(mode, ModeWinRt, StringComparison.OrdinalIgnoreCase))
            return ModeWinRt;

        if (string.Equals(mode, ModeWinRtOnly, StringComparison.OrdinalIgnoreCase))
            return ModeWinRtOnly;

        if (string.Equals(mode, ModeAccessibility, StringComparison.OrdinalIgnoreCase))
            return ModeAccessibility;

        return ModeAuto;
    }

    public static bool AllowsAccessibilityFallback(string? mode)
    {
        return !string.Equals(NormalizeMode(mode), ModeWinRtOnly, StringComparison.OrdinalIgnoreCase);
    }

    public static string GetModeDescription(string? mode)
    {
        return NormalizeMode(mode) switch
        {
            ModeWinRtOnly => "Uses official Windows Notification Access (WinRT) only. If permission is denied, revoked, or unavailable, capture stops completely and never uses Accessibility fallback.",
            ModeWinRt => "Tries direct Windows Notification Access (WinRT) first, and falls back to Accessibility capture if WinRT access is unavailable.",
            ModeAccessibility => "Skips Windows Notification Access (WinRT) completely and reads visible notification pop-ups via Windows Accessibility.",
            _ => "Tries direct Windows Notification Access (WinRT) first, and automatically falls back to Accessibility capture if WinRT access is unavailable."
        };
    }
}
