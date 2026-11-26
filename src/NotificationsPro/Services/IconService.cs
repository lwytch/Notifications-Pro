using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;
using NotificationsPro.Helpers;
using NotificationsPro.Models;

namespace NotificationsPro.Services;

/// <summary>
/// Resolves notification icons per app name.
/// Icons are assigned per-app (not per-notification) — all notifications from the same app share the same icon.
/// In-memory icon cache (RAM only, never persisted — privacy safe).
/// </summary>
public class IconService
{
    private const int MaxGeometryCacheEntries = 64;
    private const int MaxIconCacheEntries = 128;

    private static readonly string CustomIconsDir = ManagedAssetPathHelper.GetRoot(ManagedAssetPathHelper.IconsFolderName);

    private readonly ConcurrentDictionary<string, ImageSource?> _iconCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DrawingImage?> _geometryCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Resolve an icon for the given app name based on current settings.
    /// Returns null if no icon should be shown.
    /// </summary>
    public ImageSource? ResolveIcon(string appName, AppSettings settings)
    {
        if (!settings.ShowNotificationIcons) return null;

        // Check per-app override
        var iconKey = settings.DefaultIconPreset;
        if (!string.IsNullOrWhiteSpace(appName) && settings.PerAppIcons.TryGetValue(appName, out var appIcon))
            iconKey = appIcon;

        if (string.IsNullOrWhiteSpace(iconKey) || iconKey == "None") return null;

        // Check if it's a built-in preset
        if (IconPreset.BuiltInIcons.TryGetValue(iconKey, out var geometryPath) && !string.IsNullOrEmpty(geometryPath))
            return GetOrCreateGeometryIcon(iconKey, geometryPath, settings);

        // Check if it's a custom image file path
        return GetOrCreateCustomIcon(iconKey);
    }

    private DrawingImage? GetOrCreateGeometryIcon(string presetName, string geometryPath, AppSettings settings)
    {
        var cacheKey = $"{presetName}_{settings.AccentColor}";
        if (_geometryCache.TryGetValue(cacheKey, out var cached)) return cached;

        try
        {
            var geometry = Geometry.Parse(geometryPath);
            var accentColor = (MediaColor)MediaColorConverter.ConvertFromString(settings.AccentColor);
            var brush = new SolidColorBrush(accentColor);
            brush.Freeze();

            var drawing = new GeometryDrawing(brush, null, geometry);
            drawing.Freeze();

            var image = new DrawingImage(drawing);
            image.Freeze();

            if (_geometryCache.Count >= MaxGeometryCacheEntries)
                _geometryCache.Clear();

            _geometryCache[cacheKey] = image;
            return image;
        }
        catch
        {
            return null;
        }
    }

    private ImageSource? GetOrCreateCustomIcon(string filePath)
    {
        // Validate path confinement BEFORE touching the filesystem so untrusted settings
        // cannot probe arbitrary file existence outside the managed icons directory.
        var managedPath = ManagedAssetPathHelper.ResolveManagedPathOrEmpty(filePath, ManagedAssetPathHelper.IconsFolderName);
        if (string.IsNullOrWhiteSpace(managedPath))
            return null;

        if (_iconCache.TryGetValue(managedPath, out var cached))
            return cached;

        try
        {
            if (!File.Exists(managedPath))
                return null;

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(managedPath, UriKind.Absolute);
            bitmap.DecodePixelWidth = 128; // Pre-scale for performance
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();

            if (_iconCache.Count >= MaxIconCacheEntries)
                _iconCache.Clear();

            _iconCache[managedPath] = bitmap;
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Clear the icon cache (e.g., when accent color changes).
    /// </summary>
    public void ClearCache()
    {
        _iconCache.Clear();
        _geometryCache.Clear();
    }

    public static void EnsureIconsDirExists()
    {
        try { Directory.CreateDirectory(CustomIconsDir); } catch { }
    }

    public static string GetCustomIconsDir() => CustomIconsDir;
}
