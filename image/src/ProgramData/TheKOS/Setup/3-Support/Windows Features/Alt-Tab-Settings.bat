@echo off
:: PowerShell started from here loads modules only from Windows' folders, never from the user's (an elevated one would run them).
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
title Alt-Tab Settings
:: Ensure admin privileges
fltmc >nul 2>&1 || (
    echo Administrator privileges are required.
    PowerShell -NoProfile Start -Verb RunAs '%0' 2> nul || (
        echo Right-click on the script and select "Run as administrator".
        pause & exit 1
    )
    exit 0
)
setlocal EnableExtensions DisableDelayedExpansion
echo [1] Immersive Alt-Tab
echo [2] Classic Alt-Tab
set /p input=":"
if "%input%"=="1" (
    goto e
) else if "%input%"=="2" (
    goto d
) else (
    exit
)

:e
setlocal EnableExtensions DisableDelayedExpansion
Reg.exe add "HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer" /v "AltTabSettings" /t REG_DWORD /d "0" /f
Reg.exe add "HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer" /v "HoverSelectDesktops" /t REG_DWORD /d "1" /f
cls
taskkill /f /im explorer.exe
start explorer.exe
endlocal
exit /b 0

:d 
setlocal EnableExtensions DisableDelayedExpansion
Reg.exe add "HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer" /v "AltTabSettings" /t REG_DWORD /d "1" /f
Reg.exe add "HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer" /v "HoverSelectDesktops" /t REG_DWORD /d "0" /f
cls
taskkill /f /im explorer.exe
start explorer.exe
endlocal
exit /b 0