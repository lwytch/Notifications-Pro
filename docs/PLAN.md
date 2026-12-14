# Plan

## Active Handoff

- **Current Version:** `1.1.10.39` (publicly released); local review build `v1.1.10.42` + unreleased **UI Standardization Pass** & **Alignment & Spacing Audit Pass** in local git history awaiting maintainer manual testing before cutting the next public release.
- **Active Focus:** Completed the 6-phase **Alignment & Spacing Pass** across `Theme.xaml`, `SettingsWindow` (shell + all 13 tabs), `WelcomeSetupWindow`, and `OverlayWindow` (fixing `SettingsTextBox` double-padding/12px placeholder jump & narrow numeric clipping so inputs/ComboBoxes align to `X=12px`, `SettingsCheckBox` multi-line wrapping & centered checkmark, `36×36` flush `ColorSwatch`, `r=6` inline 36px button parity, `PresetActionButton`, `SettingsComboBox` `MinHeight="36"` & unclipped dropdown shadow, `SettingsTabControl` symmetric padding, `FirstSettingLabel`/`SettingDesc`/`RuleFieldLabel` rhythm tokens, `OverlayMaxHeight` typed `78px` numeric input, empty-list `HasItems` collapse guards, Help tab fixed-column lists/tables, `WelcomeSetupWindow` unclipped scrolling & radio/toggle alignment, `OverlayWindow` asymmetric concentric card clipping, zero-shift highlight overlay border, null-icon collapse, `NotificationStackedFieldMarginConverter`, baseline banner timestamps, `NegativeCardGapMargin` group padding, `HitTestVisibleVisual` card/overflow hit-testing, and unified bottom-anchored `OverlayHudPill` + `ResizeModeBar`), plus 6 new layout/alignment regression tests in `UiStandardizationTests.cs`. All **376** xUnit tests pass and `scripts/check-repo-sync.ps1` passes with 0 warnings/errors.
- **Local Tooling:** .NET 10 SDK 10.0.404 is installed per-user under `%LOCALAPPDATA%\Microsoft\dotnet`; prepend that folder to the process PATH for verification/packaging. Older system runtimes and SDKs are retained.
- **Verification Gate:** `dotnet build src/NotificationsPro/NotificationsPro.csproj`, `dotnet test tests/NotificationsPro.Tests/NotificationsPro.Tests.csproj`, `powershell -ExecutionPolicy Bypass -File scripts\check-repo-sync.ps1`
- **Release Gate:** Do not `git push` or cut a new MSIX build until Liam reviews the UI standardization & alignment passes and requests an install or public release.

## Milestones

### Milestone 1: Core App — Tray + Overlay + Settings + Preview
**Status: Complete**

- [x] Solution structure (.NET 8 WPF)
- [x] AppSettings model with defaults
- [x] SettingsManager (load/save %AppData%\NotificationsPro\settings.json)
- [x] QueueManager (configurable visible limit, overflow count, dedup, expiry)
- [x] System tray app with dark-themed context menu
- [x] Overlay window (transparent, always-on-top configurable, slide-in animations)
- [x] Settings window (tabbed: Appearance / Behavior / Position)
- [x] Preview/test notification button
- [x] Premium dark theme (custom button, toggle, slider, combobox, tab, scrollbar, tooltip styles)
- [x] Unit tests (QueueManager, SettingsManager, SnapHelper)
- [x] Overlay drag fix: PreviewMouseLeftButtonDown bypasses ScrollViewer
- [x] Performance fix: removed DropShadowEffect from notification cards

### Milestone 2: Real Notification Capture
**Status: Complete**

- [x] Implement UserNotificationListener API
- [x] Request notification access permission (auto-prompts on first run)
- [x] Wire live notifications into QueueManager
- [x] Privacy validation: only notification IDs (system uint) tracked, no content stored
- [x] Document API limitations
- [x] Seed existing notifications on startup (mark as seen, don't display)
- [x] Trim seen IDs set to prevent unbounded growth (cap at 5000)
- [x] Status indicator in tray menu showing listener state
- [x] Polling fallback (every 2s) with overlap guard
- [x] Diagnostic status messages (captured count, system count, poll number)
- [x] "Grant Notification Access" always visible in tray menu
- [x] "Retry Access Check" works even when access already granted
- [x] Accessibility fallback hardened for Win11 (broader events + shell host detection + live diagnostics)
- [x] Capture-mode override and recovery: System tab now offers Auto / Prefer WinRT / Force Accessibility, and WinRT seed/poll failures automatically switch to accessibility capture

### Milestone 3: Customization Polish
**Status: Complete**

Per-field typography:
- [x] Per-field font size — independent sliders for App Name, Title, and Body
- [x] Per-field font weight — independent dropdowns for App Name, Title, and Body

Card shape & layout:
- [x] Border toggle + color picker + thickness slider (wired to UI)
- [x] Accent stripe thickness slider (configurable, was hardcoded 3px)
- [x] Accent stripe toggle (ability to disable independently)
- [x] Card gap / spacing between cards (configurable, was hardcoded 8px)
- [x] Outer content margin around card area (configurable, was hardcoded 4px)

Overflow badge consistency:
- [x] Overflow badge inherits card colors (background, text, font, corner radius)

Deduplication controls:
- [x] Deduplication on/off toggle
- [x] Deduplication window duration slider

Animation refinement:
- [x] Slide-in direction (left / right / top / bottom — configurable via Settings > Behavior > Animations)
- [x] Standard entrance animation expansion: replace the legacy fade-only entrance model with a richer set of standard notification animation styles, keep explicit direction control for directional motion, preserve reduced-motion behavior, and ensure the Behavior UI explains which styles respect direction versus pure fade/scale effects.

Settings UI reorganization (Behavior tab has 6 concerns in one panel):
- [x] Background-image and spacing polish: Restore the single-column settings rhythm on Appearance and other affected tabs, move explanatory copy into tooltips where possible, add explicit image fit behavior options, and verify the rollback README/help text still matches the shipped single-panel UI.
- [x] App-specific background assets: Allow specific apps to override the default card background image treatment without reintroducing multi-panel complexity, and add fullscreen-backdrop image support with fit/opacity controls that stay privacy-safe and export/import correctly.
- [x] Settings ownership cleanup: Add an Apps tab for per-app presentation overrides, and move Quiet Hours plus Burst Limiting out of Filtering into a behavior/scheduling home that matches what they actually do.
- [x] Overlay scrollbar theming and interaction repair: fix the overlay hit-test split so the scrollbar and search box receive normal client input without losing drag-anywhere behavior elsewhere, add themed track/thumb color plus padding/radius controls in Appearance, and keep theme/export/import coverage aligned with those new style settings.
- [x] Scrollbar default/visibility cleanup: keep the styled overlay scrollbar honest about real overflow, default it on for fresh installs, fix the live binding so the toggle actually updates the overlay, and make the enabled state render the themed scrollbar consistently instead of waiting for WPF `Auto` visibility.

Previously completed (Milestone 3):
- [x] Click-through toggle (Win32 WS_EX_TRANSPARENT)
- [x] Tray quick toggle for click-through recovery (avoid drag lockout)
- [x] Notification content controls (show/hide app name, title, body)
- [x] Configurable retained notifications (1-1000)
- [x] Overlay auto-size polish (removes ghost backdrop panel and stray scrollbar)
- [x] One-line banner mode (compact per-notification display)
- [x] Optional wrapped text in one-line mode (prevents truncation on smaller monitors)
- [x] One-line wrapped banner max-lines control (balance readability vs density)
- [x] Optional auto full-width behavior in one-line mode
- [x] One-line mode now honors app/title/body text color choices in both compact and wrapped banners
- [x] Returning from one-line mode now restores stacked line-limiting defaults for denser card flow
- [x] Stacked order control (newest-on-top vs newest-on-bottom)
- [x] App-name color customization (separate from title/body colors)
- [x] Built-in color picker buttons in Settings UI
- [x] Manual edge resize support (left/right drag handles)
- [x] Animation style controls (fade-only + extended speed range)
- [x] Tray icon preview shown in Settings header
- [x] Per-field line count controls (app/title/body)
- [x] Full-wrap stacked mode option (disable truncation / line clamps)
- [x] Long-content overflow affordance (scroll when stacked cards exceed max overlay height)
- [x] Preserve live manual width when changing unrelated settings
- [x] Tray quick toggle for Always on Top
- [x] Edge snapping on all monitors
- [x] Position presets in Settings (top/side placement shortcuts)
- [x] Max overlay height now supports high-resolution ranges up to 8K-class displays
- [x] Overlay-height presets added (1080p / 2K / 4K / 8K)
- [x] Max overlay width now supports high-resolution ranges up to 8K-class displays
- [x] Overlay-width presets added (1080p / 2K / 4K / 8K)
- [x] Guard card animations against frozen template transforms to prevent startup crashes

### Milestone 4: Card Interaction
**Status: Complete**

Core interaction:
- [x] Click to dismiss — click a card to immediately remove it (via WM_NCLBUTTONUP with drag detection)
- [x] Hover to pause expiry timer — mouse over the overlay pauses all countdowns, resume on mouse leave (via WM_NCMOUSEMOVE + poll timer)
- [x] Dismiss all — "Clear All" in right-click context menu and tray menu item
- [x] Copy notification text — right-click context menu "Copy Text" copies card content to clipboard

Right-click context menu on cards:
- [x] Dismiss this notification
- [x] Mute this app (quick per-app suppress, ties into Milestone 5 filtering)
- [x] Copy text to clipboard

Timestamps:
- [x] Optional timestamps on cards with selectable format (Relative / Time / DateTime)
- [x] Timestamp display controls in settings (show/hide + style + size + weight + color)

### Milestone 5: Filtering & Smart Control
**Status: Complete**

Per-app filtering:
- [x] Maintain a list of seen app names (names only, no content — privacy safe)
- [x] Per-app mute/unmute in settings Filtering tab (toggle buttons populated from seen apps)
- [x] Quick "Mute this app" from card context menu
- [x] Quick-mute from tray menu (recent apps list with mute toggles)

Keyword rules:
- [x] Keyword highlighting — highlight notifications containing specific words with a configurable accent color
- [x] Keyword muting — suppress notifications containing specific words

Scheduling & focus:
- [x] Quiet hours / Do Not Disturb schedule — auto-pause between configured hours (e.g. 22:00–08:00), handles midnight wrapping
- [x] Focus mode — timed pause from tray menu (15/30/60 min) with auto-resume and live countdown display
- [x] Burst-rate limiting — auto-suppress when N+ notifications arrive within M seconds (protects against notification storms)

Settings UI:
- [x] New Filtering tab in Settings window (per-app mute, keyword highlight/mute, quiet hours, burst limit)

### Milestone 6: Themes & Profiles
**Status: Complete**

Built-in theme presets:
- [x] Ship 6 presets: "Windows Dark" (default), "Dark Purple", "Light", "Frosted Glass", "High Contrast", "Minimal"
- [x] One-click apply sets all colors, opacity, corner radius, and accent at once

Custom themes:
- [x] Save current settings as a named custom theme (stored in %AppData%\NotificationsPro\themes\)
- [x] Load / switch between saved themes
- [x] Delete custom themes

Import / export:
- [x] Export settings as shareable JSON file
- [x] Import settings from JSON file

Tray integration:
- [x] Theme quick-switch submenu in tray menu (built-in + custom themes)

### Milestone 7: Accessibility & Inclusivity
**Status: Complete**

Professional accessibility support beyond basic customization.

System integration:
- [x] Respect Windows "Reduce motion" setting (`SystemParameters.ClientAreaAnimation`) — force fade-only transitions when system motion is reduced
- [x] Toggle: "Respect Windows Reduce Motion" (on by default, allow override)
- [x] Detect Windows High Contrast mode (`SystemParameters.HighContrast`) — auto-apply High Contrast theme preset
- [x] Respect Windows text scaling — optional "Scale with Windows text size" toggle
- [x] AutomationProperties on overlay window for screen reader hint (LiveSetting=Assertive)

Color accessibility:
- [x] ContrastHelper utility for WCAG 2.1 contrast ratio calculation
- [x] WcagContrastTextConverter and WcagContrastColorConverter for XAML binding
- [x] Color-Blind Safe built-in theme (Wong palette — 7th theme)

Notification timing:
- [x] Auto-duration by content length — configurable extra seconds per line of body text
- [x] Persistent notification option — notifications stay visible until manually dismissed
- [x] Extended max duration range (30s → 120s)

Keyboard & motor accessibility:
- [x] Focus indicators visible on PrimaryButton, SecondaryButton, ToggleSwitch, Slider, ComboBox
- [x] Minimum click target sizes on toggle switches (44dp MinWidth/MinHeight)
- [x] Global hotkeys for overlay control (toggle visibility, dismiss all, toggle DND)
- [x] Hotkey configuration UI in Accessibility tab
- [x] Spoken notification combinations expanded: Title Only, Title + Body, Body + Timestamp, Title + Timestamp, and Title + Body + Timestamp
- [x] Per-app spoken notification controls and voice setup help: choose which seen apps are narrated, surface Windows voice-install guidance, and disclose the built-in voice requirements clearly
- [x] Spoken notification replay guard: visible cards are spoken once, new arrivals no longer replay cards that already finished speaking, and unfinished visible cards can still resume after pause/unmute
- [x] Spoken app selector clarity: switched from Speak/Skip buttons to explicit Read Aloud checkboxes
- [x] Spoken voice availability and trigger clarity: enumerate every voice Windows exposes to Notifications Pro across app and desktop speech APIs, add an explicit narration trigger mode for `All allowed notifications` vs `Only matching narration rules`, and update help/readme wording so Narrator-only voices are disclosed honestly.

Cognitive accessibility:
- [x] Information density presets ("Compact" / "Comfortable" / "Spacious") — one-click bundles
- [x] New Accessibility tab in Settings window

### Milestone 8: UX Polish & Settings Enhancements
**Status: Complete**

Professional-grade polish that distinguishes "functional" from "premium".

Live preview:
- [x] Inline mini-preview card inside settings window — always-visible sample card that updates in real-time as sliders/pickers change (no need to send test notification or find the overlay)
- [x] Preview shows all three fields (app name, title, body) with current style applied

Empty & first-run states:
- [x] Empty overlay ghost card — when no notifications visible, show a low-opacity "Waiting for notifications..." placeholder so new users know the overlay is there
- [x] First-run tray balloon — `NotifyIcon.ShowBalloonTip()` on first launch with tray/settings quick-start guidance
- [x] First-run tip bar in settings — dismissable info bar with updated navigation/theme/shortcut guidance
- [x] Track `HasShownWelcome` in AppSettings (UI state, not notification content)

Settings window polish:
- [x] Confirm before "Reset to Defaults" — MessageBox confirmation to prevent accidental resets
- [x] "Saved" micro-feedback — brief "Saved" label appears next to "Changes are saved automatically" on each save (1.5s auto-hide)
- [x] Remember settings window position between opens (save to AppSettings)
- [x] Ctrl+T keyboard shortcut to send test notification from settings
- [x] About dialog runtime details: tray About now shows the full 4-part version, package identity, listener status, install path, and runtime version
- [x] Settings persistence audit: text alignment now round-trips through settings save/load, and export/import tests cover the new narration and capture-mode fields

Tray icon enhancements:
- [x] Checkmarks on tray menu toggle items (Pause, Always on Top, Click-Through)
- [x] Tray icon state variants — dimmed/monochrome when paused
- [x] Notification count badge on tray icon (active card count, red badge in bottom-right)
- [x] "Clear All Notifications" in tray menu (already existed from M4)

### Milestone 9: System Integration & Multi-Monitor
**Status: Complete**

- [x] Start with Windows toggle (registry `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`)
- [x] Global hotkeys via `RegisterHotKey` Win32 API (completed in M7)
- [x] Hotkey configuration UI in settings (completed in M7)
- [x] Multi-monitor picker in Position tab (ComboBox populated with `Screen.AllScreens` names + resolution)
- [x] Move overlay to selected monitor with one click
- [x] Per-monitor DPI awareness (.NET 8 WPF provides per-monitor V2 DPI awareness by default)
- [x] Monitor-aware position presets (quick position buttons now target the selected monitor)

### Milestone 10: Streaming & Presentation
**Status: Complete**

Features for streamers, presenters, and content creators.

- [x] Chroma key background option — solid green/blue/magenta background for OBS chroma key capture
- [x] OBS-friendly fixed window mode — non-transparent, fixed-size window that captures cleanly in OBS window capture
- [x] Presentation mode — auto-enable DND when a specific app is fullscreen (PowerPoint, Zoom, etc.)
- [x] Per-app color tinting — optional subtle background tint derived from app name hash (e.g., Teams = blue, Slack = purple)

### Milestone 9.5: Enhanced Settings, Sounds, Icons & Theming
**Status: Complete**

Quick wins, dynamic theming, sounds, icons, and settings UX enhancements.

- [x] Width text input box (Position tab) for precise pixel overlay width entry
- [x] Accessibility master toggle + section descriptions in Accessibility tab
- [x] Fullscreen overlay mode with configurable opacity
- [x] Settings window dynamic theming (Windows Dark/Light, High Contrast, System, or Custom colors)
- [x] True Frosted Glass settings opacity layered transparency (applies alpha channel to surfaces)
- [x] StaticResource→DynamicResource conversion for live theme switching (Theme.xaml + SettingsWindow.xaml)
- [x] SettingsThemeService for runtime Application.Resources brush updates
- [x] Overlay scrollbar controls (show/hide, width 4-20px, opacity)
- [x] Toast suppression toggle (remove Windows toast after capture, WinRT only, safe on exit)
- [x] Settings window popup display mode (Window vs Popup anchored to toast corner on the taskbar monitor, auto-close option)
- [x] Settings window compact display mode (Shrink the width of the panel for a lighter footprint)
- [x] Settings Export & Import serialization preservation across app restarts
- [x] Per-app notification sounds (system sounds + custom WAV, per-app overrides)
- [x] Per-app notification icons (10 built-in vector presets, icon size slider 16-48px, per-app overrides)
- [x] IconService, SoundService, IconPreset, AppIconConverter
- [x] 16 new unit tests (M9.5 defaults, clone, deep-copy, JSON round-trip, IconPreset, SoundService, QueueManager NotificationAdded, ThemePreset settings colors)

### Milestone 11: Packaging & Final Polish
**Status: Complete**

- [x] Security Strategy: Remove currently-tracked `.agents` directory (`git rm -r --cached .agents`).
- [x] Legal Strategy: Add an open-source `GPL v3` `LICENSE` to the repo root.
- [x] Legal Strategy: Add an explicit "Disclaimer of Liability" and "As-Is" warranty section to `README.md`.
- [x] Packaging Strategy: Implement an MSIX packaging project (`.wapproj`) to bundle the WPF app and grant native WinRT permissions.
- [x] Update Strategy: keep MSIX update/install metadata in the maintainer-local packaging workflow rather than requiring a tracked public `.appinstaller` file.
- [x] Final polish: settings popup now anchors to the Windows toast corner on the taskbar monitor (multi-monitor aware)
- [x] Final polish: settings popup position restore no longer overrides popup mode placement
- [x] Final polish: fullscreen overlay mode now renders true fullscreen (monitor bounds) without taskbar/work-area clipping
- [x] Final polish: settings UI now uses a professional left navigation layout for reliable tab access in popup mode
- [x] Final polish: settings default display mode changed to Popup for new installs/reset defaults
- [x] Final polish: overlay theme application can now be decoupled from settings-window theme via UI toggle
- [x] Final polish: settings tips and first-run guidance updated for current feature set
- [x] Final polish: reduced-motion handling now keeps reliable fade animations instead of silently disabling all transitions
- [x] Final polish: cramped per-app sound/icon rows cleaned up to prevent clipped labels
- [x] Final polish: default dark palette shifted to Windows-like neutral colors (overlay, settings UI, tray menu)
- [x] Final polish: surfaced hidden UI Styling color fields (surface light/hover + secondary/muted text)
- [x] Final polish: default visible notifications increased from 3 to 15 for better context retention
- [x] Final polish: overlay theme controls moved into Appearance; Profiles tab now focuses on full settings import/export
- [x] Final polish: timestamp controls now include size, display mode, weight, and color with live preview
- [x] Final polish: windowed settings title bar now uses immersive dark non-client styling (no light-gray chrome clash)
- [x] Final polish: UI theme preset dropdown now mirrors overlay theme names (built-in + custom) for consistent selection
- [x] Final polish: settings spacing pass applied for improved readability across panels
- [x] Final polish: section headers now render in boxed panels across settings tabs for faster visual scanning
- [x] Final polish: tray/settings icon updated to monochrome white badge with black "N" (purple removed)
- [x] Final polish: primary button text now auto-contrasts against accent color (fixes high-contrast readability)
- [x] Final polish: timestamp style controls moved to Appearance; Behavior keeps timestamp visibility toggle
- [x] Final polish: overlay theme apply now explicitly preserves settings-window theme when link toggle is off
- [x] Final polish: Position tab reorganized (monitor targeting + snapping + 3x3 quick presets) and size controls moved to dedicated Size tab
- [x] Final polish: settings tab content top-gap reduced and section/action control spacing tightened to reduce visual clutter
- [x] Final polish: keyword/presentation add-remove actions widened to prevent clipped button labels in Filtering/Streaming
- [x] Final polish: accessibility fallback now splits merged browser-hosted notifications (e.g., Reddit + X from Chrome) into separate cards
- [x] Final polish: popup panel height reduced (68% → 55% of work area) for a more proportionate panel on 1080p+
- [x] Final polish: settings window rounded corners with adjustable radius slider (0–20px) in UI Styling tab — XAML clipping in popup mode, DWM corner preference in windowed mode
- [x] Final polish: tooltips added to all UI Styling color picker labels and section headers
- [x] README finalization with screenshots

### UI/UX Audit & Polish Pass
**Status: Complete**

Comprehensive professional UI/UX review — 21 fixes covering spacing, consistency, visual hierarchy, and Help content:
- [x] Settings window height reduced (760→680)
- [x] Section header and setting label vertical rhythm improved
- [x] Color pickers standardized (swatch size, button labeling, live-update bindings)
- [x] Toggle row margins tightened (12→8px)
- [x] Redundant self-tooltip on section headers removed
- [x] Custom theme delete button properly labeled
- [x] List item button sizing and row margins unified
- [x] Add-keyword input row margins made consistent
- [x] Redundant Quick Position label removed
- [x] Conditional/nested settings visually indented
- [x] Help tab grids unified (column width, row spacing)
- [x] Help tab expanded with Settings Overview and extra troubleshooting
- [x] Overlay default size reduced for smaller displays
- [x] Tab panel corner radius unified (10→8px)
- [x] Tab content padding asymmetry fixed
- [x] UI Styling color picker spacing reduced
- [x] ComboBox bottom margins standardized
- [x] Per-keyword highlight colors with per-keyword color picker

### Milestone 12: Security Hardening & Code Quality
**Status: Complete**

Findings from comprehensive pre-release audit.

Security fixes (must fix before public release):
- [x] S1 (HIGH): Path traversal in custom icon loading — validate file paths stay within AppData icons/sounds directory in IconService.GetOrCreateCustomIcon()
- [x] S2 (MEDIUM): Settings import validation — add 1MB file size limit, validate numeric bounds, validate custom icon/sound paths in imported JSON
- [x] S3 (MEDIUM): Regex timeout — add timeout to keyword matching in QueueManager.MatchesAnyKeyword() to prevent hangs
- [x] S4 (MEDIUM): Hex parsing crash — use TryParse in ContrastHelper.ParseHexToRgb() instead of Convert.ToByte for malformed hex like "#GGGGGG"
- [x] S5 (MEDIUM): Add SetLastError=true to HotkeyManager P/Invoke declarations for better error diagnostics
- [x] S6 (LOW): Sanitize exception messages in NotificationListener StatusMessage to avoid exposing debug info

Code quality fixes (critical):
- [x] C1 (CRITICAL): Memory leak — timestamp DispatcherTimer in OverlayViewModel never stopped; store as field, stop on cleanup
- [x] C2 (CRITICAL): Memory leak — OverlayWindow subscribes to SettingsChanged in OnLoaded but never unsubscribes on close
- [x] C3 (HIGH): Crash guard — Screen.AllScreens[0] accessed without length check in App.xaml.cs popup positioning fallback
- [x] C4 (MEDIUM): SystemParameters.StaticPropertyChanged event handler in App.xaml.cs never unsubscribed
- [x] C5 (LOW): HwndSource not disposed in HotkeyManager (only set to null)

Release preparation:
- [x] Add SECURITY.md (privacy statement + security reporting instructions)
- [x] Add CONTRIBUTING.md
- [x] Add .gitattributes (line ending normalization)

### Milestone 13: Functionality & UX Improvements
**Status: Essential + High Value complete**

Post-release improvements identified by comprehensive audit.

Essential (before or shortly after release):
- [x] About dialog in tray menu (version, GitHub link, license, listener mode, .NET version)
- [x] Listener health status in tray tooltip ("Listening via WinRT/Accessibility" + paused/click-through state)
- [x] ~~WinRT auto-retry~~ — **removed**: RequestAccessAsync returns false-positive "Allowed" for unpackaged apps, causing auto-upgrade to silently kill the working accessibility hook. Manual retry via tray menu still works.
- [x] Streaming preset button — one-click OBS setup (chroma key ON, fixed window ON, tint ON)
- [x] Keyboard shortcut hints in tray menu items (e.g., "Show Overlay    Ctrl+Alt+N")

High value (v1.1):
- [x] Regex support for keyword matching (toggle per keyword — ".*" button on highlight and mute keywords)
- [x] ~~Search/filter overlay~~ — **reverted**: ICollectionView binding caused notification display to break over time. Overlay binds directly to ObservableCollection. Search UI remains but filtering is disabled pending a safer implementation.
- [x] Right-click card quick action: "Settings for this app..." opens settings on Filtering tab
- [x] Copy visible notifications to clipboard ("Copy All to Clipboard" in card context menu)
- [x] Drag cursor affordance on overlay resize edges (already handled by Win32 HTLEFT/HTRIGHT hit test)
- [x] Consolidate Position + Size tabs into "Layout" (single tab with Monitor, Quick Position, Size, Snapping, Startup)
- [x] Session-only in-memory notification archive (RAM-only, opt-in, bounded, never persisted, cleared on close)

Nice-to-have:
- [x] Notification grouping by app — toggle in Behavior tab, ICollectionView GroupDescriptions, themed group headers in overlay
- [x] Time-based theme switching — schedule day/night themes with configurable HH:mm times, 60-second polling timer
- [x] CLI arguments — --pause, --resume, --theme <name>, --send-test, --hide, --show (parsed in OnStartup after init)
- [x] Dyslexia-friendly font preset — bundled OpenDyslexic-Regular.otf, quick-select buttons in Appearance > Typography
- [x] Undo/redo for settings — Ctrl+Z/Y with 50-entry stack, undo/redo buttons in settings header
- [x] Named profiles — ProfileManager service (%AppData%\profiles\), save/load/delete UI in Profiles tab, tray menu submenu
- [x] Full keyboard navigation audit — tab mnemonics (Alt+A/B/F/L/O/R/Y/U/P/H), Escape closes, Cycle navigation on TabControl
- [x] Screen reader / AutomationProperties audit — AutomationProperties.Name on Window, TabControl, all TabItems, notification cards

### Milestone 14: Bug Fixes & Refinements
**Status: Complete**

Addressed post-release feedback to improve reliability and visual consistency:
- [x] Settings popup minimize to tray — added window controls (Minimize/Close) when settings are in default Popup mode.
- [x] Standardized MSIX app icons — regenerated white "N" logo for Start Menu tiles and splash screen to match the system tray icon.
- [x] Help tab layout fix — corrected margin alignment in the Privacy section of the Help tab.
- [x] Settings tab visual polish — replaced plain text headers with embedded Lucide SVG icons (no external scripts).
- [x] "Startup with Windows" package fix — migrated from Registry Run key to MSIX `desktop:StartupTask` API so the toggle works securely inside the container.
- [x] "Per-App Muting" initialization fix — fixed "No apps seen yet" by populating the known apps list immediately upon opening settings instead of waiting for a new notification.
- [x] Improved out-of-box defaults:
  - Animation speed increased to 1200ms.
  - Max visible notifications increased to 40.
  - Default overlay height dynamically matches the primary monitor's total height on first run.
- [x] UI scaling fixes for textboxes, comboboxes, and position buttons.
- [x] Keyword highlight layout realignment.
- [x] Added GitHub link to the Help tab.
- [x] Fixed Settings popup header buttons not receiving clicks due to title bar drag preview events.
- [x] Fixed title bar dragging by stripping the explicit `Cursor` logic to prevent move icon overriding native WPF cursors on Undo/Redo.
- [x] Fixed Settings Window squashing UI when toggling "Show Preview" by adding mathematical `SizeChanged` WPF event.
- [x] Fixed Preview failing to shrink the window automatically when collapsed due to WPF hiding SizeChanged quirk. 
- [x] Fixed `Undo` memory action failing to visibly update the UI by adding explicit C# reflection `OnPropertyChanged` loop for all inputs.
- [x] Settings UI structural overhaul — migrated layout controls to "Appearance", OS controls to new "System" tab, and functional configuration to "Behavior".
- [x] Text Alignment rendering controls (Left, Center, Right) for all Notification components.
- [x] Single-Line Banner mode natively renders the timestamp inline.
- [x] Detached "Replace Mode" so it can be used globally outside of single-line structures.
- [x] Settings information architecture pass — audit every tab, move misplaced controls into logical homes, fix the broken text-alignment path, repair the hotkey editor, and refresh in-app help/documentation to match the revised layout.
- [x] Highlight and animation refinement pass — highlighted cards now support configurable tint opacity, border framing, and `Flash` / `Pulse` / `Shake` emphasis, and entrance motion now exposes `EaseOut` / `Bounce` / `Elastic` / `Linear` easing in Behavior.
- [x] Profile/theme persistence hardening — loading profiles or tray-applied themes now preserves the full settings-window palette/opacity state, refreshes the settings UI immediately, and the tray About dialog reflects the current GPL v3 license.

### Milestone 15: Voice Access & Accessibility Hardening
**Status: Complete**

- [x] Microsoft Voice Access card labels — added an opt-in Accessibility-tab setting with Off, Body Only, and Title + Body + Timestamp modes; verified cards expose meaningful UI Automation names instead of class names; documented the privacy/accessibility implications in Help and release notes.
- [x] Post-reorg diagnostics hardening — System tab now exposes in-app notification access recovery (open settings + retry check), and Accessibility now surfaces hotkey registration failures for invalid or already-taken combos.

### Milestone 16: Spoken Notifications
**Status: Complete**

- [x] Built-in spoken notification reader — Accessibility tab now includes on/off narration, Body Only vs Title + Body + Timestamp modes, installed-voice selection, speed/volume controls, Preview Voice playback, and privacy disclosures that explain nearby-audio exposure plus RAM-only handling.
- [x] Expanded spoken content combinations — added Title Only, Title + Body, Body + Timestamp, and Title + Timestamp modes so narration can be tuned more precisely without needing separate features.

### Milestone 17: Default UX & Grouping Polish
**Status: Complete**

- [x] Default settings alignment: unify the shipped first-run/reset defaults for visible-card count, animation timing, and related docs/example files so the out-of-box experience matches the intended UX.
- [x] Overflow affordance hardening: make the overflow badge actionable without retaining discarded notification content, and update the wording so it no longer implies hidden cards can be expanded later.
- [x] Grouping customization pass: move information density into Appearance, keep app-grouping behavior in its logical tab, and replace the hardcoded app banner with a properly styleable grouping presentation.

### Milestone 18: Stable Single-Panel Enhancements
**Status: Complete**

Targeted rules and narration:
- [x] Field-scoped keyword rules: highlight and mute rules should target `Title`, `Body`, or `Title + Body`, preserve regex support, and work cleanly in the restored single-panel app.
- [x] Field-scoped narration triggers: keep the existing built-in narrator, but add optional title/body/title+body matching rules that can force `Read Aloud` or `Skip Read Aloud` with spoken-content overrides.
- [x] App-filtered rules: allow highlight, mute, and narration rules to be limited to one source app so browser-hosted services like X can be targeted precisely without affecting every notification.
- [x] Social/account targeting model: X/social workflows should support text-pattern targeting for handles, hashtags, account names, and watchwords using literal or regex rules with optional app filters; Windows still exposes text only, not structured account IDs.

Visual customisation:
- [x] Background image card mode: add optional image-backed notification cards for the single-panel app so each visible notification can render an image instead of a flat background colour, with privacy-safe local asset storage plus opacity, hue, and brightness controls.
- [x] Highlight live-update pass: visible notifications should re-evaluate highlight matches when filtering/highlight settings change, and existing highlighted cards should resync the current highlight animation/overlay treatment without waiting for a brand-new notification.
- [x] Filtering preview control: add a Filtering-tab test notification action that injects a local highlighted preview so users can verify highlight colour, border mode, and animation styling without waiting for a real toast.

Settings UX and persistence:
- [x] Quick tips control: add an explicit user-facing toggle so tray/settings first-run guidance can be turned off without relying on the one-time welcome-state flag alone.
- [x] Export/import coverage expansion: restored single-panel rule and background-image settings must round-trip through `AppSettings`, `SettingsViewModel`, export/import JSON, reset defaults, and regression tests.
- [x] Install/update persistence audit: traced the packaged app to the single `%AppData%\NotificationsPro\settings.json` store, then added a one-time startup settings-schema migration so legacy `3`-card / `300ms` / `480px` installs upgrade cleanly without overwriting current user choices on every launch.
- [x] Startup-defaults repair follow-up: bump the settings schema so already-stamped broken installs still self-repair from the old `3` visible notifications / `0-300ms` animation / `480px` height startup state on their next packaged launch.

Docs and release readiness:
- [x] README workflow guides: add dedicated sections for `Getting the Most Out of Notifications Pro`, `Getting the Most Out of X`, `Other Social Platforms`, and `Common Notification-Heavy Tools`, covering setup, browser-hosted app limitations, per-app narration, privacy limits, and troubleshooting for services such as X, Reddit, Instagram, Codex, and Antigravity in the single-panel app.
- [x] README/Help gap analysis: update README, in-app Help, example settings, and status text for advanced narration rules, card background images, voice setup, privacy disclosures, defaults, and troubleshooting without reintroducing multi-panel language.
- [x] Public repo sanitisation audit: reviewed the tracked tree and git history for secrets, local certificates, hardcoded signing material, proprietary/internal tooling references, author metadata, and publisher identity; the public follow-up was contributor-doc cleanup plus explicit acceptance of the remaining non-sensitive metadata.
- [x] Packaging automation hardening: prefer local certificate-store identities for MSIX signing, support explicit env-var overrides, and fail fast when a PFX password is unavailable instead of hanging on a hidden prompt.
- [x] Signing credential rotation follow-through: rotated the exposed MSIX signing credential locally, pinned the active packaging workflow to the replacement certificate thumbprint, retired the old current-user signing cert/PFX from the active path, and updated the local packaging docs/metadata accordingly.

### Milestone 19: Settings IA Cleanup & Advanced Image Controls
**Status: Complete**

Information architecture cleanup from the 2026-03-12 settings audit:
- [x] Apps-tab cleanup: Make `Apps` the canonical per-app overrides surface by renaming the section to `Per-App Overrides`, moving per-app narration into it, adding app search plus `Only modified` filtering, and adding per-app clear/reset actions so large app lists stay manageable.
- [x] Apps card layout cleanup: rework the per-app override cards into a cleaner aligned form layout, keep long background-image paths out of the main visual flow, and make the card-background override actions read as one coherent control group instead of a cramped mixed row.
- [x] Scrollbar polish: add a card-to-scrollbar gap control, hide the themed scrollbar while the idle waiting placeholder is shown, and clarify in the UI/docs that scrollbars only apply to currently visible cards rather than discarded overflow.
- [x] Tooltip and inline-copy audit: Reduce non-critical inline guidance in dense tabs, keep privacy/access/live-status text inline where required, and move general usage hints into tooltips so sections stay readable.
- [x] Filtering readability and compact-mode follow-up: restore a single-column rule-editor rhythm for the Filtering tab, prevent highlight tint from washing out notification text, reduce button truncation, and keep the layout deliberate at compact settings-window widths.
- [x] Slider-visibility follow-up: strengthen slider track visibility in dense cards and section surfaces so the control line stays readable against dark backgrounds.
- [x] Accessibility disclosure cleanup: moved the built-in narration and Voice Access transparency/privacy copy out of the main Accessibility layout and into the relevant tooltips, while keeping the fuller disclosures in Help/README.

Control-system and visual-rhythm cleanup from the 2026-03-12 layout audit:
- [x] Filtering redesign and rule-editor cleanup: Split global highlight defaults from per-rule editing, shrink and promote the preview CTA into a deliberate accent action, standardize the repeated rule-card layout across highlight/mute/narration rules, and make added keywords/rules editable instead of forcing delete-and-recreate.
- [x] Highlight styling override expansion: Add explicit highlight-border thickness control plus per-rule highlight animation, border-mode, opacity, and border-width overrides so filtered notifications can be styled intentionally rather than inheriting only one global treatment.
- [x] Profile/export completeness hardening: Audit every `AppSettings` field against `SettingsViewModel`, flush pending debounced edits before saving profiles, ensure keyword/rule collections and compact settings-window state round-trip through profiles and JSON export/import, and cover the regressions with tests plus an analysis report.
- [x] Filtering polish follow-up: after the first redesign, tighten the action hierarchy, reduce non-critical helper text to tooltips, and normalize per-rule button sizing and stacking so highlight, mute, and narration cards still look intentional at popup/compact widths.

Background image and advanced visual-control gaps:
- [x] Card background image treatment expansion: Add missing image-processing controls for notification cards, including at minimum `Black & White`, `Saturation`, and `Contrast`, while keeping existing `Fit`, `Placement`, `Opacity`, `Hue`, and `Brightness` controls coherent and export/import safe.
- [x] Explicit card background mode: Add a clearer `Solid / Image` card-background mode so image-backed cards are an explicit styling decision instead of something users infer from whether an image path happens to be populated.
- [x] Portrait-image handling pass: Add a practical portrait-safe crop/anchor option (for example `Top / Center / Bottom`) if current fit modes still crop tall artwork poorly in wide cards, and verify text readability across the built-in density presets.
- [x] Single-line banner compatibility guard: Keep banner mode on solid backgrounds only, but make that constraint explicit in the UI/help so users understand why card background images do not apply there.

Operational gaps:
- [x] Real listener diagnostics: Add a `Run Capture Diagnostic` or equivalent action under `System > Notification Access` so users can distinguish overlay rendering issues from live WinRT/accessibility capture failures.
- [x] Toast suppression flash fix: tighten the WinRT suppression path so `Suppress Toast Popups` removes the system toast before overlay presentation when possible, avoid regressions in live capture, and document any remaining platform limits honestly.
- [x] Security audit refresh: ran a packaged-app security sweep across the working tree, dependencies, packaging/signing workflows, and privacy-sensitive runtime surfaces, then converted the confirmed issues into tracked remediation items below.
- [x] Dependency currency review: reviewed the shipped NuGet graph and packaging/tooling surfaces; no known vulnerable packages were reported from the configured feeds, so the immediate follow-up remains runtime/path hardening rather than package CVEs.
- [x] Privacy-surface regression review: inspected capture, suppression, session archive, clipboard, profile/export, and local asset-loading paths; the remaining gaps are sound-path confinement and portable asset-path serialization rather than direct notification-content persistence.
- [x] Sound-path confinement hardening: restrict `DefaultSound` and `PerAppSounds` to trusted Windows sound identifiers or files under `%AppData%\NotificationsPro\sounds`, reject UNC/out-of-root paths during settings load/import/profile apply, and cover the behavior with regression tests.
- [x] Portable asset-path exports/profiles: stop serializing machine-specific absolute asset paths for custom sounds/icons/backgrounds in shared settings exports and saved profiles; migrate toward managed relative asset identifiers so shared JSON is privacy-safer and more portable.
- [x] Startup self-notification suppression follow-up: prevent Notifications Pro from mirroring its own startup balloon/system toasts back into the overlay when toast suppression is enabled, so first interaction after launch does not surface a non-actionable app notification or interfere with clicking.
- [x] Overlay anchor retention follow-up: keep overlays dragged to the top edge top-anchored when tall card stacks hit the monitor height limit, so timer expiry shrink does not reinterpret the window as bottom-anchored and reverse the stacking direction.
- [x] Public metadata hygiene follow-up: historical local-only metadata was scrubbed before public release so the public repo does not expose maintainer-only workspace details.
- [x] Regression hardening for settings moves: extended regression coverage for moved settings defaults, `SettingsViewModel` persistence, reset defaults, export/import, profile round-trips, and tab-navigation header resolution so future IA passes are less likely to break persistence or discoverability silently.
- [x] Animation persistence hardening: add regression coverage for any new standard-animation settings so default values, JSON export/import, profile save/load, reset defaults, and legacy `FadeOnlyAnimation` migration all stay in sync.

Post-redesign process guardrails:
- [x] Create a local `settings-regression-checklist` skill after the new layout is finalized: require a focused pass over spacing, control heights, button widths, tooltip usage, moved-setting persistence, profile save/load coverage, and export/import coverage whenever a settings feature is added or reorganized.

### Milestone 20: Reliability, HiDPI, Highlight Accuracy, UI/UX Polish & Multi-Agent Sync
**Status: Implemented — Ready for Manual Testing (Phase 6 Gate)**

- [x] Multi-agent & skill standardization: align `AGENTS.md`, `CLAUDE.md`, `scripts/check-repo-sync.ps1`, and gitignored local `.agents/skills/` (kept gitignored) across Antigravity, Claude Code, Codex, and Grok.
- [x] Critical runtime fixes: fix `HotkeyManager` `HwndSource.Dispose` regression (dedicated hidden message window + change-gated re-registration), systemic HiDPI physical-pixel vs WPF-DIP conversion across overlay/settings/hover/presets, Undo stack order reversal past 50 edits, duplicate rule keyword save crash + multi-app same-keyword support, `GroupByApp` startup initialization, `DayThemeName` default (`"Light"` + `"Windows Light"` alias), Presentation Mode process/window-title matching + handle/pause fixes, color picker `IWin32Window` owner wrapper, and single-instance Mutex/Named Pipe CLI forwarding + atomic `settings.json` writes.
- [x] Highlight accuracy & reliability/security hardening: fix `HighlightBorderMode = Accent Side Only` to highlight only the left accent edge, add opt-in per-rule `BreakThroughDnd` for Pause/Quiet Hours, restore live Highlight Preview updates, restrict WinEvent hook off `EVENT_OBJECT_LOCATIONCHANGE`, fix WinRT `_seenIds` race, fix `App Filter = X` false-matching `Codex`/`Firefox`, preserve Hover-to-Pause remaining time and clean up fade timers, fix expiry slide-out Storyboard, gate startup migration on schema version, cache tray icons, cache fullscreen backdrop transforms, add safe clipboard retries, harden SAPI speech threading/timeouts, complete JSON/path/asset clamping, and tidy `.wapproj` + `bin_*/` ignore.
- [x] UI/UX polish pass: custom dark `CheckBox` style, dynamic `ToggleSwitch` & Light-mode focus/title-bar theming, auto-contrast `Header Chip`, `TextBox` placeholders, collapsible Filtering rule cards, distinct Accessibility icon, hide duplicate Window-mode chrome buttons, preserve selected tab across Popup↔Window/profile rebuilds, pre-filter Apps tab from `ShowSettingsForApp`, friendly OpenDyslexic label, live `AccentThickness` in preview, delete confirmations for custom themes/profiles, incremental Apps/Muted list refresh, real `Alt+key` tab mnemonics, and Help tab accuracy sync.
- [x] Automated regression tests (`Milestone20RegressionTests.cs`) and docs sync (`settings.example.json`, `README.md`, `docs/STATUS.md`, `docs/ARCHITECTURE.md`, `REPO_MAP.md`, `CHANGELOG.md`).
- [x] First-run & overlay usability pass: fast single-item WinRT toast suppression + best-effort Accessibility post-read dismissal + redesigned Notification Access status card & tray submenu + Windows Do Not Disturb shortcut; screen-aware `AutoFitMonitorHeight` default & `380px` default width; direct hover edge/corner overlay resizing (`Width` & `MaxHeight`) preserving `SizeToContent="Height"` + `Ctrl + Mouse Wheel` & right-click proportional card scaling (`OverlayCardScaleHelper`).
- [x] Fixed overlay zone & automatic card-count fit: `OverlayHeightMode` (`Auto-Fit Content` / `Fixed Size` with no snap-back on vertical drag + empty-interior click pass-through + dashed idle frame + bottom-anchored alignment), `AutoFitNotificationCount` + `FitOverflowMode` (`Replace Oldest` / `Count Overflow`) measuring real rendered card heights (`OverlayFitCalculator` + `QueueManager.EnforceMeasuredFitLimit`), live `~N cards` drag HUD, and upgraded overlay right-click menu.
- [x] Pre-release fault scan & hardening: fixed `RunMeasuredFitPass` shrinking-viewport/search-trim bug, `SettingsViewModel` external-toggle sync + debounced flush on close/quit + Apps/Sounds refresh on load/reset/Undo/Redo + real-theme schedule picker, `ObsFixedWindowMode` width/height/resize-handle protection, closed `OverlayViewModel` recovery, `NotificationListener` generation guards + hook-leak protection, Focus Mode manual-resume cleanup, cancelled SAPI completion guard, `SingleLineMaxLines` clamp parity, themed `Target Monitor` dropdown, Buy Me a Coffee support card in Help tab, and full documentation sync (`README.md`, `docs/ARCHITECTURE.md`, `docs/STATUS.md`, `SECURITY.md`, `CONTRIBUTING.md`, `REPO_MAP.md`, Help tab).
- [x] Automated verification passed: `dotnet build src/NotificationsPro/NotificationsPro.csproj` (0 warnings, 0 errors), `dotnet test tests/NotificationsPro.Tests/NotificationsPro.Tests.csproj` (311/311 passing), and `scripts/check-repo-sync.ps1 -CheckReleaseNotes` (PASS).
- [x] Local test build `v1.1.10.38` packed, signed locally (`AppPackages\NotificationsPro.msix` + exported public `AppPackages\NotificationsPro.cer`), installed cleanly via MSIX (`IsDevelopmentMode = False`) with packaged user settings preserved, and verified launching from the Start menu shortcut (kept strictly local — no remote push or public release yet).
- [ ] Public release sign-off: publish/push only after maintainer confirms packaged MSIX testing passes.

### Milestone 21: Overlay Controls & Card/Banner Settings Ownership
**Status: Implemented — Ready for Manual Testing**

- [x] Overlay tab: independently style/show/hide the idle waiting card and hints, with a preview; own size/fit/resize and fullscreen backdrop controls here.
- [x] Settings ownership: Appearance owns content/display, stacked/banner controls and per-app tint; Behavior owns window interaction; Layout owns monitor/position/snapping; rename Card Themes and Custom Card Themes.
- [x] Banner styling: share field typography and card styling, add text-gap spacing without empty-field gaps, use the available width before truncating, and clamp wrapped height using the largest enabled font; match the settings preview.
- [x] Persistence and verification: legacy defaults, numeric/colour normalization, SettingsViewModel, profile and export/import round-trips, idle resize recovery and actual banner-template rendering covered; build has zero warnings/errors, all 326 tests pass, repo sync and public-repo scans pass.
- [ ] Manual review: toggle/style/hide the waiting card, receive/dismiss test notifications, enter/exit resize mode, compare stacked/banner styles and wrapping, use compact settings, and confirm restart/profile/import/undo/reset behaviour before public publication.

## Current Focus
- [x] Full-app UI Standardization pass: unified `Theme.xaml` 4-tier button hierarchy, zero-shift keyboard focus rings, disabled/read-only control states, and shared typography/card/callout/badge/swatch styles; added WCAG AA theme-aware semantic status brushes (`SuccessBrush`, `WarningBrush`, `ErrorBrush` + muted tints) and `ResolvePaletteColors` in `SettingsThemeService`; extracted shared `WindowChromeHelper` for DWM dark/light titlebar theming, Windows 11 corner rounding, and `RectangleGeometry` rounded clipping on borderless popups and cards; standardized Settings shell chrome, 13 unified `16×16` sidebar icons, live preview parity, and all 13 tabs (eliminating `620px` compact-mode horizontal clipping, fixing card button contrast, unifying color pickers and empty states, and overhauling Help tables/lists); polished `WelcomeSetupWindow` radio cards/steps and `OverlayWindow` (search placeholder + `×`/Esc close, single-line icon centering, rounded card clipping, overflow spacing fix, theme-aware Resize Mode bar & HUD, and collapsed-element hit-test + pre-`Loaded` width guards); upgraded the WinForms system tray menu to follow Dark/Light/High Contrast/Custom themes with muted disabled items, native `ShortcutKeyDisplayString`, `&` escaping, and active Theme/Profile checkmarks; standardized US English across all UI copy; added 14 automated regression tests (`UiStandardizationTests.cs`, 370/370 passing).
- [x] Issue #36 privacy & First-Time Setup (`TASK-2713` / `TASK-2714` / `TASK-2715`): declared `uap3:Capability userNotificationListener` in `Package.appxmanifest`, added `WinRT Only` mode with explicit `Stopped`/`Setup` states and zero Accessibility fallback, added 3-layer per-app mute hardening + pre-muting + default-ON `BlockUnknownAppsWhenExclusionsActive` + native-toast preservation for excluded apps, built 3-step `WelcomeSetupWindow` (deferred capture until user picks a route, First-Run Overlay Confirmation Card, re-runnable from System/Help/Tray/`--first-run-setup`, one-time upgrade notice for existing users), polished System/Filtering UI, upgraded Help tab, and added 14 automated regression tests (356/356 passing).
- [x] Runtime/dependency and security verification: .NET 10 LTS SDK 10.0.404/runtime 10.0.15, current compatible stable test packages, explicit-source NuGet advisory checks, source/history secret scans, corrected certificate trust, and synthetic current-settings screenshots are verified for v1.1.10.39.
- [x] Separate entry/exit animations: keep Match Entry as the default; add independent outgoing style, direction, duration and easing, preserve them in settings/profiles/export/import, synchronize queue removal timing, and verify actual card expiry.
- [x] Supported runtime and outbound animation: migrate app/tests and local packaging to current .NET 10 LTS tooling, review/update dependencies, diagnose and repair outgoing animation style/direction, add focused regression coverage, and complete this before packaging/install. Older system runtimes remain installed for other apps.
- [x] Release v1.1.10.39 preparation: document all work since public v1.1.10.37, verify source/history/dependencies/privacy, correct certificate trust and upgrade instructions, build/sign/install locally, and finalize public release wording and checksums.
- [x] Overlay controls and settings ownership: add an Overlay tab for size, fullscreen backdrop and independently styled/optional idle placeholder; move window interaction to Behavior and presentation controls/tint to Appearance, rename card themes, and repair banner typography/spacing with persistence coverage.
- [x] Overlay mouse-wheel scrolling fix: routed wheel input into the overlay scroll viewer even when the card stack is still treated as draggable caption chrome, added focused wheel-delta regression coverage, and rebuilt plus reinstalled a local packaged review build for testing.
- [x] Settings-window position retention fix: stopped live settings saves from re-centering the open Settings window on the primary monitor, restored saved popup/window coordinates on reopen and shell rebuilds, and added targeted placement regression coverage.
- [x] Local error-surface hardening: sanitized user-facing exception dialogs so unexpected errors, narration preview failures, notification-access recovery failures, and background-image copy failures no longer show raw exception text, and aligned the public privacy docs to describe RAM-only handling as a persistence boundary rather than a process-isolation claim.
- [x] README troubleshooting refresh: re-audit the troubleshooting table against the current shipped settings names, capture recovery flow, sound behavior, and practical user support cases so the public README points to accurate recovery steps instead of stale or over-broad advice.
- [x] Architecture/status doc refresh: re-audited `docs/ARCHITECTURE.md` and `docs/STATUS.md` against the shipped codebase, refreshed stale component/storage/privacy/build-verification claims, and aligned the tracked docs with the current public project-level workflow plus the `1.1.10.34` verification state.
- [x] Documentation-maintenance guard skills: added local `maintain-architecture-docs` and `maintain-status-docs` skills so future agents explicitly recheck architecture/status drift whenever runtime shape, packaging/trust flow, defaults, privacy wording, or verification guidance changes.
- [x] Background-image runtime hardening: bound the transformed background-image cache so long Settings/Appearance editing sessions cannot retain unbounded processed bitmaps, reuse the managed asset-path helper for background-image path confinement parity, and add regression coverage for cache limits plus sibling-directory path rejection.
- [x] Privacy-disclosure accuracy pass: align Session Archive tray/settings wording and tracked docs (`SECURITY.md`, `README.md`, `docs/STATUS.md`, `CHANGELOG.md`) with the shipped clipboard behavior and the persisted app-name-derived settings/profile data.
- [x] Local settings/theme load hardening: add the same 1 MB guardrails used by explicit import flows to normal `settings.json` and custom-theme loads so oversized/tampered local files fail closed instead of causing avoidable startup/settings-window pressure, and cover the behavior with tests.
- [x] Release v1.1.10.34 hardening pass: updated README release notes plus repo-map/status/changelog planning docs, rebuilt a fresh signed MSIX, reran build/test/vulnerability checks, and completed local install verification with the replacement signing cert trusted on the review machine.
- [x] Release v1.1.10.36: fixed Settings-window live-save repositioning on multi-monitor setups, refreshed the public docs/release notes, reran build/test/repo-safety checks, and rebuilt plus installed a fresh signed MSIX for review.
- [x] Public contributor/release-readiness cleanup: removed the broken tracked `.slnx` contributor path, switched tracked docs and validation guidance to explicit project-level restore/build/test commands, aligned startup/clipboard/security wording with the shipped app, and tightened custom-icon path confinement with regression coverage.
- [x] Settings/profile/export pipeline hardening: audited the full `AppSettings` snapshot path used by settings save, profile save/load, and JSON export/import; fixed settings-window theme retention bugs (including profile switching and theme-copy omissions); and expanded regression tests so future settings drift is caught automatically.
- [x] Settings-window profile/import follow-up: fixed live profile switching for the already-open Settings window so saved settings-window accent, popup/window mode, popup auto-close behavior, and imported settings-window theme fields are reapplied instead of drifting toward stale shell/theme state.
- [x] Test pipeline audit and hardening: reviewed the Notifications Pro test surface, added targeted regression coverage for high-risk helper/settings path behavior, and documented the remaining manual-only release/runtime risk areas in tracked docs.
- [x] Public repo guard skill: added a dedicated local AI skill that treats Notifications Pro as a public repository by default, with explicit checks for secrets, local certificates, hardcoded user paths, private assets, and privacy-rule regressions before edits or release work.
- [x] Skill review and maintenance pass: tightened the local sanitisation, repackaging, and settings-regression skills so future agents keep release safety, settings persistence, and documentation hygiene in view.
- [x] Release v1.1.10.33: fixed the popup Settings Window slider/value refresh regression, refreshed the public README/install/privacy wording, reset the in-file release-notes block to a fresh baseline, and generated plus installed a new packaged build for review.
- [x] Signing-key hardening follow-up: rotated the active Notifications Pro MSIX signing identity to a dedicated non-exportable current-user certificate, aligned the tracked package metadata with the new thumbprint, and clarified the public README guidance around the maintainer-name certificate subject and public-only `.cer` file.
- [x] Release v1.1.10.25: updated README release notes, reran the verification/build pipeline, and generated a fresh signed MSIX package after the audit work landed.

## Blocked
- No blockers. `v1.1.10.39` is verified and ready for maintainer push and GitHub Release publishing. The .NET 8 lifecycle finding is resolved by the verified .NET 10 package.
- Runtime note: (Unpackaged developer runs can still fall back to Accessibility capture if Windows withholds WinRT `UserNotificationListener` delivery without package identity; the packaged MSIX build remains the primary runtime.)
