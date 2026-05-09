@echo off
setlocal
set "ROOT=%~dp0.."
set "WORKSPACE=%~1"
set "LISTEN=%~2"
if "%WORKSPACE%"=="" set "WORKSPACE=%ROOT%"
if "%LISTEN%"=="" set "LISTEN=http://127.0.0.1:5057"
where dotnet >nul 2>nul
if not %ERRORLEVEL%==0 (
  echo Agent.Server is a development host and requires dotnet. The dependency-free artifact is the CLI agent binary. 1>&2
  exit /b 1
)
dotnet run --project "%ROOT%\src\Agent.Server" -- --workspace "%WORKSPACE%" --listen "%LISTEN%"
exit /b %ERRORLEVEL%
