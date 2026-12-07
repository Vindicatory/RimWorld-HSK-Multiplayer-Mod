@echo off
setlocal DisableDelayedExpansion
call "%~dp0lab\Lab.cmd" quicktest %*
set "result=%errorlevel%"
if not "%result%"=="0" if /i not "%~1"=="--no-pause" if /i not "%~2"=="--no-pause" if /i not "%~3"=="--no-pause" pause
exit /b %result%
