using NotificationsPro.Models;
using NotificationsPro.Services;

namespace NotificationsPro.Helpers;

public static class AppSettingsAssetPathHelper
{
    public static AppSettings CreatePortableSnapshot(AppSettings settings)
    {
        var snapshot = settings.Clone();
        NormalizeForRuntime(snapshot);

        snapshot.DefaultSound = ToPortableSoundReference(snapshot.DefaultSound);
        snapshot.PerAppSounds = BuildCaseInsensitiveMap(
            snapshot.PerAppSounds,
            ToPortableSoundReference,
            value => !IsDefaultSound(value));

        snapshot.DefaultIconPreset = ToPortableIconReference(snapshot.DefaultIconPreset);
        snapshot.PerAppIcons = BuildCaseInsensitiveMap(
            snapshot.PerAppIcons,
            ToPortableIconReference,
            value => !string.IsNullOrWhiteSpace(value) && !string.Equals(value, "None", StringComparison.OrdinalIgnoreCase));

        snapshot.CardBackgroundImagePath = ManagedAssetPathHelper.ToPortableManagedPathOrEmpty(
            snapshot.CardBackgroundImagePath,
            ManagedAssetPathHelper.BackgroundsFolderName);
        snapshot.FullscreenOverlayImagePath = ManagedAssetPathHelper.ToPortableManagedPathOrEmpty(
            snapshot.FullscreenOverlayImagePath,
            ManagedAssetPathHelper.BackgroundsFolderName);
        snapshot.PerAppBackgroundImages = BuildCaseInsensitiveMap(
            snapshot.PerAppBackgroundImages,
            value => ManagedAssetPathHelper.ToPortableManagedPathOrEmpty(value, ManagedAssetPathHelper.BackgroundsFolderName),
            value => !string.IsNullOrWhiteSpace(value));

        return snapshot;
    }

    public static void NormalizeForRuntime(AppSettings settings)
    {
        settings.DefaultSound = NormalizeSoundReference(settings.DefaultSound);
        settings.PerAppSounds = BuildCaseInsensitiveMap(
            settings.PerAppSounds,
            NormalizeSoundReference,
            value => !IsDefaultSound(value));

        settings.DefaultIconPreset = NormalizeIconReference(settings.DefaultIconPreset);
        settings.PerAppIcons = BuildCaseInsensitiveMap(
            settings.PerAppIcons,
            NormalizeIconReference,
            value => !string.IsNullOrWhiteSpace(value) && !string.Equals(value, "None", StringComparison.OrdinalIgnoreCase));

        settings.CardBackgroundImagePath = ManagedAssetPathHelper.ResolveManagedPathOrEmpty(
            settings.CardBackgroundImagePath,
            ManagedAssetPathHelper.BackgroundsFolderName);
        settings.FullscreenOverlayImagePath = ManagedAssetPathHelper.ResolveManagedPathOrEmpty(
            settings.FullscreenOverlayImagePath,
            ManagedAssetPathHelper.BackgroundsFolderName);
        settings.PerAppBackgroundImages = BuildCaseInsensitiveMap(
            settings.PerAppBackgroundImages,
            value => ManagedAssetPathHelper.ResolveManagedPathOrEmpty(value, ManagedAssetPathHelper.BackgroundsFolderName),
            value => !string.IsNullOrWhiteSpace(value));
    }

    /// <summary>
    /// Safely normalizes dictionary entries into a case-insensitive dictionary without throwing
    /// on null dictionaries or case-only duplicate keys in hand-edited/imported JSON.
    /// </summary>
    private static Dictionary<string, string> BuildCaseInsensitiveMap(
        IDictionary<string, string>? source,
        Func<string?, string> transform,
        Func<string, bool> keepValue)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (source == null)
            return result;

        foreach (var entry in source)
        {
            var key = entry.Key?.Trim();
            if (string.IsNullOrWhiteSpace(key))
                continue;

            var value = transform(entry.Value);
            if (!keepValue(value))
                continue;

            result[key] = value;
        }

        return result;
    }

    internal static string NormalizeSoundReference(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (IsDefaultSound(trimmed))
            return "None";

        var expanded = Environment.ExpandEnvironmentVariables(trimmed);
        var trustedSystemSound = SoundService.GetWindowsSounds()
            .FirstOrDefault(sound => string.Equals(sound.WavPath, expanded, StringComparison.OrdinalIgnoreCase));
        if (trustedSystemSound != null)
            return trustedSystemSound.WavPath;

        var managedSoundPath = ManagedAssetPathHelper.ResolveManagedPathOrEmpty(
            expanded,
            ManagedAssetPathHelper.SoundsFolderName);

        return string.IsNullOrWhiteSpace(managedSoundPath)
            ? "None"
            : managedSoundPath;
    }

    private static string ToPortableSoundReference(string? value)
    {
        var normalized = NormalizeSoundReference(value);
        if (IsDefaultSound(normalized))
            return "None";

        var portableManagedSound = ManagedAssetPathHelper.ToPortableManagedPathOrEmpty(
            normalized,
            ManagedAssetPathHelper.SoundsFolderName);

        return string.IsNullOrWhiteSpace(portableManagedSound)
            ? normalized
            : portableManagedSound;
    }

    private static string NormalizeIconReference(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed) || string.Equals(trimmed, "None", StringComparison.OrdinalIgnoreCase))
            return "None";

        if (IconPreset.BuiltInIcons.ContainsKey(trimmed))
            return trimmed;

        return ManagedAssetPathHelper.ResolveManagedPathOrEmpty(trimmed, ManagedAssetPathHelper.IconsFolderName);
    }

    private static string ToPortableIconReference(string? value)
    {
        var normalized = NormalizeIconReference(value);
        if (string.IsNullOrWhiteSpace(normalized) || string.Equals(normalized, "None", StringComparison.OrdinalIgnoreCase))
            return "None";

        if (IconPreset.BuiltInIcons.ContainsKey(normalized))
            return normalized;

        return ManagedAssetPathHelper.ToPortableManagedPathOrEmpty(normalized, ManagedAssetPathHelper.IconsFolderName);
    }

    private static bool IsDefaultSound(string? value)
    {
        return string.IsNullOrWhiteSpace(value) || string.Equals(value, "None", StringComparison.OrdinalIgnoreCase);
    }
}
