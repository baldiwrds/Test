@echo off
setlocal
cd /d "%~dp0"
if not exist "dist\NetworkControl.exe" (
  echo EXE not found. Run Build-NetworkControl-Fixed.bat first.
  pause
  exit /b 1
)
start "" "dist\NetworkControl.exe"
