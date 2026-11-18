@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: .NET SDK is missing. Install .NET 9 SDK or newer first.
  exit /b 2
)
echo ===== RESTORE =====
dotnet restore ContextIndex.sln || exit /b 1
echo ===== BUILD =====
dotnet build ContextIndex.sln -c Debug --no-restore || exit /b 1
echo ===== SOURCE / SQLITE INTEGRATION TESTS =====
dotnet run --project src/ContextIndex.Tests -c Debug --no-build || exit /b 1
echo ===== ALL AUTOMATED CHECKS COMPLETED =====
echo Next: launch src/ContextIndex.Web in Visual Studio using F5 and validate UI and MCP.
exit /b 0
