@echo off
REM ============================================================================
REM  Quiz Builder - publish a GitHub Release (batch wrapper)
REM
REM  Thin wrapper over publish-release.ps1 so there is ONE source of truth. It
REM  creates a GitHub Release tagged from version.json and uploads BOTH the
REM  desktop .exe zip and the signed Android .apk.
REM
REM  Prerequisites: GitHub CLI (gh) installed and `gh auth login` done once.
REM
REM    publish-release.bat                publish artifacts already built
REM    publish-release.bat build          build desktop + Android first, then publish
REM    publish-release.bat build release   ...using a Release (store-track) APK
REM    publish-release.bat draft          create the release as a draft
REM    publish-release.bat prerelease     mark it a pre-release
REM    publish-release.bat force          overwrite assets if the tag already exists
REM    publish-release.bat repo=me/QuizBuilder   target a specific repo
REM
REM  Flags may be combined in any order.
REM ============================================================================

setlocal EnableDelayedExpansion
pushd "%~dp0"

set "PS_ARGS="

:parse
if "%~1"=="" goto run
if /i "%~1"=="build"      set "PS_ARGS=!PS_ARGS! -Build"
if /i "%~1"=="release"    set "PS_ARGS=!PS_ARGS! -AndroidConfiguration Release"
if /i "%~1"=="draft"      set "PS_ARGS=!PS_ARGS! -Draft"
if /i "%~1"=="prerelease" set "PS_ARGS=!PS_ARGS! -Prerelease"
if /i "%~1"=="force"      set "PS_ARGS=!PS_ARGS! -Force"
REM  repo=<owner/name> targets a repo; target=<branch|sha> pins the tag's commit.
for /f "tokens=1,2 delims==" %%a in ("%~1") do (
    if /i "%%a"=="repo" set "PS_ARGS=!PS_ARGS! -Repo %%b"
    if /i "%%a"=="target" set "PS_ARGS=!PS_ARGS! -Target %%b"
)
shift
goto parse

:run
where pwsh >nul 2>&1
if %errorlevel%==0 (
    set "PWSH=pwsh"
) else (
    set "PWSH=powershell"
)

echo Running: !PWSH! publish-release.ps1!PS_ARGS!
!PWSH! -NoProfile -ExecutionPolicy Bypass -File "publish-release.ps1"!PS_ARGS!
set "EXITCODE=!errorlevel!"

popd
endlocal & exit /b %EXITCODE%
