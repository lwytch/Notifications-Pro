# Changelog

## Unreleased

Comprehensive page-by-page UI standardization and forensic alignment & spacing pass across `Theme.xaml`, `SettingsWindow` (shell + all 13 tabs), `WelcomeSetupWindow`, `OverlayWindow`, and the system tray menu.

### Added
- **Shared design-system tokens (`Theme.xaml`) & semantic status palette (`SettingsThemeService`):** Added a 4-tier button hierarchy (`38px` footer/dialog, `36px` inline/card, `28px` compact/disclosure, `30×30` icon buttons) with zero-shift keyboard focus rings and explicit disabled states, `PresetActionButton` (`32px`), `FirstSettingLabel` / `SettingDesc` / `RuleFieldLabel` spacing rhythm tokens, shared typography/card/callout/badge/swatch styles, global themed `Hyperlink` style, horizontal `ScrollBar` template, and WCAG AA semantic status brushes (`SuccessBrush`, `WarningBrush`, `ErrorBrush` + muted tints) dynamically adapted to Dark, Light, High Contrast, and Custom palettes.
- **Shared window chrome helper (`WindowChromeHelper`) & stacked margin converter (`NotificationStackedFieldMarginConverter`):** Extracted shared DWM dark/light titlebar theming, Windows 11 corner-preference rounding, `RectangleGeometry` rounded clipping for borderless popups, asymmetric per-corner `UpdateCardRoundedClip` for accent-bordered notification cards, and `NotificationStackedFieldMarginConverter` (eliminating doubled gaps and trailing margins across all 16 stacked field-visibility combinations).
- **Theme-aware system tray menu (`ThemedTrayMenuRenderer`):** Replaced the hardcoded dark tray menu renderer with a dynamic renderer matching Dark, Light, High Contrast, System, and Custom themes, rendering disabled items in muted text, using native `ShortcutKeyDisplayString` hotkey columns, escaping `&` in dynamic names, disabling `Clear All Notifications` when empty, and showing active checkmarks for matching Themes and Profiles.
- **Overlay search bar UX & card polish:** Added a placeholder prompt and centered vector close button (`Esc` also clears and closes search) to the overlay search bar, centered icons only in compact Single-Line mode, collapsed the icon column when an app has no resolved icon, added asymmetric concentric rounded card clipping and zero-shift `HighlightFrameBorder` overlays, aligned one-line banner timestamps to the text baseline via `<Run>`s, scaled group counts with `AppNameFontSize`, aligned `OverflowBadge` with `TextAlignment`, added rounded keyboard focus visuals on card containers, and stacked `OverlayHudPill` + `ResizeModeBar` cleanly without height jumps or DPI overlap.
- **Typed `OverlayMaxHeight` numeric input (`SettingsWindow.xaml`):** Added a matching `78px` numeric `TextBox` + `"px"` readout to `Overlay Max Height` so both Overlay Width and Max Height sliders align to the pixel and support direct numeric entry.
- **Regression tests (`UiStandardizationTests.cs`):** Added 20 automated tests verifying WCAG AA semantic status contrast, palette resolution, DWM titlebar luminance detection, `WelcomeSetupViewModel` corner-radius/access-command states, `SettingsViewModel` command/empty-state/chrome properties, `OverlayViewModel` concentric radius/grouping/alignment/idle scaling, `NotificationStackedFieldMarginConverter` across all 16 field combinations, asymmetric `UpdateCardRoundedClip`, measured WPF `SettingsTextBox` / `SettingsComboBox` `12px` alignment & `78px` numeric fit, and `SettingsCheckBox` wrapping inside narrow widths (376/376 passing).

### Changed
- **Settings shell & all 13 tabs (`SettingsWindow.xaml`):** Added a crisp `1px` header bottom divider (`Padding="20,12"`), unified banner borders, balanced `SettingsTabControl` content-pane and nav-rail padding, unified `36×36` `ColorSwatch` + `CornerRadius="6"` inline `36px` button row parity, applied `FirstSettingLabel` across section-start and toggle-dependent labels, converted both `HH:mm` time grids to wrap-safe 2-row grids, standardized `8px` horizontal/vertical `WrapPanel` spacing and `UniformGrid` edge offsets, added `HasItems="False"` collapse guards on offset list controls, unified all 13 sidebar tab icons to `16×16` (`24×24` viewBox, `1.75` stroke), added `CardSecondaryButton` contrast inside elevated cards, added empty states for Filtering rules / Apps / Presentation Apps / Profiles, bound dependent controls' `IsEnabled` states cleanly, fixed `620px` compact-width clipping across all tabs, overhauled Help tab tables (`0.36* / 0.64*`), fixed-column list rails, prose rhythm, and shortcut docs (`Alt+O`/`Alt+R`), and standardized US English copy across all UI surfaces.
- **First-Time Setup (`WelcomeSetupWindow.xaml`):** Upgraded step pills and capture-mode cards to semantic `<RadioButton>` controls so hover no longer erases active selection, combined the header title and `"· Setup"` on a single baseline, removed mid-air `ScrollViewer` clipping and step-switch horizontal jump, aligned choice radio circles and Step 3 multi-line toggles cleanly, zeroed trailing last-card margins across all 3 steps, unified card radii and typography (eliminating half-point font sizes), and preserved configured DWM corner rounding in Window mode.

### Fixed
- **Control template geometry & alignment (`Theme.xaml`):** Fixed `SettingsTextBox` double-padding (`12px` placeholder-to-caret jump, `15px` TextBox-vs-ComboBox misalignment, and narrow `78px` numeric clipping), fixed `SettingsCheckBox` broken text wrapping and off-center checkmark, switched `SettingsComboBox` from fixed `Height="36"` to `MinHeight="36"` with exact `12px` dropdown item alignment and unclipped popup drop shadow, fixed `SettingsSlider` vertical centering and full-height hit track, and aligned context submenu `VerticalOffset` (`-13`) with collapsed empty gesture columns.
- **Collapsed overlay resize-thumb ghost hits, pre-`Loaded` width clobbering & live resize margins (`OverlayWindow.xaml(.cs)`):** Filtered out `Collapsed` and non-hit-testable visuals in `HitTestVisibleVisual` across `FindNotificationAtPoint`, `IsOverflowBadgeHit`, `IsPointWithinElement`, `IsInteractiveClientElementHit`, and `IsHitOnRenderedOverlayElement`; added `FallbackValue=Collapsed` on resize chrome bindings; guarded `OnSizeChanged` with `!IsLoaded` so initial `CW_USEDEFAULT` layout never overwrites `OverlayWidth`; and replaced hardcoded `OuterContentMargin` with `GetVerticalOuterMargin` during live resize drags.
- Fixed `Framed Group` bottom padding (`NegativeCardGapMargin`), `Minimal Label` inverted header-divider spacing, `IdlePlaceholderCard` trailing `CardGap` and empty Auto-Fit Resize Mode bar overlap, `+N not shown` double-space XAML formatting, stale Settings tab path references in overlay context menu tooltips and Settings copy, and `OverlayWindow` standalone resource loading (`{DynamicResource UIFont}`).

## [v1.1.10.42] - 2026-12-14

Local review candidate built and installed in place for Windows verification (not yet published publicly). Addresses GitHub Issue #36 privacy, permission, and capture-mode feedback alongside First-Time Setup, UI polish, and Help upgrades.

### Added
- **MSIX `userNotificationListener` capability (`Package.appxmanifest`):** Declared `uap3:Capability Name="userNotificationListener"` alongside `runFullTrust` so packaged MSIX installs register properly with Windows **Privacy & security → Notifications**.
- **`WinRT Only` capture mode:** Added `WinRT Only` to `Capture Mode` (`Settings → System`) so capture stops completely (entering explicit `Stopped` state with zero Accessibility hooks) whenever Windows Notification Access is denied, revoked mid-session, or unavailable.
- **First-Time Setup Experience (`WelcomeSetupWindow`):** Added a 3-step privacy-first onboarding wizard for brand-new installs (`HasCompletedFirstRunSetup`). Capture stays paused until the user explicitly selects their capture route (`WinRT Only` pre-selected on fresh installs) and finishes setup, then shows a clear local First-Run Overlay Confirmation Card. Re-runnable anytime via **Run First-Time Setup...** in `Settings → System`, `Settings → Help`, tray **Notification Access**, or `--first-run-setup` (existing themes, layout, rules, and profiles stay preserved). Existing upgrading users keep their saved capture mode and see a one-time dismissible upgrade privacy notice in Settings.
- **Pre-mute sensitive apps & unknown-app protection (`Settings → Filtering`):** Added a **Mute an app by name** input (`Add Muted App`) to exclude apps before their first notification arrives, plus **Block Unknown-App Notifications** (`BlockUnknownAppsWhenExclusionsActive`, default ON) to discard fallback toasts with an empty/unknown app name whenever muted apps or app-scoped mute rules are configured.

### Security & Privacy
- **Pre-suppression exclusion guard:** `NotificationListener` now evaluates `QueueManager.ShouldExcludeNotification` before removing/dismissing native Windows toasts when `Suppress Toast Popups` is on, so excluded/muted apps' native Windows notifications are never silently deleted from Action Center.
- **Exact-match 2-part Accessibility attribution & safe title fallback:** Accessibility capture now recognizes exact/wildcard known/muted app names on 2-part toasts without false positives on short app names (`X`, `Mail`), and checks exact/prefixed muted-app titles before queuing.
- **Diagnostics off by default:** `Capture Details & Diagnostics` remains collapsed/off by default and `Run Capture Diagnostic` runs only when explicitly clicked.

### Changed
- **UI polish & Help tab upgrades:** Promoted **Capture Mode** into the visible `Settings → System → Notification Access` card with a 3-state color badge (`WinRT` green / `Accessibility` amber / `Stopped` red) and live plain-English mode description; wrapped `Filtering → Per-App Muting` in a cohesive `RuleCard` with distinct empty vs no-filter-match messages; fixed tray tooltip/About dialog status labels when stopped; and significantly upgraded the Help tab (`Getting Started & First-Time Setup`, `Capture Modes: WinRT vs Accessibility`, `App Exclusions, Muting & Unknown-App Safety`, 4 new Troubleshooting rows, and 3 stale tab-path fixes).

### Fixed
- Added `NotificationCaptureMode` normalization and `MutedApps` whitespace/duplicate sanitization inside `SettingsManager.NormalizeLoadedSettings()` (covering `Load`, `Apply`, `ProfileManager`, and `ThemeManager.ImportSettings`).
- Flushed pending debounced settings edits before mutating `MutedApps` in `ToggleMuteApp` and `AddMutedApp`.

## [v1.1.10.39] - 2026-12-06

Public release consolidating all changes since **v1.1.10.37** (including the skipped internal v1.1.10.38 / Milestone 20 work).

### Added
- Independent outgoing animation style, direction, duration and easing under Behavior > Animations > Customize Exit Animation, with Match Entry as the default.
- Overlay tab with independent waiting-card visibility, hints, colours, opacity, font size, padding, corner radius and border styling, plus an idle preview. Explicit Resize Overlay temporarily reveals hidden idle guidance.
- Banner Text Gap spacing between visible fields; banners now honour per-field typography, wrap to the largest enabled font and use the available width before truncating. Settings preview follows banner mode.
- Fixed Size overlay zone (`OverlayHeightMode = Fixed Size` / `Auto-Fit Content`), explicit toggleable **Resize Mode** (8-way grips, dashed zone outline, floating `W × H px · ~N cards` + `Done` bar; hidden during normal active/idle use so empty interior passes clicks cleanly), and opt-in measured notification-count fitting (`AutoFitNotificationCount` + `FitOverflowMode = Replace Oldest / Count Overflow` via `OverlayFitCalculator`).
- Direct mouse resizing on the overlay, `Ctrl + Mouse Wheel` proportional card scaling (`OverlayCardScaleHelper`) with HUD readout, live Settings slider sync, and upgraded WCAG contrast-checked right-click context menus (`Pause/Resume`, `Resize Overlay`, `Overlay Size`, `Card Size`, `Position` corners, `Send Test Notification`, `Click-Through`, `Open Settings...`).
- `AutoFitMonitorHeight` (enabled by default) and widened default `OverlayWidth` (`340px` → `380px`) so the overlay recognizes the active monitor's full work-area height instead of clipping at `480px`.
- Opt-in per-rule `BreakThroughDnd` so critical highlight rules can break through Pause / Focus Mode and Quiet Hours.
- Single-instance CLI forwarding (`Mutex` + current-user-only named pipe) for `--pause`, `--resume`, `--theme`, `--send-test`, `--hide`, `--show`, and `--show-settings`.
- Themed **Buy Me a Coffee** (`https://buymeacoffee.com/lwytch`) support card in the Help tab with `http`/`https` scheme validation in `SettingsWindow.OnRequestNavigate`.

### Security
- Excluded application debug symbols from Release output so public MSIX packages do not carry source-location metadata.
- Included GPL license, third-party notices and the OpenDyslexic font license in build/publish output; refreshed settings screenshots from isolated synthetic data.
- Updated self-signed certificate distribution guidance: users upgrading from public v1.1.10.37 must trust the matching replacement `.cer` in Local Computer > Trusted People. Removed broad Root-store/antivirus-exclusion advice, added fingerprint/checksum verification and in-place upgrade recovery steps. The current signing key remains non-exportable in the Windows certificate store.
- Security sweep found no credential-pattern matches in over 1,300 reachable historical text blobs or sensitive/local-only tracked files. NuGet reported no known vulnerable packages from nuget.org; the app has no third-party NuGet dependencies.
- Migrated the app/tests from unsupported .NET 8 to .NET 10 LTS, with SDK 10.0.404 and self-contained runtime/Windows Desktop 10.0.15. Updated `Microsoft.NET.Test.Sdk` to 18.12.0, `coverlet.collector` to 10.1.1 and `xunit.runner.visualstudio` to 4.0.2; retained current xUnit 2.9.3. Existing system runtimes remain available for other apps.
- Hardened `IconService.GetOrCreateCustomIcon` to validate managed-directory confinement BEFORE calling `File.Exists`, removing the external file-existence probe oracle, and bounded both icon caches.
- Hardened `SoundService.PlayWav` to enforce managed-directory / trusted-Windows-sound confinement before playback.
- Hardened `SettingsManager.Save()` with atomic temp-file write + replace, added finite numeric clamping on load/import/profile load, added reserved Windows device-name (`CON`/`NUL`/`COM1`/etc.) and length guards in `ThemeManager.SanitizeFileName`, and made `AppSettingsAssetPathHelper` resilient to case-only duplicate JSON keys.
- Added user-scoped named-pipe access control (`CurrentUser` only) for single-instance CLI forwarding and cleaned `.wapproj` duplicate/hardcoded signing properties so public contributors can open/build cleanly.

### Fixed
- Automatic expiry no longer ignores animation controls through a hardcoded 300 ms right-slide/fade. Exit motion honours its effective controls, Reduce Motion and animation-off/instant settings; queue removal follows exit duration and delayed highlights cannot overwrite exit motion. Manual dismissal remains immediate.
- Fixed overlay entrance animations and Reduce Motion transparency: separated smooth `CubicEase` opacity fading from `Bounce` / `Elastic` motion easing (stopping opacity flickering), initialized horizontal/vertical/`Pop` transforms cleanly with zero resting-frame flash, prevented highlight resets from interrupting non-highlighted card entrances, and added an inline `Allow Overlay Motion` notice plus automatic Reduce Motion release when explicitly selecting motion while Windows Animation Effects are disabled.
- Upgraded Windows toast suppression: WinRT `OnNotificationChanged` uses synchronous single-item `GetNotification(id)` and immediate `RemoveNotification(id)` on the callback thread with thread-safe `_seenIds` locking, accelerates WinRT fallback polling to `150 ms` whenever `Suppress Toast Popups` is enabled, speeds up Accessibility post-read dismissal (`120 ms` + `WindowPattern.Close()` fallback), and updates `Settings → System` with a clean Notification Access status card, collapsible diagnostics, and a 1-click Windows Do Not Disturb shortcut.
- Fixed missing body text on live Windows notifications: WinRT capture falls back across all `Visual.Bindings` (splitting single multi-line `<text>` payloads into `Title` + `Body` while preserving intentional line breaks); Accessibility capture prevents `FindNotificationSplitContainers` from falsely splitting internal header/body/footer groups of a single Windows 11 toast and adds `ValuePattern`/`TextPattern`/`Document`/`Edit` fallbacks.
- Fixed overlay scrollbar appear-then-disappear conflict and scrolling mechanics: `AutoFitNotificationCount` defaults to `false` so overflowing stacks stay retained and scrollable out of the box, with track PageUp/PageDown repeat buttons, active thumb-drag/hover protection, accurate `OuterMargin * 2` height subtraction, and top alignment during scrollable overflow.
- Fixed white-on-white / Aero2 light-themed right-click context menus and submenus by adding full themed `ContextMenu`, `MenuItem` (including `SubmenuHeader` popups), and `Separator` templates in `Theme.xaml` plus WCAG contrast-checked overlay menu resources.
- Fixed `HotkeyManager` `HwndSource.Dispose()` regression using a dedicated hidden message-only window (`HWND_MESSAGE`) and change-gated hotkey re-registration so saving settings no longer destroys `OverlayWindow`'s WndProc or causes drag/click-through deadlocks.
- Fixed systemic HiDPI physical-pixel vs WPF-DIP scaling bugs via `DpiCoordinateHelper` across `OverlayWindow` (hover bounds, fullscreen mode, monitor work areas, mixed-DPI multi-monitor seams, and Fixed Size recalculation on monitor moves), `App.xaml.cs` (settings popup placement), and `SettingsViewModel` (quick position presets, monitor moves, reset defaults).
- Fixed Undo stack trim loop past 50 edits reversing stack order; fixed duplicate keyword `ToDictionary` crash so multiple highlight/mute/narration rules can share a keyword across distinct app filters or scopes; fixed `GroupByApp` startup initialization; fixed `DayThemeName` defaulting to `"Light"` (with `"Windows Light"` alias).
- Fixed Presentation Mode friendly app matching (`PowerPoint` → `POWERPNT`, `Microsoft Teams` → `ms-teams`, `Google Meet` via window title), `Process` handle leaks, multi-monitor fullscreen detection, and manual-pause preservation.
- Fixed `HighlightBorderMode = Accent Side Only` highlighting only the left accent edge, restored live Highlight Preview updates, and upgraded `NotificationRuleMatcher.MatchesAppFilter` to word-bounded tokens and `*` wildcards (so `App Filter = X` no longer falsely matches `Codex`, `Firefox`, `Xbox`, or `Excel`).
- Fixed `NotificationListener` WinEvent hooks by splitting into targeted `EVENT_OBJECT_SHOW` and `EVENT_OBJECT_NAMECHANGE` hooks with `ShellHost` support, fixed WinRT `_seenIds` race, and added session-generation/shutdown guards.
- Fixed Hover-to-Pause preserving remaining expiry time, cancelled pending fade-out timers on dismiss/clear, fixed `IsExpiring` slide-out Storyboard targeting `TransformGroup`, synced live `PersistentNotifications`/background-image/narration-rule changes to visible cards, and hardened OBS Fixed Window mode, Search-safe auto-fit, external tray/overlay toggle sync, debounced save flushing on close/quit, closed `OverlayWindow` recovery, orphaned Focus Mode timer cleanup, and stale SAPI completion handling.

### Changed
- Moved size/fit/resize and fullscreen backdrop to Overlay, window interaction to Behavior, and content/display, stacked/banner controls and per-app tint to Appearance. Renamed theme sections Card Themes / Custom Card Themes; Layout retains monitor, position and snapping. Added `Alt+O` for Overlay and moved Profiles to `Alt+R`.
- Idle and banner settings round-trip through settings, profiles and JSON, with bounded import values and legacy defaults. Notification content remains RAM-only.
- Fixed `StartupSettingsMigrationHelper` resetting modern users who intentionally chose `MaxVisible = 3`, `Animation <= 300ms`, and `MaxHeight <= 480px` by gating legacy repair on schema version
- Fixed `SettingsWindow` color pickers leaking `WinForms.NativeWindow` WndProc subclasses, added dynamic Light/Dark DWM title bar, preserved native `Ctrl+Z`/`Ctrl+Y` inside `TextBox` controls, fixed non-destructive runtime High Contrast mode (no longer overwrites saved theme), added safe clipboard retry handling (`SafeClipboardHelper`), cached tray icons and fullscreen backdrop transforms, hardened SAPI desktop speech on a dedicated STA thread with COM RCW cleanup and rate-scaled preview timeouts, and added `try/catch` feedback + collision-safe/size-bounded asset import for custom sounds/icons/backgrounds
- **Milestone 12: Security Hardening & Code Quality**
- BackgroundImageService now resolves custom background files through the managed asset-path helper and keeps its transformed bitmap cache bounded during long styling sessions
- Startup `settings.json` loads and custom theme discovery now reject oversized (>1 MB) local JSON payloads just like the explicit import/profile paths
- SECURITY.md now distinguishes RAM-only notification title/body handling from the user-configured app-name metadata that can be saved in settings/profiles
- Public privacy docs now clarify that "RAM-only by default" reduces persistence, not exposure to sufficiently privileged local process-memory inspection
- Local MSIX signing now uses a dedicated non-exportable current-user certificate for the Notifications Pro publisher identity, reducing the chance of the active signing key being exported again from the normal workflow
- Path traversal validation in IconService — custom icon file paths validated to stay within AppData icons directory
- Settings import hardened with 1MB file size limit and numeric range clamping to prevent DoS/corrupt values
- Regex timeout (100ms) added to keyword matching in QueueManager to prevent potential UI hangs
- Safe hex parsing in ContrastHelper using TryParse instead of Convert.ToByte (prevents crash on malformed input)
- SetLastError=true added to HotkeyManager P/Invoke declarations for better error diagnostics
- Exception messages in NotificationListener status sanitized (type name only, no sensitive message text)
- Local release packaging workflow now takes the MSIX signing password from `NOTIFICATIONSPRO_PFX_PASSWORD` or a secure prompt instead of relying on a hardcoded secret
- Public-release cleanup removed tracked local build-error dumps and cleaned the public contributor/build/privacy docs for the open-source repo
- Local signing credential rotation follow-through — replaced the current-user MSIX signing certificate used by the maintainer-only packaging workflow and retired the previous local cert/PFX from the normal signing path

### Fixed
- Mouse-wheel scrolling now works across the overlay notification stack when cards overflow the max height, so scrolling over the cards no longer gets swallowed by the draggable overlay shell
- Added focused overlay mouse-wheel regression coverage, bringing the verified suite to 285 passing tests
- The Settings window no longer snaps back to the centre of the primary monitor when popup mode is open and a live setting auto-save runs; regular setting changes now leave the open shell where you placed it
- Settings-window placement is remembered again across popup/window reopen flows and popup-shell rebuilds, and popup resizes now stay on the current display instead of being re-centered
- Added targeted settings-window placement regression coverage, bringing the verified suite to 281 passing tests
- User-facing error dialogs no longer show raw exception messages for unexpected failures, narration preview errors, notification-access recovery failures, or background-image copy failures; they now show sanitized summaries with safe exception types only
- The tray Session Archive action now explicitly says it copies the archive to the Windows clipboard, aligning the menu wording with the actual behavior
- README install guidance now explains why the exported `.cer` currently shows `CN=LiamWytcherley` and makes it explicit that the release certificate is public-only and does not contain the private signing key
- Settings Window popup-mode theme sliders now raise the correct property-change notifications, so their live numeric readouts stay in sync while dragging opacity, surface, element, and corner-radius controls
- README install/privacy/accessibility copy was tightened for first-time public users, and the in-file release notes were reset to a fresh current baseline
- Public contributor docs now use explicit project-level `dotnet restore` / `dotnet build` / `dotnet test` commands instead of a broken root solution workflow
- Startup/privacy docs now match the packaged `StartupTask` behavior and the app's clipboard export disclosures
- IconService now rejects sibling-directory prefix escapes when loading custom icons, with targeted regression coverage
- The open Settings-window `UI Theme Preset` combo no longer writes `Windows Dark` back into the viewmodel while its option list is being refreshed during profile loads or settings imports, so named UI theme presets now survive real profile switching with the Settings window open
- Added bound-combobox regression coverage for Settings-window theme preset profile load and import paths, bringing the suite to 267 passing tests
- Popup-mode profile switching now suppresses the eager live Settings-window refresh while profiles/imports are being applied, then performs a single rebuild after the final resolved theme state is synced, so the popup shell no longer stays visually stuck on the previous profile
- Named Settings Window themes now restore correctly when loading saved profiles or importing settings in popup mode, so switching back to an earlier profile no longer leaves the popup UI stuck on the previous theme or a stale serialized palette
- Added named-theme regression coverage for popup-mode profile switching and settings import, bringing the suite to 265 passing tests
- Settings-window theme selection now applies the full UI theme state instead of only the color palette, so profile switching and settings export/import keep the expected settings-window background theme, opacity, and corner-radius treatment instead of drifting back toward defaults
- Live profile switching and imported settings now also reapply the already-open Settings window shell correctly, so saved popup/window mode, popup auto-close behavior, and custom settings-window accent/theme state no longer stay stuck on stale UI chrome after switching
- Changing the Settings Window UI theme while the window is already open in popup mode no longer crashes the app; popup-shell properties are now only applied during initial shell creation or explicit popup/window-mode switches
- Switching back to an earlier saved profile in popup mode now forces the Settings Window popup shell to rebuild after the profile/import apply path, so the popup UI theme no longer stays stuck on the previous profile's visuals
- Settings/profile/export pipeline audit tightened the shared snapshot path, and settings-window theme copy helpers now carry the full retained UI theme state when overlay themes are applied without linking
- Test hardening now exercises the animation-style/easing normalization helpers and the managed-asset path sanitizer directly, reducing the chance that future animation, export/import, or profile changes silently drift out of sync
- Top-right and other non-bottom overlay placements now keep their original vertical anchor even when the card stack temporarily hits the monitor-height limit, so expiry removals no longer snap the overlay down to the bottom edge or reverse the stack direction
- `Suppress Toast Popups` now removes WinRT toasts before forwarding the captured notification to the overlay queue, reducing the visible system-toast flash when suppression is enabled
- Notifications Pro now ignores its own startup/self notifications during capture, preventing the app’s tray balloon from being mirrored back into the overlay as a non-actionable first-launch card
- Standard animation settings now round-trip through defaults, JSON import/export, and profile save/load, and legacy `FadeOnlyAnimation` installs migrate cleanly into the new animation-style model
- Managed custom sound/icon/background references now serialize as relative Notifications Pro asset paths in settings export/profile JSON, while runtime load resolves them back to local AppData paths and rejects out-of-root custom sound references
- Filtering now uses stacked single-column rule editors in compact popup mode, so highlight/mute/narration rules no longer rely on cramped multi-column rows or truncated action buttons
- Highlight tint now composes beneath the notification content/background layers instead of washing over the text, improving readability on highlighted cards
- Settings slider tracks now use a stronger visible rail, making highlight and other dense-card sliders readable again on darker surfaces
- Non-critical helper copy was moved out of the Filtering layout and related dense settings sections into tooltips, keeping the cards cleaner without dropping the guidance
- Filtering highlight styling no longer reuses the normal card-border width implicitly; highlighted notifications now have an explicit highlight border-width control and resolved per-notification highlight styling in the overlay
- Saving a profile now flushes the current debounced settings state first, so newly edited filtering rules, settings-window state, and other in-flight changes are not lost in saved profiles
- Existing highlighted cards now update live when you change highlight rules, tint opacity, or highlight animation settings instead of waiting for a brand-new notification
- Highlighted cards no longer lose their left-edge frame when the accent stripe is disabled, and the tray About dialog now reports the current `GPL v3` license text
- Loading a named profile or tray-applied theme now preserves the full settings-window palette/opacity state and refreshes the settings UI immediately instead of reverting to a preset snapshot
- Settings regression hardening now covers moved settings through the `SettingsViewModel` save path, reset defaults, settings export/import, profile round-trips, and shared settings-tab navigation header matching so future IA cleanup is less likely to drift silently
- Fresh installs now enable the styled overlay scrollbar by default again, while still only surfacing it when the retained cards actually overflow the overlay height
- Startup defaults repair now follows settings schema version `5`, so installs that were already stamped during the earlier broken migration still self-correct from the old `3` visible notifications / `0-300ms` animation / `480px` height startup state on their next launch
- Overlay hit-testing now treats the real scrollbar and search controls as client input regions, so the scrollbar can be clicked and dragged normally without sacrificing drag-anywhere behavior on the rest of the overlay
- Overlay scrollbar toggling now updates the live overlay correctly, and the enabled state keeps the themed scrollbar visible instead of relying on WPF `Auto` visibility
- Overlay scrollbar polish — the idle `Waiting for notifications...` placeholder no longer shows the themed scrollbar, the overflow affordance now explains that scrollbars only apply to currently visible cards, and `Preview Voice` now uses app-focused sample wording instead of build/release phrasing
- Overlay scrollbar visibility now follows real visible-card overflow instead of merely the toggle state, so enabling the feature no longer suggests that discarded `+N not shown` items are scrollable later
- Startup settings persistence now uses a one-time schema migration for legacy installs, so older `3`-visible / `300ms` / `480px` defaults upgrade once instead of resurfacing on later packaged launches
- Apps tab per-app override cards were rebuilt into a cleaner aligned form layout, and app-specific background overrides now show a short status label with the full path moved into the tooltip
- App-specific card background status text now sits vertically centered in its field instead of hugging the top edge
- Accessibility voice-picker guidance no longer sits inline in the control flow; the Windows voice-exposure explanation now lives in the relevant tooltip instead
- README setup guidance now documents Windows notification setup, browser-app/PWA workflows, and the current rule-only narration path, and the placeholder screenshots section was removed for this release
- Filtering > Narration Rules now includes an explicit `Only speak matching rules` toggle that mirrors the Accessibility narration-trigger mode, so rule-gated speech is discoverable where narration rules are actually configured
- Accessibility disclosure cleanup — built-in narration and Voice Access transparency/privacy copy now lives in the relevant tooltips instead of occupying the main control flow on the Accessibility tab
- Replaced the broken HTML placeholder at `Fonts/OpenDyslexic-Regular.otf` with the real font binary so the OpenDyslexic preset is shippable again
- Spoken notifications now support an explicit `Only Matching Narration Rules` trigger mode, so narration rules can gate speech cleanly without forcing you to disable the normal global narration path by hand
- Spoken voice enumeration now merges the Windows app speech voice list with the desktop speech voice list, so Notifications Pro shows more of the voices actually usable on the machine instead of only the WinRT subset
- Packaged MSIX builds no longer force the fallback unpackaged AUMID at startup, avoiding split Windows notification identities that could stop live notification capture after updates
- Apps tab per-app background path display now uses an explicit one-way binding, preventing the `BackgroundImageDisplay` read-only property from crashing the settings window when the tab refreshes or a test notification is sent
- Apps tab combo-box and command bindings now resolve through the settings window directly, preventing the tab from throwing repeated WPF binding errors when opened
- Restored the stable single-panel UX by removing the experimental routing/lane model from the shipped codepath and reintroducing the newer useful features directly on top of the original overlay flow
- Filtering now supports field-scoped and app-filtered highlight/mute/narration rules without changing the core built-in narrator behavior that was already working
- Appearance now supports local image-backed notification cards again, and the settings preview reflects the same image-backed card mode
- Background-image editing now follows the original single-column settings rhythm, with portrait-safe fit modes, content-vs-full-card coverage, and single-line banner mode intentionally kept solid-color for readability
- Default-value drift resolved across `AppSettings`, the settings viewmodel, tests, docs, and `settings.example.json`, so first-run/reset defaults now consistently use 40 visible notifications and 1200ms animation speed
- Overflow summary semantics corrected so skipped notifications are reported honestly as `not shown` instead of behaving like a hidden expandable queue
- Settings-window programmatic tab navigation now resolves the real tab labels again after the left-nav header rework
- Spoken-content fallback now uses the available title/body text if a notification is missing the exact field combination you selected
- Spoken-notification pause/resume now follows the real app pause state, including tray, hotkeys, and CLI paths
- Live notification recovery now has a manual capture-mode override and automatically drops back to accessibility capture if WinRT seed/poll fails at runtime
- Spoken notifications no longer replay cards that already finished speaking when a new notification arrives while multiple cards are visible
- Settings tab organization pass — moved misplaced controls into logical tabs so styling, behavior, filtering, layout, streaming, accessibility, and system actions are no longer split across unrelated sections
- Text alignment now renders correctly in stacked cards, compact banners, wrapped banners, and the settings live preview
- Text alignment settings now persist correctly across save/load and export/import again
- Global hotkey editor now exposes the three implemented shortcuts (Show/Hide Overlay, Dismiss All, Toggle DND) instead of broken non-existent bindings
- Hotkey registration failures are now surfaced in Settings > Accessibility when a combo is invalid or already taken
- Help tab references now match the current tab layout and control locations
- Quiet Hours and Burst Limiting moved into Behavior so suppression scheduling and flood protection sit with other runtime behavior controls instead of the Filtering tab
- Per-app presentation overrides moved into a dedicated Apps tab, and the "Settings for this app" shortcut now lands there instead of Filtering
- Spoken-notification selectors no longer render with the extra left indentation that made the section look misaligned
- Notification cards now expose meaningful Windows UI Automation names instead of the raw model class name
- Memory leak: timestamp DispatcherTimer in OverlayViewModel now stored as field and stopped on cleanup

### Added
- **Milestone 20: Single-Instance CLI, Collapsible Rules, Themeable CheckBoxes & Multi-Agent Sync**
- Added single-instance enforcement (`Local\NotificationsPro_SingleInstance` Mutex) with named-pipe CLI forwarding (`--pause`, `--resume`, `--theme`, `--send-test`, `--hide`, `--show`, `--show-settings`) to the running instance
- Added per-rule `Break through Pause & Quiet Hours` (`BreakThroughDnd`) option on Highlight Rules so critical alerts can break through Focus Mode / Pause and Quiet Hours while respecting explicit app/keyword mutes
- Added custom dark/light/HC-themed `CheckBox` control style, dynamic `ToggleSwitch` accent animation (no longer hardcoded to default blue), theme-aware `FocusIndicatorBrush`, `TextBox` placeholder prompts, WCAG auto-contrast `Header Chip` text, collapsible summary cards for Highlight/Mute/Narration rules, slimmer 176px settings sidebar, distinct Accessibility icon, real `Alt+key` tab mnemonics across all 12 tabs, friendly `OpenDyslexic (Bundled)` font label, live `AccentThickness` in settings preview, delete confirmations for custom themes/profiles, preserved selected tab across Popup↔Window/profile rebuilds, pre-filtered `Settings for <app>` routing, and incremental Apps/Muted list refresh
- Added `scripts/check-repo-sync.ps1` mechanical repo sync check, standardized `AGENTS.md` / `CLAUDE.md` / `REPO_MAP.md` / `docs/PLAN.md` (`Active Handoff`) for Antigravity, Claude Code, Codex, and Grok, and added `Milestone20RegressionTests.cs`
- Added regression coverage for settings-window theme preset application plus live profile/import application of settings-window palette, accent, opacity, corner-radius, and display-mode fields, bringing the suite to 262 passing tests
- Added direct regression coverage for animation helper normalization and managed asset portability/security paths, bringing the automated suite to 256 passing tests
- Standard entrance animation styles in `Behavior > Animations` — notifications can now use `Slide + Fade`, `Slide`, `Fade`, `Drift + Fade`, `Zoom + Fade`, or `Pop`, while directional styles still respect the explicit motion-direction selector
- Filtering tab redesign — highlight defaults are now separated from the rule list, the preview CTA is a smaller accent action, and highlight/mute/narration rules share a cleaner repeated-card layout
- Highlight rules now support per-rule animation, border mode, tint opacity, and border width overrides, plus per-rule preview buttons and in-place keyword editing
- Added profile-round-trip regression coverage for filtering/style settings, including rule overrides and compact settings-window mode
- Memory leak: OverlayWindow now unsubscribes from SettingsChanged event on close (prevents GC retention)
- Crash guard: 0-monitor fallback in popup positioning handles empty Screen.AllScreens safely
- Event leak: SystemParameters.StaticPropertyChanged handler properly unsubscribed on app exit
- Resource leak: HwndSource properly disposed in HotkeyManager.Unregister()
- Legacy settings/import files that predate `CardBackgroundMode` now upgrade correctly to image-backed cards when they already contain a card background image path, instead of silently normalizing back to `Solid`
- Filtering now includes a `Send Highlight Preview` action that injects a local highlighted test notification so highlight colour, border mode, and animation styling can be checked immediately
- Highlight effect controls in `Filtering` — highlighted cards now support configurable tint opacity, `Full Border` / `Accent Side Only` / `No Border` framing, and optional `Flash`, `Pulse`, or `Shake` emphasis
- Entrance animation easing selection in `Behavior` — overlay card motion can now use `EaseOut`, `Bounce`, `Elastic`, or `Linear`
- Retained-notification capacity now scales up to `1000` cards, while anything beyond the selected retained limit still stays privacy-safe as `+N not shown`
- Appearance now includes overlay scrollbar style controls for track color, thumb color, hover color, inset padding, and corner radius, and overlay themes now carry those scrollbar visuals with the rest of the overlay palette
- Appearance now includes a card-to-scrollbar gap control so the themed scrollbar can be visually separated from stacked notification cards without changing the card padding itself
- Overlay scrollbars now default to on for fresh settings while still staying hidden until the retained cards actually overflow the overlay height
- `Refresh Voices` action in Accessibility so the narration voice picker can be rescanned without reopening the app after Windows voice changes
- Settings IA polish pass — `Persistent Notifications` and `Auto-Duration` now live in `Behavior`, app-specific narration moved into `Apps`, overlay window interaction moved into `Layout`, quick tips moved into `Settings Window`, and `System` now includes a `Run Capture Diagnostic` action
- Apps tab management tools — per-app override search, `Only modified` filtering, `Read aloud` checkboxes, and one-click `Clear Overrides`
- Advanced image treatment controls — card backgrounds and fullscreen backdrops now expose `Saturation`, `Contrast`, `Black & White`, and portrait-safe `Vertical Focus`, and card backgrounds now use an explicit `Solid / Image` mode
- Single-panel social/tooling workflow guides in `README.md` for Notifications Pro itself, X, other social platforms, and common notification-heavy tools such as Codex and Antigravity
- System > Settings Experience > Show Quick Tips toggle for the first-run settings guidance banner
- App grouping customization — grouped notifications can now render as `Framed Group`, `Header Chip`, or `Minimal Label`, with optional visible-count labels and styling that follows the existing appearance theme controls
- Overflow badge recovery affordance — clicking the `+N not shown` summary now offers to raise the visible-notification limit for future cards, while clearly disclosing that skipped content was not retained
- App-specific card background overrides in the new Apps tab, so selected apps can use their own local card artwork without introducing multi-panel routing
- Fullscreen backdrop images with local asset browsing and fit controls, so fullscreen monitoring mode can use either a solid tint or a chosen image
- Expanded spoken notification combinations — Added Title Only, Title + Body, Body + Timestamp, and Title + Timestamp to the Accessibility narration selector
- Per-app spoken notification controls — Accessibility now lets you keep per-app `Read aloud` checkboxes on/off so narration can stay on globally without reading every source aloud
- Built-in spoken notifications — Accessibility tab now includes an on/off narration toggle with Body Only vs Title + Body + Timestamp modes, installed voice selection, rate/volume controls, and an in-app Preview Voice button
- Help/privacy disclosure for spoken notifications — Help tab and README now explain that spoken audio is audible to nearby people, stays RAM-only, and does not keep overflow text for later playback
- Microsoft voice setup guidance — Help now links directly to official Microsoft pages for installing and choosing supported Windows voices, and external Help hyperlinks now launch correctly
- Tray About dialog detail upgrade — About now reports the full installed package version, package identity, listener status, runtime version, and install path
- **Milestone 13: Functionality & UX Improvements (Essential)**
- About dialog in tray menu — shows version, listener mode (WinRT/Accessibility), .NET version, license, and GitHub link
- Listener health status in tray tooltip — "Listening via WinRT/Accessibility" with paused/click-through indicators
- WinRT auto-retry — retries WinRT initialization every 60s when using accessibility fallback, auto-upgrades when access granted
- Streaming preset button — one-click "Apply OBS Streaming Preset" enables chroma key (green), fixed window mode, and per-app tinting
- Keyboard shortcut hints in tray menu — Show/Hide Overlay and Pause items display assigned hotkey combos when global hotkeys are enabled
- Microsoft Voice Access card labels — opt-in Accessibility setting offers Off, Body Only, or Title + Body + Timestamp label modes for visible notifications, with privacy disclosures in the app Help
- In-app notification access recovery — System tab now shows live capture status plus Open Windows Notification Access and Retry Access Check controls
- **Milestone 13: High Value UX Improvements**
- Copy All to Clipboard — right-click overlay context menu copies all visible notifications as text
- "Settings for [app]..." — right-click card context menu opens settings Filtering tab for quick per-app configuration
- Position + Size tabs consolidated into single "Layout" tab (Monitor, Quick Position, Size, Fullscreen Overlay, Snapping)
- **Regex keyword matching** — per-keyword ".*" toggle treats the keyword as a regex pattern (supports highlight and mute keywords, with timeout protection and invalid-regex safety)
- **Overlay search/filter** — right-click "Search..." on overlay toggles a search bar that filters visible notifications by text content (app name, title, body)
- **Session-only notification archive** — opt-in RAM-only archive (Settings > System) keeps up to 1000 notifications in memory for the current session. Never persisted to disk. Explicit archive-copy actions are available in the tray menu and settings when you want to hand that text to the Windows clipboard.
- 8 new unit tests: regex mute/highlight matching, invalid regex safety, session archive enable/disable/max items/RAM-only
- Version info added to project (v1.0.0)
- SECURITY.md — privacy guarantee, security design, threat model, vulnerability reporting instructions
- CONTRIBUTING.md — code conventions, privacy rules, submission checklist
- .gitattributes — line ending normalization for source and binary files
- **Per-keyword highlight colors** — each keyword can have its own highlight color with per-keyword color picker in Filtering tab
- **Comprehensive UI/UX polish pass (21 fixes)**
  - Settings window default height reduced (760→680) for better fit on 1080p
  - Section header margins increased for clearer visual separation between sections
  - Setting label top margin increased for better vertical rhythm
  - Setting description bottom margin reduced to tighten spacing
  - Color picker standardization: all swatches 28×28, all Pick buttons labeled, all hex inputs live-update
  - Toggle row spacing tightened (12px→8px bottom gap)
  - Redundant section header self-tooltip removed
  - Custom theme Delete button now labeled (was cryptic "X")
  - List item button sizing standardized across all tabs (Remove=72px, Add=110px)
  - List item row margins unified to 6px
  - Add-keyword input row margins made consistent
  - Redundant "Quick Position" label removed (section header suffices)
  - Conditional sub-settings now visually indented 12px for hierarchy
  - Help tab grid columns unified to 180px width with consistent row spacing
  - Help tab expanded: Settings Overview section, extra troubleshooting entries, hotkey format guidance
  - Overlay default width reduced (380→340) and max height (600→480) for smaller displays
  - Tab panel corner radius unified to 8px (was 10px) matching control radius
  - Tab content top padding reduced for tighter first-section clearance
  - UI Styling color picker spacing reduced (12px→4px between rows)
  - ComboBox bottom margins standardized to 0px

### Previously added
- **Milestone 9.5: Enhanced Settings, Sounds, Icons & Theming**
- Width text input box next to overlay width slider in Position tab for precise pixel entry
- Accessibility master toggle — one-click enable of all recommended accessibility settings (persistent notifications, reduce motion, high contrast, text scaling, spacious density)
- Accessibility tab descriptions explaining what each section does and why
- Fullscreen overlay mode — expands overlay background to fill entire screen with configurable opacity
- Settings window dynamic theming — Dark/Light/System mode selector with DynamicResource conversion for live theme switching
- SettingsThemeService for runtime Application.Resources brush updates
- Settings window custom color pickers for background, surface, text, accent, and border colors
- Overlay scrollbar controls — show/hide toggle, width slider (4-20px), opacity slider
- Toast suppression — removes Windows toast popups after capture (per-notification, safe on exit, WinRT only)
- Settings window display mode — Window (normal) or Popup (floating above taskbar, ToolWindow style, optional auto-close on deactivate)
- Per-app notification sounds — master toggle, default system sound selector (None/Asterisk/Beep/Exclamation/Hand/Question), per-app overrides
- SoundService for system sounds and custom WAV playback
- QueueManager.NotificationAdded event for sound/icon integration
- Per-app notification icons — 10 built-in vector geometry presets (Bell, Megaphone, Star, Warning, Info, Heart, Lightning, Fire, Chat, Checkmark)
- IconService for per-app icon resolution with in-memory cache (RAM only, privacy safe)
- IconPreset model with built-in WPF geometry paths
- AppIconConverter for XAML multi-value binding icon resolution
- Icon size slider (16-48px) and default icon preset selector in Appearance tab
- Custom sound upload — browse for WAV files, copies to AppData sounds directory
- Custom icon upload — browse for PNG/JPG/ICO files, copies to AppData icons directory
- Test Sound button next to default sound selector for preview
- Per-app sound and icon assignment UI in Filtering tab (dropdown per seen app)
- Fullscreen overlay background color picker (configurable backdrop color in addition to opacity)
- Settings popup mode now positions precisely above system tray notification area via Win32 FindWindow/GetWindowRect
- Popup mode now uses borderless window (no title bar) at 70% screen height, fixed above system tray
- Fullscreen overlay mode now uses the selected monitor index instead of current window position
- Fullscreen mode properly saves/restores overlay position and size when toggling
- Show/hide preview card toggle in settings header
- New "UI Styling" tab — consolidates settings window theme, display mode, and custom color controls
- First-run tip bar now respects light mode (uses DynamicResource instead of hardcoded color)
- Light mode colors improved for better contrast (buttons, borders, text readability)
- Settings window and theme customization options moved out of Themes and Behavior tabs into dedicated UI Styling tab
- Fullscreen overlay section moved from Behavior tab to Position tab for better logical grouping
- 9 settings window color properties on ThemePreset for theme-aware settings window colors
- Light theme preset includes light settings window colors
- 16 new unit tests covering M9.5 AppSettings defaults, clone, deep-copy PerAppSounds/PerAppIcons, JSON round-trip, IconPreset, SoundService, QueueManager NotificationAdded event, ThemePreset settings colors
- **Milestone 10: Streaming & Presentation**
- Chroma key background — toggle a solid green/blue/magenta background on the overlay for OBS chroma key capture
- Chroma key color presets (Green, Blue, Magenta) and custom color picker in Streaming tab
- OBS-friendly fixed window mode — locks overlay to a fixed width/height for clean OBS window capture
- OBS fixed width slider (200–7680) and fixed height slider (200–4320)
- Presentation mode — auto-enables DND when a configured fullscreen app is detected (polls every 3s)
- Default presentation apps: PowerPoint, Zoom, Google Meet, Microsoft Teams (user-configurable list)
- Add/remove presentation apps from Streaming tab
- Per-app color tinting — subtle deterministic background tint per source app using FNV-1a hash (10-color palette)
- Per-app tint intensity slider (5%–40%)
- AppTintHelper utility for deterministic app-to-color mapping
- FullscreenHelper utility using Win32 GetForegroundWindow + GetWindowRect for fullscreen detection
- AppTintBrushConverter (IMultiValueConverter) for XAML card background blending
- New Streaming tab in Settings window (between Position and Accessibility)
- 13 new unit tests covering M10 AppSettings defaults, clone, deep-copy PresentationApps, JSON round-trip, AppTintHelper determinism/distribution/edge cases, FullscreenHelper
- **Milestone 9: System Integration & Multi-Monitor**
- Start with Windows toggle — adds/removes registry Run key (HKCU\Software\Microsoft\Windows\CurrentVersion\Run)
- Startup registry state synced on app launch to ensure consistency
- Multi-monitor picker in Position tab — ComboBox populated with detected monitors (resolution + primary label)
- "Move" button moves overlay to the selected monitor (top-right position)
- "Refresh" button re-detects connected monitors without restarting
- Position presets (top-left, top-center, etc.) now target the selected monitor instead of the current one
- Monitor section and Startup section added to Settings > Position tab
- StartupHelper utility for safe registry read/write/delete of Run key
- 7 new unit tests covering M9 AppSettings defaults, clone, JSON round-trip, StartupHelper, and MonitorInfo
- **Milestone 8: UX Polish & Settings Enhancements**
- Inline live preview card in settings window — always-visible sample notification that updates in real-time as you change colors, fonts, and shape
- Empty overlay ghost card — low-opacity "Waiting for notifications..." placeholder when no cards are visible
- First-run tray balloon tip on first launch ("Notifications Pro is running. Right-click the tray icon for settings.")
- First-run tip bar in settings — dismissable info bar with drag and Ctrl+T hints (tracks HasShownWelcome)
- Confirm before "Reset to Defaults" — MessageBox confirmation prevents accidental resets
- "Saved" micro-feedback — brief "Saved" label appears next to "Changes are saved automatically" after each save (1.5s auto-hide)
- Remember settings window position between opens (SettingsWindowLeft/Top in AppSettings)
- Ctrl+T keyboard shortcut to send test notification from the settings window
- Checkmarks on tray menu toggle items (Pause, Always on Top, Click-Through) for quick visual state
- Tray icon dimmed/monochrome variant when notifications are paused
- Tray icon notification count badge (red badge with active card count in bottom-right)
- 9 new unit tests covering M8 AppSettings defaults, clone, JSON round-trip, icon variants, and empty queue state
- **Milestone 7: Accessibility & Inclusivity**
- Persistent notification mode — notifications stay visible until manually dismissed (no auto-expiry timer)
- Auto-duration by content length — configurable base seconds + per-line seconds for longer notifications
- Extended notification duration slider max from 30s to 120s
- Respect Reduce Motion — auto-disables slide animations when Windows "Reduce Motion" setting is active (on by default)
- Respect High Contrast — auto-applies built-in High Contrast theme when Windows HC mode activates (on by default)
- Respect Text Scaling — scales overlay font sizes to match Windows accessibility text size setting
- Global hotkeys — system-wide keyboard shortcuts via Win32 RegisterHotKey for toggle overlay, dismiss all, toggle DND
- Hotkey configuration UI with customizable key combo text fields (e.g. Ctrl+Alt+N)
- Information density presets: Compact (tighter), Comfortable (default), Spacious (larger) — one-click bundles
- Color-Blind Safe built-in theme using Wong palette (7th built-in theme, WCAG AA compliant)
- WCAG 2.1 contrast ratio helper (ContrastHelper) with relative luminance, ratio calculation, and level grading
- WCAG contrast XAML converters (WcagContrastTextConverter, WcagContrastColorConverter) for future inline labels
- Keyboard focus indicators on PrimaryButton, SecondaryButton, ToggleSwitch, Slider, and ComboBox control templates
- Minimum 44dp click target size on toggle switches for motor accessibility
- AutomationProperties on overlay window (Name, LiveSetting=Assertive) for screen reader compatibility
- New Accessibility tab in Settings window consolidating timing, system integration, hotkeys, and density controls
- 24 new unit tests covering ContrastHelper, QueueManager persistent/auto-duration, HotkeyManager parsing, accessibility defaults, and Color-Blind Safe theme WCAG compliance
- InternalsVisibleTo added to project for test access to internal APIs
- **Milestone 6: Themes & Profiles**
- 6 built-in theme presets: Dark Purple (default), Dark Neutral, Light, Frosted Glass, High Contrast, Minimal
- One-click theme apply sets all visual properties (colors, opacity, corner radius, accent, border) at once
- Custom theme support: save current settings as a named theme, load/switch/delete custom themes
- Custom themes stored as individual JSON files in %AppData%\NotificationsPro\themes\
- Export full settings to a shareable JSON file via Save dialog
- Import settings from a JSON file via Open dialog
- Theme quick-switch submenu in tray menu (built-in + custom themes, dynamically populated)
- New Themes tab in Settings window with built-in theme grid, custom theme management, import/export
- ThemePreset model captures visual-only properties (doesn't overwrite behavior/position/filtering)
- ThemeManager service for custom theme persistence with file name sanitization
- 15 new unit tests covering ThemePreset (apply, round-trip, built-in validation) and ThemeManager (save/load/delete, import/export, corruption handling)
- **Milestone 5: Filtering & Smart Control**
- Per-app muting: mute/unmute apps from card context menu, tray Quick Mute submenu, or new Filtering settings tab
- Keyword highlighting: notifications matching configured keywords get a colored accent stripe (configurable highlight color)
- Keyword muting: silently suppress notifications containing configured keywords
- Quiet hours / Do Not Disturb: auto-suppress notifications between configurable start and end times (handles midnight wrapping)
- Burst rate limiting: auto-suppress when N+ notifications arrive within a configurable time window
- Focus mode: timed pause from tray menu (15/30/60 min) with live countdown and auto-resume
- New Filtering tab in Settings with per-app mute toggles, keyword management, quiet hours, burst limit controls
- Quick Mute App submenu in tray menu populated from seen apps this session
- "Mute [AppName]" / "Unmute [AppName]" option in card right-click context menu
- SeenAppNames tracking (RAM only, never persisted — privacy safe)
- 10 new unit tests covering mute, highlight, keyword, quiet hours, and burst filtering
- Slide-in direction setting: notifications can now enter from Left, Right, Top, or Bottom (Behavior > Animations)
- Click to dismiss: click any notification card to immediately remove it
- Hover to pause: mouse over the overlay pauses all expiry timers; moving away resumes them
- Right-click context menu on cards: Dismiss, Copy Text, Clear All
- Context menu themed to match current overlay colors (background, text, border)
- "Clear All Notifications" tray menu item to remove all visible cards at once
- Optional relative timestamps on notification cards ("just now", "2m ago") with 15-second refresh
- Show Timestamp toggle in Settings > Behavior > Content
- Per-field font size controls: independent sliders for App Name, Title, and Body text
- Per-field font weight controls: independent dropdowns for App Name, Title, and Body text
- Card border controls: toggle, color picker, and thickness slider (Appearance > Card Border)
- Accent stripe controls: toggle to show/hide and thickness slider (Appearance > Accent Stripe)
- Card gap slider to control vertical spacing between notification cards
- Outer margin slider to control spacing around the card area inside the overlay
- Deduplication controls: on/off toggle and adjustable time window (Behavior > Deduplication)
- Overflow badge now inherits card theme colors (background, text, font, corner radius)
- Tray menu toggle for click-through mode ("Disable Click-Through (Allow Dragging)")
- Click-through state surfaced in tray tooltip for faster troubleshooting
- Behavior settings for:
  - max visible notifications (1-40)
  - per-field display toggles (app name, title, body)
- In-memory notification model now carries source app name separately from title/body for richer card layout
- One-line banner mode toggle for compact, long-strip notification cards
- Settings color picker buttons for title/body/app/background/accent colors
- Dedicated app-name color setting (separate from notification title/body colors)
- Settings header now shows the app's tray icon for stronger visual identity
- Optional manual overlay edge resize (left/right) with persisted width
- Per-field stacked-mode line count controls (app name, title, body)
- Tray quick toggle for Always on Top
- Stacked-mode "Limit Text Lines (Truncate)" toggle for full wrapped text when disabled
- Stacked-order toggle so notifications can flow newest-on-top or newest-on-bottom
- Single-line "Wrap Banner Text" toggle for preserving long banner text on smaller screens
- Single-line wrapped banner "Max Lines" setting to control card height/density
- Single-line "Auto Full-Width Banner" toggle for near edge-to-edge monitor-width banners
- Position preset buttons (top/side anchors) in Settings > Position
- Overlay-width preset buttons for 1080p, 2K, 4K, and 8K display classes
- Overlay-height preset buttons for 1080p, 2K, 4K, and 8K display classes

### Changed
- Default dark palette updated to a Windows-style neutral look (overlay cards, settings UI defaults, and tray menu colors)
- Default built-in theme changed from purple-centric to `Windows Dark`; previous purple look remains available as `Dark Purple`
- Settings popup placement now anchors to the same toast corner used by Windows notifications on the taskbar monitor
- UI Styling now surfaces all settings-window color channels (surface light/hover + secondary/muted text in addition to existing fields)
- Settings window navigation switched to a left-sidebar layout for more reliable section access in popup mode
- Settings display mode default changed to `Popup` for new installs and reset-to-defaults flows
- Theme application now targets overlay visuals by default; settings-window theming can optionally be linked via `Link Overlay Theme to UI Theme`
- Overlay theme controls moved into `Appearance`; the `Themes` tab was repurposed to `Profiles` (full settings import/export)
- UI Styling theme selector now supports explicit presets: `Windows Dark`, `Windows Light`, `High Contrast`, `System`, and `Custom`
- Timestamp controls now support display mode (`Relative`, `Time`, `DateTime`) and adjustable timestamp font size
- Timestamp controls now also support independent font weight and color customization (with live preview)
- UI theme preset dropdown now mirrors overlay theme names (built-in + custom), plus `System` and `Custom`
- Timestamp appearance controls were moved to `Appearance` (Behavior now keeps only the show/hide toggle)
- Section headings across settings tabs are now rendered as boxed panels to improve scanability in long forms
- Default visible notification count increased from `3` to `15` (still user-configurable 1-40)
- Windowed settings mode now applies immersive dark title-bar styling to avoid light-gray native chrome
- Settings panel spacing refined (labels/controls/descriptions) to reduce cramped layouts
- Settings tab content top padding reduced and action-row spacing tightened for denser, cleaner scanning
- Position tab reorganized for clearer flow (monitor picker + action row, snapping section, 3x3 quick-position grid)
- Overlay size controls moved from `Position` into a dedicated `Size` tab
- Quick-position presets expanded to include bottom row and middle-center anchors
- App icon design updated to monochrome white badge with black `N` (purple removed) across tray/settings surfaces
- Respect Reduce Motion now keeps fade animations active while removing directional movement (fade-only fallback)
- First-run tips and tray welcome copy updated for current feature set (navigation, theme linkage, shortcuts)
- All StaticResource brush references in Theme.xaml and SettingsWindow.xaml converted to DynamicResource for runtime theme switching
- Settings window styles (buttons, toggles, sliders, combos, tabs, scrollbars, tooltips) now respond to theme changes at runtime
- Overlay scrollbar width and opacity now configurable from Appearance tab (was fixed at 14px)
- NotificationListener constructor now accepts SettingsManager for toast suppression access
- Overlay card template now uses a two-column grid layout (icon + content) when icons are enabled
- CLAUDE.md updated to allow optional per-app icons (user-configured, not from notification content)
- Built-in theme count increased from 6 to 7 (added Color-Blind Safe)
- Notification duration slider maximum extended from 30s to 120s for accessibility
- Existing "Font Size" and "Font Weight" labels renamed to "Body Font Size" and "Body Font Weight" for clarity
- ShowBorder default changed to false (border is now opt-in)
- BorderColor default changed from accent purple (#7C5CFC) to subtle dark (#363650)
- ScrollViewer max height in overlay now bound to OverlayMaxHeight setting (was hardcoded 600px)
- Accessibility fallback now listens to a broader WinEvent range and uses shell-host + toast-size heuristics instead of strict class/object filters
- Overlay drag path now retries HWND hook attach on load and keeps a WPF `DragMove` fallback if hook attachment is unavailable
- Overlay cards now apply configured line spacing to both title and body text for readability
- WinRT + accessibility text shaping now separates app name from content more reliably before rendering
- Font size range increased (up to 56px) for accessibility
- Animation controls expanded with fade-only mode and a wider speed range (0-1200ms)
- Settings save path now preserves live manually-resized overlay width unless width control was explicitly changed
- Overlay snapping/clamping now uses the active monitor work area instead of primary-only metrics
- Overlay scroll behavior now auto-shows vertical scrolling only when content exceeds Max Overlay Height
- Settings window now uses the same generated tray icon in the window title-bar icon slot
- One-line banner text shaping now prioritizes preserving title context before body preview
- Visible notifications range increased from 1-8 to 1-40
- Preview/test action now applies pending settings immediately before enqueuing preview cards
- Max Overlay Height range increased from 1200px to 4320px for high-resolution displays
- Overlay Width range increased from 1400px to 7680px for high-resolution displays

### Fixed
- Overlay theme application now explicitly preserves the current settings-window theme/palette when link mode is disabled
- Primary button text readability in high-contrast UI themes by auto-selecting black/white foreground against accent color
- Fullscreen overlay no longer stops above the taskbar; it now uses true monitor bounds without work-area clipping
- Popup mode position regression: saved normal-window coordinates no longer override popup placement
- Popup-mode section navigation reliability improved by replacing fragile horizontal tab-strip scrolling with a sidebar
- Filtering tab per-app sound/icon row clipping by switching to a stacked control layout
- Keyword/presentation list action buttons no longer clip text (`Add Keyword`, `Add App`, `Remove`)
- Drag lockout diagnosability: click-through state is now obvious and quickly reversible from tray menu
- Accessibility mode diagnostics now report captured/candidate/event counters to show whether shell events are being seen
- Accessibility fallback notification extraction now detects Pane/Group/ListItem split containers and prevents occasional merged browser-hosted toasts (e.g., Reddit + X in Chrome)
- Notification body text visibility bug (body was bound through a boolean converter incorrectly)
- Faint transparent panel under cards and persistent tiny scrollbar artifacts in the overlay
- Expiry removal now respects animation disablement (instant removal when animations are off)
- Single-line mode regression where changing font size could revert overlay width
- Stacked-mode readability issue where users could remain effectively constrained to one-line cards after leaving single-line mode
- Snap-to-edge behavior failing on secondary monitors
- Long stacked notifications appearing cut off because overflow had no visible scroll affordance
- Click-through mode intercepting mouse hit-tests instead of fully passing through
- Right-edge anchoring during width changes could drift off the monitor edge in banner mode
- Overlay max-height behavior now clamps against monitor work area to avoid off-screen clipped cards
- Overlay scrollbar usability at large font sizes improved (wider scrollbar + explicit content scrolling)
- Overlay now constrains internal scroll region to effective monitor-aware max height, preventing bottom card clipping
- Single-line full-width mode now preserves and restores manual width state when toggled off
- Preview/test notifications now generate unique content to avoid dedup hiding expected card counts
- Single-line text color regression where title/app segments could ignore configured color choices
- Stacked-mode density regression when leaving single-line mode with wrapped content (oversized cards + premature scrollbar)
- Startup crash on launch when animating a frozen card `TranslateTransform` from the notification template

## Milestone 2 — Real Notification Capture

### Added
- NotificationListener service using UserNotificationListener API
- Auto-permission request on first launch (Windows prompts user)
- Real-time notification detection via NotificationChanged event
- Toast text extraction (title + body) forwarded to QueueManager
- Startup seeding: existing notifications marked as seen (not displayed)
- Seen ID trimming at 5000 entries to prevent unbounded memory growth
- Status indicator in tray context menu (shows listener state)
- Tray icon tooltip updates to reflect access status

### Changed
- Target framework updated to net8.0-windows10.0.19041.0 for WinRT API access
- SettingsManager now accepts custom path (testable with isolated temp directories)
- OverlayLeft/OverlayTop changed from double.NaN to nullable double for JSON compatibility

### Fixed
- Settings save silently failing due to double.NaN serialization
- SettingsManager tests now isolated from user's real settings file

## Milestone 1 — Core App Skeleton

### Added
- .NET 8 WPF solution structure
- System tray app with purple "N" icon and dark-themed context menu
- Overlay window: transparent, always-on-top (configurable), draggable, edge-snapping
- Notification cards: slide-in from left, fade-out on expiry, left accent border
- QueueManager: max 3 visible notifications, overflow count (+N more), deduplication, expiry timers
- SettingsManager: load/save from %AppData%\NotificationsPro\settings.json
- Settings window with three tabs:
  - **Appearance**: font family, size, weight, line spacing, colors (title/body/background/accent), opacity, corner radius, padding
  - **Behavior**: notification duration, always-on-top toggle, click-through toggle, animation toggle and speed
  - **Position**: overlay width, max height, snap-to-edges toggle and distance
- Premium dark theme with custom styles for buttons, toggle switches, sliders, combo boxes, tabs, scrollbars, and tooltips
- Preview/test notification button with rotating sample content
- Reset to Defaults button
- Auto-save with 500ms debounce
- Unit tests: QueueManager (12 tests), SettingsManager (7 tests), SnapHelper (7 tests)
- Documentation: PLAN.md, STATUS.md, ARCHITECTURE.md, CLAUDE.md, AGENTS.md
