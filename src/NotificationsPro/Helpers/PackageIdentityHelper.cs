using Windows.ApplicationModel;

namespace NotificationsPro.Helpers;

/// <summary>
/// Detects whether the current process is running with MSIX package identity
/// (required by Windows for reliable WinRT UserNotificationListener access).
/// </summary>
public static class PackageIdentityHelper
{
    public static bool HasPackageIdentity()
    {
        try
        {
            _ = Package.Current.Id.FullName;
            return true;
        }
        catch
        {
            return false;
        }
    }
}
