using System.Runtime.InteropServices;

namespace NotificationsPro.Helpers;

/// <summary>
/// Safely copies text to the Windows clipboard with brief retries to avoid
/// crashing when another app temporarily holds the clipboard lock.
/// Never logs or persists copied notification content.
/// </summary>
internal static class SafeClipboardHelper
{
    public static bool TrySetText(string text, int maxAttempts = 5)
    {
        if (string.IsNullOrEmpty(text))
            return false;

        var attempts = Math.Max(1, maxAttempts);
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                return true;
            }
            catch (COMException) when (attempt < attempts - 1)
            {
                Thread.Sleep(25 * (attempt + 1));
            }
            catch
            {
                return false;
            }
        }

        return false;
    }
}
