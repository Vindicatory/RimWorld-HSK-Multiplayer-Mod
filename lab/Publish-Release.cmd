@echo off
setlocal DisableDelayedExpansion
if "%~1"=="" goto usage
if not "%~3"=="" goto usage
if /i "%~2"=="--dry-run" goto preview
if not "%~2"=="" goto usage
call "%~dp0Lab.cmd" PublishRelease -Version "%~1"
exit /b %errorlevel%

:preview
call "%~dp0Lab.cmd" PublishRelease -Version "%~1" --dry-run
exit /b %errorlevel%

:usage
echo Usage: Publish-Release.cmd 0.1.0-alpha.1 [--dry-run]
exit /b 2
