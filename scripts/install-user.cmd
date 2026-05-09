@echo off
setlocal EnableExtensions
set "ROOT=%~dp0.."
set "INSTALL_DIR=%LOCALAPPDATA%\LocalCodingAgent\bin"
set "SOURCE_EXE=%ROOT%\publish\win-x64\agent.exe"

if /I "%~1"=="/uninstall" goto uninstall
if /I "%~1"=="--uninstall" goto uninstall

if not "%~1"=="" set "SOURCE_EXE=%~1"
if not "%~2"=="" set "INSTALL_DIR=%~2"

if not exist "%SOURCE_EXE%" (
  echo Published executable not found: %SOURCE_EXE% 1>&2
  exit /b 1
)

if not exist "%INSTALL_DIR%" mkdir "%INSTALL_DIR%"
copy /Y "%SOURCE_EXE%" "%INSTALL_DIR%\agent.exe" >nul

for /f "tokens=2*" %%A in ('reg query HKCU\Environment /v Path 2^>nul') do set "USER_PATH=%%B"
if "%USER_PATH%"=="" (
  reg add HKCU\Environment /v Path /t REG_EXPAND_SZ /d "%INSTALL_DIR%" /f >nul
) else (
  echo ;%USER_PATH%; | find /I ";%INSTALL_DIR%;" >nul
  if errorlevel 1 reg add HKCU\Environment /v Path /t REG_EXPAND_SZ /d "%USER_PATH%;%INSTALL_DIR%" /f >nul
)

echo Installed agent to: %INSTALL_DIR%\agent.exe
echo Open a new terminal, then run: agent version
exit /b 0

:uninstall
if exist "%INSTALL_DIR%\agent.exe" del /F /Q "%INSTALL_DIR%\agent.exe"
echo Removed agent.exe from: %INSTALL_DIR%
echo Remove %INSTALL_DIR% from the user Path if it is no longer needed.
exit /b 0
