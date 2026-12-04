@echo off
setlocal DisableDelayedExpansion

if /i "%~1"=="--test-all" (
    set "HSK_LAB_FULL_TEST=1"
    shift /1
) else set "HSK_LAB_FULL_TEST="

if not "%~2"=="" goto usage
if not "%~1"=="" if /i not "%~1"=="--no-pause" goto usage

set "HSK_LAB_QUICKTEST_RUN=%~dp0.lab\r\HSK-quicktest"
set "HSK_LAB_TEST_TOKEN=%RANDOM%-%RANDOM%-%RANDOM%"
set "monitorArgs="
if /i "%~1"=="--no-pause" set "monitorArgs=-NoPause"

findstr /L /C:"0007-wire-parallel-quicktest.patch" "%HSK_LAB_QUICKTEST_RUN%\manifest.json" >nul 2>&1
if errorlevel 1 goto missing
if not exist "%HSK_LAB_QUICKTEST_RUN%\Host\Config\ModsConfig.xml" goto missing
if not exist "%HSK_LAB_QUICKTEST_RUN%\Client\Config\ModsConfig.xml" goto missing
if defined HSK_LAB_FULL_TEST (
    pwsh.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "%~dp0lab\Prepare-QuicktestChecks.ps1"
    if errorlevel 1 goto error
    set "monitorArgs=%monitorArgs% -TestAll"
)

rem RimWorld applies Prefs.xml after reading Unity's display arguments.
powershell.exe -NoProfile -NonInteractive -Command ^
    "$ErrorActionPreference = 'Stop'; $settings = @{ fullscreen = 'False'; screenWidth = '1120'; screenHeight = '768' };" ^
    "foreach ($role in 'Host', 'Client') {" ^
    "  $path = Join-Path $env:HSK_LAB_QUICKTEST_RUN ($role + '\Config\Prefs.xml');" ^
    "  $prefs = [xml]::new(); $prefs.PreserveWhitespace = $true;" ^
    "  if (Test-Path -LiteralPath $path) { $prefs.Load($path) } else { $prefs.LoadXml('<PrefsData/>') };" ^
    "  foreach ($name in $settings.Keys) {" ^
    "    $node = $prefs.SelectSingleNode('/PrefsData/' + $name);" ^
    "    if (-not $node) { $node = $prefs.CreateElement($name); [void]$prefs.DocumentElement.AppendChild($node) };" ^
    "    $node.InnerText = $settings[$name];" ^
    "  }; $prefs.Save($path);" ^
    "  $reportPath = Join-Path $env:HSK_LAB_QUICKTEST_RUN ($role + '\MpDesyncs');" ^
    "  $reports = if (Test-Path -LiteralPath $reportPath -PathType Container) { Get-Item -LiteralPath $reportPath };" ^
    "  if ($reports -and $reports.PSIsContainer -and -not ($reports.Attributes -band [IO.FileAttributes]::ReparsePoint)) {" ^
    "    try {" ^
    "      $old = Get-ChildItem -LiteralPath $reports.FullName -File -Filter 'Desync-*.zip' | Where-Object { $_.Name -match '^Desync-[0-9]+\.zip$' } | Sort-Object LastWriteTimeUtc, Name -Descending | Select-Object -Skip 1;" ^
    "      foreach ($archive in $old) { Remove-Item -LiteralPath $archive.FullName };" ^
    "    } catch { Write-Warning ('Could not remove old Quicktest desync reports for ' + $role + '. ' + $_.Exception.Message) };" ^
    "  };" ^
    "}"
if errorlevel 1 (
    echo Could not set the Quicktest window preferences.
    goto error
)

echo [1/2] Starting the host and generating a Quicktest colony.
call "%~dp0Start-HSK.cmd" host quicktest --quicktest-host
if errorlevel 1 goto failed

echo [2/2] Starting the client. It will join once the colony is ready.
call "%~dp0Start-HSK.cmd" client quicktest --quicktest-client
if errorlevel 1 goto failed

goto monitor

:missing
echo The Quicktest profile needs the current Multiplayer build.
echo Run Build and Prepare -Profile HSK -Run quicktest first.
goto error

:failed
set "monitorArgs=%monitorArgs% -LaunchFailed"

:monitor
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0lab\Watch-Quicktest.ps1" %monitorArgs%
exit /b %errorlevel%

:error
if /i not "%~1"=="--no-pause" pause
exit /b 1

:usage
echo Usage: Start-HSK-Host+Client.cmd [--test-all] [--no-pause]
exit /b 2
