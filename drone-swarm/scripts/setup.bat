@echo off
REM Drone Swarm Project Setup Script - Batch Wrapper
REM This script launches the PowerShell setup script

REM Check if PowerShell is available
where powershell >nul 2>nul
if %ERRORLEVEL% neq 0 (
    echo ERROR: PowerShell is not available on this system.
    echo Please install PowerShell or run setup.ps1 directly.
    pause
    exit /b 1
)

REM Get the directory where this batch file is located
set SCRIPT_DIR=%~dp0

REM Run the PowerShell script with execution policy bypass
powershell.exe -ExecutionPolicy Bypass -File "%SCRIPT_DIR%setup.ps1" %*

REM Exit with the same error code as PowerShell
exit /b %ERRORLEVEL%
