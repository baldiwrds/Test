@echo off
setlocal EnableExtensions
cd /d "%~dp0"
title Build Network Control - Stable Modern UI

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"

if not exist "%CSC%" (
  echo ERROR: The .NET Framework C# compiler was not found.
  echo Install the .NET Framework 4.8 Developer Pack, then run this file again.
  pause
  exit /b 1
)
if not exist "NetworkControlFixed.cs" (
  echo ERROR: NetworkControlFixed.cs is missing. Extract the complete ZIP first.
  pause
  exit /b 1
)
if not exist "network-control.manifest" (
  echo ERROR: network-control.manifest is missing. Extract the complete ZIP first.
  pause
  exit /b 1
)

if not exist "dist" mkdir "dist"
del /q "dist\NetworkControl.exe" 2>nul

echo.
echo Building the native Windows desktop application...
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /win32manifest:network-control.manifest /out:"dist\NetworkControl.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Management.dll "NetworkControlFixed.cs"
if errorlevel 1 (
  echo.
  echo BUILD FAILED. Copy the compiler errors and send them for correction.
  pause
  exit /b 1
)

if not exist "dist\NetworkControl.exe" (
  echo ERROR: The compiler did not create the EXE.
  pause
  exit /b 1
)

echo.
echo BUILD SUCCESSFUL.
for %%F in ("dist\NetworkControl.exe") do echo EXE size: %%~zF bytes
echo.
echo This is a native Windows Forms EXE. It does not start PowerShell.
echo UAC will ask for Administrator permission when the application starts.
echo Ethernet control uses Windows WMI first, then netsh fallback if needed.
echo Windows 11 uses DWM native rounded corners; other Windows versions use a rounded-region fallback.
echo.
choice /C YN /N /M "Launch the app now? [Y/N] "
if errorlevel 2 goto done
start "" "%CD%\dist\NetworkControl.exe"
:done
echo.
echo Output: %CD%\dist\NetworkControl.exe
pause
