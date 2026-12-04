@echo off
setlocal

set "role=Host"
if not "%~1"=="" (
    if /i "%~1"=="host" (
        set "role=Host"
    ) else if /i "%~1"=="client" (
        set "role=Client"
    ) else if /i "%~1"=="solo" (
        set "role=Solo"
    ) else goto usage
)

set "runName=menu"
if not exist "%~dp0.lab\r\HSK-menu\manifest.json" set "runName=ready"
if not "%~2"=="" set "runName=%~2"
for /f "eol=| delims=ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_" %%I in ("%runName%") do goto usage

set "launchArgs="
if /i "%~3"=="--connect" if "%role%"=="Client" set "launchArgs=-connect=127.0.0.1:30502"
if /i "%~3"=="--quicktest-host" if "%role%"=="Host" if /i "%runName%"=="quicktest" if defined HSK_LAB_TEST_TOKEN set "launchArgs=-quicktest -hsk-lab-autohost=%HSK_LAB_TEST_TOKEN%"
if /i "%~3"=="--quicktest-client" if "%role%"=="Client" if /i "%runName%"=="quicktest" if defined HSK_LAB_TEST_TOKEN set "launchArgs=-hsk-lab-autojoin=%HSK_LAB_TEST_TOKEN%"
if not "%~3"=="" if not defined launchArgs goto usage
if not "%~4"=="" goto usage

set "run=%~dp0.lab\r\HSK-%runName%"
set "game=%run%\game"
set "data=%run%\%role%"
set "log=%data%\Player.log"
if not exist "%game%\RimWorldWin64.exe" goto missing
if not exist "%data%\Config\ModsConfig.xml" goto missing

if exist "%log%" (
    copy /Y "%log%" "%data%\Player-prev.log" >nul
    if errorlevel 1 exit /b 1
)

if /i "%~3"=="--quicktest-host" goto quicktest
if /i "%~3"=="--quicktest-client" goto quicktest

start "" /D "%game%" "%game%\RimWorldWin64.exe" "-savedatafolder=%data:\=/%" "-username=Lab%role%" -logFile "%log%" -screen-fullscreen 0 -screen-width 1120 -screen-height 720 %launchArgs%
exit /b %errorlevel%

:quicktest
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "%~dp0lab\Start-QuicktestGame.ps1" -GameDirectory "%game%" -DataDirectory "%data%" -Role "%role%"
exit /b %errorlevel%

:missing
echo Prepared HSK profile not found: "%run%"
exit /b 1

:usage
echo Usage: Start-HSK.cmd [host ^| client ^| solo] [run] [--connect for client]
exit /b 2
