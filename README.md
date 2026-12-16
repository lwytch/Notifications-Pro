<p align="center"><img src="docs/screenshots/00-hero-banner.webp" alt="Notifications Pro – a privacy-first, fully customisable notification overlay for Windows 10 and 11" width="100%"></p>

<div align="center">

  [![Platform](https://img.shields.io/badge/Platform-Windows_10%20%7C%2011-blue.svg)](#requirements)
  [![Framework](https://img.shields.io/badge/Framework-.NET_10%20%7C%20WPF-purple.svg)](#build--run--test)
  [![Privacy](https://img.shields.io/badge/Privacy-RAM--only%20by%20default-2f855a.svg)](#privacy--data-model)
  [![Accessibility](https://img.shields.io/badge/Accessibility-Built--in%20support-0f766e.svg)](#accessibility)
  [![License](https://img.shields.io/badge/License-GPLv3-blue.svg)](LICENSE)
  [![Status](https://img.shields.io/badge/Status-Active_Development-orange.svg)](docs/STATUS.md)
</div>

A privacy-first Windows tray app (C# .NET 10 + WPF) that captures native Windows toast notifications and mirrors them into a fully customisable, always-on-top overlay. It is especially useful on 4K, 5K, ultrawide, and multi-monitor setups where default Windows toasts are easy to miss. Filter noise, style cards per app, narrate only the alerts that matter, and keep notification text RAM-only by default. If you explicitly enable Session Archive, Notifications Pro also keeps a temporary in-memory archive for the current app session so you can review or copy recent captured notifications; it is never written to disk and is cleared when the app closes.

<p align="center"><img src="docs/screenshots/01-never-miss-what-matters.webp" alt="Always-on-top Notifications Pro overlay showing stacked notification cards over a Windows desktop" width="100%"></p>

## Quick Start

1. Download the latest **`.msix`** package and matching **`.cer`** certificate from [GitHub Releases](https://github.com/lwytch/Notifications-Pro/releases).
2. Install the certificate only if you trust the release and want Windows to trust that package signature, then install the `.msix`.
3. Launch Notifications Pro and grant Windows notification access when prompted.
4. On a fresh install, the **First-Time Setup** wizard walks you through choosing your capture route (`WinRT Only` pre-selected for strict privacy, `Auto` for WinRT + Accessibility fallback, or `Force Accessibility`), requesting Windows Notification Access, and optionally pre-muting sensitive apps. You can re-run setup anytime via `Settings > System > Run First-Time Setup...`, `Settings > Help`, or the tray menu. If live notifications still do not appear, check `Settings > System > Notification Access`, use `Retry Access Check`, or change `Capture Mode`.

## Why Notifications Pro Instead of Default Windows Notifications?

| Default Windows notifications | Notifications Pro |
|------------------------------|-------------------|
| Small transient toasts that are easy to miss on 4K/5K/ultrawide displays | A resizable always-on-top overlay you can place exactly where you want, including a dedicated side monitor |
| One-size-fits-all presentation | Per-app icons, sounds, card backgrounds, typography, timestamps, density, and grouping controls |
| Limited control over what breaks focus | App mute, field-scoped rules, app-filtered rules, deduplication, quiet hours, burst protection, and focus mode |
| No dedicated notification workspace | Put notifications on any monitor, use a fullscreen backdrop on a spare display, or pin the overlay to a consistent corner |
| Basic speech/accessibility control | Built-in narration, per-app read aloud, rule-gated speech, Voice Access labels, auto-duration, and accessibility-aware styling |
| System decides when to dismiss toasts | Persistent cards, auto-duration, hover-to-pause, and explicit visible-card limits |
| Overflow and history behavior are opaque | RAM-only visible cards, overflow count only, and no disk history of notification content by default |

<p align="center"><img src="docs/screenshots/03-built-for-multi-monitor.webp" alt="Notifications Pro on a dedicated portrait monitor next to the main display" width="100%"></p>

Notifications Pro is built for people who need more control than Windows offers out of the box: developers watching builds and reviews, social/community managers tracking mentions, streamers keeping alerts readable on a second screen, and anyone using a high-resolution desktop where standard toasts disappear too quickly or too far into the corner.

## 🎯 Who is this for?

| Role | Why You Need It |
|------|-----------------|
| **Streamers & Creators** | Read chat and alerts on a single monitor while maintaining full-screen gaming focus. Use OBS Chroma-key integration for seamless stream overlays. |
| **Developers & Engineers** | Catch CI/CD build failures, PR reviews, or server alerts while deep in focus mode. Texts aren't truncated like default Windows toasts. |
| **ADHD & Neurodivergent** | Never lose a thought. Persistent notifications ensure you decide when a reminder disappears, not an arbitrary 5-second timer. |
| **Professionals** | Filter noise. Auto-mute Slack during meetings, but highlight "urgent" emails in red so you only break focus for emergencies. |
| **Social & Community Managers** | Monitor brand mentions, DMs, and engagement across platforms like X (Twitter), Discord, and Reddit without drowning in browser tabs. |

---

## Feature Overview

### Notification Capture
- **WinRT listener** (`UserNotificationListener`) — the primary capture path, requires a one-time permission grant via Windows Settings.
- **Accessibility fallback** — uses `SetWinEventHook` + UI Automation to read toast text when the WinRT path is unavailable (e.g. unpackaged app restrictions). Simultaneous notifications are split into individual entries rather than merged.
- **Capture modes & First-Time Setup** — `Settings > System > Notification Access` shows a 3-state status card (`WinRT` green, `Accessibility` amber, `Stopped` red), a promoted `Capture Mode` selector (`WinRT Only`, `Auto`, `Prefer WinRT`, `Force Accessibility`) with live plain-English explanation, a **Run First-Time Setup...** button, and a collapsed-by-default `Capture Details & Diagnostics` drawer (`Run Capture Diagnostic` only runs when clicked). In `WinRT Only` mode, capture stops completely without Accessibility fallback if Windows permission is denied or unavailable.
- **Pre-muting & unknown-app exclusion guard** — `Settings > Filtering > Per-App Muting` lets you pre-mute sensitive apps by name before their first notification arrives, leaves muted apps' native Windows notifications untouched even when `Suppress Toast Popups` is on, and enables **Block Unknown-App Notifications** by default so unattributed fallback toasts cannot slip past active app exclusions.
- **Polling guard** — an adaptive polling loop supplements the event-driven WinRT path for reliability (`150 ms` when `Suppress Toast Popups` is enabled so native banners close near-instantly even if Windows delays `NotificationChanged`, `2 s` otherwise); a flag prevents overlapping polls.
- **Toast suppression** (optional) — after capturing a notification, the app can remove the native Windows toast popup so only the overlay shows. The WinRT path uses synchronous single-item removal on the arrival callback plus fast `150 ms` suppression polling (and Notifications Pro ignores its own startup/self toasts), while Accessibility mode uses a shortened capture window with best-effort Dismiss/Close invocation. For zero flash, Notifications Pro also provides a quick shortcut to Windows Do Not Disturb. Off by default.

### Overlay Window
- Always-on-top, transparent, borderless — sits over any application.
- **Click-through mode** — overlay is visually present but all mouse events pass through to whatever is beneath. In `Fixed Size` mode, empty interior space below/around cards also natively passes clicks straight through to desktop apps underneath.
- **Drag to reposition & upgraded right-click menu** — drag any notification card (or the idle placeholder card) to reposition the overlay smoothly across monitors. Right-click a card or the idle placeholder for the upgraded themed context menu (dismiss, copy notification text, mute/configure app, Pause/Resume, Search, `Resize Overlay`, `Overlay Size`, `Card Size`, `Position` corners, Send Test, Click-Through, and Settings).
- **Click-to-dismiss** — left-click a card to remove it.
- **Hover-to-pause** — hovering over the overlay pauses expiry timers at their remaining time so you can finish reading before cards disappear, without flashing resize borders.
- **Mouse-wheel scrolling & card scaling** — scroll over visible cards or the themed scrollbar whenever retained cards exceed the max overlay height; hold `Ctrl + Mouse Wheel` over the overlay to scale card typography, padding, and icons up or down proportionally.
- **Multi-monitor support** — identify the target by model name and active pixel resolution when available. Place the overlay on any connected display (including mixed-DPI and left/above secondary displays); it remembers which monitor and adapts to the target display height.
- **Quick position + monitor move** — `Settings > Layout` can move the overlay directly to a selected monitor and snap it to common corners/edges without manual dragging.
- **Edge snapping** — configurable snap distance; overlay aligns smoothly to screen edges via Win32 `WM_MOVING` when dragged nearby and detaches cleanly across monitor seams.
- **Explicit Resize Mode (`Resize Overlay`)** — during normal use (both when notifications are visible and when idle), all resize borders and edge handles stay completely hidden. Right-click the overlay (or tray icon) and choose **Resize Overlay** — or click **Resize Overlay Now** in `Settings > Overlay` — to show the dashed zone outline, 8-way edge/corner grips, and floating `W × H px · ~N cards` + **Done** bar (works whether notifications are displayed or idle). Dragging a top, bottom, or corner edge locks into `Fixed Size` (no snap-back); click **Done**, press **Esc**, or right-click → **Done Resizing Overlay** to hide the frame again. Resize anchors to the edge it is near so right/bottom-aligned overlays do not jump.
- **Fullscreen overlay mode** — expands the overlay to cover an entire monitor with a configurable semi-transparent backdrop (solid colour or local image, with opacity and fit controls). Useful as a dedicated notification monitor or for focus sessions.
- **OBS fixed-window mode** — locks the overlay to a precise width/height for predictable window-capture in OBS/streaming tools.

<p align="center"><img src="docs/screenshots/02-full-screen-alerts.webp" alt="Full-screen alert mode: a critical alert takes over the monitor with a dimmed backdrop" width="100%"></p>

### Layout Modes

- **Overlay controls** — `Settings > Overlay` contains size, Auto-Fit/Fixed Size, count fitting, resizing and fullscreen backdrop controls. `Layout` owns monitor/position/snapping; `Behavior > Window Interaction` owns always-on-top and click-through.
- **Empty overlay** — `Overlay > Empty Overlay > Show Waiting Card` hides or shows the idle placeholder (shown by default). Style its background/text/border colours, opacity, text size, padding, corners and border independently from notification cards; hide hints separately. Resize mode temporarily reveals positioning guidance. Fullscreen backdrop and tray Show/Hide Overlay remain separate controls.
- **Stacked cards** — each notification is a separate card, and the optional scrollbar applies when the currently visible cards need more vertical space.
- **Single-line banner mode** — configure in `Appearance > Banner Mode`. Share app-name/title/body font sizes, weights and colours, card padding/gap, borders and accents with stacked cards. Adjust `Banner Text Gap` between visible fields, and line spacing/max lines for wrapping; hidden or empty fields leave no gaps. Text uses the available width before ellipsis. Timestamps render inline and card images remain stacked-only. The settings preview follows the selected mode.
- **Replace mode** — globally available text-replacement rendering that works across all layout modes.
- **Text alignment** — choose Left / Center / Right alignment for stacked cards, wrapped banner cards, and the live preview.
- **Newest-on-top** toggle — controls whether new notifications appear at the top or bottom.
- **Retained notifications** — configurable 1–1000 retained cards, with new installs/reset defaults now starting at `40`. Extra notifications increment a `+N not shown` summary instead of being retained, and clicking that summary can raise the limit for future cards. The themed scrollbar is enabled by default for fresh installs but only appears when the retained cards overflow the overlay height; it does not resurrect discarded overflow items.
- **Fixed overlay zone & scrollable vs auto-fit overflow** — turn on **Resize Overlay** to drag any edge or corner and define an exact `Width × Height` zone (vertical/corner drags lock into `Fixed Size` with no snap-back and pass clicks straight through empty interior space). By default, notifications extending beyond the overlay height stay retained (up to `Retained Notifications`) and scroll cleanly with the themed scrollbar (supporting thumb drag, track page-up/down clicks, and mouse-wheel scrolling). You can also switch `When Full` to **Auto-Fit** (`Replace Oldest` or `Count Overflow`, via `Settings > Overlay > Auto-Adjust Count to Fit Height` or right-click `Overlay Size`) to measure real rendered card heights and trim cleanly to complete cards without scrolling or flashing a scrollbar.
- **Upgraded overlay right-click menu** — right-click any card or the overlay to dismiss, copy, mute/configure an app, Pause/Resume, Search, switch `Overlay Size` (`Fixed Size` / `Auto-Fit Content` / `Auto-Adjust Count` / `Match Screen Height`), adjust `Card Size` (`Ctrl+Scroll` or Compact/Comfortable/Spacious), snap to screen corners (`Position`), send a test notification, toggle Click-Through, or open Settings.
- **Width / height presets** — quick buttons for Match Screen / 1080p / 2K / 4K / 8K display sizes, with a `380 px` default width.

<p align="center"><img src="docs/screenshots/06-layouts-and-density.webp" alt="Single-line banner mode alongside Compact and Spacious density presets" width="100%"></p>

### Appearance & Theming

- **Card themes** and **Custom Card Themes** style notification cards and scrollbars. Waiting-card styling lives separately in `Overlay`. Content & Display, Stacked Layout, Banner Mode and Per-App Color Tinting now live in `Appearance`.
- **Built-in theme presets** — select from a dropdown and apply in one click.
- **Custom themes** — save your current card look by name; re-apply or delete any time.
- **Import / export** — share a complete settings profile as a JSON file. Filtering rules, settings-window theme state, settings-window display mode, and compact-window mode round-trip cleanly, while managed custom assets are stored as relative Notifications Pro references instead of machine-specific absolute paths.
- **Named profiles** — save, load, and delete full profile snapshots from the Profiles tab or tray menu, including filtering rules, settings-window styling, popup/window behavior, and the same portable managed-asset references used by settings export/import.
- **Typography** — independently configure font family, size, and weight for app name, title, and body text. Line spacing control.
- **Timestamps** — optional per-card timestamps in Relative (`2m ago`), Time (`14:35`), or DateTime format, with independent size, weight, and colour.
- **Colours** — independent hex colours for title, app name, body text, background, and accent stripe.
- **Background opacity** — from fully opaque to near-transparent.
- **Card background images** — optional local image per stacked notification card with explicit `Solid / Image` mode plus opacity, hue, brightness, saturation, contrast, black-and-white, fit, coverage, and vertical-focus controls. You can keep the image inside the padded content area or let it span the full card, while the normal background colour remains the fallback base.
- **Card shape** — corner radius, internal padding, card gap, outer margin.
- **Grouping appearance** — grouped notifications can render as a `Framed Group`, `Header Chip`, or `Minimal Label`, with optional per-group counts, while reusing the normal accent/border/text styling controls.
- **Accent stripe** — 3 px coloured bar on the left edge of each card.
- **Optional border** — thin border around each card, configurable colour and thickness.
- **Highlight styling** — matched highlight rules can add configurable tint opacity, explicit highlight border width, choose a full border / accent-side-only (left accent edge) / no-border frame, optionally break through Pause/Quiet Hours, optionally play `Flash`, `Pulse`, or `Shake`, and individual highlight rules can override those treatments directly from `Settings > Filtering`. `Send Highlight Preview` lets you verify the current highlight styling locally without waiting for a real toast.
- **Per-app tint** — subtle colour tint on each card based on the source app name, configured in `Appearance > Per-App Color Tinting`.
- **Icons** — optional per-app icons using 10 built-in vector presets (Bell, Megaphone, Star, Warning, Info, Heart, Lightning, Fire, Chat, Checkmark) or your own image files. Icon size configurable 16–48 px.
- **Dyslexia-friendly font** — bundled OpenDyslexic typeface with one-click preset buttons in `Appearance > Typography`. It is packaged as an app-local Notifications Pro resource rather than installed into Windows system fonts. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
- **Apps tab overrides** — assign per-app `Read aloud`, sound, icon, and card-background overrides once Notifications Pro has seen that app, with app search, `Only modified`, and one-click reset.
- **Apps tab stability** — per-app override controls now bind directly to the settings window, avoiding the repeated WPF popup-binding errors that could appear when opening the `Apps` tab.
- **Chroma key** — solid-colour background (green / blue / magenta / custom) for OBS chroma-key filtering.
- **Information density presets** — Compact / Comfortable / Spacious — adjusts typography, spacing, and line limits in one click from the `Appearance` tab.

<p align="center"><img src="docs/screenshots/04-seven-built-in-themes.webp" alt="The same notification cards in all seven built-in themes" width="100%"></p>

<p align="center"><img src="docs/screenshots/07-make-it-yours.webp" alt="Per-app icons, per-app tints, custom colours and corner radius on notification cards" width="100%"></p>

### Behaviour & Control
- **Notification duration** — configurable display time in seconds; each card has its own timer.
- **App grouping** — optional grouping by source app, with a separate appearance control with grouping and its styling together in `Appearance`.
- **Persistent notifications** — disable auto-expiry; cards stay until manually dismissed.
- **Auto-duration** — extends display time based on notification length (configurable base seconds + seconds-per-line).
- **Animations** — entry and automatic expiry can use different styles, sides, durations and easing: enable `Behavior > Animations > Customize Exit Animation`, or leave it off to match entry. Manual dismissal discards immediately. Choose from `Slide + Fade`, `Slide`, `Fade`, `Drift + Fade`, `Zoom + Fade`, or `Pop`; directional styles respect Left / Right / Top / Bottom, duration is configurable up to `3000ms`, and motion easing can use `EaseOut`, `Bounce`, `Elastic`, or `Linear` (opacity fades always stay smooth without bouncing/flickering). If Windows Animation Effects are off while `Respect Reduce Motion` is enabled, `Settings > Behavior > Animations` displays an inline notice with a one-click `Allow Overlay Motion` button and automatically honors explicit motion-style/direction/easing selections.
- **Deduplication** — suppress identical notifications within a configurable time window.
- **Quiet hours** — block all notifications between configurable start/end times (supports overnight ranges).
- **Burst protection** — cap the number of notifications accepted in a sliding time window to avoid floods.
- **Always-on-top** — toggle without restarting; also available from the tray menu.

### Filtering & Smart Control
- **Per-app mute** — silence notifications from specific apps. Muted-app choices are saved in settings, and the Settings UI also shows apps seen this session for quick management.
- **Field-scoped keyword rules** — highlight or mute rules can target `Title Only`, `Body Only`, or `Title + Body`, with optional regex matching.
- **App-filtered rules** — highlight, mute, and narration rules can be limited to a specific app name using word-bounded matching (so `X` won't accidentally match `Codex` or `Firefox`) or wildcards like `*Mail*`, and multiple rules can share the same keyword across different apps or scopes.
- **Editable collapsible rule cards** — highlight, mute, and narration rules render as compact summary cards you can expand to edit in place, keeping long rule lists easy to scan.
- **Break through Pause & Quiet Hours** — individual highlight rules can optionally break through Focus Mode / Pause and Quiet Hours for critical alerts while still respecting explicit app and keyword mutes.
- **Narration rules** — optional read-aloud overrides can force `Read Aloud` or `Skip Read Aloud` for matching notifications, with an optional spoken-content override and a mirrored `Only speak matching rules` toggle in `Settings > Filtering`.
- **Local highlight preview** — `Settings > Filtering > Send Highlight Preview` injects a local highlighted test card so you can verify tint, border, and animation changes immediately.
- **Focus mode** — a timed DND period (configurable minutes) accessible from the tray menu.
- **Presentation mode** — auto-DND when a configured app (PowerPoint, Zoom, Teams, etc.) goes fullscreen.

<p align="center"><img src="docs/screenshots/05-highlight-rules.webp" alt="Highlight rules settings with red, amber and green highlighted notification cards" width="100%"></p>

### Sounds
- **Master toggle** for notification sounds.
- **Windows sound list** — Notifications Pro enumerates the Windows sound events currently exposed in the registry, deduplicated by WAV path, so you can pick from the sounds your machine actually exposes instead of a hardcoded short list.
  > Note: Windows 11 unified many system sound events, so some choices may still produce the same audio. For distinct sounds use a custom WAV file.
- **Custom WAV files** — browse for any `.wav` file; stored under `%AppData%\NotificationsPro\sounds\`.
- **Per-app overrides** — assign a different sound to each app. Imported settings and saved profiles now trust only Windows system sounds or files inside Notifications Pro’s managed sounds folder.
- **Test button** — play the current default sound immediately.

### System Integration
- **Start with Windows** — enables/disables the packaged Windows Startup Task for Notifications Pro.
- **Notification access & toast suppression** — the System tab displays a 3-state status card (`WinRT` / `Accessibility` / `Stopped`), plain-English guidance, promoted `Capture Mode` selector (`WinRT Only` / `Auto` / `Prefer WinRT` / `Force Accessibility`), a **Run First-Time Setup...** button, a collapsed-by-default `Capture Details & Diagnostics` drawer, and one-click links to Windows `Privacy → Notifications` and `Windows Do Not Disturb`. In installed MSIX WinRT mode, `Suppress Toast Popups` removes captured native toasts immediately while leaving muted/excluded apps' native Windows toasts untouched.
- **Session archive** — optional, off by default, and still RAM-only. When enabled, Notifications Pro keeps a temporary in-memory list of captured notifications for the current app session so you can review them in Settings or use the explicit copy actions in Settings and the tray menu to send them to the Windows clipboard. Notifications Pro does not save that archive to files or databases, and clears it when the app closes.
- **About dialog** — tray menu About shows the installed version, package identity, listener mode/status, runtime version, and project link.
- **Tray quick actions** — the tray menu can show/hide the overlay, pause notifications, toggle always-on-top / click-through, start focus mode, clear all, quick mute seen apps, and switch saved themes or profiles.
- **Tray listener health** — tray tooltip surfaces the active listener mode plus current status details for faster troubleshooting.
- **Global hotkeys** — register system-wide keyboard shortcuts for: toggle overlay visibility, dismiss all notifications, toggle Do Not Disturb.
- **Settings undo/redo** — Ctrl+Z and Ctrl+Y with a 50-entry history stack, plus undo/redo buttons in the settings header.
- **Settings window theming** — Dark / Light / System / any named card theme. Colours are fully customisable (background, surface, text, accent, border), and you can link the card theme and settings-window theme when you want both to move together.
- **Settings popup mode** — settings window can open as a normal resizable window or as a popup shell, with optional auto-close, a compact-width layout, and remembered placement so live setting changes do not yank it back to the primary display.
- **Quick tips toggle** — `Settings > Settings Window` can turn the first-run guidance banner on or off without affecting notification capture.

### Accessibility
- **Accessibility mode** toggle — enables persistent notifications + system motion/contrast/text-scaling respect in one click.
- **Respect Reduce Motion** — disables slide animations when Windows "Reduce Motion" is active.
- **Respect High Contrast** — adapts overlay colours when Windows High Contrast is active.
- **Respect Text Scaling** — scales notification text with the Windows text-size accessibility setting.
- **Auto-duration** — longer notifications stay visible longer so there is time to read them.
- **Spoken notifications** — built-in narration can read multiple title/body/timestamp combinations, using every voice Windows currently exposes to Notifications Pro through its app and desktop speech APIs, with adjustable speed, volume, preview, explicit trigger mode, a mirrored `Only speak matching rules` toggle in `Filtering`, and per-app `Read aloud` checkboxes in `Settings > Apps`. Each visible card is spoken once, so newly arriving cards do not replay cards that already finished speaking.
- **Microsoft Voice Access labels** — choose `Off`, `Body Only`, or `Title + Body + Timestamp` for the card-level UI Automation label used by Voice Access and similar assistive tools.
- **Keyboard navigation** — Alt-key mnemonics for every settings tab, Escape to close, and full tab-cycle navigation across all controls.
- **Scrollable overlay** — when visible cards exceed the max height, a clickable themed scrollbar keeps those visible cards readable without giving up drag-anywhere behavior on the rest of the overlay. It stays hidden while the idle `Waiting for notifications...` placeholder is showing.
- **Overlay scrollbar customisation** — show/hide scrollbar, configurable width, opacity, track/thumb colours, inset padding, card-to-scrollbar gap, and corner radius, all carried by card themes.
- **Bundled accessibility font notice** — OpenDyslexic is included only for Notifications Pro itself and is not registered system-wide. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for attribution and license details.

### Automation & Scheduling
- **CLI arguments (single-instance forwarded)** — `--pause`, `--resume`, `--theme <name>`, `--send-test`, `--hide`, `--show`, `--show-settings`, and `--first-run-setup` can control the running instance from shortcuts or scripts without spawning duplicate tray apps.
- **Theme scheduling** — automatically switch between day/night themes on a configured schedule.

---

## Common Use Cases

### Streaming / OBS
Keep notifications readable on-stream without disrupting your layout:
1. Settings > Streaming — enable **Chroma Key**, pick a key colour (Green / Blue / Magenta).
2. Settings > Streaming — enable **OBS Fixed Window Mode**, then set width and height to match your capture dimensions.
3. In OBS, add a **Window Capture** source for the overlay, then add a **Chroma Key** filter using the matching colour.
4. Use **Per-app icons** and **Per-app tint** so viewers can instantly identify which app each notification is from.

### Presenting / Meetings
Avoid distraction without missing urgent messages:
- Enable **Presentation Mode** — the app auto-pauses notifications when PowerPoint, Zoom, Teams, or any configured app goes fullscreen.
- Use **Quiet Hours** to block notifications during scheduled meeting blocks.
- Use **Keyword highlight** with **Break through Pause & Quiet Hours** enabled so critical words like `"urgent"` or `"pagerduty"` still appear during focus mode, presentation mode, or quiet hours.

### Gaming / Fullscreen Apps
- Enable **Click-through** so the overlay never steals focus mid-game.
- Use **Per-app mute** to silence low-priority apps while keeping alerts from important ones.
- Position the overlay in a corner that does not overlap your HUD.
- Use **Single-line banner mode** with a wide overlay for minimal screen real-estate.

### Accessibility & Readability
- Enable **Accessibility Mode** for a sensible bundle of defaults (persistent cards, motion/contrast/scaling respect).
- Increase body/title font size for large monitors or vision needs.
- Use **Auto-duration** so you are never rushed to read a long notification.
- Enable **Density: Spacious** for larger tap targets and more breathing room between elements.
- Turn on **Settings > Accessibility > Read Notifications Aloud** if you want Notifications Pro itself to narrate incoming notifications.
- Use **Timestamps** in DateTime mode to track when notifications arrived.
- Use **Settings > Accessibility > Microsoft Voice Access** to expose either a generic card label, the notification body only, or the title + body + timestamp through Windows accessibility APIs.

### Monitoring & Alerts
- Set up **Keyword highlight** for terms like `failed`, `down`, `critical`, `error`, `urgent`.
- Enable **Sounds** for specific apps (e.g., a monitoring tool) while keeping others silent.
- Use **Burst limiting** so a flood of alerts from a runaway process does not bury the overlay.
- Set **Retained Notifications** high and **Duration** long so alerts accumulate until acknowledged.
- Use **Persistent Notifications** for critical alerts that must not auto-expire.

### Daily Communications (Teams / Slack / Discord / Outlook)
- Long chat messages, email previews, and calendar reminders display in full — no truncation.
- Use **Per-app mute** to silence low-signal channels at certain times.
- Right-click a card to copy the full notification text to the clipboard.
- Use **Deduplication** to suppress rapid-fire duplicate messages from chatty threads.

### Social Media & Community Management (X / Reddit / Instagram)
- Track mentions, replies, and DMs without keeping heavy browser tabs open or switching contexts.
- Use **Keyword highlight** for your brand name or specific campaign hashtags so you never miss an important engagement.
- Use **Deduplication** and **Burst limiting** to filter out rapid-fire "liked your post" storms while keeping meaningful comments visible.
- Keep the overlay tucked in the corner of your screen to passively monitor community health while working on other tasks.

---

## Workflow Guides

### Getting the Most Out of Notifications Pro
- Start with `Settings > System > Notification Access`: pick `WinRT Only` if you never want Accessibility fallback, or `Auto` for automatic fallback. If preview notifications work but real ones do not, check whether capture is `Stopped (WinRT Only)` and grant Windows Notification Access or switch `Capture Mode` to `Auto` / `Force Accessibility`.
- Use `Settings > Filtering` for targeting logic, `Settings > Apps` for per-app presentation overrides, `Settings > Accessibility` for voice/rate/output choices, and `Settings > Appearance` for how stacked cards look.
- If you want the app itself to speak, turn on `Settings > Accessibility > Read Notifications Aloud`. Then use either `Settings > Accessibility > Narration Trigger` or `Settings > Filtering > Only speak matching rules` when speech should happen only for rule matches instead of for every allowed app.
- Use `Settings > Filtering > Send Highlight Preview` whenever you adjust highlight tint, border mode, animation, or per-rule overrides and want to verify the look immediately.
- Background images are local-only assets copied into Notifications Pro's backgrounds folder. Stacked cards can use fit and coverage controls, single-line banner mode stays solid-colour for readability, app-specific overrides live in `Settings > Apps`, and shared exports/profiles keep those managed assets as relative Notifications Pro references instead of leaking machine-specific absolute paths.
- If browser-hosted services all look like one browser app, install those sites as browser apps/PWAs first so Windows can surface a cleaner app identity when the browser supports it.

### Getting the Most Out of X
- Browser-hosted X notifications usually surface as plain Windows notification text: `AppName`, `Title`, and `Body`. Notifications Pro does not receive structured account IDs or post metadata from X itself.
- If X is arriving as a generic browser host, install it as a browser app/PWA first. Chrome’s desktop app flow is here: [Install or manage apps in Chrome](https://support.google.com/chrome/answer/9658361?co=GENIE.Platform%3DDesktop&hl=en). Edge also supports installable apps here: [Install as app from Microsoft Edge](https://learn.microsoft.com/en-us/microsoft-edge/progressive-web-apps-chromium/how-to/install). In practice, if X notifications are inconsistent in Edge on your machine, Chrome remains the safer workflow.
- Use `Settings > Filtering > Highlight Rules` with `Match Scope` set to `Title Only` or `Body Only` depending on where the account name or watchword usually appears in your Windows notifications.
- Use literal keywords like `@openai`, `@nvidia`, or a campaign hashtag when the text is stable. Turn on `.*` only when you really need regex patterns.
- Add `App Filter = X` if you want X-specific rules without affecting Outlook, Reddit, Slack, or other notification sources using similar words.
- Use `Settings > Filtering > Narration Rules` if only certain handles, phrases, or alerts should be spoken aloud while the rest of X stays visual-only. If speech should happen only for those matches, turn on `Only speak matching rules`.

### Other Social Platforms
- The same rule system works for Reddit, Instagram, Discord communities, and browser-hosted social tools, but the exact usable keywords depend on what Windows puts into the `Title` and `Body`.
- For moderation or community work, use `Body Only` rules for phrases like `reported`, `reply`, `mention`, or a subreddit/community name, then add an app filter if the same phrase appears in unrelated apps.
- Use per-app `Read aloud` checkboxes in `Settings > Apps` when an entire platform should stay silent, then add narration rules only for truly high-signal posts or messages.
- When several services all arrive through the same browser host, rely on text patterns and app filters rather than assuming Notifications Pro can distinguish accounts structurally.

### Common Notification-Heavy Tools
- Tools like Codex, Antigravity, CI dashboards, repo alerts, and monitoring systems work best with field-scoped rules instead of broad global keywords. Match the exact repo name, environment name, or failure phrase where it usually appears.
- Use `Title Only` rules for concise build/status subjects, `Body Only` rules for longer deployment or tool output phrases, and app filters when several tools share similar wording.
- Pair highlight rules with the built-in narrator carefully: keep the global spoken toggle on only for the apps you routinely care about, then use narration rules to elevate truly urgent phrases.
- If a tool is too noisy, mute it at the app level first, then reintroduce a small set of specific highlight or narration rules for the signals that matter.

---

## Why No Clickable Links or Images?

This is deliberate:
- **Safety**: an always-on-top overlay with clickable URLs increases the risk of accidental clicks and phishing. URLs render as plain text only.
- **Predictability**: Windows toasts can include action buttons and rich media. The overlay is intentionally passive (read / dismiss / copy) so behaviour is consistent across both the WinRT and accessibility capture paths.
- **Privacy**: rendering images from notification payloads would require decoding potentially remote content.

Per-app icons are user-configured (built-in vector presets or your own files) and are never sourced from notification payloads.

---

## Privacy & Data Model

Notifications Pro is designed to avoid persisting notification content:
- **No notification title or body is ever written to disk** — no database, no cache, no logs of notification text.
- Notification content exists only in RAM. By default, Notifications Pro keeps only the currently visible notifications on screen, releases each one after dismissal or expiry, and stores overflow as a count only. If you explicitly enable **Session Archive**, the app also keeps a temporary in-memory session list of captured notifications so you can review them or copy them while the app is running. Session Archive is off by default, is not saved by Notifications Pro to files or databases, and is cleared when the app closes.
- Windows processes do not automatically share Notifications Pro's address space. However, sufficiently privileged local software, debuggers, or malware that can inspect this process while it is running could still read visible notification text from memory. RAM-only by default reduces persistence; it is not a claim against local machine compromise.
- Using **Copy Notification Text**, **Copy All Visible**, or either Session Archive copy action hands the selected notification text to the Windows clipboard. Notifications Pro does not persist that text itself, but Windows clipboard history or third-party clipboard tools may retain copied text outside the app.
- The app makes **no network calls** and includes **no telemetry**.
- If **Spoken Notifications** is enabled, the text is spoken through your selected Windows audio output and may be audible to people nearby. Notifications Pro still keeps that text in RAM only and never saves spoken content to disk.
- Visible notification text is available to Windows accessibility tools while on screen. The Voice Access setting controls the card-level UI Automation label only; it does not save or transmit the text.

Windows may keep notification history in the Action Center independently. The optional toast-suppression feature removes captured notifications from the Action Center; leave it off to preserve Windows default behaviour.

### Files Written

Under `%AppData%\NotificationsPro\`:

| Path | Contents |
|------|----------|
| `settings.json` | App preferences and app-level overrides, including muted app names, but no notification title/body content |
| `themes\*.json` | Named custom card themes |
| `profiles\*.json` | Named full-settings profiles (no notification title/body content) |
| `backgrounds\` | Optional user-provided background image files for cards and fullscreen backdrops |
| `icons\` | Optional user-provided icon image files |
| `sounds\` | Optional custom WAV files |

---

## Requirements

- Windows 10 or Windows 11
- .NET 10 SDK for source builds; `global.json` selects SDK 10.0.404 with compatible patch roll-forward. The distributed x64 MSIX is self-contained and bundles .NET / Windows Desktop 10.0.15; users do not install a separate runtime.
- .NET 10 is the supported LTS line used by this release. Existing system .NET versions can stay installed for other applications. See [Microsoft support policy](https://dotnet.microsoft.com/en-us/platform/support/policy) and [SECURITY.md](SECURITY.md).

## Build / Run / Test

Check `dotnet --list-sdks` for the .NET 10 SDK selected by `global.json`. If you use a per-user SDK installation, put its installation folder on PATH before running these commands.

```bash
dotnet restore src/NotificationsPro/NotificationsPro.csproj
dotnet restore tests/NotificationsPro.Tests/NotificationsPro.Tests.csproj
dotnet build src/NotificationsPro/NotificationsPro.csproj
dotnet run --project src/NotificationsPro
dotnet test tests/NotificationsPro.Tests/NotificationsPro.Tests.csproj
```

## Publish (self-contained)

```bash
dotnet publish src/NotificationsPro/NotificationsPro.csproj -c Release -r win-x64 --self-contained
```

---

## Installation (MSIX)

Notifications Pro is distributed as a native Windows App package (`.msix`). Because it relies on Windows package identity for the best notification-access behavior, the installer must be digitally signed. Current releases use a dedicated self-signed signing certificate for Notifications Pro.

### Certificate change for v1.1.10.39

**Upgrading from the last public release (v1.1.10.37) requires the new matching certificate.** Download both files from the same release; an older certificate with the same publisher name is not interchangeable. The publisher remains `CN=LiamWytcherley`, so an in-place update is intended; uninstalling first is unnecessary.

| Certificate detail | Expected value for v1.1.10.39 |
|---|---|
| Subject / publisher | `CN=LiamWytcherley` |
| Thumbprint (certificate identifier) | `0C1D9A627D094CFFC18AE41FFF5FBAAC288CBEDF` |
| Public `.cer` SHA-256 | `BF6E1F5225E372E82B43A19C2BCC5BA65AB9E297262BCB7F4818DE56F0517A53` |
| Valid through | 30 November 2029 |

The `.cer` contains the public verification certificate only. The private signing key is kept in the maintainer's Windows certificate store and is non-exportable.

### Install or update

1. If already installed, optionally export a backup through **Settings > Profiles > Export Settings**, then **Quit** Notifications Pro from its tray menu. The update retains the existing package identity and saved settings.
2. Download **NotificationsPro.msix**, **NotificationsPro.cer** and **SHA256SUMS.txt** from the same [GitHub release](https://github.com/lwytch/Notifications-Pro/releases). Compare the file hashes with the release checksums, and check the certificate details above before trusting it.
3. Right-click **NotificationsPro.cer** > **Install Certificate**. Choose **Local Machine**, approve the administrator prompt, then **Place all certificates in the following store** > **Browse** > **Trusted People**. Complete the wizard. If your organisation manages certificate trust, ask its administrator to perform this step.
4. Double-click **NotificationsPro.msix** and choose **Install** or **Update**. Launch **Notifications Pro** from Start afterwards.
5. Open **Settings > System > Notification Access**, grant/retry access if Windows requests it, and send a test notification. The new waiting-card controls are in **Settings > Overlay**.

Administrator PowerShell alternative for the certificate step (run from the download folder):

```powershell
Import-Certificate -FilePath .\NotificationsPro.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

Then install the package for your normal Windows account with App Installer, or run `Add-AppxPackage -Path .\NotificationsPro.msix` in that account's PowerShell. Windows trust errors such as `0x800B0109` usually mean the matching certificate is missing from **Local Computer > Trusted People**. Package-in-use errors require quitting the tray app and retrying.

Use **Trusted People**, rather than adding this signing certificate to Trusted Root Certification Authorities. See [Microsoft's MSIX certificate-trust guidance](https://learn.microsoft.com/en-us/windows/msix/msix-troubleshooting-guide#certificate-not-trusted-0x800b0109). Previously trusting an old certificate does not trust this replacement. Remove an obsolete Notifications Pro certificate only after checking its exact thumbprint and whether any older packages still require it; do not delete certificates by publisher name alone.

Self-signed releases can still trigger SmartScreen or antivirus reputation checks. Verify the source, publisher, signature and matching release hashes; do not disable protection or add broad exclusions to make an unverified package install.

---

## How To Use

### Tray Icon
Right-click the tray icon to access: `Notification Access` submenu (status, Open Privacy → Notifications, Open Windows Do Not Disturb, Retry Access Check, System Settings), show/hide overlay, pause/resume (DND), always-on-top, click-through, focus mode timer, quick mute app, switch theme, switch profile, clear all, copy session archive to clipboard, settings, about, quit.

### Overlay Interaction
| Action | Effect |
|--------|--------|
| Left-click a card | Dismiss it |
| Drag a card | Drag any notification card (or the idle card) to reposition the overlay on any monitor |
| Hover | Pauses expiry timers at their remaining time; resize handles appear only during explicit Resize Overlay mode |
| Mouse wheel | Scroll through retained cards when they exceed max height |
| Ctrl + Mouse wheel | Scale notification card typography, padding, and icons up or down proportionally |
| Right-click overlay | Upgraded themed context menu (dismiss, copy, mute/configure app, Pause/Resume, Search, `Overlay Size`, `Card Size`, `Position` corners, Send Test, Click-Through, Settings) |
| Drag edges / corners | Enable Resize Overlay first, then resize width and height; vertical/corner drags select Fixed Size. Overflow stays scrollable by default, with count fitting optional. |

### Settings
The tabs are Appearance, Overlay, Behavior, Filtering, Apps, Layout, Sounds, Streaming, Accessibility, Settings Window, System, Profiles and Help. Use Alt+O for Overlay and Alt+R for Profiles.

Changes are debounced and auto-saved. Use **Send Test Notification** (Ctrl+T) to preview general styling without waiting for a real notification, and use **Settings > Filtering > Send Highlight Preview** when you want a local highlighted card for filter-specific styling checks. The header also exposes undo/redo, and **Reset to Defaults** asks for confirmation before replacing your current settings.

<details>
<summary>Settings tour</summary>

<p>Current v1.1.10.39 settings, rendered with synthetic sample data and empty profile/theme stores.</p>
<table>
<tr>
<td width="50%"><img src="docs/screenshots/v39-appearance.png" alt="Appearance: card themes, typography and presentation controls" width="100%"></td>
<td width="50%"><img src="docs/screenshots/v39-overlay.png" alt="Overlay: independent waiting-card visibility and styling, size and fullscreen backdrop" width="100%"></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/v39-behavior.png" alt="Behavior: timing, animation and window interaction" width="100%"></td>
<td width="50%"><img src="docs/screenshots/v39-exit-animation.png" alt="Independent outgoing style, direction, duration and easing" width="100%"></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/v39-filtering.png" alt="Filtering: mute, highlight and narration rules" width="100%"></td>
<td width="50%"><img src="docs/screenshots/v39-apps.png" alt="Apps: overrides using a synthetic sample app" width="100%"></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/v39-layout.png" alt="Layout: target monitor, quick position and snapping" width="100%"></td>
<td width="50%"><img src="docs/screenshots/v39-sounds.png" alt="Sounds: default and custom notification sounds" width="100%"></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/v39-streaming.png" alt="Streaming: chroma key, OBS size and presentation mode" width="100%"></td>
<td width="50%"><img src="docs/screenshots/v39-accessibility.png" alt="Accessibility: narration, Windows integration and shortcuts" width="100%"></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/v39-settings-window.png" alt="Settings Window: shell mode and theme controls" width="100%"></td>
<td width="50%"><img src="docs/screenshots/v39-system.png" alt="System: notification access and privacy options" width="100%"></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/v39-profiles.png" alt="Profiles: full settings profiles and import/export" width="100%"></td>
<td width="50%"><img src="docs/screenshots/v39-help.png" alt="Help: current usage, privacy and installation guidance" width="100%"></td>
</tr>
</table>

</details>

### Windows notification setup
Notifications Pro mirrors the notifications Windows is already surfacing. If Windows notifications are off for an app, there is nothing for the overlay to capture.

- Microsoft setup guide: [Change notification settings in Windows](https://support.microsoft.com/windows/change-notification-settings-in-windows-8942c744-6198-fe56-4639-34320cf9444e)
- In Notifications Pro, use `Settings > System > Notification Access` for `Open Windows Privacy → Notifications`, `Retry Access Check`, `Run First-Time Setup...`, `Capture Mode` (`WinRT Only` / `Auto` / `Prefer WinRT` / `Force Accessibility`), and the collapsed-by-default `Capture Details & Diagnostics` drawer (`Run Capture Diagnostic`).

### Browser-hosted apps and PWAs
If several services all show up as `Google Chrome`, `Microsoft Edge`, or another browser host, install the site as an app/PWA when the browser supports it. That gives Windows a better chance to surface a distinct app name instead of the shared browser host name.

- Chrome desktop app/PWA install: [Install or manage apps in Chrome](https://support.google.com/chrome/answer/9658361?co=GENIE.Platform%3DDesktop&hl=en)
- Microsoft Edge app/PWA install: [Install as app from Microsoft Edge](https://learn.microsoft.com/en-us/microsoft-edge/progressive-web-apps-chromium/how-to/install)
- Notifications Pro only sees the Windows app name, title, and body it receives. It does not get direct platform account IDs or browser-internal metadata.

### Spoken Notifications
In **Settings > Accessibility > Spoken Notifications**, turn on **Read Notifications Aloud** to make Notifications Pro narrate captured notifications itself.

Choose from `Body Only`, `Title Only`, `Title + Body`, `Body + Timestamp`, `Title + Timestamp`, or `Title + Body + Timestamp`. You can also choose whether narration should speak `All Allowed Notifications` or `Only Matching Narration Rules`, pick an available Windows voice, adjust rate and volume, and use **Preview Voice** or **Refresh Voices** immediately.

Per-app narration now lives in `Settings > Apps`, where each seen app has a `Read aloud` checkbox alongside its other app-specific overrides. Unchecked apps still stay visible on screen but are ignored by narration. If you need finer control, `Settings > Filtering > Narration Rules` can force `Read Aloud` or `Skip Read Aloud` for matching title/body text, optionally limited to a specific app. If you want speech only for rule hits, turn on `Only speak matching rules` in `Settings > Filtering` or switch `Narration Trigger` to `Only Matching Narration Rules` in Accessibility. Visible cards are spoken once, so new arrivals do not replay cards that already finished speaking.

Notifications Pro now lists every voice Windows exposes to it through the local app speech API and the desktop speech API. Some Narrator Natural voices may still be missing even after installation because Windows does not expose every Narrator voice to third-party app text-to-speech. Use **Refresh Voices** after installing new voices, or reopen the app if Windows still has not published the new voice list.

If you want to install more voices, Microsoft’s setup guides are:
- [Customize Narrator voices](https://support.microsoft.com/windows/chapter-7-customizing-narrator-6e30e2d0-b2f3-b907-d264-a5d30502ad73)
- [Supported Narrator languages and voices](https://support.microsoft.com/windows/appendix-a-supported-languages-and-voices-for-narrator-448ec015-eb18-4ac2-8d0d-fac74d441e3b)

This is the app's own text-to-speech feature. Audio plays through your default Windows output and can be heard by people nearby. Notifications Pro does not write spoken text to disk and does not keep overflow notification content for later playback.

### Microsoft Voice Access
In **Settings > Accessibility > Microsoft Voice Access**, choose `Off`, `Body Only`, or `Title + Body + Timestamp` to control the card-level Windows UI Automation label that Microsoft Voice Access can reference for visible notifications.

This is an accessibility integration, not a separate text-to-speech engine inside Notifications Pro. The selected text is only exposed while the card is on screen, stays in RAM only, and is never written to disk, logged, or sent over the network.

---

## Notification Access

On first run, Windows will prompt for notification access. If you denied it or it was not granted:
1. Open **Windows Settings → Privacy → Notifications** (or search for `notification access`).
2. Find the notification listener / notification access section.
3. Enable access for **Notifications Pro**.

Official Windows help:
- [Change notification settings in Windows](https://support.microsoft.com/windows/change-notification-settings-in-windows-8942c744-6198-fe56-4639-34320cf9444e)

The tray menu's **Notification Access** submenu also has **Open Privacy → Notifications...**, **Open Windows Do Not Disturb...**, and **Retry Access Check** for troubleshooting.

The same recovery controls appear in **Settings > System > Notification Access**, alongside the 3-state status badge, `Capture Mode` (`WinRT Only` / `Auto` / `Prefer WinRT` / `Force Accessibility`), **Run First-Time Setup...**, and a collapsed-by-default `Capture Details & Diagnostics` drawer (`Run Capture Diagnostic`).

If capture shows **Stopped (WinRT Only)**, that is intentional because `WinRT Only` refuses to fall back to Accessibility when Windows Notification Access is off or unavailable — enable Notifications Pro in Windows **Privacy & security → Notifications** and click **Retry Access Check**, or switch `Capture Mode` to `Auto`. If live notifications stall while preview/test notifications still work, switch `Capture Mode` to `Force Accessibility`.

---

## Troubleshooting

| Symptom | Fix |
|---------|-----|
| MSIX won't install or Windows says the package is untrusted | Download the matching **`.msix`** and **`.cer`** from the same release, verify the new certificate thumbprint, and install the **`.cer`** into **Local Computer > Trusted People**. See [installation and upgrade steps](#installation-msix). |
| No notifications captured | First check **Settings > System > Notification Access** to confirm First-Time Setup is complete, capture is not `Stopped (WinRT Only)`, and the tray menu is not showing `Resume Notifications`. Then use tray **Notification Access → Retry Access Check**. If `WinRT Only` is active, grant Windows Notification Access in **Open Windows Privacy → Notifications** or switch `Capture Mode` to `Auto` / `Force Accessibility`. |
| Can't drag the overlay | Click-through is on. Turn off the tray **Click-Through** item or disable **Settings > Behavior > Click-Through Mode**. |
| Windows toasts stop appearing | If you want both native Windows toasts and the overlay, turn off **Settings > System > Suppress Toast Popups**. When enabled, Notifications Pro intentionally removes captured native toasts while it is running. |
| Several Windows sound choices sound identical or very similar | Notifications Pro lists the distinct WAV files Windows currently exposes for its default sound events, but Windows can still map multiple event names to the same or very similar audio. Use **Settings > Sounds > Test** to preview the current choice, or **Browse Custom Sound...** if you want a clearly distinct alert. |
| The app is running in the tray but I can't see the overlay | Use the tray **Show Overlay** item first. If the overlay appears off-screen, open **Settings > Layout** and use **Quick Position** presets to move it back. |
| Notifications are not read aloud | Turn on **Settings > Accessibility > Read Notifications Aloud**, then use **Preview Voice**. If Preview Voice is silent, check your Windows output device and selected voice. If Preview Voice works but live notifications stay silent, ensure notifications are not paused, confirm the app is still checked in **Settings > Apps > Read aloud**, and verify that **Settings > Filtering > Only speak matching rules** or `Narration Trigger = Only Matching Narration Rules` is not enabled unless you already have a matching `Read Aloud` rule. |
| A highlight, mute, or narration rule is affecting the wrong app | Open **Settings > Filtering** and add or tighten the optional **App Filter** so the rule only matches the intended source such as `X`, `Outlook`, `Slack`, `Codex`, or `Antigravity`. |
| Everything shows up as `Google Chrome` or `Microsoft Edge` | Install the site as a browser app/PWA so Windows can surface a more specific app identity when the browser supports it. If it still comes through as the browser host, keep the browser app name as the **App Filter** and narrow the match with title/body rule text. |
| Voice Access only sees "Notification" | Change **Settings > Accessibility > Voice Access Card Labels** from `Off` to `Body Only` or `Title + Body + Timestamp`. `Off` intentionally keeps the generic card label. |

---

## Project Docs

- [`docs/STATUS.md`](docs/STATUS.md) — current capabilities and manual test checklist
- [`docs/PLAN.md`](docs/PLAN.md) — milestones and roadmap
- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — component overview

---

## Disclaimer of Liability

**Notifications Pro is strictly provided "AS IS", without warranty of any kind.**  
While extensively tested, this software hooks into Windows UI Automation and notification systems. The authors and contributors cannot be held liable for any claim, damages, data loss, or other liability, whether in an action of contract, tort or otherwise, arising from, out of, or in connection with the software or the use or other dealings in the software. Please refer to the `LICENSE` file for the full legal text.

---

<details>
<summary><strong>Release Notes</strong></summary>

### Release v1.1.10.43

Released 14 December 2026. This is the first public release since **v1.1.10.39** and consolidates all privacy, notification-access, First-Time Setup, UI standardization, and alignment upgrades on **.NET 10 LTS** (bundled .NET / Windows Desktop 10.0.15; all 376 automated tests passing). Uses the same signing certificate (`0C1D9A627D094CFFC18AE41FFF5FBAAC288CBEDF`) as v1.1.10.39 — existing v1.1.10.39 installs upgrade in place cleanly without re-trusting a certificate.

**Notification Access, Strict Privacy Capture & First-Time Setup**
- **MSIX `userNotificationListener` capability:** declared `<uap3:Capability Name="userNotificationListener" />` alongside `runFullTrust` in `Package.appxmanifest` so packaged MSIX installs register cleanly in **Windows Settings → Privacy & security → Notifications**.
- **`WinRT Only` capture mode:** added `WinRT Only` under `Settings → System → Capture Mode`. When Windows Notification Access is denied, revoked mid-session, or unavailable, capture stops completely (`Stopped` state) with zero Accessibility fallback hooks.
- **3-step First-Time Setup Experience (`WelcomeSetupWindow`):** styled onboarding wizard that matches your `Popup` or `Window` display mode (rounded corners and clipping in Popup mode; native DWM dark/light title bar and Windows 11 corner rounding in Window mode). Fresh installs defer capture until you explicitly choose a capture route (`WinRT Only` pre-selected) and click **Finish & Apply**, then display a clear local First-Run Overlay Confirmation Card. Re-runnable anytime via `Settings → System → Run First-Time Setup...`, `Settings → Help`, tray **Notification Access**, or `--first-run-setup` without losing existing themes, layout, rules, or profiles. Existing upgrading users keep their saved capture mode and see a one-time dismissible upgrade privacy notice in Settings.
- **Safe app exclusions & pre-muting:** added **Mute an app by name** (`Settings → Filtering → Per-App Muting`) to exclude sensitive apps before their first notification arrives, added exact/wildcard 2-part Accessibility app attribution and safe title-prefix fallback, enabled **Block Unknown-App Notifications** by default whenever app exclusions are active (with plain-English explanations in Setup and Help), and guarded native toast suppression so excluded/muted apps' native Windows toasts are never removed even when `Suppress Toast Popups` is on.
- **Promoted Capture Mode & off-by-default diagnostics:** moved `Capture Mode` (`WinRT Only`, `Auto`, `Prefer WinRT`, `Force Accessibility`) into the visible `Settings → System → Notification Access` card with a theme-aware 3-state status badge (`WinRT` green, `Accessibility` amber, `Stopped` red) and live plain-English explainer; `Capture Details & Diagnostics` stays collapsed/off by default and `Run Capture Diagnostic` only runs when explicitly clicked.

**Full-App UI Standardization & Theme-Aware System Tray**
- **Unified design system (`Theme.xaml`, `SettingsThemeService`, `WindowChromeHelper`):** standardized a 4-tier button hierarchy (`38px` dialog/footer, `36px` inline/card with `r=6` row parity, `32px` presets, `28px` compact/disclosure, `30×30` icons) with zero-shift keyboard focus rings and explicit disabled states; added WCAG AA theme-aware semantic status brushes (`SuccessBrush`, `WarningBrush`, `ErrorBrush`) across Dark, Light, High Contrast, and Custom palettes; unified DWM dark/light title bars and rounded clipping across Settings, Setup, and Overlay cards.
- **Theme-aware system tray menu (`ThemedTrayMenuRenderer`):** replaced the hardcoded dark tray menu with a dynamic renderer matching Dark, Light, High Contrast, System, and Custom themes, with muted disabled items, native `ShortcutKeyDisplayString` hotkey columns, `&` escaping, dynamic `Clear All Notifications` enablement, and active checkmarks for matching Themes and Profiles.
- **Settings shell & all 13 tabs:** unified all 13 sidebar icons to `16×16` (`24×24` viewBox), added a crisp `1px` header divider, upgraded `ColorSwatch` to `36×36` flush with `36px` inputs and `Pick` buttons, added a matching `78px` typed numeric input + `"px"` readout on `Overlay Max Height`, improved `CardSecondaryButton` contrast inside elevated cards, added empty states across Filtering/Apps/Streaming/Profiles, bound dependent controls' `IsEnabled` states cleanly, fixed `620px` compact-width clipping across every tab, standardized US English copy, and overhauled the **Help** tab (WinRT vs Accessibility guide, exclusion safety, 4 new troubleshooting rows, corrected tab paths, fixed-column lists, and uniform `0.36* / 0.64*` tables).

**Alignment, Spacing & Overlay Fixes**
- **Control template geometry (`Theme.xaml`):** fixed `SettingsTextBox` double-padding (eliminating the `12px` placeholder-to-caret jump, `15px` TextBox-vs-ComboBox misalignment, and narrow `78px` numeric clipping so inputs and ComboBoxes align cleanly at `X = 12px`); upgraded `SettingsCheckBox` to a wrapping 2-column grid with a centered checkmark; changed `SettingsComboBox` to `MinHeight="36"` with exact `12px` dropdown text alignment and unclipped drop shadow; balanced `SettingsTabControl` content padding and context submenu offsets.
- **Settings & Setup rhythm:** applied consistent section-start and toggle-dependent label spacing (`FirstSettingLabel`), converted both `HH:mm` time grids to wrap-safe 2-row grids, standardized `8px` horizontal/vertical `WrapPanel` spacing and empty-list collapse behavior, and removed mid-air `ScrollViewer` clipping and step-switch horizontal jumps in `WelcomeSetupWindow`.
- **Overlay cards, groups, search & HUD (`OverlayWindow`):** added a placeholder prompt and centered vector close button (`Esc` clears/closes) to the overlay search bar, asymmetric per-corner rounded card clipping (`UpdateCardRoundedClip`), non-shifting `HighlightFrameBorder` overlays, null-icon column collapsing, `NotificationStackedFieldMarginConverter` (eliminating doubled gaps and trailing margins when stacked fields are hidden), baseline-aligned banner timestamp `<Run>`s, symmetric `Framed Group` padding (`NegativeCardGapMargin`) with `AppNameFontSize`-scaled counts, `TextAlignment`-aligned `OverflowBadge`, zero-trailing `IdleCardMargin` with empty Resize Mode clearance, a unified bottom-anchored `OverlayHudPill` + `ResizeModeBar` stack, accurate `GetVerticalOuterMargin` during live resize drags, visibility-filtered `HitTestVisibleVisual` hit-testing (eliminating ghost hits on collapsed resize thumbs), and pre-`Loaded` width protection.
- **Verification & security:** all 376 xUnit tests pass on .NET 10 LTS; tracked files and full git history passed `gitleaks v8.30.1` (0 leaks), `sanitise-for-publish`, `scripts/check-repo-sync.ps1 -CheckReleaseNotes`, and explicit-source `nuget.org` vulnerability audits (0 advisories; zero third-party runtime dependencies). See [SECURITY.md](SECURITY.md#release-security-review--14-december-2026).

### Release v1.1.10.39

Released 6 December 2026. This is the first public release since **v1.1.10.37** and includes **all Milestone 20 / skipped v1.1.10.38 changes** alongside **v1.1.10.39** on **.NET 10 LTS** (bundled .NET / Windows Desktop 10.0.15; all 342 automated tests passing).

**Certificate Replacement — Action Required**
- **Upgrading from v1.1.10.37 or earlier:** trust the new matching public `NotificationsPro.cer` in **Local Computer > Trusted People** before installing/updating. Expected thumbprint: `0C1D9A627D094CFFC18AE41FFF5FBAAC288CBEDF` (private key is non-exportable and never distributed). See [Install / Update Instructions](#installation-msix) for verification, trust, and recovery steps.

**New Features & Overlay Controls (v1.1.10.37 → v1.1.10.39)**
- **New Overlay tab & empty-state controls:** dedicated **Overlay** tab (`Alt+O`; **Profiles** moves to `Alt+R`) to show/hide the waiting card and hints, with independent background/text/border colours, opacity, font size, padding, corner radius, border width, and live idle preview. Size/fit/resize and fullscreen backdrop move to **Overlay**; content/display, stacked/banner controls, and per-app tint move to **Appearance**; window interaction moves to **Behavior**; theme sections are renamed **Card Themes** and **Custom Card Themes**.
- **Fixed Size overlay zone & explicit Resize Mode:** all resize borders, dashed outlines, and perimeter grips stay completely hidden during normal active and idle use so empty interior space passes clicks cleanly through to apps underneath. Right-click the overlay or tray icon and choose **Resize Overlay** (or `Settings → Overlay → Resize Overlay Now`) to reveal 8-way resize handles, positioning guidance, and a floating `W × H px · ~N cards` + **Done** bar (`Esc` or `Done` exits). Vertical/corner drags lock into `Fixed Size` with no snap-back.
- **Scrollable-by-default overflow & opt-in measured Auto-Fit:** overflowing stacks stay retained and scrollable out of the box (with custom scrollbar PageUp/PageDown repeat buttons, thumb-drag/hover protection, and screen-aware `AutoFitMonitorHeight` + `380px` default width). Switch `When Full` in `Overlay Size` or `Settings → Overlay` to opt-in **Auto-Adjust Count to Fit Height** (`Replace Oldest` or `Count Overflow`), measuring real rendered card heights via `OverlayFitCalculator` with no false scrollbar flashes.
- **Direct mouse resizing & `Ctrl + Mouse Wheel` card scaling:** drag overlay edges/corners in Resize Mode and use `Ctrl + Mouse Wheel` to proportionally scale notification cards with a live HUD readout and live Settings slider sync.
- **Unified one-line banner styling & typography:** app-name, title, and body typography now works consistently in both stacked and banner modes. Added **Banner Text Gap** spacing between visible fields; wrapped banners respect the largest enabled font, use available width before truncating, share card padding/gaps/borders/accents, and render accurately in the Settings preview.
- **Independent entry & exit animations:** `Behavior → Animations` adds **Customize Exit Animation** with separate outgoing style, direction, duration, and easing (defaulting to **Match Entry**).
- **Upgraded WCAG themed overlay menus:** right-click overlay menu adds `Pause/Resume`, `Resize Overlay`, `Overlay Size`, `Card Size`, `Position` corners, `Send Test Notification`, `Click-Through Mode`, and `Open Settings...`, with full dark/light/high-contrast themed `ContextMenu`, `MenuItem`, submenu popups, and `Separator` templates.
- **Single-instance CLI forwarding:** running Notifications Pro with `--pause`, `--resume`, `--theme`, `--send-test`, `--hide`, `--show`, or `--show-settings` forwards the command to the active instance over a current-user-only named pipe instead of spawning a duplicate tray process.
- **Smarter highlight & filter rules:** added opt-in **Break through Pause & Quiet Hours** (`BreakThroughDnd`) on highlight rules, allowed multiple highlight/mute/narration rules to share a keyword across distinct app filters or scopes, and upgraded `App Filter` to word-bounded tokens and `*` wildcards (so `X` no longer falsely matches `Codex`, `Firefox`, `Xbox`, or `Excel`).
- **Cleaner Notification Access UI:** `Settings → System` now shows a status card with plain-English guidance, collapsible **Capture Details & Diagnostics**, and a 1-click **Open Windows Do Not Disturb Settings** button alongside a tidied tray submenu.
- **Settings UI polish:** slimmer 176px sidebar, real `Alt+key` tab mnemonics, themed dark/light/HC CheckBoxes, animated ToggleSwitches, Light/Dark DWM title bars, TextBox placeholders, WCAG auto-contrast header chips, collapsible rule cards, live `AccentThickness` preview, delete confirmations for custom themes/profiles, friendly `OpenDyslexic (Bundled)` label, incremental Apps/Muted refresh, and a Buy Me a Coffee support card in the Help tab.

**Bug Fixes & Reliability**
- **Live notification body-text capture:** WinRT capture now falls back across all `Visual.Bindings` (splitting single multi-line payloads into Title + Body while preserving line breaks); Accessibility capture prevents false splitting of internal Windows 11 toast groups (fixing dropped body text and partial Replace Mode overwrites) and adds `ValuePattern`/`TextPattern`/`Document`/`Edit` fallbacks.
- **Faster Windows toast suppression:** WinRT suppresses toasts synchronously on arrival with thread-safe `_seenIds` locking and fast `150 ms` fallback polling; Accessibility speeds up post-read dismissal (`120 ms` + `WindowPattern.Close` fallback) and narrows WinEvent hooks to `EVENT_OBJECT_SHOW` / `EVENT_OBJECT_NAMECHANGE` + `ShellHost`.
- **Animation & Reduce Motion fixes:** removed the hardcoded 300 ms right-slide expiry effect, synchronized queue removal to exit duration, prevented delayed highlight motion from overriding expiry, separated smooth `CubicEase` opacity fade from `Bounce` / `Elastic` motion (eliminating flicker), fixed initial directional/`Pop` transform flashes, and added an inline **Allow Overlay Motion** notice when Windows Animation Effects are disabled.
- **HiDPI & multi-monitor fixes:** added `DpiCoordinateHelper` for accurate physical-pixel vs WPF-DIP scaling across hover bounds, fullscreen backdrop, mixed-DPI seams, negative-coordinate monitors, Fixed Size monitor moves, Settings popup placement, and `WM_MOVING` edge snapping.
- **Hotkey & deadlock fix:** `HotkeyManager` now uses a dedicated hidden message-only window (`HWND_MESSAGE`) with change-gated re-registration so saving settings no longer breaks `OverlayWindow`'s WndProc or causes drag/click-through deadlocks.
- **Additional fixes:** preserved remaining expiry time on Hover-to-Pause; fixed `HighlightBorderMode = Accent Side Only` and live Highlight Preview; fixed Presentation Mode friendly aliases (`PowerPoint`, `Microsoft Teams`, `Google Meet`), handle leaks, multi-monitor fullscreen, and manual-pause preservation; fixed Undo stack order past 50 edits, `GroupByApp` startup init, and `DayThemeName` default (`"Light"`); hardened OBS Fixed Window mode, Search-safe auto-fit, external tray/overlay toggle sync, debounced save flush on close/quit, closed overlay recovery, orphaned Focus Mode timer cleanup, safe clipboard retries, and dedicated-STA SAPI speech cleanup.

**Security, Runtime & Packaging**
- **Runtime migration (.NET 10 LTS):** migrated from unsupported .NET 8 to .NET 10 LTS, bundling .NET / Windows Desktop 10.0.15 in the self-contained x64 MSIX (`global.json` selects SDK 10.0.404). Updated test tooling (`Microsoft.NET.Test.Sdk` 18.12.0, `coverlet.collector` 10.1.1, `xunit.runner.visualstudio` 4.0.2; `xunit` 2.9.3). Zero third-party runtime NuGet dependencies; older system runtimes need no removal.
- **Hardening & hygiene:** enforced pre-disk managed-directory confinement in `IconService` and `SoundService`, atomic temp-file `settings.json` saves, finite numeric clamping, Windows reserved-filename guards, current-user-only CLI pipe ACLs, Release `.pdb` debug-symbol exclusion, bundled GPL/third-party/OpenDyslexic licenses, and synthetic settings screenshots. Tracked files and reachable Git history passed credential/hygiene scans and explicit `nuget.org` advisory checks — see [SECURITY.md](SECURITY.md#release-security-review--6-december-2026).

### Release v1.1.10.37
- Fixed overlay mouse-wheel scrolling so overflowing notification stacks can now be scrolled while the pointer is over the cards themselves instead of only via scrollbar dragging.
- Added focused wheel-scrolling regression coverage and reran the project-level build/test verification pass.

### Release v1.1.10.36
- Fixed the Settings window so ordinary live setting changes no longer shove popup mode back to the centre of the primary monitor.
- Restored remembered Settings-window placement across popup/window reopen and rebuild flows, and kept popup resizes on the current display instead of re-centering them.
- Added focused placement regression coverage and reran the project-level build/test verification pass.

### Release v1.1.10.35
- Hardened user-facing error handling so unexpected crash prompts, narration preview failures, notification-access recovery failures, and background-image copy failures no longer show raw exception text.
- Clarified the public privacy and security docs that `RAM-only by default` reduces notification-content persistence, but does not claim hardened protection against sufficiently privileged local process inspection.
- Added regression coverage for the safe exception-dialog formatting helper and reran the project-level build/test verification pass.

### Release v1.1.10.34
- Hardened local background image handling so custom card/fullscreen artwork now uses stricter managed-path validation and a bounded transformed-image cache during long styling sessions.
- Made Session Archive copy actions more explicit in the tray and settings flows, and tightened the public privacy/security wording around clipboard behavior plus what app-level metadata can still be saved in settings or profiles.
- Added 1 MB guardrails to normal startup settings and custom-theme JSON loads, with expanded regression coverage for the new hardening paths.

### Release v1.1.10.33
- Fixed `Settings Window` slider and live-binding refresh issues in popup mode by correcting the Settings Window theme property notifications. Opacity, surface, element, and corner-radius values now update their on-screen readouts reliably while you drag.
- Tightened the public README for first-time users with a clearer quick-start/install path, safer MSIX trust wording, explicit app-local OpenDyslexic disclosure, and more direct privacy wording around Session Archive behavior.
- Reset the in-README release notes to a fresh baseline so this section reflects the current app cleanly instead of carrying a long stale history.

</details>

> Still in active development. I use it every day. More updates coming.
