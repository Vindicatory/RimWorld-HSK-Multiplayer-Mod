@echo off
setlocal DisableDelayedExpansion
if "%~1"=="" goto usage
if not "%~2"=="" goto usage
call "%~dp0Lab.cmd" Release -Version "%~1"
exit /b %errorlevel%

:usage
echo Usage: Build-Release.cmd 0.1.0-alpha.1
exit /b 2
