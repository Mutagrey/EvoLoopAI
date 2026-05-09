@echo off
setlocal
set "ROOT=%~dp0.."
where dotnet >nul 2>nul
if not %ERRORLEVEL%==0 (
  echo dotnet SDK is required to build from source. Install .NET SDK 6.0+ or use a published self-contained binary. 1>&2
  exit /b 1
)
dotnet build "%ROOT%\Agent.sln" %*
exit /b %ERRORLEVEL%
