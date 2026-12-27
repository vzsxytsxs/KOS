@echo off
setlocal EnableExtensions
:: cmd skips the current folder when looking for programs: a powershell.exe or reg.bat dropped next to this script is not run.
set "NoDefaultCurrentDirectoryInExePath=1"
:: PowerShell started from here loads modules only from Windows' folders, never from the user's (an elevated one would run them).
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
fltmc >nul 2>&1 && goto KOS_ADMIN
set "KOS_SCRIPT=%~f0"
set "KOS_SCRIPT_ARGS=%*"
powershell.exe -NoProfile -Command "try { $a=@{}; if ($env:KOS_SCRIPT_ARGS) { $a.ArgumentList=$env:KOS_SCRIPT_ARGS }; $p=Start-Process -FilePath $env:KOS_SCRIPT -Verb RunAs -Wait -PassThru @a; exit $p.ExitCode } catch { exit 1 }"
exit /b %errorlevel%
:KOS_ADMIN
title Enable/Disable TextInputHost.exe
:: 1 = on (as Windows), 2 = off: the exe is renamed to .old. Without an argument it asks.
set "TIH=%SystemRoot%\SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\TextInputHost"
echo [1] Enable TextInputHost (emoji, clipboard history and touch keyboard)
echo [2] Disable TextInputHost
set "input=%~1"
if not defined input set /p input=":"
cd /d %SystemRoot%
if not exist "%SystemRoot%\superUser64.exe" (
    echo superUser64.exe is not in the Windows folder, so nothing was changed. Run KOS Setup again: it installs it.
    goto failed
)
if "%input%"=="1" goto on
if "%input%"=="2" goto off
exit /b 2

:on
:: What this script wrote until 2026-12-27 instead of renaming. Only its Debugger value goes: exploit protection's mitigations in the key stay.
reg query "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\TextInputHost.exe" /v Debugger >nul 2>&1 && %SystemRoot%\superUser64.exe /ws Reg.exe delete "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\TextInputHost.exe" /v Debugger /f
reg query "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\WindowsInternal.ComposableShell.Experiences.TextInput.InputApp.exe" /v Debugger >nul 2>&1 && %SystemRoot%\superUser64.exe /ws Reg.exe delete "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\WindowsInternal.ComposableShell.Experiences.TextInput.InputApp.exe" /v Debugger /f
reg query "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\TextInputHost.exe" /v Debugger >nul 2>&1 && goto failed
if not exist "%TIH%.exe" %SystemRoot%\superUser64.exe /ws "%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile $env:PSModulePath='%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules'; Rename-Item -Path "%TIH%.old" -NewName "TextInputHost.exe"
if exist "%TIH%.exe" goto done
goto failed

:off
:: Ended, renamed, and one started in between ended too. -Force: a Windows update puts the .exe back beside an older .old, which is replaced.
%SystemRoot%\superUser64.exe /ws taskkill.exe /im "TextInputHost.exe" /f >nul 2>&1
if exist "%TIH%.exe" %SystemRoot%\superUser64.exe /ws "%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile $env:PSModulePath='%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules'; Move-Item -Force -Path "%TIH%.exe" -Destination "%TIH%.old"
%SystemRoot%\superUser64.exe /ws taskkill.exe /im "TextInputHost.exe" /f >nul 2>&1
if exist "%TIH%.old" if not exist "%TIH%.exe" goto done
goto failed

:done
echo done
if "%~1"=="" pause
exit /b 0

:failed
echo TextInputHost could not be switched.
if "%~1"=="" pause
exit /b 1
