using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using NotificationsPro.Helpers;
using NotificationsPro.Models;

namespace NotificationsPro.Services;

/// <summary>
/// Manages custom user themes stored in %AppData%\NotificationsPro\themes\.
/// Each theme is a separate JSON file. Never stores notification content.
/// </summary>
public class ThemeManager
{
    internal const long MaxThemeFileBytes = 1_048_576;
    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private readonly string _themesDir;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public ThemeManager() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "NotificationsPro", "themes"))
    { }

    public ThemeManager(string themesDir)
    {
        _themesDir = themesDir;
    }

    public List<ThemePreset> LoadCustomThemes()
    {
        var themes = new List<ThemePreset>();
        if (!Directory.Exists(_themesDir))
            return themes;

        foreach (var file in Directory.GetFiles(_themesDir, "*.json"))
        {
            try
            {
                var fileInfo = new FileInfo(file);
                if (fileInfo.Length > MaxThemeFileBytes)
                    continue;

                var json = File.ReadAllText(file);
                var theme = JsonSerializer.Deserialize<ThemePreset>(json, JsonOptions);
                if (theme != null && !string.IsNullOrWhiteSpace(theme.Name))
                    themes.Add(theme);
            }
            catch
            {
                // Skip corrupted theme files
            }
        }

        return themes.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void SaveCustomTheme(ThemePreset theme)
    {
        if (string.IsNullOrWhiteSpace(theme.Name))
            return;

        try
        {
            Directory.CreateDirectory(_themesDir);
            var filename = SanitizeFileName(theme.Name) + ".json";
            var path = Path.Combine(_themesDir, filename);
            var json = JsonSerializer.Serialize(theme, JsonOptions);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Ignore filesystem write errors for custom themes
        }
    }

    public void DeleteCustomTheme(string themeName)
    {
        if (string.IsNullOrWhiteSpace(themeName) || !Directory.Exists(_themesDir))
            return;

        try
        {
            var filename = SanitizeFileName(themeName) + ".json";
            var path = Path.Combine(_themesDir, filename);
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignore filesystem delete errors
        }
    }

    public static void ExportSettings(AppSettings settings, string filePath)
    {
        if (!settings.SettingsSchemaVersion.HasValue || settings.SettingsSchemaVersion.Value < SettingsManager.CurrentSettingsSchemaVersion)
            settings.SettingsSchemaVersion = SettingsManager.CurrentSettingsSchemaVersion;

        var snapshot = AppSettingsAssetPathHelper.CreatePortableSnapshot(settings);
        var json = JsonSerializer.Serialize(snapshot, JsonOptions);
        File.WriteAllText(filePath, json);
    }

    public static AppSettings? ImportSettings(string filePath)
    {
        if (!File.Exists(filePath))
            return null;

        // Limit import file size to 1 MB to prevent DoS
        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Length > MaxThemeFileBytes)
            return null;

        var json = File.ReadAllText(filePath);
        var hasCardBackgroundMode = SettingsManager.JsonPropertyExists(json, nameof(AppSettings.CardBackgroundMode));
        var hasNotificationAnimationStyle = SettingsManager.JsonPropertyExists(json, nameof(AppSettings.NotificationAnimationStyle));
        var hasAutoFitMonitorHeight = SettingsManager.JsonPropertyExists(json, nameof(AppSettings.AutoFitMonitorHeight));
        var imported = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);

        if (imported != null)
        {
            SettingsManager.NormalizeLoadedSettings(imported, hasCardBackgroundMode, hasNotificationAnimationStyle, hasAutoFitMonitorHeight);
            AppSettingsAssetPathHelper.NormalizeForRuntime(imported);
        }

        return imported;
    }

    internal static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sanitized = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray())
            .Trim()
            .TrimEnd('.');

        if (string.IsNullOrWhiteSpace(sanitized))
            sanitized = "untitled";

        if (sanitized.Length > 80)
            sanitized = sanitized[..80].TrimEnd('.', ' ');

        var dotIndex = sanitized.IndexOf('.');
        var stem = dotIndex >= 0 ? sanitized[..dotIndex] : sanitized;
        if (ReservedWindowsNames.Contains(stem))
            sanitized = $"_{sanitized}";

        return string.IsNullOrWhiteSpace(sanitized) ? "untitled" : sanitized;
    }
}
