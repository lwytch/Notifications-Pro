using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using NotificationsPro.Helpers;
using NotificationsPro.Models;

namespace NotificationsPro.Services;

/// <summary>
/// Manages named settings profiles stored in %AppData%\NotificationsPro\profiles\.
/// Each profile is a complete AppSettings snapshot saved as a JSON file.
/// Never stores notification content.
/// </summary>
public class ProfileManager
{
    private readonly string _profilesDir;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public ProfileManager() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "NotificationsPro", "profiles"))
    { }

    public ProfileManager(string profilesDir)
    {
        _profilesDir = profilesDir;
    }

    public List<string> GetProfileNames()
    {
        if (!Directory.Exists(_profilesDir))
            return new List<string>();

        return Directory.GetFiles(_profilesDir, "*.json")
            .Select(f => Path.GetFileNameWithoutExtension(f))
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void SaveProfile(string name, AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(name))
            return;

        try
        {
            Directory.CreateDirectory(_profilesDir);
            var filename = ThemeManager.SanitizeFileName(name) + ".json";
            var path = Path.Combine(_profilesDir, filename);
            var snapshot = settings.Clone();
            if (!snapshot.SettingsSchemaVersion.HasValue || snapshot.SettingsSchemaVersion.Value < SettingsManager.CurrentSettingsSchemaVersion)
                snapshot.SettingsSchemaVersion = SettingsManager.CurrentSettingsSchemaVersion;
            snapshot = AppSettingsAssetPathHelper.CreatePortableSnapshot(snapshot);
            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Ignore filesystem write errors for profiles
        }
    }

    public AppSettings? LoadProfile(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !Directory.Exists(_profilesDir))
            return null;

        var filename = ThemeManager.SanitizeFileName(name) + ".json";
        var path = Path.Combine(_profilesDir, filename);
        if (!File.Exists(path))
            return null;

        try
        {
            var fileInfo = new FileInfo(path);
            if (fileInfo.Length > SettingsManager.MaxSettingsFileBytes)
                return null;

            var json = File.ReadAllText(path);
            var hasCardBackgroundMode = SettingsManager.JsonPropertyExists(json, nameof(AppSettings.CardBackgroundMode));
            var hasNotificationAnimationStyle = SettingsManager.JsonPropertyExists(json, nameof(AppSettings.NotificationAnimationStyle));
            var hasAutoFitMonitorHeight = SettingsManager.JsonPropertyExists(json, nameof(AppSettings.AutoFitMonitorHeight));
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded != null)
            {
                SettingsManager.NormalizeLoadedSettings(loaded, hasCardBackgroundMode, hasNotificationAnimationStyle, hasAutoFitMonitorHeight);
                AppSettingsAssetPathHelper.NormalizeForRuntime(loaded);
            }

            return loaded;
        }
        catch
        {
            return null;
        }
    }

    public void DeleteProfile(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !Directory.Exists(_profilesDir))
            return;

        try
        {
            var filename = ThemeManager.SanitizeFileName(name) + ".json";
            var path = Path.Combine(_profilesDir, filename);
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignore filesystem delete errors
        }
    }
}
