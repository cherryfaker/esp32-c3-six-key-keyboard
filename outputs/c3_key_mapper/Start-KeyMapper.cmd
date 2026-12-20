@echo off
setlocal
where.exe pwsh.exe >nul 2>&1
if errorlevel 1 goto apppath
start "" pwsh.exe -NoLogo -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0KeyMapper.ps1"
exit /b
:apppath
rem Shell launch also searches the Windows App Paths registrations.
start "" pwsh -NoLogo -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0KeyMapper.ps1"
