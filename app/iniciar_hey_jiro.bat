@echo off
cd /d "%~dp0"
if not exist "HeyJiro.exe" (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0compilar.ps1"
)
start "" "%~dp0HeyJiro.exe"
