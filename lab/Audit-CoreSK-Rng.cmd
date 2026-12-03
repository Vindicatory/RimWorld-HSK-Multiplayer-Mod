@echo off
setlocal DisableDelayedExpansion

if not "%~1"=="" (
    call "%~dp0Audit-Rng.cmd" %*
    exit /b
)
call "%~dp0Audit-Rng.cmd" "%~dp0..\.lab\r\HSK-quicktest\game\Mods\Core_SK\Assemblies\Core_SK.dll"
exit /b %errorlevel%
