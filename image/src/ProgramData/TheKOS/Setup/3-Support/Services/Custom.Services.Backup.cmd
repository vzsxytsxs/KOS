@echo off
:: PowerShell started from here loads modules only from Windows' folders, never from the user's (an elevated one would run them).
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
PowerShell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0ServiceBackup.ps1" -Mode Capture -Snapshot Custom.Backup.Services
if errorlevel 1 (echo Backup failed.) else (echo Backup complete.)
pause
