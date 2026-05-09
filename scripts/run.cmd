@echo off
setlocal
set "ROOT=%~dp0.."
set "AGENT_EXE=%ROOT%\publish\win-x64\agent.exe"
if exist "%AGENT_EXE%" (
  "%AGENT_EXE%" %*
  exit /b %ERRORLEVEL%
)

where dotnet >nul 2>nul
if %ERRORLEVEL%==0 (
  dotnet run --project "%ROOT%\src\Agent.Cli" -- %*
  exit /b %ERRORLEVEL%
)

echo No published agent.exe found and dotnet is not installed. 1>&2
echo Expected binary: %AGENT_EXE% 1>&2
exit /b 1
