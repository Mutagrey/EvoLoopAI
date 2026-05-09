@echo off
setlocal
set "ROOT=%~dp0.."
set "RID=%~1"
if "%RID%"=="" set "RID=win-x64"
if "%CONFIGURATION%"=="" set "CONFIGURATION=Release"
set "OUTPUT=%ROOT%\publish\%RID%"
where dotnet >nul 2>nul
if not %ERRORLEVEL%==0 (
  echo dotnet SDK is required to publish from source. Published binaries do not require dotnet at runtime. 1>&2
  exit /b 1
)

if "%NUGET_SOURCE%"=="" (
  dotnet publish "%ROOT%\src\Agent.Tui\Agent.Tui.csproj" -c %CONFIGURATION% -r %RID% --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=false -p:PublishReadyToRun=false -p:ValidateExecutableReferencesMatchSelfContained=false -p:NoWarn=NETSDK1179 -o "%OUTPUT%"
) else (
  dotnet publish "%ROOT%\src\Agent.Tui\Agent.Tui.csproj" -c %CONFIGURATION% -r %RID% --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=false -p:PublishReadyToRun=false -p:ValidateExecutableReferencesMatchSelfContained=false -p:NoWarn=NETSDK1179 -o "%OUTPUT%" --source "%NUGET_SOURCE%"
)
exit /b %ERRORLEVEL%
