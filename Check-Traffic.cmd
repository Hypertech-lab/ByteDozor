@echo off
setlocal
cd /d "%~dp0win-x64"
if not exist "ByteDozor.Windows.Tests.exe" (
  echo Extract all files before running the test.
  pause
  exit /b 1
)
ByteDozor.Windows.Tests.exe --etw
if errorlevel 1 (
  echo Check failed. Run this file as administrator and review the error.
  pause
  exit /b 1
)
pause
