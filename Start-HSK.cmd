000@echo off
setlocal DisableDelayedExpansion
call "%~dp0lab\Lab.cmd" launch %*
exit /b %errorlevel%
