@echo off
setlocal
set "SCRIPT_DIR=%~dp0"
set "RID=%~1"
if "%RID%"=="" set "RID=win-x64"

call "%SCRIPT_DIR%build.cmd"
if errorlevel 1 exit /b %ERRORLEVEL%

call "%SCRIPT_DIR%test.cmd"
if errorlevel 1 exit /b %ERRORLEVEL%

call "%SCRIPT_DIR%publish.cmd" %RID%
if errorlevel 1 exit /b %ERRORLEVEL%

call "%SCRIPT_DIR%package.cmd" %RID%
exit /b %ERRORLEVEL%
