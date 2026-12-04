@echo off
setlocal DisableDelayedExpansion

set "source=%~1"
if not defined source set "source=%~dp0..\.lab\r\HSK-quicktest"
for %%I in ("%source%") do set "source=%%~fI"
set "scope="
if /i "%~2"=="--all" set "scope=--all"
if /i "%~2"=="--preflight" set "scope=--preflight"
if /i "%~2"=="--catalog" set "scope=--catalog"
if /i "%~2"=="--commands" set "scope=--commands"
if not "%~2"=="" if not defined scope goto usage
if not "%~3"=="" goto usage

set "mode="
if exist "%source%\Host\Config\ModsConfig.xml" set "mode=--profile"
if not defined mode if "%scope%"=="--preflight" goto usage
if not defined mode if "%scope%"=="--catalog" goto usage
if not defined mode if "%scope%"=="--commands" goto usage
if not defined mode if /i not "%source:~-4%"==".dll" (
    >&2 echo Profile not found: "%source%". Prepare Quicktest or pass a prepared run directory.
    exit /b 2
)
if not exist "%source%" (
    >&2 echo Assembly not found: "%source%".
    exit /b 2
)

dotnet build "%~dp0tools\RngAudit\RngAudit.csproj" -c Release --nologo --verbosity quiet 1>&2
if errorlevel 1 exit /b %errorlevel%
dotnet "%~dp0tools\RngAudit\bin\Release\net6.0\RngAudit.dll" %mode% "%source%" %scope%
exit /b %errorlevel%

:usage
>&2 echo Usage: Audit-Rng.cmd [prepared run directory ^| assembly.dll] [--all ^| --preflight ^| --catalog ^| --commands]
exit /b 2
