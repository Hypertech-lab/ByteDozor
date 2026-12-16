@echo off
setlocal
cd /d "%~dp0"
set "APP=src\ByteDozor.Windows\bin\Release\net10.0-windows\ByteDozor.exe"
if not exist "%APP%" (
  echo Build the project first using Build.cmd.
  pause
  exit /b 1
)
start "" "%APP%"
