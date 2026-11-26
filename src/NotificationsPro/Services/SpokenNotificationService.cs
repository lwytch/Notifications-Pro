using System.Collections.Specialized;
using NotificationsPro.Helpers;
using NotificationsPro.Models;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;

namespace NotificationsPro.Services;

/// <summary>
/// Speaks notifications from the live in-memory queue using Windows-installed speech voices.
/// Overflow content is never spoken because it is never retained.
/// </summary>
public sealed class SpokenNotificationService : IDisposable
{
    private const string SystemSpeechVoicePrefix = "sapi:";
    private const int SystemSpeechAsyncFlag = 1;
    private const int SystemSpeechPurgeBeforeSpeakFlag = 2;

    private readonly QueueManager _queueManager;
    private readonly SettingsManager _settingsManager;
    private readonly Dispatcher _dispatcher;
    private readonly Queue<NotificationItem> _pendingItems = new();
    private readonly MediaPlayer _mediaPlayer;
    private readonly SpokenNotificationPlaybackTracker _playbackTracker = new();

    private int _playbackGeneration;
    private bool _isSynthesizing;
    private NotificationItem? _currentItem;
    private CancellationTokenSource? _currentSystemSpeechCts;
    private SpeechSynthesisStream? _currentStream;
    private MediaSource? _currentSource;
    private bool _disposed;

    public SpokenNotificationService(QueueManager queueManager, SettingsManager settingsManager, Dispatcher dispatcher)
    {
        _queueManager = queueManager;
        _settingsManager = settingsManager;
        _dispatcher = dispatcher;

        _mediaPlayer = new MediaPlayer();
        _mediaPlayer.CommandManager.IsEnabled = false;
        _mediaPlayer.SystemMediaTransportControls.IsEnabled = false;
        _mediaPlayer.MediaEnded += OnMediaEnded;
        _mediaPlayer.MediaFailed += OnMediaFailed;

        _queueManager.NotificationDisplayed += OnNotificationDisplayed;
        ((INotifyCollectionChanged)_queueManager.VisibleNotifications).CollectionChanged += OnVisibleNotificationsChanged;
        _settingsManager.SettingsChanged += OnSettingsChanged;
    }

    public static IReadOnlyList<NarrationVoiceOption> GetInstalledVoices()
    {
        var voices = new List<NarrationVoiceOption>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var defaultVoice = SpeechSynthesizer.DefaultVoice;
            var defaultDisplayName = BuildWinRtVoiceDisplayLabel(defaultVoice);
            var defaultLabel = string.IsNullOrWhiteSpace(defaultDisplayName)
                ? "System Default"
                : $"System Default ({defaultDisplayName})";

            voices.Add(new NarrationVoiceOption(string.Empty, defaultLabel, defaultVoice?.Language ?? string.Empty, isSystemDefault: true));
            seenIds.Add(string.Empty);

            foreach (var voice in SpeechSynthesizer.AllVoices
                         .OrderBy(BuildWinRtVoiceDisplayLabel, StringComparer.OrdinalIgnoreCase))
            {
                var voiceId = voice.Id?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(voiceId) || !seenIds.Add(voiceId))
                    continue;

                voices.Add(new NarrationVoiceOption(voiceId, BuildWinRtVoiceDisplayLabel(voice), voice.Language));
            }
        }
        catch
        {
            voices.Add(new NarrationVoiceOption(string.Empty, "System Default", string.Empty, isSystemDefault: true));
            seenIds.Add(string.Empty);
        }

        foreach (var desktopVoice in GetInstalledSystemSpeechVoices())
        {
            if (!seenIds.Add(desktopVoice.Id))
                continue;

            voices.Add(desktopVoice);
        }

        return voices;
    }

    public static async Task PlayPreviewAsync(AppSettings settings)
    {
        var previewText = SpokenNotificationTextFormatter.BuildText(
            "Notifications Pro",
            "Notifications Pro keeps important alerts readable, audible, and easy to follow on busy, high-resolution desktops.",
            DateTime.Now,
            settings.ReadNotificationsAloudMode,
            settings.TimestampDisplayMode);

        if (string.IsNullOrWhiteSpace(previewText))
            return;

        if (IsSystemSpeechVoiceId(settings.ReadNotificationsAloudVoiceId))
        {
            await PlaySystemSpeechPreviewAsync(settings, previewText);
            return;
        }

        using var synthesizer = new SpeechSynthesizer();
        ConfigureSynthesizer(synthesizer, settings);
        using var stream = await synthesizer.SynthesizeTextToStreamAsync(previewText);
        using var player = new MediaPlayer();
        player.CommandManager.IsEnabled = false;
        player.SystemMediaTransportControls.IsEnabled = false;
        player.Volume = Math.Clamp(settings.ReadNotificationsAloudVolume, 0.0, 1.0);

        var playbackCompletion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        player.MediaEnded += (_, _) => playbackCompletion.TrySetResult(true);
        player.MediaFailed += (_, _) => playbackCompletion.TrySetResult(false);

        using var source = MediaSource.CreateFromStream(stream, stream.ContentType);
        player.Source = source;
        player.Play();

        var rate = Math.Clamp(settings.ReadNotificationsAloudRate, 0.5, 6.0);
        var timeoutSeconds = Math.Clamp(20.0 / rate, 20.0, 45.0);
        await playbackCompletion.Task.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
    }

    private void OnNotificationDisplayed(NotificationItem item)
    {
        _dispatcher.InvokeAsync(() =>
        {
            if (_disposed || !ShouldUseSpeech())
                return;

            if (!_queueManager.VisibleNotifications.Contains(item))
                return;

            if (!ShouldSpeakItem(item))
                return;

            if (!_playbackTracker.TryQueue(item, _currentItem))
                return;

            _pendingItems.Enqueue(item);
            TryStartNext();
        });
    }

    private void OnVisibleNotificationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _dispatcher.InvokeAsync(() =>
        {
            if (_disposed)
                return;

            PrunePendingItems();

            if (_currentItem != null && !_queueManager.VisibleNotifications.Contains(_currentItem))
            {
                StopCurrentPlayback(clearPending: false);
                TryStartNext();
                return;
            }

            if (_currentItem == null && !_isSynthesizing)
                TryStartNext();
        });
    }

    private void OnSettingsChanged()
    {
        _dispatcher.InvokeAsync(() =>
        {
            if (_disposed)
                return;

            if (!ShouldUseSpeech())
            {
                StopCurrentPlayback(clearPending: true);
                return;
            }

            _mediaPlayer.Volume = Math.Clamp(_settingsManager.Settings.ReadNotificationsAloudVolume, 0.0, 1.0);
            PrunePendingItems();

            if (_currentItem != null && !ShouldSpeakItem(_currentItem))
                StopCurrentPlayback(clearPending: false);

            EnqueueVisibleNotifications();

            if (_currentItem == null && !_isSynthesizing)
                TryStartNext();
        });
    }

    private void OnMediaEnded(MediaPlayer sender, object args)
    {
        _dispatcher.InvokeAsync(() =>
        {
            if (_disposed)
                return;

            if (_currentItem != null)
                _playbackTracker.MarkSpoken(_currentItem);

            StopCurrentPlayback(clearPending: false);
            TryStartNext();
        });
    }

    private void OnMediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
    {
        _dispatcher.InvokeAsync(() =>
        {
            if (_disposed)
                return;

            StopCurrentPlayback(clearPending: false);
            TryStartNext();
        });
    }

    private bool ShouldUseSpeech()
    {
        var settings = _settingsManager.Settings;
        return settings.ReadNotificationsAloudEnabled
            && !settings.NotificationsPaused;
    }

    private bool ShouldSpeakItem(NotificationItem item)
        => ShouldSpeakItem(item, _settingsManager.Settings);

    internal static bool ShouldSpeakItem(NotificationItem item, AppSettings settings)
    {
        if (string.Equals(
                NarrationTriggerModeHelper.Normalize(settings.ReadNotificationsAloudTriggerMode),
                NarrationTriggerModeHelper.OnlyMatchingNarrationRules,
                StringComparison.OrdinalIgnoreCase))
        {
            return item.ReadAloudEnabledOverride == true;
        }

        if (item.ReadAloudEnabledOverride.HasValue)
            return item.ReadAloudEnabledOverride.Value;

        var appName = item.AppName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(appName))
            return true;

        return !settings.SpokenMutedApps.Contains(appName, StringComparer.OrdinalIgnoreCase);
    }

    private void TryStartNext()
    {
        if (_disposed || !ShouldUseSpeech() || _currentItem != null || _isSynthesizing)
            return;

        PrunePendingItems();
        if (_pendingItems.Count == 0)
            return;

        var item = _pendingItems.Dequeue();
        _playbackTracker.MarkDequeued(item);
        if (!_queueManager.VisibleNotifications.Contains(item) || !ShouldSpeakItem(item))
        {
            TryStartNext();
            return;
        }

        StartSpeaking(item);
    }

    private async void StartSpeaking(NotificationItem item)
    {
        if (_disposed || !ShouldUseSpeech() || !_queueManager.VisibleNotifications.Contains(item) || !ShouldSpeakItem(item))
            return;

        var settings = _settingsManager.Settings;
        var spokenText = SpokenNotificationTextFormatter.BuildText(
            item.Title,
            item.Body,
            item.ReceivedAt,
            string.IsNullOrWhiteSpace(item.ReadAloudModeOverride)
                ? settings.ReadNotificationsAloudMode
                : item.ReadAloudModeOverride,
            settings.TimestampDisplayMode);

        if (string.IsNullOrWhiteSpace(spokenText))
        {
            TryStartNext();
            return;
        }

        var generation = ++_playbackGeneration;
        _currentItem = item;
        _isSynthesizing = false;

        if (TryStartSystemSpeechPlayback(item, spokenText, settings, generation))
            return;

        _isSynthesizing = true;

        SpeechSynthesisStream? stream = null;
        try
        {
            using var synthesizer = new SpeechSynthesizer();
            ConfigureSynthesizer(synthesizer, settings);
            stream = await synthesizer.SynthesizeTextToStreamAsync(spokenText);
        }
        catch
        {
            _currentItem = null;
            _isSynthesizing = false;
            stream?.Dispose();
            TryStartNext();
            return;
        }

        _isSynthesizing = false;

        if (_disposed
            || generation != _playbackGeneration
            || !ShouldUseSpeech()
            || _currentItem == null
            || !_queueManager.VisibleNotifications.Contains(item))
        {
            if (ReferenceEquals(_currentItem, item))
                _currentItem = null;
            stream.Dispose();
            TryStartNext();
            return;
        }

        try
        {
            _currentStream = stream;
            _currentSource = MediaSource.CreateFromStream(stream, stream.ContentType);
            _mediaPlayer.Volume = Math.Clamp(settings.ReadNotificationsAloudVolume, 0.0, 1.0);
            _mediaPlayer.Source = _currentSource;
            _mediaPlayer.Play();
        }
        catch
        {
            StopCurrentPlayback(clearPending: false);
            TryStartNext();
        }
    }

    private static void ConfigureSynthesizer(SpeechSynthesizer synthesizer, AppSettings settings)
    {
        var voiceId = settings.ReadNotificationsAloudVoiceId?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(voiceId) && !IsSystemSpeechVoiceId(voiceId))
        {
            var voice = SpeechSynthesizer.AllVoices.FirstOrDefault(v => string.Equals(v.Id, voiceId, StringComparison.Ordinal));
            if (voice != null)
                synthesizer.Voice = voice;
        }

        synthesizer.Options.SpeakingRate = Math.Clamp(settings.ReadNotificationsAloudRate, 0.5, 6.0);
        synthesizer.Options.AudioVolume = Math.Clamp(settings.ReadNotificationsAloudVolume, 0.0, 1.0);
    }

    private void EnqueueVisibleNotifications()
    {
        foreach (var item in _queueManager.VisibleNotifications.OrderBy(notification => notification.ReceivedAt))
        {
            if (!ShouldSpeakItem(item))
                continue;

            if (!_playbackTracker.TryQueue(item, _currentItem))
                continue;

            _pendingItems.Enqueue(item);
        }
    }

    private void PrunePendingItems()
    {
        _playbackTracker.Prune(_queueManager.VisibleNotifications);

        if (_pendingItems.Count == 0)
            return;

        var remaining = _pendingItems
            .Where(item => _queueManager.VisibleNotifications.Contains(item) && ShouldSpeakItem(item))
            .ToArray();
        _pendingItems.Clear();

        foreach (var item in remaining)
            _pendingItems.Enqueue(item);
    }

    private void StopCurrentPlayback(bool clearPending)
    {
        _playbackGeneration++;

        if (_currentSystemSpeechCts != null)
        {
            try { _currentSystemSpeechCts.Cancel(); } catch { }
            _currentSystemSpeechCts = null;
        }

        try { _mediaPlayer.Pause(); } catch { }
        try { _mediaPlayer.Source = null; } catch { }

        _currentSource?.Dispose();
        _currentSource = null;

        _currentStream?.Dispose();
        _currentStream = null;

        _currentItem = null;
        _isSynthesizing = false;

        if (clearPending)
        {
            foreach (var item in _pendingItems)
                _playbackTracker.MarkDequeued(item);
            _pendingItems.Clear();
        }
    }

    private static IReadOnlyList<NarrationVoiceOption> GetInstalledSystemSpeechVoices()
    {
        var voices = new List<NarrationVoiceOption>();
        var voiceObject = CreateSystemSpeechVoice();
        if (voiceObject == null)
            return voices;

        object? tokensObject = null;
        try
        {
            dynamic voice = voiceObject;
            tokensObject = voice.GetVoices();
            if (tokensObject == null)
                return voices;

            dynamic tokens = tokensObject;
            var count = (int)tokens.Count;
            for (var index = 0; index < count; index++)
            {
                object? tokenObject = null;
                try
                {
                    tokenObject = tokens.Item(index);
                    if (tokenObject == null)
                        continue;

                    dynamic token = tokenObject;
                    var tokenId = SafeString(token.Id);
                    if (string.IsNullOrWhiteSpace(tokenId))
                        continue;

                    var displayLabel = SafeString(token.GetDescription());
                    if (string.IsNullOrWhiteSpace(displayLabel))
                        displayLabel = tokenId;

                    voices.Add(new NarrationVoiceOption(
                        BuildSystemSpeechVoiceId(tokenId),
                        displayLabel,
                        string.Empty));
                }
                finally
                {
                    ReleaseComObjectSafe(tokenObject);
                }
            }
        }
        catch
        {
            return voices;
        }
        finally
        {
            ReleaseComObjectSafe(tokensObject);
            ReleaseComObjectSafe(voiceObject);
        }

        return voices;
    }

    private static string BuildWinRtVoiceDisplayLabel(VoiceInformation? voice)
    {
        if (voice == null)
            return string.Empty;

        var registryLabel = TryReadRegistryVoiceDisplayName(voice.Id);
        if (!string.IsNullOrWhiteSpace(registryLabel))
            return registryLabel;

        return string.IsNullOrWhiteSpace(voice.Language)
            ? voice.DisplayName
            : $"{voice.DisplayName} ({voice.Language})";
    }

    private static string? TryReadRegistryVoiceDisplayName(string? voiceId)
    {
        if (string.IsNullOrWhiteSpace(voiceId))
            return null;

        const string hklmPrefix = @"HKEY_LOCAL_MACHINE\";
        if (!voiceId.StartsWith(hklmPrefix, StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(voiceId[hklmPrefix.Length..]);
            return key?.GetValue(null) as string;
        }
        catch
        {
            return null;
        }
    }

    private bool TryStartSystemSpeechPlayback(NotificationItem item, string spokenText, AppSettings settings, int generation)
    {
        if (!IsSystemSpeechVoiceId(settings.ReadNotificationsAloudVoiceId))
            return false;

        var cts = new CancellationTokenSource();
        _currentSystemSpeechCts = cts;
        var voiceId = settings.ReadNotificationsAloudVoiceId;
        var rate = settings.ReadNotificationsAloudRate;
        var volume = settings.ReadNotificationsAloudVolume;

        _ = SpeakOnDedicatedStaThreadAsync(voiceId, rate, volume, spokenText, cts.Token)
            .ContinueWith(task =>
            {
                var succeeded = task.Status == TaskStatus.RanToCompletion && task.Result;
                _dispatcher.InvokeAsync(() =>
                {
                    if (ReferenceEquals(_currentSystemSpeechCts, cts))
                        _currentSystemSpeechCts = null;
                    cts.Dispose();
                    HandleSystemSpeechCompletion(item, generation, succeeded);
                });
            }, TaskScheduler.Default);

        return true;
    }

    private void HandleSystemSpeechCompletion(NotificationItem item, int generation, bool completedSuccessfully)
    {
        if (_disposed || generation != _playbackGeneration)
        {
            if (ReferenceEquals(_currentItem, item))
                _currentItem = null;

            _isSynthesizing = false;
            TryStartNext();
            return;
        }

        if (completedSuccessfully && ReferenceEquals(_currentItem, item))
            _playbackTracker.MarkSpoken(item);

        StopCurrentPlayback(clearPending: false);
        TryStartNext();
    }

    private static async Task PlaySystemSpeechPreviewAsync(AppSettings settings, string previewText)
    {
        var rate = Math.Clamp(settings.ReadNotificationsAloudRate, 0.5, 6.0);
        var timeoutSeconds = Math.Clamp(20.0 / rate, 20.0, 45.0);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        var succeeded = await SpeakOnDedicatedStaThreadAsync(
            settings.ReadNotificationsAloudVoiceId,
            settings.ReadNotificationsAloudRate,
            settings.ReadNotificationsAloudVolume,
            previewText,
            cts.Token);

        if (!succeeded && !cts.IsCancellationRequested)
            throw new InvalidOperationException("The selected desktop speech voice is unavailable on this machine.");
    }

    private static Task<bool> SpeakOnDedicatedStaThreadAsync(
        string voiceId,
        double rate,
        double volume,
        string spokenText,
        CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var staThread = new Thread(() =>
        {
            object? voiceObject = null;
            try
            {
                voiceObject = CreateSystemSpeechVoice();
                if (voiceObject == null || !TryConfigureSystemSpeechVoice(voiceObject, voiceId, rate, volume))
                {
                    tcs.TrySetResult(false);
                    return;
                }

                dynamic voice = voiceObject;
                voice.Speak(spokenText, SystemSpeechAsyncFlag);

                while (true)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        try { voice.Speak(string.Empty, SystemSpeechPurgeBeforeSpeakFlag); } catch { }
                        tcs.TrySetResult(false);
                        return;
                    }

                    if ((bool)voice.WaitUntilDone(100))
                    {
                        tcs.TrySetResult(true);
                        return;
                    }
                }
            }
            catch
            {
                tcs.TrySetResult(false);
            }
            finally
            {
                ReleaseComObjectSafe(voiceObject);
            }
        })
        {
            IsBackground = true,
            Name = "NotificationsPro-SapiSpeech"
        };

        staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        return tcs.Task;
    }

    private static object? CreateSystemSpeechVoice()
    {
        try
        {
            var voiceType = Type.GetTypeFromProgID("SAPI.SpVoice", throwOnError: false);
            return voiceType == null ? null : Activator.CreateInstance(voiceType);
        }
        catch
        {
            return null;
        }
    }

    private static bool TryConfigureSystemSpeechVoice(object voiceObject, string? voiceId, double rate, double volume)
    {
        object? tokensObject = null;
        try
        {
            dynamic voice = voiceObject;
            var storedVoiceId = voiceId?.Trim() ?? string.Empty;
            if (!IsSystemSpeechVoiceId(storedVoiceId))
                return false;

            var tokenId = storedVoiceId[SystemSpeechVoicePrefix.Length..];
            tokensObject = voice.GetVoices();
            if (tokensObject == null)
                return false;

            dynamic tokens = tokensObject;
            var count = (int)tokens.Count;
            for (var index = 0; index < count; index++)
            {
                object? tokenObject = null;
                try
                {
                    tokenObject = tokens.Item(index);
                    if (tokenObject == null)
                        continue;

                    dynamic token = tokenObject;
                    if (!string.Equals(SafeString(token.Id), tokenId, StringComparison.OrdinalIgnoreCase))
                        continue;

                    voice.Voice = token;
                    voice.Rate = MapSystemSpeechRate(rate);
                    voice.Volume = (int)Math.Round(Math.Clamp(volume, 0.0, 1.0) * 100.0);
                    return true;
                }
                finally
                {
                    ReleaseComObjectSafe(tokenObject);
                }
            }
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleaseComObjectSafe(tokensObject);
        }

        return false;
    }

    private static int MapSystemSpeechRate(double configuredRate)
    {
        var clampedRate = Math.Clamp(configuredRate, 0.5, 6.0);
        if (clampedRate >= 1.0)
            return (int)Math.Round(((clampedRate - 1.0) / 5.0) * 10.0);

        return (int)Math.Round(((clampedRate - 1.0) / 0.5) * 10.0);
    }

    private static string BuildSystemSpeechVoiceId(string tokenId)
        => $"{SystemSpeechVoicePrefix}{tokenId}";

    private static bool IsSystemSpeechVoiceId(string? voiceId)
        => !string.IsNullOrWhiteSpace(voiceId)
           && voiceId.StartsWith(SystemSpeechVoicePrefix, StringComparison.OrdinalIgnoreCase);

    private static string SafeString(object? value)
        => value?.ToString()?.Trim() ?? string.Empty;

    private static void ReleaseComObjectSafe(object? comObject)
    {
        if (comObject == null)
            return;

        try
        {
            if (Marshal.IsComObject(comObject))
                Marshal.FinalReleaseComObject(comObject);
        }
        catch
        {
            // Best-effort cleanup only.
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _queueManager.NotificationDisplayed -= OnNotificationDisplayed;
        ((INotifyCollectionChanged)_queueManager.VisibleNotifications).CollectionChanged -= OnVisibleNotificationsChanged;
        _settingsManager.SettingsChanged -= OnSettingsChanged;
        _mediaPlayer.MediaEnded -= OnMediaEnded;
        _mediaPlayer.MediaFailed -= OnMediaFailed;

        StopCurrentPlayback(clearPending: true);
        _mediaPlayer.Dispose();
    }
}
