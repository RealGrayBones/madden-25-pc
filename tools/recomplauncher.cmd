@echo off
rem RecompLauncher starts this. Players of the project itself use "Madden 25.exe".
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0recomplauncher.ps1" %*
exit /b %errorlevel%
