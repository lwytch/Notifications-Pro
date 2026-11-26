param(
    [switch]$CheckReleaseNotes
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$failures = New-Object System.Collections.Generic.List[string]
$warnings = New-Object System.Collections.Generic.List[string]

function Add-Failure([string]$message) { $failures.Add($message) }
function Add-Warning([string]$message) { $warnings.Add($message) }

# 1. Version parity: NotificationsPro.csproj vs Package.appxmanifest (and README when checking release notes)
$csprojPath = Join-Path $repoRoot "src\NotificationsPro\NotificationsPro.csproj"
$manifestPath = Join-Path $repoRoot "src\NotificationsPro.Package\Package.appxmanifest"
$readmePath = Join-Path $repoRoot "README.md"

$csprojText = Get-Content -Raw $csprojPath
$manifestText = Get-Content -Raw $manifestPath
$csprojVersion = if ($csprojText -match '<Version>([^<]+)</Version>') { $Matches[1].Trim() } else { "" }
$manifestVersion = if ($manifestText -match '<Identity[\s\S]*?Version="([^"]+)"') { $Matches[1].Trim() } else { "" }

if ([string]::IsNullOrWhiteSpace($csprojVersion) -or [string]::IsNullOrWhiteSpace($manifestVersion)) {
    Add-Failure "Could not parse version from NotificationsPro.csproj or Package.appxmanifest."
} elseif ($csprojVersion -ne $manifestVersion) {
    Add-Failure "Version mismatch: NotificationsPro.csproj=$csprojVersion vs Package.appxmanifest=$manifestVersion."
}

if ($CheckReleaseNotes -and -not [string]::IsNullOrWhiteSpace($csprojVersion)) {
    $readmeText = Get-Content -Raw $readmePath
    if ($readmeText -notmatch ("### Release v" + [regex]::Escape($csprojVersion))) {
        Add-Failure "README.md Release Notes is missing heading '### Release v$csprojVersion'."
    }
}

# 2. AppSettings.cs public instance properties vs settings.example.json keys
$appSettingsPath = Join-Path $repoRoot "src\NotificationsPro\Models\AppSettings.cs"
$exampleSettingsPath = Join-Path $repoRoot "settings.example.json"

$appSettingsLines = Get-Content $appSettingsPath
$modelProps = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
foreach ($line in $appSettingsLines) {
    if ($line -match '^\s*public\s+(?!const\b|static\b|class\b)(?:[A-Za-z0-9_<>,\.\?\s]+?)\s+([A-Za-z0-9_]+)\s*\{\s*get;\s*set;\s*\}') {
        [void]$modelProps.Add($Matches[1])
    }
}

$exampleJson = Get-Content -Raw $exampleSettingsPath | ConvertFrom-Json
$exampleProps = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
foreach ($prop in $exampleJson.PSObject.Properties) {
    [void]$exampleProps.Add($prop.Name)
}

foreach ($prop in $modelProps) {
    if (-not $exampleProps.Contains($prop)) {
        Add-Failure "settings.example.json is missing AppSettings property '$prop'."
    }
}
foreach ($prop in $exampleProps) {
    if (-not $modelProps.Contains($prop)) {
        Add-Failure "settings.example.json contains unknown property '$prop' not found in AppSettings.cs."
    }
}

# 3. Tracked hygiene: no settings.json, private keys, certs, or unignored bin_* directories
$trackedFiles = git -C $repoRoot ls-files
foreach ($file in $trackedFiles) {
    if ($file -match '(^|/)settings\.json$' -or $file -match '\.(pfx|p12|pem|key|token)$' -or $file -match '(^|/)\.env(\.|$)') {
        if ($file -notmatch '\.env\.example$') {
            Add-Failure "Sensitive or local-only file is tracked by git: $file"
        }
    }
    if ($file -match '^\.github/workflows/') {
        Add-Failure "Disallowed GitHub Actions workflow tracked: $file"
    }
}

$untrackedBinDirs = Get-ChildItem -Path (Join-Path $repoRoot "src") -Directory -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -like "bin_*" }
foreach ($dir in $untrackedBinDirs) {
    Add-Warning "Leftover build directory exists on disk: $($dir.FullName)"
}

# 4. REPO_MAP.md coverage of Services and Test files
$repoMapText = Get-Content -Raw (Join-Path $repoRoot "REPO_MAP.md")
$serviceFiles = Get-ChildItem -Path (Join-Path $repoRoot "src\NotificationsPro\Services") -Filter "*.cs"
foreach ($svc in $serviceFiles) {
    if ($repoMapText -notmatch [regex]::Escape($svc.Name)) {
        Add-Failure "REPO_MAP.md is missing service file '$($svc.Name)'."
    }
}

$testFiles = Get-ChildItem -Path (Join-Path $repoRoot "tests\NotificationsPro.Tests") -Filter "*Tests.cs"
foreach ($testFile in $testFiles) {
    if ($repoMapText -notmatch [regex]::Escape($testFile.Name)) {
        Add-Warning "REPO_MAP.md does not list test file '$($testFile.Name)'."
    }
}

# 5. Check for broken bare 'dotnet build' / 'dotnet test' (without explicit .csproj) in tracked docs and local skills
$docTargets = @(
    (Join-Path $repoRoot "AGENTS.md"),
    (Join-Path $repoRoot "CONTRIBUTING.md"),
    (Join-Path $repoRoot "README.md"),
    (Join-Path $repoRoot "docs\STATUS.md")
)
$localSkillsDir = Join-Path $repoRoot ".agents\skills"
if (Test-Path $localSkillsDir) {
    $docTargets += (Get-ChildItem -Path $localSkillsDir -Filter "SKILL.md" -Recurse | Select-Object -ExpandProperty FullName)
}

foreach ($docPath in $docTargets) {
    if (-not (Test-Path $docPath)) { continue }
    $lines = Get-Content $docPath
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if (($line -match '`dotnet (build|test)`' -or $line -match '^\s*dotnet (build|test)\s*$') -and $line -notmatch '(?i)\bnever\b.*\bbare\b') {
            $rel = $docPath.Substring($repoRoot.Length).TrimStart('\', '/')
            Add-Failure "Bare 'dotnet build/test' without .csproj path in ${rel}:$($i + 1) (fails without root .slnx)."
        }
    }
}

# 6. Check local skill folder-name == frontmatter name parity (when .agents/skills exists)
if (Test-Path $localSkillsDir) {
    foreach ($skillDir in Get-ChildItem -Path $localSkillsDir -Directory) {
        $skillFile = Join-Path $skillDir.FullName "SKILL.md"
        if (-not (Test-Path $skillFile)) { continue }
        $skillText = Get-Content -Raw $skillFile
        if ($skillText -match '(?m)^name:\s*([^\r\n]+)') {
            $frontmatterName = $Matches[1].Trim()
            if ($frontmatterName -ne $skillDir.Name) {
                Add-Failure "Local skill folder '$($skillDir.Name)' does not match frontmatter name '$frontmatterName'."
            }
        }
        $openaiYaml = Join-Path $skillDir.FullName "agents\openai.yaml"
        if (-not (Test-Path $openaiYaml)) {
            Add-Warning "Local skill '$($skillDir.Name)' is missing agents/openai.yaml (Codex metadata)."
        }
    }
}

Write-Host "=== Notifications Pro Repo Sync Check ==="
Write-Host "App/Manifest Version : $csprojVersion"
Write-Host "AppSettings Fields   : $($modelProps.Count) (settings.example.json: $($exampleProps.Count))"

if ($warnings.Count -gt 0) {
    Write-Host "`nWARNINGS ($($warnings.Count)):" -ForegroundColor Yellow
    foreach ($w in $warnings) { Write-Host "  - $w" -ForegroundColor Yellow }
}

if ($failures.Count -gt 0) {
    Write-Host "`nFAILURES ($($failures.Count)):" -ForegroundColor Red
    foreach ($f in $failures) { Write-Host "  - $f" -ForegroundColor Red }
    exit 1
}

Write-Host "`nPASS: Repository sync checks succeeded." -ForegroundColor Green
exit 0
