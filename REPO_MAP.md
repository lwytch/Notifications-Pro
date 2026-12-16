# Repository Map

This file is the quick orientation guide for AI agents and maintainers working in this repository.

## Root Guides & Configuration

`AGENTS.md`
  Canonical AI-agent contract (Antigravity / Gemini, Claude / Claude Code, Codex, and Grok): commands, privacy constraints, Change → Follow-Up Sync Matrix, and pre-commit checklist.

`CLAUDE.md`
  Tool-specific entry pointer redirecting to `AGENTS.md`.

`REPO_MAP.md`
  Structural overview of the repository; update this when major folders, workflows, or responsibilities change.

`README.md`
  User-facing product overview, setup instructions, workflow guidance, troubleshooting, and release notes.

`CHANGELOG.md`
  Rolling engineering changelog for user-visible additions, fixes, and behavior changes.

`LICENSE`
  GPL v3 license for the project.

`SECURITY.md`
  Security/privacy posture, dated release audit findings, certificate-trust guidance and runtime-support release gate.

`CONTRIBUTING.md`
  Contributor workflow and repository expectations.

`global.json`
  Selects the supported .NET 10 SDK feature band/patch roll-forward for app and test builds.

`settings.example.json`
  Example serialized settings payload; keep 1:1 field parity with `AppSettings.cs`.

`scripts/check-repo-sync.ps1`
  Tracked mechanical sync gate verifying version parity, `AppSettings.cs` ↔ `settings.example.json` parity, tracked-file hygiene, `REPO_MAP.md` coverage, explicit `.csproj` command hygiene, and local skill metadata.

`docs/`
  Living project documentation.
  `PLAN.md`                     — Active handoff block, roadmap, active implementation backlog, and completed milestones.
  `STATUS.md`                   — Current shipped behavior, manual verification checklist, and known limitations.
  `ARCHITECTURE.md`             — Higher-level system design and component relationships.

## Core Application (`src/NotificationsPro/`)

`App.xaml(.cs)`
  Application entry point, single-instance Mutex + user-scoped named-pipe CLI forwarding, tray menu wiring, non-destructive High Contrast runtime overlay, profile/theme switching, focus/presentation/theme timers, and unified shutdown cleanup.

`Models/`
  In-memory and persisted configuration/state models such as `AppSettings`, `NotificationItem`, `IconPreset`, `ThemePreset`, `HighlightRuleDefinition` (including `BreakThroughDnd`), `MuteRuleDefinition`, and `NarrationRuleDefinition`.

`Services/`
  Operational services and persistence boundaries.
  `NotificationListener.cs`     — WinRT + targeted accessibility (`EVENT_OBJECT_SHOW` / `EVENT_OBJECT_NAMECHANGE`) notification capture pipeline.
  `QueueManager.cs`             — RAM-only visible queue, overflow counting, filtering, highlighting (with optional Pause/Quiet Hours breakthrough), and remaining-time-preserving expiry/hover timers.
  `SettingsManager.cs`          — Atomic load/save/apply for `settings.json`, numeric/path normalization, and 1 MB startup payload cap.
  `ThemeManager.cs`             — Custom theme storage, reserved-name filename sanitization, plus settings import/export with 1 MB guardrails.
  `ProfileManager.cs`           — Named full-settings profile save/load/delete with size-limited JSON loads and normalization.
  `SettingsThemeService.cs`     — Runtime theming for the settings window and tray menu with frozen brushes, dynamic focus/contrast colors, and WCAG AA semantic status brushes (`SuccessBrush`, `WarningBrush`, `ErrorBrush`).
  `SpokenNotificationService.cs` — Built-in WinRT + dedicated-STA SAPI narration pipeline and voice management.
  `IconService.cs` / `SoundService.cs` — Managed local asset handling for per-app icons and sounds with confinement checks before file access.
  `HotkeyManager.cs`            — Global hotkey registration on a dedicated hidden message-only `HwndSource` and diagnostics.
  `BackgroundImageService.cs`   — Managed local background-image validation plus bounded resolution-aware transformed-image caching for card/fullscreen artwork.

`ViewModels/`
  MVVM state and command surfaces for the UI.
  `OverlayViewModel.cs`         — Overlay-facing computed settings, grouping initialization, contrast-aware chip foregrounds, and rendering state.
  `SettingsViewModel.cs`        — Main settings, save pipeline, Undo/Redo, incremental per-app list sync, commands, import/export, and profile operations.
  `SettingsViewModel.SinglePanelEnhancements.cs`
                                — Filtering/rule-editor and card/fullscreen background helpers.
  `SettingsViewModel.SettingsAuditPolish.cs`
                                — Settings IA cleanup helpers such as app filtering/search views and capture diagnostics.
  `KeywordHighlightEntry.cs`, `MuteKeywordEntry.cs`, `NarrationRuleEntry.cs`, `FontOption.cs`, `WelcomeSetupViewModel.cs`, `BaseViewModel.cs`, `RelayCommand.cs`
                                — Collapsible rule-card item models, font display option model, First-Time Setup view model, and MVVM primitives.

`Views/`
  WPF windows and templates.
  `OverlayWindow.xaml(.cs)`     — Notification rendering surface, DPI-aware monitor/fullscreen/hover bounds, card animations, hit-testing, and overlay interaction.
  `SettingsWindow.xaml(.cs)`    — Thirteen-tab settings UI (Appearance card/banner styling; Overlay idle/size/backdrop; Behavior interaction; Layout position; Filtering pre-muting & unknown-app protection; System Capture Mode & collapsed diagnostics; expanded Help tab) with `Alt+key` mnemonics, dynamic DWM title-bar theming, collapsible rule cards, placeholders, tooltips, and window/popup behavior.
  `WelcomeSetupWindow.xaml(.cs)` — Three-step First-Time Setup wizard (welcome & privacy promise, WinRT vs Accessibility mode selection + on-demand access check, pre-muting & opt-in preferences) re-runnable anytime from Settings or tray.

  `Helpers/`
  Focused normalization, DPI, matching, and formatting helpers used across settings, rendering, and tests.
  Includes `WindowChromeHelper`, `DpiCoordinateHelper`, `MonitorLabelHelper`, `OverlayCardScaleHelper`, `OverlayFitCalculator`, `OverlayHeightModeHelper`, `PackageIdentityHelper`, `SafeClipboardHelper`, `TextBoxPlaceholderHelper`, `SettingsTabNavigationHelper`, `NotificationRuleMatcher`, `NotificationMatchScopeHelper`, `NotificationCaptureModeHelper`, `AnimationEasingHelper`, `NotificationAnimationStyleHelper`, `HighlightAnimationHelper`, `HighlightBorderModeHelper`, `StartupSettingsMigrationHelper`, `AppSettingsAssetPathHelper`, `ManagedAssetPathHelper`, `CardBackgroundModeHelper`, `CardBackgroundImageFitModeHelper`, `CardBackgroundImagePlacementHelper`, `ImageVerticalFocusHelper`, `NarrationRuleActionHelper`, `NarrationTriggerModeHelper`, `SpokenNotificationTextFormatter`, `TimestampTextFormatter`, `VoiceAccessTextFormatter`, `IconHelper`, `AppTintHelper`, `StartupHelper`, `SnapHelper`, `EdgeAnchorHelper`, `FullscreenHelper`, `ContrastHelper`, `SafeErrorDialogHelper`, and `OverlayMouseWheelHelper`.

`Converters/`
  WPF value converters for colors (with optional numeric opacity parameter), icons, timestamps, stacked field margins, one-line content, Voice Access labels, and card background image sources. `NotificationBannerGapConverter.cs` hides spacing for empty/disabled banner fields, and `NotificationStackedFieldMarginConverter.cs` prevents doubled gaps and trailing margins across stacked notification fields.

`Resources/Theme.xaml`
  Shared visual resource dictionary for the app, First-Time Setup, and settings window (4-tier button hierarchy with zero-shift focus rings, shared typography/card/callout/badge/swatch tokens, WCAG AA semantic brushes, themed `CheckBox`, dynamic `ToggleSwitch`, placeholder-aware `SettingsTextBox`, compact sidebar `SettingsTabControl`, and themed `ContextMenu`/`ScrollBar`/`ToolTip`).

`Fonts/`
  Bundled type assets such as `OpenDyslexic-Regular.otf`.

`Assets/`
  Application-owned visual assets used by the desktop app.

## Packaging & Distribution

`src/NotificationsPro.Package/`
  MSIX packaging project and package metadata.
  `NotificationsPro.Package.wapproj` — Windows application packaging project.
  `Package.appxmanifest`        — Package identity, startup task, capabilities, and visual metadata.
  `Images/`                     — MSIX tile, splash, and store imagery.

`scripts/app-packaging/`
  Maintainer-only local PowerShell packaging pipeline. This folder is gitignored and may be absent from the public checkout.
  `release.ps1`                 — Version bump + build + sign orchestration.
  `build_msix.ps1`              — Self-contained publish plus `MakeAppx` packaging step.
  `sign_msix.ps1`               — Certificate-store / PFX signing flow for the MSIX artifact.

`AppPackages/`
  Local generated MSIX output directory for release artifacts. Gitignored.

## Tests (`tests/NotificationsPro.Tests/`)

`NotificationsPro.Tests.csproj`
  xUnit test project for app logic (`StaThreadTestHelper.cs` provides STA execution for WPF tests).

- `QueueManagerTests.cs` — Queue, filtering, highlight, overflow, preview, and expiry coverage.
- `SettingsManagerTests.cs` — Settings defaults, migration, normalization, clone, and persistence coverage.
- `SettingsViewModelRegressionTests.cs` — SettingsViewModel save/load, theme preset, profile, and moved-settings regression coverage.
- `Milestone20RegressionTests.cs` — Regression coverage for HiDPI conversion, HotkeyManager teardown, Undo >50 ordering, duplicate multi-app rules, `BreakThroughDnd`, Hover-to-Pause remaining duration, `NotificationRuleMatcher` word boundaries, `FullscreenHelper` aliases, clamping/reserved filenames, and asset confinement.
- `ThemeTests.cs` — Theme preset behavior, JSON import/export coverage, and oversized custom-theme load guardrails.
- `ProfileManagerTests.cs` — Full-profile round-trip coverage.
- `ExitAnimationRegressionTests.cs` — Independent entry/exit controls, actual-template expiry, queue removal duration, Reduce Motion and persistence coverage.
- `OverlayControlsRegressionTests.cs` — Idle visibility/resize recovery, banner rendering, settings/profile/import persistence and bounds.
- `OverlayViewModelTests.cs` — Overlay-facing state, scrollbar visibility, and computed-behavior checks.
- `OverlayMouseWheelHelperTests.cs` — Overlay mouse-wheel routing delta checks.
- `SettingsTabNavigationHelperTests.cs` — Tab-header and `AccessText` mnemonic navigation coverage.
- `SettingsWindowPlacementHelperTests.cs` — Popup/window placement clamping and monitor-retention coverage.
- `BackgroundImageServiceTests.cs` — Managed background-image path validation and transformed-image cache-boundary coverage.
- `AppSettingsAssetPathHelperTests.cs` — Portable managed asset reference normalization and confinement coverage.
- `IconServiceTests.cs` — Built-in and managed custom icon resolution + path-traversal rejection coverage.
- `NotificationListenerTests.cs` — Capture-path parsing and browser-toast split behavior coverage.
- `Issue36PrivacyAndSetupTests.cs` — Regression coverage for `Package.appxmanifest` `userNotificationListener` capability, `WinRT Only` no-fallback stopped state, 2-part Accessibility attribution, unknown-app exclusion guard, pre-muting, First-Time Setup view model, and settings/profile/import round-trips.
- `UiStandardizationTests.cs` — Regression coverage for WCAG AA semantic status colors, theme palette resolution, DWM title-bar luminance helper, Welcome Setup corner-radius/access-command state, SettingsViewModel command/empty-state/chrome properties, and OverlayViewModel idle scaling/centering.
- `NotificationOneLineContentConverterTests.cs` — One-line banner segment shaping coverage.
- `AnimationHelperTests.cs` — Animation style, easing, and highlight helper normalization coverage.
- `MonitorLabelHelperTests.cs` — Display names, pixel dimensions, primary marker and fallback labels.
- `SnapHelperTests.cs` / `EdgeAnchorHelperTests.cs` — Monitor edge-snapping and anchor retention coverage.
- `StartupSettingsMigrationHelperTests.cs` — One-time legacy startup defaults migration and schema-version gate coverage.
- `SafeErrorDialogHelperTests.cs` — Sanitized error-dialog formatting coverage.
- `SpokenNotificationServiceTests.cs`, `SpokenNotificationTextFormatterTests.cs`, `SpokenNotificationPlaybackTrackerTests.cs` — Narration trigger, text shaping, and spoken-once tracking coverage.
- `VoiceAccessTextFormatterTests.cs` / `AccessibilityTests.cs` — Voice Access labels, WCAG contrast, hotkeys, and accessibility defaults coverage.
- `StreamingPresentationTests.cs`, `SystemIntegrationTests.cs`, `UxPolishTests.cs`, `M95Tests.cs` — Feature-area regression coverage for streaming, system integration, UX polish, and M9.5 features.

## Local Ops & AI Tooling (Gitignored)

`.agents/skills/`
  Maintainer-local AI-agent skills (18 skills including `commit-updates`, `end-of-task-handoff`, `public-repo-guard`, `sanitise-for-publish`, `settings-regression-checklist`, `update-repo-map`, `maintain-plan`, `maintain-architecture-docs`, `maintain-status-docs`, `maintain-settings-sync`, `maintain-workflow-readme`, `update-readme`, `update-help`, `update-release-notes`, `style-help-lists`, `repack-msix`, `install-msix`, and `clear-build-cache`), synced with Codex `agents/openai.yaml` metadata via `.agents/sync-local-skills.ps1`. Intentionally gitignored for the public repo.

`.claude/`
  Local Claude Code workspace settings and mirrored `.claude/skills/` directory. Intentionally gitignored.

`runbooks/`
  Gitignored owner-facing operational notes and manual recovery procedures.

`analysis/`
  Gitignored local audit notes, implementation reports, and one-off investigations.
