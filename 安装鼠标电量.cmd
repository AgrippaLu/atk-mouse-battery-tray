@echo off
chcp 65001 >nul
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0autostart\Deploy-AtkMouseTray.ps1"
echo.
pause