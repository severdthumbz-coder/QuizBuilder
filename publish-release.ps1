<#
    publish-release.ps1 -- Publish a GitHub Release for Quiz Builder.

    Creates (or updates) a GitHub Release tagged from version.json and uploads
    BOTH deliverables:
      * the desktop app  : the version-stamped self-contained .exe zip
      * the Android build : the signed, sideloadable .apk

    What it does, in order:
      1. Read version.json -> tag like v0.26.0.66.
      2. Locate the desktop zip (in the archives folder) and the Android APK.
         With -Build, it runs build.bat / build-android.ps1 first to produce any
         that are missing.
      3. gh release create <tag> <files...>  (or gh release upload if the release
         already exists), with generated notes.

    Prerequisites:
      * GitHub CLI (gh) installed and authenticated: run `gh auth login` once.
      * Run from inside the repo (any folder under it) OR pass -Repo owner/name.

    Usage:
      ./publish-release.ps1                 publish using artifacts already built
      ./publish-release.ps1 -Build          build desktop + Android first, then publish
      ./publish-release.ps1 -Draft          create the release as a draft
      ./publish-release.ps1 -Prerelease     mark it a pre-release
      ./publish-release.ps1 -Repo me/QuizBuilder   target a specific repo
      ./publish-release.ps1 -AndroidConfiguration Release   use a Release APK

    Notes:
      * A Debug APK is debug-signed -- fine for sideloading/testing, NOT the Play
        Store. For a store build, produce a Release APK with a real keystore
        (see build-android.ps1) and pass -AndroidConfiguration Release.
      * This script never pushes code or commits. It only creates a Release and
        uploads the two files. gh creates the tag at the latest commit of the
        repo's DEFAULT BRANCH on GitHub -- so push your build-66 commit first, or
        pass -Target <branch|sha> to pin the tag. (The git one-liner the build
        prints does the push.)
#>

[CmdletBinding()]
param(
    [switch]$Build,
    [switch]$Draft,
    [switch]$Prerelease,
    [string]$Repo,
    [ValidateSet('Debug', 'Release')]
    [string]$AndroidConfiguration = 'Debug',
    # Overwrite the release's assets if the release/tag already exists.
    [switch]$Force,
    # Commit-ish the tag should point at (branch, SHA, or tag). Defaults to the
    # latest commit of the repo's default branch on GitHub, which is gh's own
    # default. Pass this (e.g. -Target main, or a SHA) to pin it explicitly.
    [string]$Target
)

$ErrorActionPreference = 'Stop'
$ScriptVersion = 'publish-release 1.0'
Set-Location -Path $PSScriptRoot

function Write-Stage([string]$t) { Write-Host "`n==> $t" -ForegroundColor Cyan }
function Fail([string]$m) { Write-Host "`n[ERROR] $m" -ForegroundColor Red; exit 1 }

Write-Stage 'Quiz Builder release publisher'
Write-Host "  $ScriptVersion"

# --- 1. gh present and authenticated ---------------------------------------- #
$gh = Get-Command gh -ErrorAction SilentlyContinue
if (-not $gh) {
    Fail @"
GitHub CLI (gh) is not installed or not on PATH.
Install it from https://cli.github.com/ (or: winget install GitHub.cli),
then run 'gh auth login' once, and re-run this script.
"@
}

# gh auth status writes to stderr on success -- neutralise the stop-on-stderr
# trap (same hazard as the JDK probe in build-android.ps1) and check the exit code.
$old = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
gh auth status 2>&1 | Out-Null
$authed = ($LASTEXITCODE -eq 0)
$ErrorActionPreference = $old
if (-not $authed) {
    Fail "gh is installed but not authenticated. Run 'gh auth login' and try again."
}
Write-Host "  gh              : installed and authenticated"

# --- 2. version -> tag ------------------------------------------------------ #
if (-not (Test-Path 'version.json')) { Fail "version.json not found (run from the repo root)." }
$v = Get-Content 'version.json' -Raw | ConvertFrom-Json
foreach ($k in 'major', 'minor', 'patch', 'build') {
    if ($null -eq $v.$k) { Fail "version.json is missing '$k'." }
}
$version = "$($v.major).$($v.minor).$($v.patch).$($v.build)"
$tag = "v$version"
Write-Host "  Version         : $version"
Write-Host "  Tag             : $tag"

$repoArgs = @()
if ($Repo) { $repoArgs = @('--repo', $Repo); Write-Host "  Repo            : $Repo" }

# --- 3. optionally build the artifacts -------------------------------------- #
if ($Build) {
    Write-Stage 'Building desktop app (build.bat)'
    & cmd /c "build.bat"
    if ($LASTEXITCODE -ne 0) { Fail "Desktop build failed; fix it before publishing." }

    Write-Stage "Building Android app (build-android.ps1 -Configuration $AndroidConfiguration)"
    & "$PSScriptRoot\build-android.ps1" -Configuration $AndroidConfiguration
    if ($LASTEXITCODE -ne 0) { Fail "Android build failed; fix it before publishing." }
}

# --- 4. locate the desktop zip --------------------------------------------- #
Write-Stage 'Locating artifacts'

# The desktop zip is written to ..\..\archives (a sibling of the repo tree) by
# build.bat, named "QuizBuilder v<version>.zip". Match on the exact version first,
# then fall back to the newest zip there if the exact name isn't present.
$archiveDir = Resolve-Path -Path (Join-Path $PSScriptRoot '..\..\archives') -ErrorAction SilentlyContinue
$desktopZip = $null
if ($archiveDir) {
    $exact = Join-Path $archiveDir.Path "QuizBuilder v$version.zip"
    if (Test-Path $exact) {
        $desktopZip = $exact
    }
    else {
        $newest = Get-ChildItem $archiveDir.Path -Filter '*.zip' -ErrorAction SilentlyContinue |
                  Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($newest) {
            $desktopZip = $newest.FullName
            Write-Host "  (exact-version zip not found; using newest: $($newest.Name))" -ForegroundColor Yellow
        }
    }
}
if (-not $desktopZip) {
    Fail @"
Desktop zip not found in the archives folder.
Expected: ...\archives\QuizBuilder v$version.zip
Run this script with -Build, or run build.bat first.
"@
}
Write-Host "  Desktop zip     : $desktopZip"

# --- 5. locate the signed APK ---------------------------------------------- #
$apkRoot = Join-Path $PSScriptRoot "QuizBuilder.Player\bin\$AndroidConfiguration\net10.0-android"
$apk = $null
if (Test-Path $apkRoot) {
    # Prefer the signed apk (the installable one); fall back to any apk.
    $signedApk = Get-ChildItem $apkRoot -Recurse -Filter '*-Signed.apk' -ErrorAction SilentlyContinue |
                 Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($signedApk) {
        $apk = $signedApk.FullName
    }
    else {
        $anyApk = Get-ChildItem $apkRoot -Recurse -Filter '*.apk' -ErrorAction SilentlyContinue |
                  Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($anyApk) { $apk = $anyApk.FullName }
    }
}
if (-not $apk) {
    Fail @"
Signed APK not found under:
    $apkRoot
Run this script with -Build, or run build-android.ps1 first.
"@
}
Write-Host "  Android APK     : $apk"

# Copy the APK to a clear, version-stamped name so the release asset is obvious.
$apkStaged = Join-Path $env:TEMP "QuizBuilder-Player-v$version.apk"
Copy-Item $apk $apkStaged -Force
Write-Host "  APK asset name  : $(Split-Path $apkStaged -Leaf)"

# --- 6. create or update the release ---------------------------------------- #
Write-Stage "Publishing release $tag"

$assets = @($desktopZip, $apkStaged)

# Does a release for this tag already exist?
$old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
gh release view $tag @repoArgs 2>&1 | Out-Null
$exists = ($LASTEXITCODE -eq 0)
$ErrorActionPreference = $old

if ($exists) {
    if (-not $Force) {
        Fail @"
A release for $tag already exists.
Re-run with -Force to upload/overwrite its assets, or bump 'build' in version.json
for a new release.
"@
    }
    Write-Host "  Release exists; uploading assets with --clobber (-Force)." -ForegroundColor Yellow
    gh release upload $tag @assets --clobber @repoArgs
    if ($LASTEXITCODE -ne 0) { Fail "Uploading assets to the existing release failed." }
}
else {
    $flags = @('--title', "Quiz Builder $version", '--generate-notes')
    if ($Draft)      { $flags += '--draft' }
    if ($Prerelease) { $flags += '--prerelease' }
    if ($Target)     { $flags += @('--target', $Target) }

    gh release create $tag @assets @flags @repoArgs
    if ($LASTEXITCODE -ne 0) { Fail "Creating the release failed." }
}

Write-Stage 'Done'
Write-Host "  Published $tag with:" -ForegroundColor Green
Write-Host "    - $(Split-Path $desktopZip -Leaf)  (desktop)"
Write-Host "    - $(Split-Path $apkStaged  -Leaf)  (Android, signed)"
$view = @('release', 'view', $tag, '--web') + $repoArgs
Write-Host "`n  Open it with: gh $($view -join ' ')"
