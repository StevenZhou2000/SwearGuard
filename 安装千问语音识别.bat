@echo off
chcp 65001 >nul
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\setup-qwen.ps1"
if errorlevel 1 (
  echo.
  echo 安装未完成，请查看上方提示。已经下载的部分会保留，重新双击可从断点继续。
  pause
  exit /b 1
)
echo.
echo 千问语音识别安装完成！现在可以打开 别骂了.exe 使用。
pause