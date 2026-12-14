# Security Policy

## Privacy Guarantee

Notifications Pro is designed with a strict **zero-persistence notification-content model**:

- **Notification title/body content is never written to disk** — not to files, databases, registry, cache, logs, or telemetry.
- Notification text exists **only in RAM** while displayed on screen (or while kept in the opt-in, disabled-by-default **Session Archive** for the current app session, which is never written to disk and is cleared when the app closes).
- Overflow notifications store **only a count**, never content.
- Explicit user clipboard actions (`Copy Notification Text`, `Copy All Visible`, and Session Archive copy actions) hand selected text to the Windows clipboard, and optional **Spoken Notifications** play RAM-only notification text through the selected Windows audio output.
- User-configured app-name metadata such as muted apps, spoken-app preferences, and per-app icon/sound/background overrides can be saved in settings or profiles.
- The only persistent data is user settings (`%AppData%\NotificationsPro\settings.json`), saved profiles, custom themes, and optional user-provided icon/sound/background assets.

## Supported Versions

| Version | Supported |
|---------|-----------|
| Latest  | Yes       |

## Reporting a Vulnerability

If you discover a security vulnerability in Notifications Pro, please report it responsibly:

1. **Do not open a public issue** for security vulnerabilities.
2. Email the maintainer directly or use GitHub's [private vulnerability reporting](https://docs.github.com/en/code-security/security-advisories/guidance-on-reporting-and-writing-information-about-vulnerabilities/privately-reporting-a-security-vulnerability) feature on this repository.
3. Include a clear description of the vulnerability and steps to reproduce.
4. Allow reasonable time for a fix before public disclosure.

## Security Design

- **No external dependencies** — the app uses only .NET 10 framework libraries (WPF, WinForms, WinRT). No third-party NuGet packages in the main application.
- **No network access** — the app makes no outbound connections. No telemetry, analytics, or update checks.
- **No elevated privileges** — runs as a standard user process. Registry access is limited to read-only Windows metadata queries under current-user/local-machine hives for sound and speech discovery, and notification content is never written to the registry.
- **Input validation** — startup settings, profile/import payloads, and custom theme JSON are size-limited to 1 MB where Notifications Pro loads them, numeric values are clamped to valid ranges, and custom asset paths are validated to stay within the designated AppData directory.
- **Regex safety** — keyword matching uses timeouts to prevent ReDoS.

## Threat Model

Notifications Pro reads all Windows toast notifications via the WinRT `UserNotificationListener` API (or UI Automation fallback). This means:

- The app processes notification text from all applications on the system.
- Windows does not automatically give other applications this process's memory, but sufficiently privileged local software, debuggers, or malware that can inspect the running process could still read notification text currently held in RAM.
- Notifications Pro does not claim special process-memory isolation beyond the normal Windows process boundary; its main guardrails are minimizing retention and avoiding persistence, transmission, and logging of notification content.
- An attacker who compromises this process could read notification text currently displayed in the overlay.
- The app does **not** store, transmit, or log notification content, limiting the window of exposure to what is currently visible on screen (or retained in RAM while the opt-in Session Archive is enabled for the current session).


## Release security review — 14 December 2026

Scope: the working tree, tracked files, full Git history, NuGet dependencies, notification-content persistence boundaries, `WinRT Only` capture mode, First-Time Setup onboarding, app-exclusion/unknown-app guards, UI standardization & alignment changes, and signed MSIX payload for the **v1.1.10.43** public release.

- **Secret & history scan passed (`gitleaks v8.30.1` + `sanitise-for-publish`):** `gitleaks detect` scanned all commits in Git history with **0 leaks found**; tracked-file regex scans found 0 credentials, 0 hardcoded user paths, 0 sensitive files (`settings.json`, `.pfx`, `.key`, `.env`, local `.agents/`/`scripts/app-packaging/`/`AppPackages/`), noreply author emails only, and complete `.gitignore` and legal governance file coverage (`LICENSE`, `README.md`, `SECURITY.md`, `CONTRIBUTING.md`, `THIRD_PARTY_NOTICES.md`, `licenses/OpenDyslexic-OFL-1.1.txt`).
- **Dependency advisory check passed:** both `NotificationsPro.csproj` (zero third-party runtime NuGet dependencies) and `NotificationsPro.Tests.csproj` passed explicit-source `nuget.org` vulnerability audits (`--vulnerable --include-transitive --source https://api.nuget.org/v3/index.json`) with **0 vulnerable packages**.
- **Privacy & capture-mode review passed:** `Package.appxmanifest` declares `uap3:Capability Name="userNotificationListener"` alongside `runFullTrust`; fresh installs defer capture until the user completes First-Time Setup (`WinRT Only` pre-selected); `WinRT Only` stops capture completely without Accessibility fallback when Windows permission is denied or unavailable; `BlockUnknownAppsWhenExclusionsActive` defaults on when exclusions are configured; muted apps are excluded before native toast suppression; diagnostics remain collapsed/off by default; and zero notification title/body content is written to disk, logs, registry, or network.
- **Release payload & signature checked:** signed with the same certificate as `v1.1.10.39` (`0C1D9A627D094CFFC18AE41FFF5FBAAC288CBEDF`) via Windows certificate store (`Cert:\CurrentUser\My`), bundling .NET / Windows Desktop 10.0.15 and license files with `.pdb` debug symbols, personal settings, and private keys excluded.

## Release security review — 6 December 2026

Scope: the working tree, tracked files, reachable Git history, NuGet dependencies, notification-content persistence boundaries, local asset/import handling, and signing/distribution guidance for the v1.1.10.39 release.

- **Credential and repository hygiene checks passed:** credential-pattern scan of over 1,300 reachable historical text blobs found no matches; current tracked files contain no personal settings, private keys/certificates, local packaging scripts, assistant state, build output or workflow files. Ignore coverage was checked for these local/sensitive paths. This is a scoped pattern scan and code review, not a guarantee against every possible vulnerability.
- **Dependency advisory check passed:** both projects reported no known vulnerable direct/transitive NuGet packages using the explicit nuget.org source. The application declares no third-party NuGet dependencies. The machine had no configured NuGet sources, so the default SDK audit failed; the successful check used `--source https://api.nuget.org/v3/index.json` without changing global configuration.
- **Privacy review passed for this change:** persistence/export paths serialize settings, profiles and themes, not notification title/body text. Visible cards and the opt-in Session Archive remain RAM-only; overflow remains count-only. The CLI pipe is restricted to the current user, regex matching has timeouts, and asset paths/JSON loads retain their existing confinement/size checks.
- **Release payload checked:** personal settings, private certificates/keys and local tooling are excluded; application debug symbols are disabled for Release output to avoid shipping source-location metadata.
- **License distribution checked:** build/publish output now includes the GPL license, third-party notices and OpenDyslexic OFL license. Current settings screenshots use synthetic sample notifications with isolated empty profile/theme stores.
- **Distribution guidance corrected:** self-signed package trust belongs in Local Computer > Trusted People, with matching certificate/publisher/hash checks. This signing certificate should not be installed as a root CA. The private key is non-exportable and remains outside the repository; release assets include only the signed MSIX, public CER and checksums. See [Microsoft's trust guidance](https://learn.microsoft.com/en-us/windows/msix/msix-troubleshooting-guide#certificate-not-trusted-0x800b0109).
- **Runtime lifecycle finding resolved:** .NET 8 reached end of support on 10 November 2026. The app and tests now target supported .NET 10 LTS; SDK 10.0.404 selects .NET / Windows Desktop 10.0.15 for the self-contained package. Updated test tooling remains development-only; the application adds no third-party NuGet dependencies. [Microsoft support policy](https://dotnet.microsoft.com/en-us/platform/support/policy) confirms the supported line. Older system runtimes remain installed for other applications and are not used by this self-contained release.

The final signed MSIX was verified for identity/version, matching public certificate, bundled .NET/Windows Desktop 10.0.15, included licenses and absence of personal settings/private-key/symbol files. Its in-place install and packaged launch were verified with Windows package status Ok.

Manual verification covers live WinRT/accessibility capture, mixed-DPI/monitor interaction, certificate trust on a clean machine and SmartScreen reputation.
