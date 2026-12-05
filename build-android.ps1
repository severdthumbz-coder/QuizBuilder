<#
================================================================================
  Quiz Player - Android build script (PowerShell)

  Builds the .NET MAUI Android player (QuizBuilder.Player) into an installable
  artifact. Mirrors build.bat's spirit: check the toolchain up front, stage the
  output clearly, and fail with a message you can act on rather than a wall of
  MSBuild noise.

  USAGE
    ./build-android.ps1                       Debug APK (prints path; no install)
    ./build-android.ps1 -Configuration Release   Release APK + AAB (needs keystore)
    ./build-android.ps1 -Install              Build Debug, then adb-install it
    ./build-android.ps1 -Launch              Install, then launch on the device
    ./build-android.ps1 -Launch -Device emulator-5554   ...target one device
    ./build-android.ps1 -Clean                Clean first
    ./build-android.ps1 -NoBuildCore          Skip the Core net10 sanity build

  -Launch implies -Install. -Device <serial> selects the adb target and is
  required only when more than one device/emulator is connected.

  DEFAULT: Debug. A Debug build is signed with Android's auto-generated debug
  key, needs no keystore, and can be sideloaded straight onto a phone -- the
  fast inner loop. Release trims + AOT-compiles and produces BOTH an APK (for
  direct install/testing) and an AAB (for the Play Store), signed with YOUR
  keystore if these environment variables are set:

      QB_KEYSTORE          path to the .keystore / .jks file
      QB_KEYSTORE_PASS     keystore (store) password
      QB_KEY_ALIAS         key alias inside the keystore
      QB_KEY_PASS          key password (defaults to QB_KEYSTORE_PASS if unset)

  If those are absent, a Release build still runs but stays debug-signed and
  prints how to sign it -- it never silently produces something you think is
  release-signed when it isn't.

  REQUIREMENTS
    - .NET 10 SDK (MAUI 10 ships with .NET 10)
    - The Android MAUI workload: dotnet workload install android maui
      (some setups expose it as a single id: dotnet workload install maui-android)
    - A JDK + Android SDK (the workload's acquisition can install these)
================================================================================
#>

[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',

    [switch]$Install,
    [string]$Device,
    [switch]$Launch,
    [switch]$Clean,
    [switch]$NoBuildCore,
    [switch]$SkipWorkloadCheck,

    # Point the build at a specific JDK home (containing bin\java.exe) when auto-
    # detection can't find a compatible one. Must still be in the supported range.
    [string]$JdkHome
)

$ErrorActionPreference = 'Stop'

# Run from the script's own directory so it works from anywhere.
Set-Location -Path $PSScriptRoot

$Project     = 'QuizBuilder.Player/QuizBuilder.Player.csproj'
$CoreProject = 'QuizBuilder.Core/QuizBuilder.Core.csproj'
$Framework   = 'net10.0-android'
# Package id (must match <ApplicationId> in the .csproj). Used to launch the app
# via adb after install; the launcher activity is resolved by intent category so
# we never hardcode MAUI's generated activity class name.
$PackageId   = 'com.severdthumbz.quizplayer'

function Write-Stage([string]$text) {
    Write-Host ''
    Write-Host "==> $text" -ForegroundColor Cyan
}

function Fail([string]$text) {
    Write-Host ''
    Write-Host "[ERROR] $text" -ForegroundColor Red
    exit 1
}

# ----------------------------------------------------------------------------
#  Toolchain checks -- clear messages beat cryptic MSBuild failures.
# ----------------------------------------------------------------------------
Write-Stage 'Checking the toolchain'

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Fail "The .NET SDK was not found on PATH. Install the .NET 10 SDK from https://dot.net"
}

$sdkVersion = (& dotnet --version).Trim()
Write-Host "  .NET SDK        : $sdkVersion"

# The Android build needs the maui-android workload. Detect it robustly via the
# machine-readable JSON (the human table is formatted and localised, so string-
# matching its text is brittle -- it produced false "not installed" errors even
# right after a successful install). We check the JSON 'installed' list, and if
# that call fails for any reason we fall back to a permissive text scan rather
# than blocking a machine that genuinely has the workload.
# The Android build needs the Android MAUI workload. Detecting it by name is
# genuinely fiddly: depending on how it was installed and the SDK version, the
# installed list can read `android`, `maui`, `maui-android`, `maui-mobile`, or a
# versioned/aliased form -- and a prior false "not installed" here blocked a
# machine that actually had it. So we accept any of those names, and if the name
# check is inconclusive we fall back to the fact that actually matters: is the
# Android build pack present on disk? If MSBuild can find the Android SDK pack,
# the workload is effectively there regardless of what the list calls it.
# $workloadReport is shown in the failure message so a real miss is diagnosable.
$hasWorkload = $false
$workloadReport = ''

# Any of these tokens in an installed-workload id means we're good.
$wanted = @('android', 'maui', 'maui-android', 'maui-mobile')

if ($SkipWorkloadCheck) {
    Write-Host "  MAUI workload   : check skipped (-SkipWorkloadCheck)"
    $hasWorkload = $true
}

# (1) machine-readable JSON: the installed ids as an array.
if (-not $hasWorkload) {
    try {
        $mr = & dotnet workload list --machine-readable 2>$null | Out-String
        $start = $mr.IndexOf('{'); $end = $mr.LastIndexOf('}')
        if ($start -ge 0 -and $end -gt $start) {
            $json = $mr.Substring($start, $end - $start + 1) | ConvertFrom-Json
            if ($json.installed) {
                $workloadReport = ($json.installed -join ', ')
                foreach ($id in $json.installed) {
                    if ($wanted -contains $id) { $hasWorkload = $true; break }
                }
            }
        }
    }
    catch { }
}

# (2) plain-text list: match a workload id at the start of a row (the first
# column), so 'android', 'maui', etc. are caught however the table is localised.
if (-not $hasWorkload) {
    $listText = (& dotnet workload list 2>$null | Out-String)
    if ($listText) {
        if (-not $workloadReport) {
            # Pull the id column from each data row for the diagnostic report.
            # Skip the header and separator rows: a real workload id is lower-case
            # and is NOT one of the column headings (which vary by locale but are
            # commonly Workload/Installed/Manifest/Source/Use/Id).
            $headerWords = @('workload','installed','manifest','source','use','id',
                             'version','installation')
            $ids = @()
            foreach ($line in ($listText -split "`r?`n")) {
                if ($line -match '^\s*([a-z][a-z0-9.\-]+)\s' -and
                    $headerWords -notcontains $Matches[1].ToLower()) {
                    $ids += $Matches[1]
                }
            }
            $workloadReport = ($ids | Select-Object -Unique) -join ', '
        }
        if ($listText -match '(?im)^\s*(android|maui|maui-android|maui-mobile)\b') {
            $hasWorkload = $true
        }
    }
}

# (3) last resort: the name check was inconclusive, so look for the Android SDK
# pack on disk. If it's installed, the build will work no matter what the list
# said -- better to proceed than to block a working machine on a naming quirk.
if (-not $hasWorkload) {
    $packRoots = @(
        (Join-Path $env:ProgramFiles 'dotnet\packs\Microsoft.Android.Sdk.Windows'),
        (Join-Path $env:ProgramFiles 'dotnet\packs\Microsoft.Android.Sdk')
    )
    foreach ($pr in $packRoots) {
        if ((Test-Path $pr) -and (Get-ChildItem $pr -Directory -ErrorAction SilentlyContinue)) {
            $hasWorkload = $true
            # Confirmed by the pack on disk; the scraped text report is unreliable
            # here (it can catch header words), so state the real basis instead.
            $workloadReport = 'confirmed via Android SDK pack on disk'
            Write-Host "  MAUI workload   : name check inconclusive, but the Android SDK pack" -ForegroundColor Yellow
            Write-Host "                    is installed -- proceeding." -ForegroundColor Yellow
            break
        }
    }
}

if (-not $hasWorkload) {
    Fail @"
The Android MAUI workload does not appear to be installed.
Install it (an elevated / admin shell is usually needed) with EITHER:
    dotnet workload install android maui
  or, on some setups:
    dotnet workload install maui-android

Installed workloads this script saw: $(if ($workloadReport) { $workloadReport } else { '(none reported)' })

If 'dotnet workload list' shows an Android/MAUI workload but you still see this,
it's a naming mismatch, not a missing install -- re-run with -SkipWorkloadCheck
to bypass the name check (the build itself will still verify the real tooling).
"@
}
if (-not $SkipWorkloadCheck -and $hasWorkload -and $workloadReport) {
    Write-Host "  MAUI workload   : present ($workloadReport)"
} elseif (-not $SkipWorkloadCheck) {
    Write-Host "  MAUI workload   : present"
}
Write-Host "  Configuration   : $Configuration"
Write-Host "  Target framework: $Framework"

# ----------------------------------------------------------------------------
#  Android SDK: find it, pass it to MSBuild explicitly, and make sure its
#  licenses are accepted. The MAUI workload installs the Android *build tooling*
#  but NOT the Android SDK itself (the platform jars / build-tools / platform-
#  tools), so a fresh machine fails with XA5300 until the SDK is present. We
#  detect the standard install locations rather than relying on .NET's auto-
#  detection, which misses non-default layouts. The resolved path is handed to
#  the build via -p:AndroidSdkDirectory so it works even when ANDROID_HOME is
#  unset.
# ----------------------------------------------------------------------------
$androidSdkArgs = @()
$sdkCandidates = @(
    $env:ANDROID_HOME,
    $env:ANDROID_SDK_ROOT,
    (Join-Path $env:LOCALAPPDATA 'Android\Sdk'),
    (Join-Path $env:ProgramData  'Android\Sdk'),
    (Join-Path $env:USERPROFILE  'Android\Sdk')
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -Unique

$androidSdk = $null
foreach ($cand in $sdkCandidates) {
    # A real SDK has a platforms/ or platform-tools/ folder; a bare empty dir
    # (which .NET would still try and fail on) does not.
    if ((Test-Path (Join-Path $cand 'platform-tools')) -or
        (Test-Path (Join-Path $cand 'platforms'))) {
        $androidSdk = $cand
        break
    }
}

if ($androidSdk) {
    Write-Host "  Android SDK     : $androidSdk"
    $androidSdkArgs = @("-p:AndroidSdkDirectory=$androidSdk")

    # Accept SDK licenses if the command-line tools are present. A pending
    # licence also causes a build failure, and accepting is safe and idempotent.
    $sdkManager = Get-ChildItem -Path (Join-Path $androidSdk 'cmdline-tools') `
                    -Filter 'sdkmanager.bat' -Recurse -ErrorAction SilentlyContinue |
                  Select-Object -First 1
    if ($sdkManager) {
        try {
            Write-Host "  Accepting Android SDK licenses (idempotent)..."
            # 'y' to every prompt; suppress the noisy output.
            cmd /c "echo y| `"$($sdkManager.FullName)`" --licenses" *> $null
        }
        catch {
            Write-Host "  (Could not auto-accept licenses; if the build reports a" -ForegroundColor Yellow
            Write-Host "   licence error, run sdkmanager --licenses by hand.)" -ForegroundColor Yellow
        }
    }
}
else {
    Write-Host ''
    Write-Host "  Android SDK     : NOT FOUND." -ForegroundColor Yellow
    Write-Host "  The MAUI workload does not include the Android SDK itself." -ForegroundColor Yellow
    Write-Host "  Easiest fix: install Android Studio (https://developer.android.com/studio)" -ForegroundColor Yellow
    Write-Host "  and let its first-run wizard download the SDK to the default location." -ForegroundColor Yellow
    Write-Host "  Then re-run this script; it will detect and use it automatically." -ForegroundColor Yellow
    Write-Host "  (If your SDK is in a custom path, set ANDROID_HOME to it and re-run.)" -ForegroundColor Yellow
    Fail 'Android SDK not found (XA5300 would follow). See the note above.'
}

# ----------------------------------------------------------------------------
#  Java SDK (JDK): the Android build compiles Java glue and needs a JDK in the
#  range the installed Android SDK supports. For Microsoft.Android.Sdk 35-36
#  that is JDK 17-21; a too-new JDK (e.g. 24/25) is REJECTED by the Android
#  tooling with error XA0030, even though `java.exe` runs fine. So it is not
#  enough to find *a* JDK -- we must find a COMPATIBLE one and pass it
#  explicitly via -p:JavaSdkDirectory, or MSBuild falls back to JAVA_HOME/PATH
#  (which is exactly how a stray JDK 25 slips in).
#
#  Android Studio bundles a compatible JBR, so on most machines one is already
#  present; we just have to prefer it over an incompatible JAVA_HOME. We probe
#  each candidate's real version and pick the first in range, newest allowed
#  first. JAVA_HOME is still considered, but no longer blindly trusted.
# ----------------------------------------------------------------------------

# Supported major-version window. Min is a hard floor (older fails XA0031);
# max is the highest the current Android SDK tooling accepts. Bump MaxJdkMajor
# when a newer Android SDK starts supporting a newer JDK.
$MinJdkMajor = 17
$MaxJdkMajor = 21

# Returns the JDK major version for a JDK home, or $null if it cannot be read.
function Get-JdkMajor([string]$jdkHome) {
    $javaExe = Join-Path $jdkHome 'bin\java.exe'
    if (-not (Test-Path $javaExe)) { return $null }
    try {
        # `java -version` writes to stderr; capture both streams.
        $out = & $javaExe '-version' 2>&1 | Out-String
    } catch { return $null }
    # Matches: version "21.0.2"  OR  version "1.8.0_301" (old scheme).
    if ($out -match 'version "(\d+)(?:\.(\d+))?') {
        $a = [int]$Matches[1]
        # Legacy 1.x naming: "1.8" means 8.
        if ($a -eq 1 -and $Matches[2]) { return [int]$Matches[2] }
        return $a
    }
    return $null
}

$javaSdkArgs = @()
$jdkCandidates = @()

# An explicit -JdkHome wins -- considered first, still version-checked below so a
# wrong one fails with the same clear message rather than a cryptic build error.
if ($JdkHome) { $jdkCandidates += $JdkHome }

# Environment pointers next (considered, not blindly trusted -- version-checked
# below like every other candidate).
if ($env:JAVA_HOME) { $jdkCandidates += $env:JAVA_HOME }
if ($env:JDK_HOME)  { $jdkCandidates += $env:JDK_HOME }

# Android Studio's bundled JetBrains Runtime (a complete, always-compatible JDK),
# across the install layouts Studio has used. Both 'jbr' and the older 'jre'.
$studioRoots = @(
    (Join-Path $env:ProgramFiles 'Android\Android Studio'),
    (Join-Path ${env:ProgramFiles(x86)} 'Android\Android Studio'),
    (Join-Path $env:LOCALAPPDATA 'Programs\Android Studio'),
    (Join-Path $env:LOCALAPPDATA 'JetBrains\Toolbox\apps\android-studio')  # Toolbox
)
foreach ($sr in $studioRoots) {
    if (-not (Test-Path $sr)) { continue }
    foreach ($sub in @('jbr', 'jre')) {
        $p = Join-Path $sr $sub
        if (Test-Path $p) { $jdkCandidates += $p }
    }
    # Toolbox nests the actual install under a versioned folder; look one level in.
    Get-ChildItem $sr -Directory -ErrorAction SilentlyContinue | ForEach-Object {
        foreach ($sub in @('jbr', 'jre')) {
            $p = Join-Path $_.FullName $sub
            if (Test-Path $p) { $jdkCandidates += $p }
        }
    }
}

# Common JDK vendors' install roots. Match jdk* AND temurin*/jbr*/zulu* folder
# names, and look one level deeper too (Adoptium nests jdk-21.0.x-hotspot).
$vendorRoots = @(
    (Join-Path $env:ProgramFiles 'Microsoft'),
    (Join-Path $env:ProgramFiles 'Eclipse Adoptium'),
    (Join-Path $env:ProgramFiles 'Eclipse Foundation'),
    (Join-Path $env:ProgramFiles 'Java'),
    (Join-Path $env:ProgramFiles 'Amazon Corretto'),
    (Join-Path $env:ProgramFiles 'Zulu'),
    (Join-Path $env:ProgramFiles 'BellSoft\LibericaJDK'),
    (Join-Path ${env:ProgramFiles(x86)} 'Java'),
    (Join-Path $env:LOCALAPPDATA 'Programs\Eclipse Adoptium')  # winget per-user
)
foreach ($root in $vendorRoots) {
    if (-not (Test-Path $root)) { continue }
    Get-ChildItem $root -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '(?i)^(jdk|temurin|zulu|corretto|liberica|openjdk)' } |
        Sort-Object Name -Descending |
        ForEach-Object { $jdkCandidates += $_.FullName }
}

# The .NET Android workload / its OpenJDK can live beside the SDK or under the
# workload packs; include the likely spots.
if ($androidSdk) {
    $wljdk = Join-Path $androidSdk 'jdk'
    if (Test-Path $wljdk) { $jdkCandidates += $wljdk }
}
$msOpenJdk = Join-Path $env:ProgramFiles 'dotnet\sdk-manifests'   # not a jdk; skip
# Microsoft ships an OpenJDK the MAUI workload can use under the user profile too.
foreach ($extra in @(
    (Join-Path $env:LOCALAPPDATA 'Android\jdk'),
    (Join-Path $env:USERPROFILE  '.dotnet\tools\jdk'))) {
    if (Test-Path $extra) {
        $jdkCandidates += $extra
        Get-ChildItem $extra -Directory -ErrorAction SilentlyContinue |
            ForEach-Object { $jdkCandidates += $_.FullName }
    }
}

# Finally, resolve `java` on PATH to its real JDK home (two levels up from
# bin\java.exe), so a JDK that's only on PATH is still considered.
$javaOnPath = Get-Command java.exe -ErrorAction SilentlyContinue
if ($javaOnPath) {
    try {
        $real = (Get-Item $javaOnPath.Source).Target
        $exe = if ($real) { $real } else { $javaOnPath.Source }   # follow a shim/symlink
        $home = Split-Path (Split-Path $exe -Parent) -Parent       # ...\bin\java.exe -> ...
        if ($home -and (Test-Path (Join-Path $home 'bin\java.exe'))) { $jdkCandidates += $home }
    } catch { }
}

# Walk candidates, probing versions. Prefer an in-range JDK; remember the best
# in-range (highest allowed) and also note any out-of-range finds so the error
# message can be specific ("found 25, need <= 21") instead of "none found".
$javaSdk = $null
$bestMajor = -1
$rejected = @()
foreach ($cand in ($jdkCandidates | Where-Object { $_ } | Select-Object -Unique)) {
    $major = Get-JdkMajor $cand
    if ($null -eq $major) { continue }
    if ($major -ge $MinJdkMajor -and $major -le $MaxJdkMajor) {
        # In range. Keep the highest allowed major we see.
        if ($major -gt $bestMajor) { $bestMajor = $major; $javaSdk = $cand }
    }
    else {
        $rejected += "$cand (JDK $major)"
    }
}

if ($javaSdk) {
    Write-Host "  Java SDK (JDK)  : $javaSdk (JDK $bestMajor)"
    $javaSdkArgs = @("-p:JavaSdkDirectory=$javaSdk")
}
else {
    Write-Host ''
    Write-Host "  Java SDK (JDK)  : no COMPATIBLE JDK found (need $MinJdkMajor-$MaxJdkMajor)." -ForegroundColor Yellow
    if ($rejected.Count -gt 0) {
        Write-Host "  Found, but OUT OF RANGE for the Android SDK:" -ForegroundColor Yellow
        foreach ($r in $rejected) { Write-Host "    - $r" -ForegroundColor Yellow }
        Write-Host "  (A too-new JDK is the XA0030 error -- a newer JDK does not work here.)" -ForegroundColor Yellow
    } else {
        Write-Host "  No JDK was found in any of the usual locations." -ForegroundColor Yellow
    }
    Write-Host ''
    Write-Host "  Fix it one of these ways:" -ForegroundColor Yellow
    Write-Host "   1. Install the Microsoft build of OpenJDK 21 (simplest):" -ForegroundColor Yellow
    Write-Host "        winget install Microsoft.OpenJDK.21" -ForegroundColor Yellow
    Write-Host "        (or: https://aka.ms/download-jdk/microsoft-jdk-21-windows-x64.msi )" -ForegroundColor Yellow
    Write-Host "      then re-run this script -- it will auto-detect it." -ForegroundColor Yellow
    Write-Host "   2. If you already have a JDK $MinJdkMajor-$MaxJdkMajor somewhere, point the script at it:" -ForegroundColor Yellow
    Write-Host "        .\build-android.ps1 -JdkHome 'C:\Path\To\jdk-21'" -ForegroundColor Yellow
    Write-Host "   3. If Android Studio is installed, its bundled JBR works:" -ForegroundColor Yellow
    Write-Host "        .\build-android.ps1 -JdkHome 'C:\Program Files\Android\Android Studio\jbr'" -ForegroundColor Yellow
    Fail 'No compatible Java SDK (JDK) found. See the options above.'
}

# ----------------------------------------------------------------------------
#  Android platform (android.jar): the build compiles against a specific API
#  level's android.jar (the Microsoft.Android.Sdk 36.x default is API 36). A
#  freshly-installed Android SDK often lacks that exact platform, giving XA5207.
#  The .NET Android tooling ships an InstallAndroidDependencies target that
#  downloads the missing platform + build-tools; we run it once if the expected
#  android.jar is absent. This touches the network, so it prints a clear notice.
#  Skippable implicitly: if the jar is already there, nothing happens.
# ----------------------------------------------------------------------------
# Determine the compile API level. The SDK pack folder name encodes it
# (Microsoft.Android.Sdk.Windows\36.1.69 -> 36); default to 36 if not found.
$apiLevel = 36
$sdkPackRoot = Join-Path $env:ProgramFiles 'dotnet\packs\Microsoft.Android.Sdk.Windows'
if (Test-Path $sdkPackRoot) {
    $newestPack = Get-ChildItem $sdkPackRoot -Directory -ErrorAction SilentlyContinue |
                  Sort-Object Name -Descending | Select-Object -First 1
    if ($newestPack -and $newestPack.Name -match '^(\d+)\.') {
        $apiLevel = [int]$Matches[1]
    }
}

$androidJar = Join-Path $androidSdk "platforms\android-$apiLevel\android.jar"
if (-not (Test-Path $androidJar)) {
    Write-Stage "Installing Android platform API $apiLevel (one-time, downloads from Google)"
    Write-Host "  Missing: $androidJar"
    Write-Host "  Running InstallAndroidDependencies (accepts SDK licenses)..."
    & dotnet build $Project -t:InstallAndroidDependencies -f $Framework `
        "-p:AndroidSdkDirectory=$androidSdk" `
        "-p:JavaSdkDirectory=$javaSdk" `
        "-p:AcceptAndroidSDKLicenses=true" | Out-Host
    if ($LASTEXITCODE -ne 0) {
        $manualCmd = "  dotnet build -t:InstallAndroidDependencies -f $Framework ""-p:AndroidSdkDirectory=$androidSdk"" ""-p:AcceptAndroidSDKLicenses=true"" $Project"
        Fail ("Failed to install the Android API $apiLevel platform. You can run it manually:`n" + $manualCmd)
    }
    if (-not (Test-Path $androidJar)) {
        Write-Host "  (InstallAndroidDependencies ran but android.jar still absent; the" -ForegroundColor Yellow
        Write-Host "   build below will report the precise remaining gap.)" -ForegroundColor Yellow
    } else {
        Write-Host "  Android platform API $apiLevel installed." -ForegroundColor Green
    }
}
else {
    Write-Host "  Android platform: API $apiLevel present"
}

# ----------------------------------------------------------------------------
#  Optional clean.
# ----------------------------------------------------------------------------
if ($Clean) {
    Write-Stage 'Cleaning'
    & dotnet clean $Project -c $Configuration -f $Framework | Out-Host
    if ($LASTEXITCODE -ne 0) { Fail 'Clean failed.' }
}

# ----------------------------------------------------------------------------
#  Sanity-build Core for net10 first. Core is multi-targeted (net8.0;net10.0);
#  building its net10 slice alone gives a fast, clear failure if the multi-
#  target is wrong, BEFORE the much longer Android build. Skippable with
#  -NoBuildCore once you trust it.
# ----------------------------------------------------------------------------
if (-not $NoBuildCore) {
    Write-Stage 'Building QuizBuilder.Core (net10.0 slice)'
    & dotnet build $CoreProject -c $Configuration -f net10.0 | Out-Host
    if ($LASTEXITCODE -ne 0) {
        Fail 'Core failed to build for net10.0. Fix this before building the Android app.'
    }
}

# ----------------------------------------------------------------------------
#  Resolve signing for Release. Detected, never required: absent keystore ->
#  debug-signed Release with a notice.
# ----------------------------------------------------------------------------
$signArgs = @()
$signed = $false

if ($Configuration -eq 'Release') {
    $ks    = $env:QB_KEYSTORE
    $ksPw  = $env:QB_KEYSTORE_PASS
    $alias = $env:QB_KEY_ALIAS
    $keyPw = if ($env:QB_KEY_PASS) { $env:QB_KEY_PASS } else { $ksPw }

    if ($ks -and $ksPw -and $alias) {
        if (-not (Test-Path $ks)) {
            Fail "QB_KEYSTORE is set to '$ks' but no file exists there."
        }
        $signArgs = @(
            '-p:AndroidKeyStore=true',
            "-p:AndroidSigningKeyStore=$ks",
            "-p:AndroidSigningStorePass=$ksPw",
            "-p:AndroidSigningKeyAlias=$alias",
            "-p:AndroidSigningKeyPass=$keyPw"
        )
        $signed = $true
        Write-Host ''
        Write-Host "  Signing         : release keystore detected ($alias)" -ForegroundColor Green
    }
    else {
        Write-Host ''
        Write-Host "  Signing         : NO keystore env vars -- Release will be DEBUG-SIGNED." -ForegroundColor Yellow
        Write-Host "                    Set QB_KEYSTORE, QB_KEYSTORE_PASS and QB_KEY_ALIAS to sign." -ForegroundColor Yellow
    }
}

# ----------------------------------------------------------------------------
#  Build / publish.
#    Debug   -> dotnet build. We set EmbedAssembliesIntoApk=true so the produced
#               APK is SELF-CONTAINED and can be installed with `adb install`
#               and launched directly. Without it, MAUI debug builds use "Fast
#               Deployment": the .NET assemblies are pushed to the device
#               SEPARATELY from the APK (into a .__override__ folder), so an
#               apk installed by hand launches, finds no assemblies, and aborts
#               with "No assemblies found ... Assuming this is part of Fast
#               Deployment. Exiting". Embedding trades a little rebuild speed for
#               an apk that actually runs when sideloaded -- the right default
#               for a script whose job is to hand you an installable file.
#    Release -> dotnet publish (trim + AOT; embeds assemblies already).
# ----------------------------------------------------------------------------
if ($Configuration -eq 'Debug') {
    Write-Stage 'Building the Android app (Debug APK, self-contained)'
    & dotnet build $Project -c Debug -f $Framework `
        -p:EmbedAssembliesIntoApk=true `
        @androidSdkArgs @javaSdkArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { Fail 'Android build failed.' }
}
else {
    Write-Stage 'Publishing the Android app (Release APK + AAB)'
    & dotnet publish $Project -c Release -f $Framework @signArgs @androidSdkArgs @javaSdkArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { Fail 'Android publish failed.' }
}

# ----------------------------------------------------------------------------
#  Locate and report the artifacts.
# ----------------------------------------------------------------------------
Write-Stage 'Artifacts'

$outputRoot = "QuizBuilder.Player/bin/$Configuration/$Framework"
$apks = @()
$aabs = @()
if (Test-Path $outputRoot) {
    $apks = Get-ChildItem -Path $outputRoot -Recurse -Filter '*.apk' -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -notmatch '-Signed' -or $true } | Sort-Object LastWriteTime
    $aabs = Get-ChildItem -Path $outputRoot -Recurse -Filter '*.aab' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime
}

if ($apks.Count -eq 0 -and $aabs.Count -eq 0) {
    Write-Host "  No .apk/.aab found under $outputRoot." -ForegroundColor Yellow
    Write-Host "  (The build reported success; check the output path above.)"
}
foreach ($f in $apks) { Write-Host "  APK  $($f.FullName)" -ForegroundColor Green }
foreach ($f in $aabs) { Write-Host "  AAB  $($f.FullName)" -ForegroundColor Green }

if ($Configuration -eq 'Release' -and -not $signed) {
    Write-Host ''
    Write-Host "  NOTE: this Release build is debug-signed and NOT suitable for the" -ForegroundColor Yellow
    Write-Host "        Play Store. Provide keystore env vars to produce a signed build." -ForegroundColor Yellow
}

# ----------------------------------------------------------------------------
#  Optional: install a Debug APK on a connected device via adb, and optionally
#  launch it. -Launch implies install (you cannot start what is not deployed).
#  -Device <serial> picks a specific target; without it we auto-detect and, if
#  more than one device is attached, stop and ask rather than guess.
# ----------------------------------------------------------------------------
if ($Install -or $Launch) {
    Write-Stage 'Installing on a connected device (adb)'
    $adb = Get-Command adb -ErrorAction SilentlyContinue
    if (-not $adb) {
        Write-Host "  adb not on PATH; skipping install/launch. The APK path is listed above." -ForegroundColor Yellow
    }
    elseif ($apks.Count -eq 0) {
        Write-Host "  No APK to install (Release produces an AAB for the store; use Debug to sideload)." -ForegroundColor Yellow
    }
    else {
        # -- Resolve the target device serial --------------------------------
        # `adb devices` lists one "serial<TAB>state" per line after a header.
        # We only count entries whose state is exactly 'device' (not 'offline'
        # or 'unauthorized'), so a half-booted emulator does not get chosen.
        $ready = @(& adb devices |
            Select-Object -Skip 1 |
            Where-Object { $_ -match '^\S+\s+device$' } |
            ForEach-Object { ($_ -split '\s+')[0] })

        $serial = $null
        if ($Device) {
            # Honour an explicit choice, but verify it is actually connected so
            # the later command fails here with a clear message, not cryptically.
            if ($ready -notcontains $Device) {
                Fail ("Requested device '$Device' is not connected/ready. Devices ready: " +
                      $(if ($ready.Count) { $ready -join ', ' } else { '(none)' }) + '.')
            }
            $serial = $Device
        }
        elseif ($ready.Count -eq 1) {
            $serial = $ready[0]
        }
        elseif ($ready.Count -eq 0) {
            Fail 'No ready device found. Start an emulator or connect a phone (USB debugging on), then re-run.'
        }
        else {
            Fail ("Multiple devices are connected (" + ($ready -join ', ') +
                  "). Re-run with -Device <serial> (or 'install device=<serial>' via the .bat) to pick one.")
        }

        # `-s <serial>` targets that one device for every adb call below.
        $adbTarget = @('-s', $serial)
        $target = $apks[-1].FullName

        Write-Host "  adb -s $serial install -r `"$target`""
        & adb @adbTarget install -r $target | Out-Host
        if ($LASTEXITCODE -ne 0) { Fail 'adb install failed (is the device authorized and USB debugging on?).' }
        Write-Host "  Installed on $serial." -ForegroundColor Green

        # -- Optionally launch the app ---------------------------------------
        # `monkey` with the LAUNCHER category resolves the app's own launch
        # intent, so we do not need to know MAUI's generated activity name.
        if ($Launch) {
            Write-Host "  Launching $PackageId ..."
            & adb @adbTarget shell monkey -p $PackageId -c android.intent.category.LAUNCHER 1 | Out-Host
            if ($LASTEXITCODE -ne 0) {
                Write-Host "  Launch command returned non-zero; open the app from the launcher if it did not start." -ForegroundColor Yellow
            }
            else {
                Write-Host "  Launched." -ForegroundColor Green
            }
        }
    }
}

Write-Host ''
Write-Host "Done." -ForegroundColor Cyan
