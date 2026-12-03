@echo off
setlocal

set "assembly=%~1"
if not defined assembly set "assembly=%~dp0.lab\r\HSK-quicktest\game\Mods\Core_SK\Assemblies\Core_SK.dll"
if not exist "%assembly%" (
    >&2 echo Assembly not found: "%assembly%". Prepare Quicktest or pass a DLL path.
    exit /b 2
)
set "scope="
if /i "%~2"=="--all" set "scope=--all"
if not "%~2"=="" if not defined scope exit /b 2
if not "%~3"=="" exit /b 2

dotnet build "%~dp0tools\RngAudit\RngAudit.csproj" -c Release --nologo --verbosity quiet 1>&2
if errorlevel 1 exit /b %errorlevel%
dotnet "%~dp0tools\RngAudit\bin\Release\net6.0\RngAudit.dll" "%assembly%" %scope%
exit /b %errorlevel%
