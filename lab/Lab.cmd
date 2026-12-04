@echo off
setlocal DisableDelayedExpansion
set "labProject=%~dp0tools\HskLab\HskLab.Cli.csproj"
dotnet build "%labProject%" -c Release --nologo --verbosity quiet -m:1 -p:NuGetAudit=false
if errorlevel 1 exit /b %errorlevel%

set "labBin=%~dp0tools\HskLab\bin\Release\net6.0"
set "labSessions=%~dp0..\.lab\cli-sessions"
if not exist "%labSessions%\." mkdir "%labSessions%" 2>nul
set "labSession=%labSessions%\%RANDOM%-%RANDOM%-%RANDOM%"
mkdir "%labSession%" 2>nul
if errorlevel 1 (
    >&2 echo Could not create a private lab tool session in "%labSessions%".
    exit /b 1
)

rem The running CLI must not lock the files that a nested build updates.
set "labResult=1"
for %%F in (HskLab.Cli.dll HskLab.Cli.deps.json HskLab.Cli.runtimeconfig.json) do (
    copy /y "%labBin%\%%F" "%labSession%\%%F" >nul
    if errorlevel 1 goto cleanup
)
dotnet "%labSession%\HskLab.Cli.dll" "%~dp0.." %*
set "labResult=%errorlevel%"

:cleanup
for %%F in (HskLab.Cli.dll HskLab.Cli.deps.json HskLab.Cli.runtimeconfig.json) do (
    if exist "%labSession%\%%F" del /q "%labSession%\%%F"
)
rmdir "%labSession%" 2>nul
exit /b %labResult%
