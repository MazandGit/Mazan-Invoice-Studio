@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\build-release.ps1"
if errorlevel 1 (
  echo Build failed. Read the error above.
  pause
  exit /b 1
)
echo Installer is in artifacts\installer
pause
