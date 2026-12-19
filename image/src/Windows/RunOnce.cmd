@echo off
:: Library entry (before anything else): a module calls  call "%KOS_LIB%" --lib :Label args  to use the helpers at the end of this file (:KOSLog, :KOSResult).
if /i "%~1"=="--lib" (
    goto KOSLib
)
:: PowerShell started from here (every module included) loads modules only from Windows' folders, never from the user's (an elevated one would run them).
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
:: cmd skips the current folder when looking for programs, and so does Windows when superUser starts a bare name (its child gets this environment): a reg.exe dropped there is never run.
set "NoDefaultCurrentDirectoryInExePath=1"
title "KOS-26H2 Post-Script / Don't close this Window"
SETLOCAL EnableDelayedExpansion
set "KOS_LOG_ENABLED=0"
set "KOS_LOG_WARN=0"
set "KOS_LOG_FAIL=0"
for /f %%I in ('powershell.exe -NoProfile -Command "Get-Date -Format yyyyMMdd-HHmmss-fff"') do set "KOS_RUN_ID=%%I"
if defined KOS_RUN_ID (
    set "KOS_LOG_DIR=%ProgramData%\TheKOS\Logs\PostSetup\RunOnce-!KOS_RUN_ID!"
    md "!KOS_LOG_DIR!" >nul 2>&1
    if exist "!KOS_LOG_DIR!\" (
        set "KOS_LOG_FILE=!KOS_LOG_DIR!\runonce.log"
        set "KOS_LOG_STATUS=!KOS_LOG_DIR!\status.txt"
        >"!KOS_LOG_STATUS!" echo INCOMPLETE
        if exist "!KOS_LOG_STATUS!" set "KOS_LOG_ENABLED=1"
    )
)
if "!KOS_LOG_ENABLED!"=="0" (
    echo [KOS] WARNING: Post-setup log could not be initialized.
    set "KOS_LOG_DIR=%TEMP%"
)
call :KOSLog "runonce" "START" "0" "Post-setup started"
if /i "%~1"=="--test-logging" (
    if /i "%~2"=="incomplete" exit /b 0
    call :KOSLog "selftest" "OK" "0" "Log write check"
    call :KOSLog "selftest" "WARN" "999" "Simulated warning; no system changes"
    if /i "%~2"=="fail" call :KOSLog "selftest" "FAIL" "998" "Simulated failure; no system changes" "999"
    call :KOSFinalize
    exit /b 0
)
:: Security profile (Basic or Advanced): chosen here, applied further down by the profile script.
call :KOSChooseProfile
call :KOSLog "profile" "INFO" "0" "Security profile !KOS_PROFILE!" "0"
set "KOS_LIB=%~f0"

:: TheKOS itself: only SYSTEM and Administrators may write there, Users read (without it ProgramData lets every user create folders in it, and so create bin, Setup or tools first).
:: What is inside inherits it. Nothing under it is writable by users: the normal (not elevated) Toolbox logs to the user's own profile.
icacls "%ProgramData%\TheKOS" /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX >nul 2>&1
:: bin and Setup hold scripts that run as administrator (the sign-in task, the Toolbox): only SYSTEM and Administrators may write there, Users read and run.
:: By SID (S-1-5-18, S-1-5-32-544, S-1-5-32-545), so it works in any Windows language. Without it ProgramData lets every user create files in them.
icacls "%ProgramData%\TheKOS\bin" /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX >nul 2>&1
icacls "%ProgramData%\TheKOS\Setup" /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX >nul 2>&1
icacls "%ProgramData%\TheKOS\tools" /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX >nul 2>&1

:: The modules. Each is a file of bin\2\RunOnce, run in this order and in this process (same variables). The ACL above comes first: no module
:: is read from a folder that ordinary users can write. A module that is not there is an error in the log, and the run goes on.
call "%ProgramData%\TheKOS\bin\2\RunOnce\10-identity.cmd" || call :KOSModuleError "10-identity"
call "%ProgramData%\TheKOS\bin\2\RunOnce\12-startup-task.cmd" || call :KOSModuleError "12-startup-task"
call "%ProgramData%\TheKOS\bin\2\RunOnce\20-installers.cmd" || call :KOSModuleError "20-installers"
call "%ProgramData%\TheKOS\bin\2\RunOnce\30-registry-import.cmd" || call :KOSModuleError "30-registry-import"
call "%ProgramData%\TheKOS\bin\2\RunOnce\32-system-settings.cmd" || call :KOSModuleError "32-system-settings"
call "%ProgramData%\TheKOS\bin\2\RunOnce\34-devices.cmd" || call :KOSModuleError "34-devices"
call "%ProgramData%\TheKOS\bin\2\RunOnce\40-services-backup.cmd" || call :KOSModuleError "40-services-backup"
call "%ProgramData%\TheKOS\bin\2\RunOnce\42-services-disable.cmd" || call :KOSModuleError "42-services-disable"
call "%ProgramData%\TheKOS\bin\2\RunOnce\44-defender-services.cmd" || call :KOSModuleError "44-defender-services"
call "%ProgramData%\TheKOS\bin\2\RunOnce\46-windows-update.cmd" || call :KOSModuleError "46-windows-update"
call "%ProgramData%\TheKOS\bin\2\RunOnce\48-defender-policy.cmd" || call :KOSModuleError "48-defender-policy"
call "%ProgramData%\TheKOS\bin\2\RunOnce\50-installer-leftovers.cmd" || call :KOSModuleError "50-installer-leftovers"
call "%ProgramData%\TheKOS\bin\2\RunOnce\52-input-and-visuals.cmd" || call :KOSModuleError "52-input-and-visuals"
call "%ProgramData%\TheKOS\bin\2\RunOnce\54-network-audio.cmd" || call :KOSModuleError "54-network-audio"
call "%ProgramData%\TheKOS\bin\2\RunOnce\56-power-profile.cmd" || call :KOSModuleError "56-power-profile"
call "%ProgramData%\TheKOS\bin\2\RunOnce\58-scheduled-tasks.cmd" || call :KOSModuleError "58-scheduled-tasks"
call "%ProgramData%\TheKOS\bin\2\RunOnce\60-nic.cmd" || call :KOSModuleError "60-nic"
call "%ProgramData%\TheKOS\bin\2\RunOnce\62-shell-and-storage.cmd" || call :KOSModuleError "62-shell-and-storage"
call "%ProgramData%\TheKOS\bin\2\RunOnce\64-searchhost.cmd" || call :KOSModuleError "64-searchhost"
call "%ProgramData%\TheKOS\bin\2\RunOnce\66-security-profile.cmd" || call :KOSModuleError "66-security-profile"
call "%ProgramData%\TheKOS\bin\2\RunOnce\70-explorer-notepad.cmd" || call :KOSModuleError "70-explorer-notepad"
call "%ProgramData%\TheKOS\bin\2\RunOnce\72-onedrive.cmd" || call :KOSModuleError "72-onedrive"
call "%ProgramData%\TheKOS\bin\2\RunOnce\74-ai-and-directx.cmd" || call :KOSModuleError "74-ai-and-directx"
call "%ProgramData%\TheKOS\bin\2\RunOnce\76-edge.cmd" || call :KOSModuleError "76-edge"
call "%ProgramData%\TheKOS\bin\2\RunOnce\78-vivetool.cmd" || call :KOSModuleError "78-vivetool"
call "%ProgramData%\TheKOS\bin\2\RunOnce\80-misc.cmd" || call :KOSModuleError "80-misc"
call "%ProgramData%\TheKOS\bin\2\RunOnce\82-baseline.cmd" || call :KOSModuleError "82-baseline"
call "%ProgramData%\TheKOS\bin\2\RunOnce\84-first-boot.cmd" || call :KOSModuleError "84-first-boot"

:: Cleanup
cls
echo [K?] Cleanup
call :KOSLog "cleanup" "START" "0" "One-time dependency cleanup started"
rmdir /s /q "%programdata%\TheKOS\bin\1" >nul 2>&1
rmdir /s /q "%programdata%\TheKOS\bin\2" >nul 2>&1
if exist "%programdata%\TheKOS\bin\1\" call :KOSLog "cleanup-bin1" "WARN" "1" "Dependency directory remains" "501"
if exist "%programdata%\TheKOS\bin\2\" call :KOSLog "cleanup-bin2" "WARN" "1" "One-time script directory remains" "502"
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
    "%windir%\SoftwareDistribution\Download"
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
del "%HOMEPATH%\AppData\Local\updater.log" >nul 2>&1
del "%HOMEPATH%\AppData\Local\UserProducts.xml" >nul 2>&1
call :KOSLog "cleanup" "OK" "0" "One-time cleanup commands completed"

echo [K?] Fix explorer white bar bug
cmd /c "start %windir%\explorer.exe"
taskkill /f /im explorer.exe >nul 2>&1
taskkill /f /im explorer.exe >nul 2>&1
cmd /c "start %windir%\explorer.exe"

:: restart
timeout /t 3 /nobreak >nul 2>&1
shutdown /r /t 3 /c "restarting..."
set "KOS_RC=!errorlevel!"
if not "!KOS_RC!"=="0" (
    call :KOSLog "reboot-request" "FAIL" "!KOS_RC!" "Windows rejected restart request" "503"
) else (
    call :KOSLog "reboot-request" "OK" "0" "Restart scheduled; boot completion not yet verified"
)
call :KOSFinalize
start /b "" cmd /c del "%~f0"&exit /b

:KOSResult
if "%~2"=="0" (
    call :KOSLog "%~1" "OK" "%~2" "%~4" "0"
    exit /b 0
)
if "%~2"=="3010" (
    call :KOSLog "%~1" "INFO" "%~2" "Restart requested by installer" "0"
    exit /b 0
)
call :KOSLog "%~1" "WARN" "%~2" "%~4" "%~3"
exit /b 0

:KOSLog
if /i "%~2"=="WARN" set /a KOS_LOG_WARN+=1 >nul
if /i "%~2"=="FAIL" set /a KOS_LOG_FAIL+=1 >nul
if "!KOS_LOG_ENABLED!"=="1" >>"!KOS_LOG_FILE!" echo [%date% %time%] event=%~1 status=%~2 native_exit=%~3 kos_code=%~5 detail=%~4
exit /b 0

:KOSFinalize
set "KOS_FINAL_STATUS=COMPLETED"
if not "!KOS_LOG_WARN!"=="0" set "KOS_FINAL_STATUS=COMPLETED_WITH_WARNINGS"
if not "!KOS_LOG_FAIL!"=="0" set "KOS_FINAL_STATUS=COMPLETED_WITH_ERRORS"
call :KOSLog "runonce" "INFO" "0" "Final status !KOS_FINAL_STATUS!; warnings !KOS_LOG_WARN!; errors !KOS_LOG_FAIL!" "0"
if "!KOS_LOG_ENABLED!"=="1" >"!KOS_LOG_STATUS!" echo !KOS_FINAL_STATUS! warnings=!KOS_LOG_WARN! errors=!KOS_LOG_FAIL!
exit /b 0

:KOSChooseProfile
:: A profile already saved in HKLM\SOFTWARE\TheKOS\Profile (e.g. test image) skips the question.
set "KOS_PROFILE="
for /f "tokens=2*" %%A in ('reg query "HKLM\SOFTWARE\TheKOS" /v Profile 2^>nul ^| findstr /i "REG_SZ"') do set "KOS_PROFILE=%%B"
if /i "!KOS_PROFILE!"=="basic" exit /b 0
if /i "!KOS_PROFILE!"=="advanced" exit /b 0
if /i "!KOS_PROFILE!"=="extreme" (set "KOS_PROFILE=advanced" & exit /b 0)
cls
echo.
echo  KOS security profile
echo  ====================
echo.
echo  [B] Basic - default
echo      Keeps the Windows protections that anti-cheats and some apps expect:
echo      DEP on, CFG on, Spectre/Meltdown and process mitigations on,
echo      VBS / memory integrity as Windows sets it, hypervisor available,
echo      DMA remapping and the default firewall rules kept.
echo.
echo  [A] Advanced
echo      Turns those protections off for the lowest overhead:
echo      DEP off, CFG off, Spectre/Meltdown and process mitigations off,
echo      VBS and memory integrity off, hypervisor off, DMA remapping off,
echo      firewall rules cleared. Some anti-cheats such as FACEIT and Vanguard
echo      may refuse to run.
echo.
echo  UAC is off in both profiles: programs you start run as administrator without asking.
echo  To turn it on: KOS Toolbox, Tweaks, Security, User Account Control (UAC).
echo  Both get the same debloat, privacy, services and performance tweaks.
echo  Defender and SmartScreen: as chosen when this image was built (removed unless the build kept them).
echo  To switch later: Setup\3-Support\Windows Features\Security Profile Basic-Advanced.cmd
echo.
set "KOS_PROFILE=basic"
choice /c BA /n /t 80 /d B /m "Choose B or A - Basic in 80 seconds: "
:: Only the exact answer A (choice returns 2) selects Advanced. "if errorlevel 2" alone is true for any code from 2 up, and a choice that was cut off or failed (255) must never pick the
:: profile that turns DEP and the firewall rules off; the two nested tests also do not depend on a variable called ERRORLEVEL (which "%errorlevel%" would read first). Basic is set BEFORE choice: a set after it would reset the errorlevel.
if errorlevel 2 if not errorlevel 3 set "KOS_PROFILE=advanced"
cls
exit /b 0

:KOSLib
:: call "%KOS_LIB%" --lib :Label args: the arguments after the label are what the label sees as %~1, %~2 ... (as with  call :Label args)
:: Only the helpers below can be reached this way: the label is never taken from the arguments as text to run.
set "KOS_LIB_TARGET="
for %%L in (:KOSLog :KOSResult :KOSModuleError) do (
    if /i "%~2"=="%%L" set "KOS_LIB_TARGET=%%L"
)
if not defined KOS_LIB_TARGET exit /b 1
shift
shift
goto %KOS_LIB_TARGET%

:KOSModuleError
call :KOSLog "module-error" "FAIL" "1" "Module %~1 is missing or ended with an error" "601"
exit /b 0
