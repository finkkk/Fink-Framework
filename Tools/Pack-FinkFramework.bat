@echo off
setlocal
chcp 65001 >nul

where pwsh >nul 2>nul
if %errorlevel%==0 (
    set "PS_EXE=pwsh"
) else (
    set "PS_EXE=powershell"
)

if "%~1"=="" (
    "%PS_EXE%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0Pack-FinkFramework.ps1" -Interactive
) else (
    "%PS_EXE%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0Pack-FinkFramework.ps1" %*
)
set "EXIT_CODE=%errorlevel%"
echo.
if not "%EXIT_CODE%"=="0" (
    echo [ERROR] Script exited with code %EXIT_CODE%.
)
pause
exit /b %EXIT_CODE%
