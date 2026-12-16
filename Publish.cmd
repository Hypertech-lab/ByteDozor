@echo off
setlocal
cd /d "%~dp0"
set "PATH=%ProgramFiles%\dotnet;%PATH%"
dotnet publish src\ByteDozor.Windows\ByteDozor.Windows.csproj -c Release -r win-x64 --self-contained true -o artifacts\win-x64 -p:DebugType=None -p:DebugSymbols=false || goto failure
dotnet publish tests\ByteDozor.Windows.Tests -c Release -r win-x64 --self-contained true -o artifacts\checks -p:DebugType=None -p:DebugSymbols=false || goto failure
powershell.exe -NoProfile -File "%~dp0Package.ps1" || goto failure
echo Published: artifacts\win-x64\ByteDozor.exe
pause
exit /b 0
:failure
echo Publish failed. See the error above.
pause
exit /b 1
