@echo off
setlocal
set "ROOT=%~dp0.."
set "RID=%~1"
if "%RID%"=="" set "RID=win-x64"
set "PUBLISH_DIR=%ROOT%\publish\%RID%"
set "DIST_DIR=%ROOT%\dist"
set "ARCHIVE=%DIST_DIR%\agent-%RID%.zip"
set "BINARY=%PUBLISH_DIR%\agent.exe"
set "BINARY_COPY=%DIST_DIR%\agent-%RID%.exe"
if not exist "%PUBLISH_DIR%" (
  echo Publish directory not found: %PUBLISH_DIR% 1>&2
  exit /b 1
)
if not exist "%BINARY%" (
  echo Published executable not found: %BINARY% 1>&2
  exit /b 1
)
if not exist "%DIST_DIR%" mkdir "%DIST_DIR%"
copy /Y "%BINARY%" "%BINARY_COPY%" >nul
powershell -NoProfile -ExecutionPolicy Bypass -Command "Compress-Archive -Path '%BINARY%' -DestinationPath '%ARCHIVE%' -Force"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-FileHash -Algorithm SHA256 '%BINARY_COPY%', '%ARCHIVE%' | ForEach-Object { ($_.Hash.ToLowerInvariant() + '  ' + (Split-Path $_.Path -Leaf)) } | Set-Content -Encoding ASCII '%DIST_DIR%\agent-%RID%.sha256'"
echo %BINARY_COPY%
echo %ARCHIVE%
exit /b %ERRORLEVEL%
