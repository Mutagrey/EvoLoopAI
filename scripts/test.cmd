@echo off
setlocal
set "ROOT=%~dp0.."
where dotnet >nul 2>nul
if not %ERRORLEVEL%==0 (
  echo dotnet SDK is required to run source tests. 1>&2
  exit /b 1
)
dotnet run --project "%ROOT%\tests\Agent.Tests" -- %*
exit /b %ERRORLEVEL%
