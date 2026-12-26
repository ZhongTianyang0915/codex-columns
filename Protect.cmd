@echo off
setlocal
if exist "%~dp0CodexColumns.exe" (
    start "" "%~dp0CodexColumns.exe" --protect
    exit /b
)
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Start.ps1" -Protect
if errorlevel 1 pause
