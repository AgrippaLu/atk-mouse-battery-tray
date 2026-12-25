@echo off
chcp 65001 >nul
"%~dp0诊断读取.exe" --once
echo.
echo 说明：offline = 接收器没连上（鼠标关机/接收器没插）；no-reply = 设备在但鼠标休眠没回电。
pause
