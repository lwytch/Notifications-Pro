# Architecture

## Overview

Notifications Pro is a .NET 10 WPF tray application that mirrors Windows toast notification text into a highly configurable always-on-top overlay. The design is text-first and privacy-first: notification title/body content stays RAM-only by default, while settings, themes, profiles, and user-provided local assets persist under `%AppData%\NotificationsPro\`.

The packaged MSIX build is the primary runtime because package identity improves notification access and startup integration. The source app project can still be built and run directly for development and test work.

## Runtime Topology

```text
App.xaml.cs
├── SettingsManager            Load/save settings.json atomically, normalize/clamp values, reject oversized payloads
├── ThemeManager               Manage custom themes plus settings import/export helpers
├── ProfileManager             Save/load full AppSettings profiles with normalization
├── QueueManager               Visible notification queue, overflow count, filtering, highlighting (incl. BreakThroughDnd), timers, Session Archive
│   ├── SoundService           Play trusted Windows registry or managed per-app sounds
│   ├── IconService            Resolve built-in or managed per-app icons (confined before disk access)
│   └── BackgroundImageService Resolve managed local background artwork with bounded resolution-aware caching
├── NotificationListener       WinRT capture, targeted accessibility hooks (SHOW/NAMECHANGE), diagnostics, retry, suppression
├── SpokenNotificationService  Built-in WinRT + dedicated-STA SAPI narration pipeline and voice playback tracking
├── HotkeyManager              Register global shortcuts on a dedicated hidden message-only HwndSource
├── SettingsThemeService       Apply runtime settings-window and tray-menu theme palettes (frozen brushes, WCAG AA semantic status brushes, dynamic focus contrast)
├── OverlayWindow              Overlay shell, DPI-aware placement/fullscreen/hover bounds, Fixed/Auto height & measured card fit, native alpha=0 empty click-through, animation, scroll behavior
│   └── OverlayViewModel       Bind visible queue state plus overlay-facing settings, height-mode state, and resize chrome visibility
└── SettingsWindow             Tabbed settings surface with Alt+key mnemonics and dynamic DWM titlebar theming
    └── SettingsViewModel      Save pipeline, Undo/Redo, incremental per-app list sync, import/export, profile/theme ops
```

`App.xaml.cs` also owns single-instance enforcement (`Mutex` + user-scoped named pipe CLI forwarding for `--pause`, `--resume`, `--theme`, `--send-test`, `--hide`, `--show`, `--show-settings`), non-destructive High Contrast runtime rendering, the tray icon, focus-mode timer, presentation-mode polling, scheduled theme switching, first-run flow, and unified shutdown cleanup.
Shared cross-cutting helpers include `WindowChromeHelper` (shared DWM dark/light titlebar theming, Windows 11 corner rounding, and `RectangleGeometry` rounded clipping for borderless popups and cards), `DpiCoordinateHelper` (per-monitor DPI physical-pixel ↔ WPF DIP conversions), and `SafeClipboardHelper` (retry wrapper for locked Windows clipboards).

## Settings Surface

The current settings UI is organized into thirteen sections:

- Appearance — card themes, content/display, stacked/banner styling and per-app tint
- Overlay — independently styled optional idle placeholder, size/fit/resize and fullscreen backdrop
- Behavior — timing, animations and window interaction
- Filtering
- Apps
- Layout — monitor, position and snapping
- Sounds
- Streaming
- Accessibility
- Settings Window
- System
- Profiles
- Help

This tab ownership matters architecturally because future doc updates need to follow the shipped UI, not historical names such as the old `UI Styling` section.

## Notification Capture Pipeline

`NotificationListener` is a configurable WinRT-first capture pipeline:

- Primary path: `Windows.UI.Notifications.Management.UserNotificationListener` (declared via `<uap3:Capability Name="userNotificationListener" />` in `Package.appxmanifest`)
- Capture policy: `Auto`, `Prefer WinRT`, `WinRT Only` (stops capture cleanly with zero Accessibility hooks when Windows Notification Access is denied, revoked, or unavailable), or `Force Accessibility`
- First-Time Setup gate: fresh installs (`!HasCompletedFirstRunSetup`) pause capture in `Setup` state (`PauseForFirstRunSetup`) until the user completes `WelcomeSetupWindow` and explicitly selects their capture route
- Reliability layer: guarded polling plus seen-ID seeding/trimming to avoid duplicate replay or unbounded growth
- Recovery tools: manual retry, promoted Capture Mode selector + plain-English mode explanation in `Settings → System`, collapsed-by-default on-demand `Capture Details & Diagnostics`, and re-runnable First-Time Setup
- Optional suppression: captured WinRT notifications use fast single-item `GetNotification(id)` + immediate `RemoveNotification(id)` on the callback thread when `Suppress Toast Popups` is enabled (and Accessibility capture performs best-effort dismissal after reading), but **excluded/muted notifications are checked via `QueueManager.ShouldExcludeNotification` first and never removed from Windows**

Accessibility capture is no longer just a passive fallback for odd unpackaged runs. It is a supported operator-selected mode that can be used explicitly when WinRT delivery stalls or reports false-positive access states.

## Queue, Filtering, and Rendering

`QueueManager` is the boundary between capture and presentation:

- Retains only currently visible notifications in the main overlay queue
- Stores overflow as a count only (`+N not shown`)
- Applies pre-enqueue control flow for pause/focus state and quiet hours (with opt-in `BreakThroughDnd` highlight rule breakthrough), unified exclusion checking (`ShouldExcludeNotification`: per-app mute, exact/prefix muted-app title fallback, default-ON `BlockUnknownAppsWhenExclusionsActive` when per-app exclusions exist, and rule-based/legacy mute matching), highlight/narration matching (word-bounded/wildcard app filters), deduplication, and burst limiting
- Supports persistent notifications, manual durations, and auto-duration based on content length

The main overlay is rendered by `OverlayWindow` and `OverlayViewModel`, which handle:

- Entry and automatic-expiry animations share controls by default, with optional independent exit style/direction/duration/easing. OverlayWindow subscribes to visible-card expiry with weak events and detaches on unload; QueueManager removes content after the effective exit duration, while manual dismiss stays immediate.
- Stacked cards and single-line banners share field typography, card spacing and shape; banners add field-gap spacing and largest-field-aware wrapped height
- Independently styled idle placeholders can be hidden; explicit resize mode temporarily reveals idle guidance without changing the saved visibility preference
- `OverlayHeightMode` (`Auto-Fit Content` vs `Fixed Size` without snap-back on vertical/corner drags) and live `AutoFitNotificationCount` (`OverlayFitCalculator` + `QueueManager.EnforceMeasuredFitLimit` supporting `Replace Oldest` and `Count Overflow`)
- Native OS-level `alpha = 0` empty-interior click-through (`OverlayContentGrid` / `NotificationScrollViewer` with `{x:Null}` background) paired with `#01` alpha perimeter resize grips (`ResizeThumbsLayer`) and card surfaces, plus `Ctrl + Mouse Wheel` card scaling (`OverlayCardScaleHelper`) and a WCAG contrast-checked overlay context menu
- Grouping, timestamps, typography, scrollbars, live search filtering, and global click-through behavior
- Smooth Win32 `WM_MOVING` drag snapping across monitors (including mixed-DPI and negative-coordinate layouts), monitor placement, OBS fixed-window mode, and fullscreen backdrop mode
- Per-app icons, sounds, tints, and card/background overrides

### Session Archive

The queue architecture has one explicit privacy exception:

- `Session Archive` is disabled by default
- When enabled, it keeps a bounded in-memory session list of captured notifications for the current app run
- It is cleared on app close
- It is not written to disk by Notifications Pro

That archive is separate from the visible queue and should always be described explicitly rather than hidden under the general RAM-only queue summary.

### In-Memory Asset Caches

Notifications Pro does use bounded in-memory caches for local rendering assets such as icons and transformed background images. These are render/performance caches only. They are not persistent storage and do not contain notification title/body history.

## Settings, Themes, Profiles, and Local Assets

Persistent data lives under `%AppData%\NotificationsPro\`:

- `settings.json` - app preferences, rule definitions, app-level overrides, and settings-window state
- `themes\*.json` - named custom card themes
- `profiles\*.json` - full `AppSettings` snapshots for profile save/load
- `icons\` - managed user-provided icon files
- `sounds\` - managed user-provided WAV files
- `backgrounds\` - managed user-provided card/fullscreen background images

Import/export/profile flows serialize `AppSettings` snapshots only. They do not persist `NotificationItem` content.

Managed asset references are normalized through the app's asset-path helpers so saved settings/profile/export JSON stores portable Notifications Pro-relative references instead of leaking machine-specific absolute paths.

Local JSON loads are guarded defensively:

- startup `settings.json`
- custom theme discovery
- settings import
- profile load

All of those paths apply a 1 MB file-size cap before loading.

## Packaging and Startup

Release distribution pairs the signed MSIX with its matching public CER and SHA256SUMS.txt; private signing material stays outside the repo. Self-signed trust uses Local Computer > Trusted People. Release v1.1.10.39 retains package publisher/identity for in-place upgrades, while its replacement certificate requires a new trust import for older public users. The app targets .NET 10 LTS and the self-contained release bundles the supported runtime.

Notifications Pro ships through:

- app project: `src/NotificationsPro/NotificationsPro.csproj`
- packaging project: `src/NotificationsPro.Package/NotificationsPro.Package.wapproj`

Runtime identity rules:

- Packaged runs keep their Windows package identity
- Unpackaged development runs set an explicit AppUserModelID only when package identity is absent
- Start-with-Windows is implemented through the packaged `StartupTask`, not a registry Run key

Release artifacts are built and signed locally, then distributed as:

- `NotificationsPro.msix`
- matching public `NotificationsPro.cer`

## Privacy Model

The privacy contract is narrower and more precise than "nothing is ever stored":

- Notification title/body content is never written to settings, themes, profiles, registry, logs, telemetry, or local caches
- Visible notification content exists in RAM while the card is on screen
- RAM-only by default is a persistence boundary, not a claim that visible notification text is unreadable to sufficiently privileged local software that can inspect the running process
- Overflow stores count only, not content
- Session Archive is the only built-in history-like feature, and it remains opt-in, RAM-only, bounded, and cleared on app close
- Clipboard copy actions and narration can hand notification text to Windows clipboard/audio surfaces, but Notifications Pro does not create its own disk-backed content history
- App-name-derived preferences can persist, including muted apps, spoken-app settings, and per-app icon/sound/background overrides
- The app makes no network calls and includes no telemetry
