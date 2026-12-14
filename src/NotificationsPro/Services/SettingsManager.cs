using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using NotificationsPro.Helpers;
using NotificationsPro.Models;

namespace NotificationsPro.Services;

public class SettingsManager
{
    public const int CurrentSettingsSchemaVersion = 6;
    internal const long MaxSettingsFileBytes = 1_048_576;

    private static readonly string DefaultSettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "NotificationsPro");

    private readonly string _settingsDir;
    private readonly string _settingsPath;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public AppSettings Settings { get; private set; } = new();
    public bool HadExistingSettingsFile { get; private set; }

    public event Action? SettingsChanged;

    public SettingsManager() : this(DefaultSettingsDir) { }

    /// <summary>
    /// Constructor accepting a custom settings directory (used for testing).
    /// </summary>
    public SettingsManager(string settingsDir)
    {
        _settingsDir = settingsDir;
        _settingsPath = Path.Combine(settingsDir, "settings.json");
    }

    public void Load()
    {
        HadExistingSettingsFile = File.Exists(_settingsPath);

        try
        {
            if (HadExistingSettingsFile)
            {
                var fileInfo = new FileInfo(_settingsPath);
                if (fileInfo.Length > MaxSettingsFileBytes)
                {
                    Settings = new AppSettings();
                }
                else
                {
                    var json = File.ReadAllText(_settingsPath);
                    var hasCardBackgroundMode = JsonPropertyExists(json, nameof(AppSettings.CardBackgroundMode));
                    var hasNotificationAnimationStyle = JsonPropertyExists(json, nameof(AppSettings.NotificationAnimationStyle));
                    var hasAutoFitMonitorHeight = JsonPropertyExists(json, nameof(AppSettings.AutoFitMonitorHeight));
                    var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                    if (loaded != null)
                    {
                        NormalizeLoadedSettings(loaded, hasCardBackgroundMode, hasNotificationAnimationStyle, hasAutoFitMonitorHeight);
                        AppSettingsAssetPathHelper.NormalizeForRuntime(loaded);
                        Settings = loaded;
                    }
                }
            }
        }
        catch
        {
            // If settings file is corrupted, use defaults silently.
            // Never log notification content — settings file never contains any.
            Settings = new AppSettings();
        }

        var primaryScreenHeight = DpiCoordinateHelper.GetPrimaryWorkAreaHeightDip();
        if (StartupSettingsMigrationHelper.Apply(Settings, primaryScreenHeight, HadExistingSettingsFile))
            Save();
    }

    public void Save()
    {
        string? tempPath = null;
        try
        {
            Directory.CreateDirectory(_settingsDir);
            if (!Settings.SettingsSchemaVersion.HasValue || Settings.SettingsSchemaVersion.Value < CurrentSettingsSchemaVersion)
                Settings.SettingsSchemaVersion = CurrentSettingsSchemaVersion;
            var snapshot = AppSettingsAssetPathHelper.CreatePortableSnapshot(Settings);
            var json = JsonSerializer.Serialize(snapshot, JsonOptions);

            // Atomic write: write temp file in the same directory then replace settings.json
            // so a crash or concurrent save cannot leave a truncated/corrupt settings file.
            tempPath = Path.Combine(_settingsDir, $"settings.{Guid.NewGuid():N}.tmp");
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _settingsPath, overwrite: true);
            tempPath = null;
        }
        catch
        {
            // Fail silently — settings are UI preferences only.
        }
        finally
        {
            if (tempPath != null)
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }

    public void Apply(AppSettings updated)
    {
        NormalizeLoadedSettings(updated, hasCardBackgroundMode: true, hasNotificationAnimationStyle: true);
        AppSettingsAssetPathHelper.NormalizeForRuntime(updated);
        Settings = updated;
        Save();
        SettingsChanged?.Invoke();
    }

    public void ResetToDefaults()
    {
        var defaults = new AppSettings();
        var primaryScreenHeight = DpiCoordinateHelper.GetPrimaryWorkAreaHeightDip();
        if (primaryScreenHeight.HasValue && primaryScreenHeight.Value > 0)
        {
            defaults.OverlayMaxHeight = Math.Clamp(Math.Round(primaryScreenHeight.Value), 200, 4320);
        }
        defaults.SettingsSchemaVersion = CurrentSettingsSchemaVersion;
        Settings = defaults;
        Save();
        SettingsChanged?.Invoke();
    }

    private static string NormalizeIdleColor(string? value, string fallback)
    {
        try
        {
            return System.Windows.Media.ColorConverter.ConvertFromString(value ?? "") is System.Windows.Media.Color
                ? value! : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    internal static void NormalizeLoadedSettings(
        AppSettings settings,
        bool hasCardBackgroundMode,
        bool hasNotificationAnimationStyle,
        bool hasAutoFitMonitorHeight = true)
    {
        settings.MutedApps = (settings.MutedApps ?? new List<string>())
            .Select(app => app?.Trim() ?? string.Empty)
            .Where(app => !string.IsNullOrWhiteSpace(app))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        settings.HighlightKeywords ??= new List<string>();
        settings.PerKeywordColors ??= new Dictionary<string, string>();
        settings.MuteKeywords ??= new List<string>();
        settings.HighlightKeywordRegexFlags ??= new Dictionary<string, bool>();
        settings.MuteKeywordRegexFlags ??= new Dictionary<string, bool>();
        settings.HighlightRules ??= new List<HighlightRuleDefinition>();
        settings.MuteRules ??= new List<MuteRuleDefinition>();
        settings.NarrationRules ??= new List<NarrationRuleDefinition>();
        settings.SpokenMutedApps ??= new List<string>();
        settings.PerAppIcons ??= new Dictionary<string, string>();
        settings.PerAppSounds ??= new Dictionary<string, string>();
        settings.PerAppBackgroundImages ??= new Dictionary<string, string>();
        settings.PresentationApps ??= new List<string>();

        // Clamp core numeric ranges to guard against corrupt or malicious JSON payloads.
        settings.FontSize = ClampFinite(settings.FontSize, 6, 72, 14);
        settings.TitleFontSize = ClampFinite(settings.TitleFontSize, 6, 72, 16);
        settings.AppNameFontSize = ClampFinite(settings.AppNameFontSize, 6, 72, 14);
        settings.TimestampFontSize = ClampFinite(settings.TimestampFontSize, 8, 32, 11);
        settings.LineSpacing = ClampFinite(settings.LineSpacing, 0.8, 3.0, 1.5);
        settings.BackgroundOpacity = ClampFinite(settings.BackgroundOpacity, 0.05, 1.0, 0.94);
        settings.CornerRadius = ClampFinite(settings.CornerRadius, 0, 100, 20);
        settings.Padding = ClampFinite(settings.Padding, 0, 64, 16);
        settings.CardGap = ClampFinite(settings.CardGap, 0, 48, 8);
        settings.OuterMargin = ClampFinite(settings.OuterMargin, 0, 48, 4);
        settings.AccentThickness = ClampFinite(settings.AccentThickness, 0, 16, 3);
        settings.BorderThickness = ClampFinite(settings.BorderThickness, 0, 12, 1);

        settings.NotificationDuration = ClampFinite(settings.NotificationDuration, 1, 300, 5);
        settings.MaxVisibleNotifications = Math.Clamp(settings.MaxVisibleNotifications, 1, AppSettings.MaxVisibleNotificationsUpperBound);
        settings.MaxAppNameLines = Math.Clamp(settings.MaxAppNameLines, 1, 20);
        settings.MaxTitleLines = Math.Clamp(settings.MaxTitleLines, 1, 20);
        settings.MaxBodyLines = Math.Clamp(settings.MaxBodyLines, 1, 50);
        settings.IdleOpacity = ClampFinite(settings.IdleOpacity, 0.05, 1, 0.42);
        settings.IdleFontSize = ClampFinite(settings.IdleFontSize, 6, 72, 14);
        settings.IdlePadding = ClampFinite(settings.IdlePadding, 0, 64, 16);
        settings.IdleCornerRadius = ClampFinite(settings.IdleCornerRadius, 0, 100, 20);
        settings.IdleBorderThickness = ClampFinite(settings.IdleBorderThickness, 0, 12, 0);
        settings.SingleLineTextGap = ClampFinite(settings.SingleLineTextGap, 0, 64, 8);
        settings.IdleBackgroundColor = NormalizeIdleColor(settings.IdleBackgroundColor, "#202020");
        settings.IdleTextColor = NormalizeIdleColor(settings.IdleTextColor, "#E6E6E6");
        settings.IdleBorderColor = NormalizeIdleColor(settings.IdleBorderColor, "#3A3A3A");
        settings.SingleLineMaxLines = Math.Clamp(settings.SingleLineMaxLines, 1, 12);
        settings.ExitAnimationDurationMs = ClampFinite(settings.ExitAnimationDurationMs, 0, 3000, 1200);
        settings.ExitAnimationStyle = NotificationAnimationStyleHelper.Normalize(settings.ExitAnimationStyle);
        settings.ExitAnimationEasing = AnimationEasingHelper.Normalize(settings.ExitAnimationEasing);
        settings.ExitSlideDirection = settings.ExitSlideDirection?.Trim() switch
        {
            "Right" => "Right", "Top" => "Top", "Bottom" => "Bottom", _ => "Left"
        };
        settings.AnimationDurationMs = ClampFinite(settings.AnimationDurationMs, 0, 3000, 1200);
        settings.DeduplicationWindowSeconds = ClampFinite(settings.DeduplicationWindowSeconds, 0, 60, 2);
        settings.BurstLimitCount = Math.Clamp(settings.BurstLimitCount, 1, 100);
        settings.BurstLimitWindowSeconds = ClampFinite(settings.BurstLimitWindowSeconds, 1, 60, 5);
        settings.AutoDurationBaseSeconds = ClampFinite(settings.AutoDurationBaseSeconds, 1, 120, 5.0);
        settings.AutoDurationSecondsPerLine = ClampFinite(settings.AutoDurationSecondsPerLine, 0, 30, 2.0);
        settings.IconSize = ClampFinite(settings.IconSize, 16, 48, 24);
        settings.ReadNotificationsAloudRate = ClampFinite(settings.ReadNotificationsAloudRate, 0.5, 6.0, 1.0);
        settings.ReadNotificationsAloudVolume = ClampFinite(settings.ReadNotificationsAloudVolume, 0.0, 1.0, 1.0);
        settings.OverlayWidth = ClampFinite(settings.OverlayWidth, 220, 7680, 380);
        settings.LastManualOverlayWidth = ClampFinite(settings.LastManualOverlayWidth, 220, 7680, settings.OverlayWidth);
        settings.OverlayMaxHeight = ClampFinite(settings.OverlayMaxHeight, 200, 4320, 480);
        if (!hasAutoFitMonitorHeight && Math.Abs(settings.OverlayMaxHeight - 480) > 0.5)
            settings.AutoFitMonitorHeight = false;
        settings.OverlayHeightMode = OverlayHeightModeHelper.NormalizeHeightMode(settings.OverlayHeightMode);
        settings.FitOverflowMode = OverlayHeightModeHelper.NormalizeFitOverflowMode(settings.FitOverflowMode);
        settings.SnapDistance = ClampFinite(settings.SnapDistance, 0, 100, 20);
        settings.OverlayScrollbarWidth = ClampFinite(settings.OverlayScrollbarWidth, 4, 20, 8);
        settings.OverlayScrollbarOpacity = ClampFinite(settings.OverlayScrollbarOpacity, 0.1, 1.0, 1.0);
        settings.FullscreenOverlayOpacity = ClampFinite(settings.FullscreenOverlayOpacity, 0.1, 1.0, 0.5);
        settings.ObsFixedWidth = ClampFinite(settings.ObsFixedWidth, 200, 7680, 400);
        settings.ObsFixedHeight = ClampFinite(settings.ObsFixedHeight, 200, 4320, 600);
        settings.PerAppTintOpacity = ClampFinite(settings.PerAppTintOpacity, 0.0, 1.0, 0.15);
        settings.SettingsWindowOpacity = ClampFinite(settings.SettingsWindowOpacity, 0.1, 1.0, 0.95);
        settings.SettingsSurfaceOpacity = ClampFinite(settings.SettingsSurfaceOpacity, 0.0, 1.0, 1.0);
        settings.SettingsElementOpacity = ClampFinite(settings.SettingsElementOpacity, 0.05, 1.0, 1.0);
        settings.SettingsWindowCornerRadius = ClampFinite(settings.SettingsWindowCornerRadius, 0, 48, 20);
        settings.SessionArchiveMaxItems = Math.Clamp(settings.SessionArchiveMaxItems, 10, 1000);

        if (string.IsNullOrWhiteSpace(settings.DayThemeName)
            || string.Equals(settings.DayThemeName.Trim(), "Windows Light", StringComparison.OrdinalIgnoreCase))
        {
            settings.DayThemeName = "Light";
        }
        if (string.IsNullOrWhiteSpace(settings.NightThemeName))
            settings.NightThemeName = "Windows Dark";

        settings.ReadNotificationsAloudTriggerMode = NarrationTriggerModeHelper.Normalize(settings.ReadNotificationsAloudTriggerMode);
        settings.NotificationCaptureMode = NotificationCaptureModeHelper.NormalizeMode(settings.NotificationCaptureMode);
        settings.NotificationAnimationStyle = NotificationAnimationStyleHelper.Normalize(
            hasNotificationAnimationStyle
                ? settings.NotificationAnimationStyle
                : NotificationAnimationStyleHelper.FromLegacyFadeOnly(settings.FadeOnlyAnimation));
        settings.FadeOnlyAnimation = NotificationAnimationStyleHelper.IsLegacyFadeOnly(settings.NotificationAnimationStyle);
        settings.AnimationEasing = AnimationEasingHelper.Normalize(settings.AnimationEasing);
        settings.HighlightOverlayOpacity = ClampFinite(settings.HighlightOverlayOpacity, 0.05, 0.80, 0.25);
        settings.HighlightAnimation = HighlightAnimationHelper.Normalize(settings.HighlightAnimation);
        settings.HighlightBorderMode = HighlightBorderModeHelper.Normalize(settings.HighlightBorderMode);
        settings.HighlightBorderThickness = ClampFinite(settings.HighlightBorderThickness, 0.5, 8.0, 1);
        settings.OverlayScrollbarTrackColor = string.IsNullOrWhiteSpace(settings.OverlayScrollbarTrackColor)
            ? "#141414"
            : settings.OverlayScrollbarTrackColor;
        settings.OverlayScrollbarThumbColor = string.IsNullOrWhiteSpace(settings.OverlayScrollbarThumbColor)
            ? "#4F4F4F"
            : settings.OverlayScrollbarThumbColor;
        settings.OverlayScrollbarThumbHoverColor = string.IsNullOrWhiteSpace(settings.OverlayScrollbarThumbHoverColor)
            ? "#0078D4"
            : settings.OverlayScrollbarThumbHoverColor;
        settings.OverlayScrollbarPadding = ClampFinite(settings.OverlayScrollbarPadding, 0.0, 6.0, 1.5);
        settings.OverlayScrollbarContentGap = ClampFinite(settings.OverlayScrollbarContentGap, 0.0, 24.0, 10.0);
        settings.OverlayScrollbarCornerRadius = ClampFinite(settings.OverlayScrollbarCornerRadius, 0.0, 12.0, 6.0);
        settings.CardBackgroundMode = CardBackgroundModeHelper.Normalize(
            !hasCardBackgroundMode && !string.IsNullOrWhiteSpace(settings.CardBackgroundImagePath)
                ? CardBackgroundModeHelper.Image
                : settings.CardBackgroundMode);
        settings.CardBackgroundImageOpacity = ClampFinite(settings.CardBackgroundImageOpacity, 0.0, 1.0, 0.45);
        settings.CardBackgroundImageHueDegrees = ClampFinite(settings.CardBackgroundImageHueDegrees, -180, 180, 0.0);
        settings.CardBackgroundImageBrightness = ClampFinite(settings.CardBackgroundImageBrightness, 0.2, 2.0, 1.0);
        settings.CardBackgroundImageSaturation = ClampFinite(settings.CardBackgroundImageSaturation, 0.0, 2.0, 1.0);
        settings.CardBackgroundImageContrast = ClampFinite(settings.CardBackgroundImageContrast, 0.2, 2.0, 1.0);
        settings.CardBackgroundImageFitMode = CardBackgroundImageFitModeHelper.Normalize(settings.CardBackgroundImageFitMode);
        settings.CardBackgroundImagePlacement = CardBackgroundImagePlacementHelper.Normalize(settings.CardBackgroundImagePlacement);
        settings.CardBackgroundImageVerticalFocus = ImageVerticalFocusHelper.Normalize(settings.CardBackgroundImageVerticalFocus);
        settings.FullscreenOverlayImageHueDegrees = ClampFinite(settings.FullscreenOverlayImageHueDegrees, -180, 180, 0.0);
        settings.FullscreenOverlayImageBrightness = ClampFinite(settings.FullscreenOverlayImageBrightness, 0.2, 2.0, 1.0);
        settings.FullscreenOverlayImageSaturation = ClampFinite(settings.FullscreenOverlayImageSaturation, 0.0, 2.0, 1.0);
        settings.FullscreenOverlayImageContrast = ClampFinite(settings.FullscreenOverlayImageContrast, 0.2, 2.0, 1.0);
        settings.FullscreenOverlayImageFitMode = CardBackgroundImageFitModeHelper.Normalize(settings.FullscreenOverlayImageFitMode);
        settings.FullscreenOverlayImageVerticalFocus = ImageVerticalFocusHelper.Normalize(settings.FullscreenOverlayImageVerticalFocus);
        foreach (var rule in settings.HighlightRules)
        {
            rule.Scope = NotificationMatchScopeHelper.Normalize(rule.Scope);
            rule.AppFilter = rule.AppFilter?.Trim() ?? string.Empty;
            rule.Animation = string.IsNullOrWhiteSpace(rule.Animation)
                ? string.Empty
                : HighlightAnimationHelper.Normalize(rule.Animation);
            rule.BorderMode = string.IsNullOrWhiteSpace(rule.BorderMode)
                ? string.Empty
                : HighlightBorderModeHelper.Normalize(rule.BorderMode);
            rule.OverlayOpacity = rule.OverlayOpacity.HasValue
                ? ClampFinite(rule.OverlayOpacity.Value, 0.05, 0.80, 0.25)
                : null;
            rule.BorderThickness = rule.BorderThickness.HasValue
                ? ClampFinite(rule.BorderThickness.Value, 0.5, 8.0, 1.0)
                : null;
        }
        settings.SettingsThemeMode = SettingsThemeService.ResolveThemeModeForLoadedSettings(settings);
    }

    private static double ClampFinite(double value, double min, double max, double fallback)
    {
        return double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
    }

    internal static bool JsonPropertyExists(string json, string propertyName)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }
}
