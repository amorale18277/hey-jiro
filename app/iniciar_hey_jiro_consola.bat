@echo off
cd /d "%~dp0"
if not exist "HeyJiroCLI.exe" (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0compilar.ps1"
)
"%~dp0HeyJiroCLI.exe" --console
pause
