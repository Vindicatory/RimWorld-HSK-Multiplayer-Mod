@echo off
setlocal DisableDelayedExpansion

if not "%~1"=="" if /i not "%~1"=="--no-pause" (
    echo Usage: Start-HSK-Test.cmd [--no-pause]
    exit /b 2
)

set "HSK_LAB_QUICKTEST_RUN=%~dp0.lab\r\HSK-quicktest"
set "log=%HSK_LAB_QUICKTEST_RUN%\Host\Player.log"
set "HSK_LAB_TEST_TOKEN=%RANDOM%-%RANDOM%-%RANDOM%"

findstr /L /C:"0002-auto-host-quicktest.patch" "%HSK_LAB_QUICKTEST_RUN%\manifest.json" >nul 2>&1
if errorlevel 1 goto missing
if not exist "%HSK_LAB_QUICKTEST_RUN%\Host\Config\ModsConfig.xml" goto missing
if not exist "%HSK_LAB_QUICKTEST_RUN%\Client\Config\ModsConfig.xml" goto missing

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
    "  $reports = Get-Item -LiteralPath (Join-Path $env:HSK_LAB_QUICKTEST_RUN ($role + '\MpDesyncs')) -ErrorAction SilentlyContinue;" ^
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

set "attempts=120"
:wait
findstr /L /C:"-hsk-lab-autohost=%HSK_LAB_TEST_TOKEN%" "%log%" >nul 2>&1
if not errorlevel 1 (
    findstr /L /X /C:"Server started." "%log%" >nul 2>&1
    if not errorlevel 1 goto client
    findstr /L /C:"HSK Lab quicktest could not start its local server." "%log%" >nul 2>&1
    if not errorlevel 1 goto failed
)
set /a attempts-=1 >nul
if %attempts% leq 0 goto failed
timeout /t 2 /nobreak >nul
if errorlevel 1 goto failed
goto wait

:client
echo [2/2] Host is ready. Starting the client on 127.0.0.1:30502.
call "%~dp0Start-HSK.cmd" client quicktest --connect
if errorlevel 1 goto failed
exit /b 0

:missing
echo The Quicktest profile needs the current Multiplayer build.
echo Run Build and Prepare -Profile HSK -Run quicktest first.
goto error

:failed
echo Quicktest startup failed. Check the host log below.
echo "%log%"

:error
if /i not "%~1"=="--no-pause" pause
exit /b 1
