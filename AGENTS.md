# AGENTS.md

Tool-agnostic guidance for any AI coding agent working in this repository (**Antigravity / Gemini, Claude / Claude Code, Codex, and Grok**).

## What This Project Is

Notifications Pro: a Windows tray app (C# .NET 10 + WPF) that mirrors Windows toast notification text into a customizable always-on-top overlay. Text-first (no rich notification content), optional user-configured per-app icons/sounds/backgrounds, and no clickable links.

## Commands

```bash
dotnet restore src/NotificationsPro/NotificationsPro.csproj               # restore app dependencies
dotnet restore tests/NotificationsPro.Tests/NotificationsPro.Tests.csproj # restore test dependencies
dotnet build src/NotificationsPro/NotificationsPro.csproj
dotnet run --project src/NotificationsPro               # run the app
dotnet test tests/NotificationsPro.Tests/NotificationsPro.Tests.csproj
powershell -ExecutionPolicy Bypass -File scripts\check-repo-sync.ps1      # verify versions, settings schema, repo map, and hygiene
# Maintainer-only local MSIX workflow (gitignored in the public repo; use only when present and ONLY after user testing):
powershell -ExecutionPolicy Bypass -File scripts\app-packaging\release.ps1 -Version "1.x.x.x"
```

> Never run bare `dotnet build` or `dotnet test` at the repo root — there is intentionally no tracked root solution file. Always pass the explicit `.csproj` path.

## Repo Map & Multi-Agent Conventions

Please read `REPO_MAP.md` in the repository root for a breakdown of the architectural structure, testing locations, packaging scripts, and AI tools.

- `AGENTS.md` is the single canonical contract for all agents (Antigravity, Claude Code, Codex, Grok). `CLAUDE.md` redirects here.
- `.agents/skills/` and `.claude/` are intentionally **gitignored** local-only maintainer tooling directories. When present locally, follow the matching local skills (including `end-of-task-handoff` before closing a task). On fresh clones or cloud runs where `.agents/skills/` is absent, follow the Change → Follow-Up Sync Matrix below directly.
- The maintainer may keep local packaging scripts under `scripts/app-packaging/`, plus local audit notes under `analysis/` and `runbooks/`. All three are gitignored and optional — treat them as maintainer-local context when present, not public contributor requirements.

## Privacy Rules (HARD CONSTRAINTS — never violate)

1. **Never persist notification content** — no database, no flat files, no registry, no cache, no telemetry.
2. **No logs containing notification title/body/content.** If logging exists, it must be OFF by default and must never include notification content even when enabled.
3. **Notification content exists only in RAM** for rendering. Discard immediately after display expires/dismissal.
4. **No history buffer by default.** Only hold what's currently visible/on-screen; overflow stores a count only. Exception: the opt-in Session Archive (disabled by default) temporarily holds notification text in RAM for the current session. It is never written to disk and is cleared when the app closes.
5. **Overflow notifications store only a count**, not content.
6. **Persistent writes are settings/assets only** — `%AppData%\NotificationsPro\settings.json`, `%AppData%\NotificationsPro\themes\*.json`, `%AppData%\NotificationsPro\profiles\*.json`, and optional user-provided assets under `%AppData%\NotificationsPro\icons\`, `%AppData%\NotificationsPro\sounds\`, and `%AppData%\NotificationsPro\backgrounds\` (plus user-chosen import/export JSON). Never write notification title/body.

## Queue Logic Rules

- Max visible notifications is configurable (default 40, range 1–1000).
- Additional notifications increment an overflow counter ("+N not shown") — do **not** store their content.
- Each visible notification expires after configurable/system duration, then is discarded from memory.

## Coding Conventions

- **MVVM pattern**: Views bind to ViewModels; no code-behind logic beyond window mechanics.
- **Naming**: PascalCase for public members, `_camelCase` for private fields, `I`-prefix for interfaces.
- **File layout**: One class per file. Name file after the class.
- **WPF bindings**: Use `INotifyPropertyChanged` or `ObservableCollection<T>`. No direct UI manipulation from services.
- **Dependency injection**: Services (QueueManager, SettingsManager, NotificationListener) should be injectable/mockable for testing.
- **No clickable links**: URLs in notification text render as plain text only.
- **Overlay icons**: Optional per-app icons (user-configured built-in presets or custom images). Icons are assigned per app name, not per notification. No notification content is used for icon selection.

## Change → Follow-Up Sync Matrix

Whenever you change code, keep the matching documentation and tests aligned in the same task:

| What Changed | Must Also Update |
|---|---|
| `AppSettings.cs` or rule models | `SettingsViewModel.cs` (`BuildCurrentSettingsSnapshot`, `LoadFromSettings`, live preview if UI theme), `SettingsManager.cs` & `ThemeManager.cs` normalization/clamping, `ProfileManager.cs` round-trip, `settings.example.json`, and unit/ViewModel regression tests |
| Settings tabs, controls, shortcuts, or overlay gestures | `SettingsWindow.xaml` Help tab, `README.md`, `docs/STATUS.md`, and `docs/ARCHITECTURE.md` (if tab ownership changed) |
| Added, moved, or deleted services, views, scripts, or test files | `REPO_MAP.md` |
| Any user-visible feature or bug fix | `docs/PLAN.md` (`Active Handoff` + milestone checklist), `docs/STATUS.md`, and `CHANGELOG.md` (under `## Unreleased` until release) |
| Cutting a release (ONLY after user manual testing sign-off) | `NotificationsPro.csproj`, `Package.appxmanifest`, `README.md` Release Notes (`### Release vX.X.X.X`), promote `CHANGELOG.md` from `## Unreleased`, and run `scripts/check-repo-sync.ps1 -CheckReleaseNotes` |

## Agent Task Workflow & Maintaining Documentation

1. Read `docs/PLAN.md` (`## Active Handoff` and active milestone) and `REPO_MAP.md` to orient cleanly.
2. Log significant new upgrades in `docs/PLAN.md` before implementing.
3. Implement the feature or fix with targeted unit/regression tests.
4. Run `dotnet build src/NotificationsPro/NotificationsPro.csproj`, `dotnet test tests/NotificationsPro.Tests/NotificationsPro.Tests.csproj`, and `powershell -ExecutionPolicy Bypass -File scripts\check-repo-sync.ps1` — all must pass.
5. Apply every applicable row from the Change → Follow-Up Sync Matrix above.
6. Verify you haven't violated the Privacy Rules.
7. Run the "Before You Commit" checklist below and commit verified changes in clean, independently buildable local git commits (do **not** `git push` unless asked). Do **not** cut or sign an MSIX release until the maintainer finishes manual testing and asks to release.

## Adding Features Safely

1. Never introduce persistence of notification content (see Privacy Rules above).
2. No GitHub Actions, CI/CD workflows, or `.github/workflows/` directory.
3. No paid services, hosted APIs, telemetry, error reporting, or cloud dependencies.
4. Settings changes go in `AppSettings.cs` model + `settings.example.json` — never commit real `settings.json`.
5. New testable logic should have corresponding unit tests.

## Before You Commit Checklist

- [ ] `dotnet build src/NotificationsPro/NotificationsPro.csproj` succeeds with no errors
- [ ] `dotnet test tests/NotificationsPro.Tests/NotificationsPro.Tests.csproj` passes all tests
- [ ] `powershell -ExecutionPolicy Bypass -File scripts\check-repo-sync.ps1` passes with 0 failures
- [ ] Grep for notification content in any file I/O, logging, or serialization — must find none
- [ ] No `settings.json` staged — only `settings.example.json`
- [ ] `.gitignore` covers new build artifacts or local files (including `bin_*/`)
- [ ] `docs/PLAN.md` (`Active Handoff` + checklist), `docs/STATUS.md`, `CHANGELOG.md`, and `REPO_MAP.md` updated where applicable
- [ ] No `.github/workflows/` files added
- [ ] No database, cache, or telemetry code introduced
