@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\uninstall.ps1" %*
set RESULT=%ERRORLEVEL%
echo.
pause
exit /b %RESULT%
