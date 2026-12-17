@echo off
setlocal
cd /d "%~dp0"
set "PATH=%ProgramFiles%\dotnet;%PATH%"
dotnet build ByteDozor.slnx -c Release || goto failure
dotnet run --project tests\ByteDozor.Tests -c Release --no-build || goto failure
dotnet run --project tests\ByteDozor.Windows.Tests -c Release --no-build -- --ui --dropdowns || goto failure
echo Build and tests passed. Double-click Start.cmd.
pause
exit /b 0
:failure
echo Build failed. Check .NET 10 SDK and NuGet access.
pause
exit /b 1
