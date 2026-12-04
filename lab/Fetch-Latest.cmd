@echo off
setlocal DisableDelayedExpansion

set "pauseOnExit=1"
if /i "%~1"=="--no-pause" set "pauseOnExit=0"
if not "%~1"=="" if /i not "%~1"=="--no-pause" (
    echo Usage: Fetch-Latest.cmd [--no-pause]
    exit /b 2
)

for %%I in ("%~dp0..\.lab\latest") do set "latest=%%~fI"
set "result=1"

echo.
echo   RimWorld Lab  /  Upstream Sources
echo   ---------------------------------
echo   Destination: "%latest%"
echo.

where git.exe >nul 2>&1
if errorlevel 1 (
    echo   Git for Windows was not found on PATH.
    goto finish
)

if not exist "%latest%\" mkdir "%latest%"
if errorlevel 1 goto finish
set "result=0"

echo   [1/2] Hardcore SK / master
call :sync "https://github.com/HardcoreSK/Hardcore-SK.git" master "%latest%\Hardcore-SK"
if errorlevel 1 set "result=1"

echo.
echo   [2/2] RimWorld Multiplayer / dev
call :sync "https://github.com/rwmt/Multiplayer.git" dev "%latest%\Multiplayer"
if errorlevel 1 set "result=1"

echo.
echo   ---------------------------------
if "%result%"=="0" echo   Ready. Working profiles use the pinned versions in Lab.cmd.

:finish
if not "%result%"=="0" echo   Update incomplete. See the message above.
echo.
if "%pauseOnExit%"=="1" pause
exit /b %result%

:sync
set "upstreamUrl=%~1"
set "upstreamBranch=%~2"
set "checkout=%~3"
if not exist "%checkout%\.git" (
    if exist "%checkout%\" (
        echo   A directory already exists without a Git checkout: "%checkout%"
        exit /b 1
    )
    git clone --depth 1 --single-branch --branch "%upstreamBranch%" --recurse-submodules --shallow-submodules --progress "%upstreamUrl%" "%checkout%"
    if errorlevel 1 exit /b 1
) else (
    git -C "%checkout%" status --porcelain --untracked-files=normal --ignore-submodules=none >nul
    if errorlevel 1 exit /b 1
    for /f "delims=" %%I in ('git -C "%checkout%" status --porcelain --untracked-files^=normal --ignore-submodules^=none') do (
        echo   Local changes found in "%checkout%". Save them before updating.
        exit /b 1
    )
    git -C "%checkout%" switch --quiet "%upstreamBranch%"
    if errorlevel 1 exit /b 1
    git -C "%checkout%" fetch --progress "%upstreamUrl%" "refs/heads/%upstreamBranch%:refs/remotes/origin/%upstreamBranch%"
    if errorlevel 1 exit /b 1
    git -C "%checkout%" merge-base --is-ancestor HEAD FETCH_HEAD
    if errorlevel 1 (
        echo   Upstream is not a fast-forward of "%checkout%".
        exit /b 1
    )
    git -C "%checkout%" merge --ff-only --quiet FETCH_HEAD
    if errorlevel 1 exit /b 1
    git -C "%checkout%" submodule update --init --recursive --depth 1 --quiet
    if errorlevel 1 exit /b 1
)
git -C "%checkout%" log -1 --format="  Commit: %%h  %%cs  %%s"
if errorlevel 1 exit /b 1
echo   Path: "%checkout%"
exit /b 0
