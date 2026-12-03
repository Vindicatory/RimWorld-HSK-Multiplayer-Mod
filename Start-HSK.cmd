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

start "" /D "%game%" "%game%\RimWorldWin64.exe" "-savedatafolder=%data:\=/%" "-username=Lab%role%" -logFile "%log%" -screen-fullscreen 0 -screen-width 1120 -screen-height 720
exit /b %errorlevel%

:missing
echo Prepared HSK profile not found: "%run%"
exit /b 1

:usage
echo Usage: Start-HSK.cmd [host ^| client ^| solo] [run]
exit /b 2
