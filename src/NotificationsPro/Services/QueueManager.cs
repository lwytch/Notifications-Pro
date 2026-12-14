using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;
using NotificationsPro.Helpers;
using NotificationsPro.Models;
using NotificationsPro.ViewModels;

namespace NotificationsPro.Services;

/// <summary>
/// Manages the in-memory notification queue.
/// - Max N visible notifications at a time (from settings).
/// - Overflow notifications store only a count (content is discarded).
/// - All notification content exists only in RAM and is discarded after expiry.
/// </summary>
public class QueueManager : BaseViewModel
{
    private sealed class ExpiryTimerState
    {
        public DispatcherTimer? ActiveTimer { get; set; }
        public DispatcherTimer? RemoveTimer { get; set; }
        public TimeSpan Remaining { get; set; }
        public DateTime StartedAtUtc { get; set; }
        public bool IsPaused { get; set; }
        public bool IsExpiring { get; set; }
    }

    private readonly SettingsManager _settingsManager;
    private readonly ObservableCollection<NotificationItem> _visibleNotifications = new();
    private readonly Dictionary<NotificationItem, ExpiryTimerState> _expiryTimers = new();
    private readonly List<DateTime> _recentNotificationTimes = new();
    private bool _timersPaused;

    /// <summary>
    /// App names seen this session (RAM only, never persisted). Used by Settings UI for mute toggles.
    /// </summary>
    public HashSet<string> SeenAppNames { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Session-only notification archive (RAM only, never persisted to disk).
    /// Stores lightweight snapshots of notifications that were displayed this session.
    /// Cleared when the app closes. Opt-in via SessionArchiveEnabled setting.
    /// </summary>
    public List<ArchiveEntry> SessionArchive { get; } = new();

    public record ArchiveEntry(string AppName, string Title, string Body, DateTime ReceivedAt);

    public ReadOnlyObservableCollection<NotificationItem> VisibleNotifications { get; }

    private int _overflowCount;
    public int OverflowCount
    {
        get => _overflowCount;
        private set
        {
            if (SetProperty(ref _overflowCount, value))
                OnPropertyChanged(nameof(HasOverflow));
        }
    }

    public bool HasOverflow => OverflowCount > 0;

    /// <summary>
    /// Fires after a notification is successfully added (with the app name).
    /// Used by SoundService to play per-app sounds.
    /// </summary>
    public event Action<string>? NotificationAdded;

    /// <summary>
    /// Fires after a notification becomes visible in the overlay.
    /// Used by spoken-notification features without persisting any extra content.
    /// </summary>
    public event Action<NotificationItem>? NotificationDisplayed;

    public QueueManager(SettingsManager settingsManager)
    {
        _settingsManager = settingsManager;
        VisibleNotifications = new ReadOnlyObservableCollection<NotificationItem>(_visibleNotifications);
        _settingsManager.SettingsChanged += OnSettingsChanged;
    }

    public void AddNotification(string title, string body)
        => AddNotification(string.Empty, title, body);

    public void AddNotification(string appName, string title, string body)
    {
        appName = appName?.Trim() ?? string.Empty;
        title = title?.Trim() ?? string.Empty;
        body = body?.Trim() ?? string.Empty;

        // Skip if both title and body are empty
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))
            return;

        var settings = _settingsManager.Settings;

        // Check Pause / Focus Mode and Quiet Hours, allowing opt-in BreakThroughDnd highlight rules through.
        if (settings.NotificationsPaused || IsInQuietHours())
        {
            var breakThroughRule = NotificationRuleMatcher.FindBreakThroughHighlightRule(
                settings.HighlightRules, appName, title, body);
            if (breakThroughRule == null)
                return;
        }

        // Check per-app mute, unknown-app exclusion guard, and mute keywords/rules
        // before any display, Session Archive, overflow, sound, or narration side effects.
        if (ShouldExcludeNotification(settings, appName, title, body))
            return;

        // Check burst rate limiting
        if (IsBurstLimited())
            return;

        // Deduplicate: skip if an identical notification arrived within the window
        if (settings.DeduplicationEnabled)
        {
            var deduplicateWindow = TimeSpan.FromSeconds(settings.DeduplicationWindowSeconds);
            foreach (var existing in _visibleNotifications)
            {
                if (existing.IsDuplicateOf(appName, title, body, deduplicateWindow))
                    return;
            }
        }

        // Track for burst rate (clean up stale entries to prevent unbounded growth)
        var burstWindow = TimeSpan.FromSeconds(Math.Max(10, settings.BurstLimitWindowSeconds));
        var burstCutoff = DateTime.Now - burstWindow;
        _recentNotificationTimes.RemoveAll(t => t < burstCutoff);
        _recentNotificationTimes.Add(DateTime.Now);

        var item = new NotificationItem(appName, title, body);
        ApplyVisualSettings(item, settings);
        ApplyNarrationRule(item, settings);
        ApplyHighlightState(item, settings);
        EnqueueNotification(item, settings, trackSeenApp: true, archiveNotification: true, ensureVisible: false, raiseEvents: true);
    }

    public void AddPreviewNotification(string appName, string title, string body, bool isHighlighted = false, string? highlightColor = null)
        => AddPreviewNotification(appName, title, body, isHighlighted, highlightColor, null, null, null, null);

    public void AddPreviewNotification(
        string appName,
        string title,
        string body,
        bool isHighlighted,
        string? highlightColor,
        string? highlightAnimation,
        double? highlightOverlayOpacity,
        string? highlightBorderMode,
        double? highlightBorderThickness)
    {
        appName = appName?.Trim() ?? string.Empty;
        title = title?.Trim() ?? string.Empty;
        body = body?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))
            return;

        var settings = _settingsManager.Settings;
        var item = new NotificationItem(appName, title, body)
        {
            IsLocalPreview = true,
            PreviewHighlightColorOverride = string.IsNullOrWhiteSpace(highlightColor) ? null : highlightColor.Trim(),
            PreviewHighlightAnimationOverride = string.IsNullOrWhiteSpace(highlightAnimation) ? null : HighlightAnimationHelper.Normalize(highlightAnimation),
            PreviewHighlightOverlayOpacityOverride = highlightOverlayOpacity,
            PreviewHighlightBorderModeOverride = string.IsNullOrWhiteSpace(highlightBorderMode) ? null : HighlightBorderModeHelper.Normalize(highlightBorderMode),
            PreviewHighlightBorderThicknessOverride = highlightBorderThickness
        };
        ApplyVisualSettings(item, settings);
        item.IsHighlighted = isHighlighted;
        if (isHighlighted)
        {
            item.HighlightColor = item.PreviewHighlightColorOverride ?? settings.HighlightColor;
            item.HighlightAnimation = item.PreviewHighlightAnimationOverride ?? settings.HighlightAnimation;
            item.HighlightOverlayOpacity = item.PreviewHighlightOverlayOpacityOverride ?? settings.HighlightOverlayOpacity;
            item.HighlightCardBorderThickness = BuildHighlightCardBorderThickness(
                item.PreviewHighlightBorderModeOverride ?? settings.HighlightBorderMode,
                item.PreviewHighlightBorderThicknessOverride ?? settings.HighlightBorderThickness);
        }
        else
        {
            item.HighlightColor = string.Empty;
            item.HighlightAnimation = settings.HighlightAnimation;
            item.HighlightOverlayOpacity = settings.HighlightOverlayOpacity;
            item.HighlightCardBorderThickness = BuildHighlightCardBorderThickness(settings.HighlightBorderMode, settings.HighlightBorderThickness);
        }

        EnqueueNotification(item, settings, trackSeenApp: false, archiveNotification: false, ensureVisible: true, raiseEvents: false);
    }

    /// <summary>
    /// Estimate the number of text lines in the notification for auto-duration.
    /// </summary>
    internal static int EstimateLineCount(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return 1;
        var newlines = body.Count(c => c == '\n') + 1;
        var wrapEstimate = (body.Length + 49) / 50; // ~50 chars per line
        return Math.Max(newlines, wrapEstimate);
    }

    internal TimeSpan? GetRemainingExpiryForTesting(NotificationItem item)
    {
        if (!_expiryTimers.TryGetValue(item, out var state))
            return null;

        if (state.IsExpiring)
            return TimeSpan.Zero;

        if (state.IsPaused)
            return state.Remaining;

        var elapsed = DateTime.UtcNow - state.StartedAtUtc;
        return state.Remaining > elapsed ? state.Remaining - elapsed : TimeSpan.Zero;
    }

    private void StartExpiryTimer(NotificationItem item)
    {
        var settings = _settingsManager.Settings;

        // Persistent mode: no expiry timer at all
        if (settings.PersistentNotifications)
            return;

        // Calculate effective duration
        double durationSeconds = Math.Max(0.25, settings.NotificationDuration);
        if (settings.AutoDurationEnabled)
        {
            var lines = EstimateLineCount(item.Body);
            durationSeconds = Math.Max(durationSeconds,
                settings.AutoDurationBaseSeconds + (lines * settings.AutoDurationSecondsPerLine));
        }

        var duration = TimeSpan.FromSeconds(durationSeconds);
        var state = new ExpiryTimerState
        {
            Remaining = duration,
            StartedAtUtc = DateTime.UtcNow,
            IsPaused = _timersPaused
        };

        _expiryTimers[item] = state;

        if (!_timersPaused)
            ArmExpiryTimer(item, state, duration);
    }

    private void ArmExpiryTimer(NotificationItem item, ExpiryTimerState state, TimeSpan interval)
    {
        state.ActiveTimer?.Stop();

        var effectiveInterval = interval > TimeSpan.FromMilliseconds(50)
            ? interval
            : TimeSpan.FromMilliseconds(50);

        var timer = new DispatcherTimer { Interval = effectiveInterval };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            state.ActiveTimer = null;
            state.IsExpiring = true;
            state.Remaining = TimeSpan.Zero;

            var settings = _settingsManager.Settings;
            var animDuration = TimeSpan.FromMilliseconds(NotificationAnimationStyleHelper.GetExitDurationMs(settings));

            if (animDuration <= TimeSpan.Zero)
            {
                RemoveNotification(item);
                return;
            }

            // Trigger the selected exit animation; retain the item only until its configured transition ends.
            item.IsExpiring = true;

            // After animation completes, remove from memory
            var removeTimer = new DispatcherTimer { Interval = animDuration };
            removeTimer.Tick += (_, _) =>
            {
                removeTimer.Stop();
                state.RemoveTimer = null;
                RemoveNotification(item);
            };
            state.RemoveTimer = removeTimer;
            removeTimer.Start();
        };

        state.ActiveTimer = timer;
        state.StartedAtUtc = DateTime.UtcNow;
        timer.Start();
    }

    private void CancelTimers(NotificationItem item)
    {
        if (!_expiryTimers.TryGetValue(item, out var state))
            return;

        state.ActiveTimer?.Stop();
        state.ActiveTimer = null;
        state.RemoveTimer?.Stop();
        state.RemoveTimer = null;
        _expiryTimers.Remove(item);
    }

    private void RemoveNotification(NotificationItem item)
    {
        CancelTimers(item);
        _visibleNotifications.Remove(item);
        ResetOverflowSummaryIfQueueCleared();
    }

    public void DismissNotification(NotificationItem item)
    {
        CancelTimers(item);
        _visibleNotifications.Remove(item);
        ResetOverflowSummaryIfQueueCleared();
    }

    public void PauseAllTimers()
    {
        _timersPaused = true;
        var now = DateTime.UtcNow;

        foreach (var state in _expiryTimers.Values)
        {
            if (state.IsExpiring || state.IsPaused)
                continue;

            state.ActiveTimer?.Stop();
            var elapsed = now - state.StartedAtUtc;
            state.Remaining = state.Remaining > elapsed
                ? state.Remaining - elapsed
                : TimeSpan.FromMilliseconds(50);
            state.IsPaused = true;
        }
    }

    public void ResumeAllTimers()
    {
        _timersPaused = false;

        foreach (var kvp in _expiryTimers.ToList())
        {
            var item = kvp.Key;
            var state = kvp.Value;
            if (state.IsExpiring || !state.IsPaused)
                continue;

            state.IsPaused = false;
            ArmExpiryTimer(item, state, state.Remaining);
        }
    }

    public void ClearAll()
    {
        foreach (var state in _expiryTimers.Values)
        {
            state.ActiveTimer?.Stop();
            state.RemoveTimer?.Stop();
        }
        _expiryTimers.Clear();
        _visibleNotifications.Clear();
        OverflowCount = 0;
    }

    public void Pause()
    {
        if (_settingsManager.Settings.NotificationsPaused)
            return;

        var updated = _settingsManager.Settings.Clone();
        updated.NotificationsPaused = true;
        _settingsManager.Apply(updated);
    }

    public void Resume()
    {
        if (!_settingsManager.Settings.NotificationsPaused)
            return;

        var updated = _settingsManager.Settings.Clone();
        updated.NotificationsPaused = false;
        _settingsManager.Apply(updated);
    }

    public bool IsPaused => _settingsManager.Settings.NotificationsPaused;

    internal static bool HasPerAppExclusions(AppSettings settings)
    {
        return settings.MutedApps.Any(a => !string.IsNullOrWhiteSpace(a))
            || settings.MuteRules.Any(r => !string.IsNullOrWhiteSpace(r.AppFilter));
    }

    internal static bool MatchesMutedAppTitleFallback(IEnumerable<string> mutedApps, string title)
    {
        var normalizedTitle = title?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedTitle))
            return false;

        foreach (var rawMuted in mutedApps)
        {
            var muted = rawMuted?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(muted))
                continue;

            if (string.Equals(normalizedTitle, muted, StringComparison.OrdinalIgnoreCase))
                return true;

            if (normalizedTitle.StartsWith(muted + ":", StringComparison.OrdinalIgnoreCase)
                || normalizedTitle.StartsWith(muted + " - ", StringComparison.OrdinalIgnoreCase)
                || normalizedTitle.StartsWith(muted + " — ", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool ShouldExcludeNotification(AppSettings settings, string appName, string title, string body)
    {
        var normalizedApp = appName?.Trim() ?? string.Empty;
        var normalizedTitle = title?.Trim() ?? string.Empty;
        var normalizedBody = body?.Trim() ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(normalizedApp))
        {
            if (settings.MutedApps.Contains(normalizedApp, StringComparer.OrdinalIgnoreCase))
                return true;
        }
        else
        {
            if (MatchesMutedAppTitleFallback(settings.MutedApps, normalizedTitle))
                return true;

            if (settings.BlockUnknownAppsWhenExclusionsActive && HasPerAppExclusions(settings))
                return true;
        }

        if (NotificationRuleMatcher.MatchesAny(settings.MuteRules, normalizedApp, normalizedTitle, normalizedBody)
            || MatchesAnyLegacyKeyword(settings.MuteKeywords, settings.MuteKeywordRegexFlags, normalizedTitle, normalizedBody))
        {
            return true;
        }

        return false;
    }

    public void MuteApp(string appName)
    {
        if (string.IsNullOrWhiteSpace(appName)) return;
        appName = appName.Trim();
        if (_settingsManager.Settings.MutedApps.Contains(appName, StringComparer.OrdinalIgnoreCase))
            return;

        var updated = _settingsManager.Settings.Clone();
        updated.MutedApps.Add(appName);
        _settingsManager.Apply(updated);
    }

    public void UnmuteApp(string appName)
    {
        var updated = _settingsManager.Settings.Clone();
        var idx = updated.MutedApps.FindIndex(a => string.Equals(a, appName, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            updated.MutedApps.RemoveAt(idx);
            _settingsManager.Apply(updated);
        }
    }

    public bool IsAppMuted(string appName)
    {
        return _settingsManager.Settings.MutedApps.Contains(appName, StringComparer.OrdinalIgnoreCase);
    }

    private bool IsInQuietHours()
    {
        if (!_settingsManager.Settings.QuietHoursEnabled) return false;
        if (!TimeSpan.TryParse(_settingsManager.Settings.QuietHoursStart, out var start)) return false;
        if (!TimeSpan.TryParse(_settingsManager.Settings.QuietHoursEnd, out var end)) return false;

        var now = DateTime.Now.TimeOfDay;
        return start <= end
            ? now >= start && now < end
            : now >= start || now < end;
    }

    private bool IsBurstLimited()
    {
        if (!_settingsManager.Settings.BurstLimitEnabled) return false;
        var window = TimeSpan.FromSeconds(_settingsManager.Settings.BurstLimitWindowSeconds);
        var cutoff = DateTime.Now - window;
        _recentNotificationTimes.RemoveAll(t => t < cutoff);
        return _recentNotificationTimes.Count >= _settingsManager.Settings.BurstLimitCount;
    }

    private static void ApplyNarrationRule(NotificationItem item, AppSettings settings)
    {
        item.ReadAloudEnabledOverride = null;
        item.ReadAloudModeOverride = string.Empty;

        var rule = NotificationRuleMatcher.FindMatchingNarrationRule(
            settings.NarrationRules,
            item.AppName,
            item.Title,
            item.Body);

        if (rule == null)
            return;

        item.ReadAloudEnabledOverride = string.Equals(rule.Action, NarrationRuleActionHelper.SkipReadAloud, StringComparison.OrdinalIgnoreCase)
            ? false
            : true;

        if (!string.Equals(rule.ReadMode, NarrationRuleReadModeHelper.UseGlobal, StringComparison.OrdinalIgnoreCase))
            item.ReadAloudModeOverride = SpokenNotificationTextFormatter.NormalizeMode(rule.ReadMode);
    }

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    private static bool MatchesAnyLegacyKeyword(List<string> keywords, Dictionary<string, bool> regexFlags, string title, string body)
    {
        if (keywords.Count == 0) return false;
        var combined = $"{title} {body}";
        foreach (var kw in keywords)
        {
            if (string.IsNullOrWhiteSpace(kw)) continue;
            var isRegex = regexFlags.TryGetValue(kw, out var flag) && flag;
            var pattern = isRegex ? kw : @"\b" + Regex.Escape(kw) + @"\b";
            try
            {
                if (Regex.IsMatch(combined, pattern, RegexOptions.IgnoreCase, RegexTimeout))
                    return true;
            }
            catch (RegexMatchTimeoutException)
            {
                // Skip this keyword to avoid UI hang
            }
            catch (ArgumentException)
            {
                // Invalid regex pattern — skip silently
            }
        }
        return false;
    }

    /// <summary>
    /// Returns the effective highlight color for the first matched keyword, or null if no keyword matches.
    /// Per-keyword color is used when set; otherwise falls back to the global highlight color.
    /// </summary>
    private static string? FindMatchingLegacyKeywordColor(
        List<string> keywords,
        Dictionary<string, bool> regexFlags,
        Dictionary<string, string> perKeywordColors,
        string globalColor,
        string title,
        string body)
    {
        if (keywords.Count == 0) return null;
        var combined = $"{title} {body}";
        foreach (var kw in keywords)
        {
            if (string.IsNullOrWhiteSpace(kw)) continue;

            var isRegex = regexFlags.TryGetValue(kw, out var flag) && flag;
            var pattern = isRegex ? kw : @"\b" + Regex.Escape(kw) + @"\b";
            try
            {
                if (Regex.IsMatch(combined, pattern, RegexOptions.IgnoreCase, RegexTimeout))
                    return perKeywordColors.TryGetValue(kw, out var kwColor) ? kwColor : globalColor;
            }
            catch (RegexMatchTimeoutException) { }
            catch (ArgumentException) { }
        }
        return null;
    }

    private void OnSettingsChanged()
    {
        ReorderByConfiguredDirection();
        ReapplyVisibleNotificationsFromSettings();
        SyncExpiryTimersWithPersistenceSetting();

        var maxVisible = Math.Clamp(_settingsManager.Settings.MaxVisibleNotifications, 1, AppSettings.MaxVisibleNotificationsUpperBound);
        while (_visibleNotifications.Count > maxVisible)
        {
            var oldestIndex = _settingsManager.Settings.NewestOnTop
                ? _visibleNotifications.Count - 1
                : 0;
            var oldest = _visibleNotifications[oldestIndex];
            CancelTimers(oldest);
            _visibleNotifications.RemoveAt(oldestIndex);
        }

        ResetOverflowSummaryIfQueueCleared();
    }

    private void SyncExpiryTimersWithPersistenceSetting()
    {
        if (_settingsManager.Settings.PersistentNotifications)
        {
            foreach (var kvp in _expiryTimers.ToList())
            {
                if (kvp.Value.IsExpiring)
                    continue;

                CancelTimers(kvp.Key);
            }
            return;
        }

        foreach (var item in _visibleNotifications)
        {
            if (!item.IsExpiring && !_expiryTimers.ContainsKey(item))
                StartExpiryTimer(item);
        }
    }

    private void ReorderByConfiguredDirection()
    {
        if (_visibleNotifications.Count < 2)
            return;

        var newestOnTop = _settingsManager.Settings.NewestOnTop;
        var currentlyNewestOnTop = _visibleNotifications[0].ReceivedAt >= _visibleNotifications[^1].ReceivedAt;
        if (newestOnTop == currentlyNewestOnTop)
            return;

        var reordered = newestOnTop
            ? _visibleNotifications.OrderByDescending(n => n.ReceivedAt).ToList()
            : _visibleNotifications.OrderBy(n => n.ReceivedAt).ToList();

        _visibleNotifications.Clear();
        foreach (var notification in reordered)
            _visibleNotifications.Add(notification);
    }

    private void ResetOverflowSummaryIfQueueCleared()
    {
        if (_visibleNotifications.Count == 0 && OverflowCount > 0)
            OverflowCount = 0;
    }

    private void EnqueueNotification(
        NotificationItem item,
        AppSettings settings,
        bool trackSeenApp,
        bool archiveNotification,
        bool ensureVisible,
        bool raiseEvents)
    {
        if (trackSeenApp && !string.IsNullOrWhiteSpace(item.AppName))
            SeenAppNames.Add(item.AppName);

        var maxVisible = Math.Clamp(settings.MaxVisibleNotifications, 1, AppSettings.MaxVisibleNotificationsUpperBound);

        if (settings.ReplaceMode && _visibleNotifications.Count > 0)
        {
            foreach (var old in _visibleNotifications.ToList())
            {
                CancelTimers(old);
                _visibleNotifications.Remove(old);
            }

            OverflowCount = 0;
        }

        if (_visibleNotifications.Count >= maxVisible)
        {
            if (ensureVisible)
            {
                RemoveOldestVisibleNotification();
            }
            else
            {
                OverflowCount++;
                return;
            }
        }

        if (settings.NewestOnTop)
            _visibleNotifications.Insert(0, item);
        else
            _visibleNotifications.Add(item);

        StartExpiryTimer(item);

        if (archiveNotification && settings.SessionArchiveEnabled)
        {
            var maxArchive = Math.Clamp(settings.SessionArchiveMaxItems, 10, 1000);
            SessionArchive.Add(new ArchiveEntry(item.AppName, item.Title, item.Body, item.ReceivedAt));
            while (SessionArchive.Count > maxArchive)
                SessionArchive.RemoveAt(0);
        }

        if (!raiseEvents)
            return;

        NotificationAdded?.Invoke(item.AppName);
        NotificationDisplayed?.Invoke(item);
    }

    private void ApplyVisualSettings(NotificationItem item, AppSettings settings)
    {
        settings.PerAppBackgroundImages.TryGetValue(item.AppName, out var perAppBackgroundImage);
        var hasPerAppBackgroundImage = !string.IsNullOrWhiteSpace(perAppBackgroundImage);
        item.BackgroundImageMode = hasPerAppBackgroundImage
            ? CardBackgroundModeHelper.Image
            : settings.CardBackgroundMode;
        item.BackgroundImagePath = hasPerAppBackgroundImage
            ? perAppBackgroundImage!
            : settings.CardBackgroundImagePath;
        item.BackgroundImageOpacity = settings.CardBackgroundImageOpacity;
        item.BackgroundImageHueDegrees = settings.CardBackgroundImageHueDegrees;
        item.BackgroundImageBrightness = settings.CardBackgroundImageBrightness;
        item.BackgroundImageSaturation = settings.CardBackgroundImageSaturation;
        item.BackgroundImageContrast = settings.CardBackgroundImageContrast;
        item.BackgroundImageBlackAndWhite = settings.CardBackgroundImageBlackAndWhite;
        item.BackgroundImageFitMode = settings.CardBackgroundImageFitMode;
        item.BackgroundImagePlacement = settings.CardBackgroundImagePlacement;
        item.BackgroundImageVerticalFocus = settings.CardBackgroundImageVerticalFocus;
    }

    private void ApplyHighlightState(NotificationItem item, AppSettings settings)
    {
        if (item.IsLocalPreview && item.IsHighlighted)
        {
            var matchedPreviewRule = NotificationRuleMatcher.FindMatchingHighlightRule(settings.HighlightRules, item.AppName, item.Title, item.Body);
            if (matchedPreviewRule != null)
            {
                ApplyResolvedHighlightState(
                    item,
                    settings,
                    string.IsNullOrWhiteSpace(matchedPreviewRule.Color) ? (item.PreviewHighlightColorOverride ?? settings.HighlightColor) : matchedPreviewRule.Color,
                    string.IsNullOrWhiteSpace(matchedPreviewRule.Animation) ? (item.PreviewHighlightAnimationOverride ?? settings.HighlightAnimation) : matchedPreviewRule.Animation,
                    matchedPreviewRule.OverlayOpacity ?? item.PreviewHighlightOverlayOpacityOverride ?? settings.HighlightOverlayOpacity,
                    string.IsNullOrWhiteSpace(matchedPreviewRule.BorderMode) ? (item.PreviewHighlightBorderModeOverride ?? settings.HighlightBorderMode) : matchedPreviewRule.BorderMode,
                    matchedPreviewRule.BorderThickness ?? item.PreviewHighlightBorderThicknessOverride ?? settings.HighlightBorderThickness);
            }
            else
            {
                ApplyResolvedHighlightState(
                    item,
                    settings,
                    item.PreviewHighlightColorOverride ?? settings.HighlightColor,
                    item.PreviewHighlightAnimationOverride ?? settings.HighlightAnimation,
                    item.PreviewHighlightOverlayOpacityOverride ?? settings.HighlightOverlayOpacity,
                    item.PreviewHighlightBorderModeOverride ?? settings.HighlightBorderMode,
                    item.PreviewHighlightBorderThicknessOverride ?? settings.HighlightBorderThickness);
            }
            return;
        }

        var matchedRule = NotificationRuleMatcher.FindMatchingHighlightRule(settings.HighlightRules, item.AppName, item.Title, item.Body);
        if (matchedRule != null)
        {
            ApplyResolvedHighlightState(
                item,
                settings,
                string.IsNullOrWhiteSpace(matchedRule.Color) ? settings.HighlightColor : matchedRule.Color,
                string.IsNullOrWhiteSpace(matchedRule.Animation) ? settings.HighlightAnimation : matchedRule.Animation,
                matchedRule.OverlayOpacity ?? settings.HighlightOverlayOpacity,
                string.IsNullOrWhiteSpace(matchedRule.BorderMode) ? settings.HighlightBorderMode : matchedRule.BorderMode,
                matchedRule.BorderThickness ?? settings.HighlightBorderThickness);
            return;
        }

        var legacyHighlightColor = FindMatchingLegacyKeywordColor(
            settings.HighlightKeywords,
            settings.HighlightKeywordRegexFlags,
            settings.PerKeywordColors,
            settings.HighlightColor,
            item.Title,
            item.Body);

        if (legacyHighlightColor != null)
        {
            ApplyResolvedHighlightState(
                item,
                settings,
                legacyHighlightColor,
                settings.HighlightAnimation,
                settings.HighlightOverlayOpacity,
                settings.HighlightBorderMode,
                settings.HighlightBorderThickness);
            return;
        }

        item.IsHighlighted = false;
        item.HighlightColor = string.Empty;
        item.HighlightAnimation = settings.HighlightAnimation;
        item.HighlightOverlayOpacity = settings.HighlightOverlayOpacity;
        item.HighlightCardBorderThickness = BuildHighlightCardBorderThickness(settings.HighlightBorderMode, settings.HighlightBorderThickness);
    }

    private void ReapplyVisibleNotificationsFromSettings()
    {
        var settings = _settingsManager.Settings;
        foreach (var notification in _visibleNotifications)
        {
            ApplyVisualSettings(notification, settings);
            ApplyNarrationRule(notification, settings);
            ApplyHighlightState(notification, settings);
        }
    }

    /// <summary>
    /// Trims visible notifications down to the measured number of whole cards that fit inside the overlay height.
    /// In rolling mode, removes oldest notifications cleanly from RAM.
    /// In overflow-count mode, removes newest excess arrivals and increments OverflowCount.
    /// </summary>
    public int EnforceMeasuredFitLimit(int maxFittingItems, bool rollOldest)
    {
        var limit = Math.Max(1, maxFittingItems);
        if (_visibleNotifications.Count <= limit)
            return 0;

        var removed = 0;
        while (_visibleNotifications.Count > limit)
        {
            if (rollOldest)
                RemoveOldestVisibleNotification();
            else
                RemoveNewestVisibleNotification();

            removed++;
        }

        if (!rollOldest && removed > 0)
            OverflowCount += removed;

        return removed;
    }

    private void RemoveOldestVisibleNotification()
    {
        if (_visibleNotifications.Count == 0)
            return;

        var oldestIndex = _settingsManager.Settings.NewestOnTop
            ? _visibleNotifications.Count - 1
            : 0;
        var oldest = _visibleNotifications[oldestIndex];
        CancelTimers(oldest);
        _visibleNotifications.RemoveAt(oldestIndex);
    }

    private void RemoveNewestVisibleNotification()
    {
        if (_visibleNotifications.Count == 0)
            return;

        var newestIndex = _settingsManager.Settings.NewestOnTop
            ? 0
            : _visibleNotifications.Count - 1;
        var newest = _visibleNotifications[newestIndex];
        CancelTimers(newest);
        _visibleNotifications.RemoveAt(newestIndex);
    }

    private static void ApplyResolvedHighlightState(
        NotificationItem item,
        AppSettings settings,
        string highlightColor,
        string highlightAnimation,
        double highlightOverlayOpacity,
        string highlightBorderMode,
        double highlightBorderThickness)
    {
        item.IsHighlighted = true;
        item.HighlightColor = string.IsNullOrWhiteSpace(highlightColor) ? settings.HighlightColor : highlightColor;
        item.HighlightAnimation = HighlightAnimationHelper.Normalize(highlightAnimation);
        item.HighlightOverlayOpacity = highlightOverlayOpacity;
        item.HighlightCardBorderThickness = BuildHighlightCardBorderThickness(highlightBorderMode, highlightBorderThickness);
    }

    private static Thickness BuildHighlightCardBorderThickness(string borderMode, double borderThickness)
    {
        var normalizedMode = HighlightBorderModeHelper.Normalize(borderMode);
        var normalizedThickness = double.IsNaN(borderThickness) ? 1 : Math.Clamp(borderThickness, 0.5, 8.0);
        return normalizedMode switch
        {
            HighlightBorderModeHelper.NoBorder => new Thickness(0),
            HighlightBorderModeHelper.AccentSideOnly => new Thickness(normalizedThickness, 0, 0, 0),
            _ => new Thickness(normalizedThickness)
        };
    }
}
