@echo off
setlocal

if /i "%~1"=="quicktest" if "%~2"=="" goto quicktest
if /i "%~1"=="multiplayer" if "%~2"=="" goto multiplayer
if not "%~2"=="" goto usage
if not "%~1"=="" if /i not "%~1"=="--no-pause" goto usage

dotnet test "%~dp0tests\HskLab.Tests.csproj" -c Release -m:1 --nologo --logger "console;verbosity=normal" "-p:RestorePackagesPath=%~dp0..\.lab\nuget"
set "result=%errorlevel%"
if "%~1"=="" pause
exit /b %result%

:multiplayer
pwsh.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0lab.ps1" -Action Test
exit /b %errorlevel%

:quicktest
set "log=%~dp0..\.lab\r\HSK-quicktest\Client\Player.log"
if not exist "%log%" (
    echo Quicktest client log not found at "%log%".
    exit /b 2
)

findstr /L /C:"Desynced after last valid tick" "%log%"
if errorlevel 2 goto unreadable
if not errorlevel 1 (
    echo Quicktest log check failed. See "%log%".
    exit /b 1
)

findstr /L /C:" Net client connected" "%log%" >nul
if errorlevel 2 goto unreadable
if errorlevel 1 (
    echo The Quicktest client log has no successful network connection.
    exit /b 2
)

findstr /L /X /C:"Game loaded" "%log%" >nul
if errorlevel 2 goto unreadable
if errorlevel 1 (
    echo The Quicktest client log has no completed world load.
    exit /b 2
)

echo The Quicktest client connected and loaded the game. The log contains no recorded desyncs.
exit /b 0

:unreadable
echo Could not read the Quicktest client log at "%log%".
exit /b 2

:usage
echo Usage: Test-HSK.cmd [--no-pause ^| multiplayer ^| quicktest]
exit /b 2
