@echo off
setlocal EnableExtensions DisableDelayedExpansion
:: DeviceCleanupCmd is optional in the image (its terms forbid automatic downloads, so a build may leave it out)
if exist "%windir%\DeviceCleanupCmd.exe" DeviceCleanupCmd.exe * -s -m:7d
for %%a in (
    WindowsUpdate.log
    setuperr.log
    setupact.log
    lsasetup.log
    DtcInstall.log
    DirectX.log
    Logs\DirectX.log
) do (
    del "%windir%\%%a" >nul 2>&1
)
for %%a in (
    "%windir%\Logs"
    "%windir%\temp"
    "%temp%"
) do (
    rem only what is inside: Windows and programs expect the folders themselves, and an MSI running as SYSTEM fails without the Windows Temp folder
    rem quoted, so a space can't split a path in two; an empty one, TEMP not set, is skipped, never the drive's root
    if not "%%~a"=="" if exist "%%~a\" (
        del /f /s /q "%%~a\*" >nul 2>&1
        for /d %%d in ("%%~a\*") do rd /s /q "%%d" >nul 2>&1
    )
)

set "wupState="
for /f "tokens=2*" %%A in ('reg query "HKLM\SOFTWARE\TheKOS" /v forceDisableWup 2^>nul') do if /i "%%A"=="REG_SZ" set "wupState=%%B"
if "%wupState%"=="1" if defined windir if exist "%windir%\SoftwareDistribution\Download" (
    rd /s /q "%windir%\SoftwareDistribution\Download" >nul 2>&1
)

set "gdidState="
for /f "tokens=2*" %%A in ('reg query "HKLM\SOFTWARE\TheKOS" /v GDIDTRACKING 2^>nul') do if /i "%%A"=="REG_SZ" set "gdidState=%%B"
if "%gdidState%"=="1" if defined LOCALAPPDATA if exist "%LOCALAPPDATA%\ConnectedDevicesPlatform" (
    rd /s /q "%LOCALAPPDATA%\ConnectedDevicesPlatform" >nul 2>&1
)

del "%HOMEPATH%\AppData\Local\updater.log" >nul 2>&1
del "%HOMEPATH%\AppData\Local\UserProducts.xml" >nul 2>&1
exit
