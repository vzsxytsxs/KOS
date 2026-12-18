@echo off
setlocal EnableExtensions EnableDelayedExpansion
:: cmd skips the current folder when looking for programs: a powershell.exe or reg.bat dropped next to this script is not run.
set "NoDefaultCurrentDirectoryInExePath=1"
:: PowerShell started from here loads modules only from Windows' folders, never from the user's (an elevated one would run them).
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
fltmc >nul 2>&1 && goto KOS_ADMIN
:: The sign-in hook starts this for every user, most of them standard users: "reapply" never raises a UAC prompt, it just does nothing without rights.
if /i "%~1"=="reapply" exit /b 0
set "KOS_SCRIPT=%~f0"
set "KOS_SCRIPT_ARGS=%*"
powershell.exe -NoProfile -Command "try { $a=@{}; if ($env:KOS_SCRIPT_ARGS) { $a.ArgumentList=$env:KOS_SCRIPT_ARGS }; $p=Start-Process -FilePath $env:KOS_SCRIPT -Verb RunAs -Wait -PassThru @a; exit $p.ExitCode } catch { exit 1 }"
exit /b %errorlevel%
:KOS_ADMIN
:: Microsoft Defender and SmartScreen on or off, for an image where Defender is installed (HKLM\SOFTWARE\TheKOS\DefenderMode = Disabled: installed but off).
:: Usage: "Defender Enable-Disable.cmd" on | off | reapply
::   on      Defender and SmartScreen back to Windows' defaults (the policies below are deleted, the services get their Windows start values).
::   off     the policies RunOnce.cmd writes for "Windows Defender - Ancel" and the service start values set to disabled; remembers it in DefenderOff = 1.
::   reapply (every sign-in, from startuptweaks.cmd) turns it off again when it was left off and Windows or a Defender platform update turned it back on.
:: Exit codes: 0 done, 2 bad usage, 3 Defender was removed from this image (DefenderMode = Removed: irreversible, nothing is changed),
::             4 Tamper Protection is on, or its state can't be read (Windows reverts these changes while it is on: turn it off in Windows Security first;
::               "off" is refused; only an explicit 0x0 or 0x4 lets it go on).
:: Restart afterwards for the services and drivers.
set "TK=HKLM\SOFTWARE\TheKOS"
set "POL=HKLM\SOFTWARE\Policies\Microsoft"
set "svc=HKLM\SYSTEM\CurrentControlSet\Services"
set "action=%~1"
if /i "%action%"=="on" goto readmode
if /i "%action%"=="off" goto readmode
if /i "%action%"=="reapply" goto readmode
exit /b 2

:readmode
set "mode="
for /f "tokens=2*" %%A in ('reg query "%TK%" /v DefenderMode 2^>nul') do if /i "%%A"=="REG_SZ" set "mode=%%B"
:: Only Disabled or Removed (REG_SZ) count as a marker. No usable marker (an image from before it): Defender is there only when its service key AND
:: its engine (MsMpEng.exe) are on disk; a leftover key without the files is a removed Defender.
if /i not "!mode!"=="Disabled" if /i not "!mode!"=="Removed" set "mode="
if not defined mode (
    set "mode=Removed"
    reg query "%svc%\WinDefend" >nul 2>&1 && (
        if exist "%ProgramFiles%\Windows Defender\MsMpEng.exe" set "mode=Disabled"
        for /d %%D in ("%ProgramData%\Microsoft\Windows Defender\Platform\*") do if exist "%%D\MsMpEng.exe" set "mode=Disabled"
    )
)
if /i "!mode!"=="Removed" (
    if /i not "%action%"=="reapply" echo Defender was removed from this image: nothing to turn %action%.
    exit /b 3
)
if /i "%action%"=="on" goto on
if /i "%action%"=="reapply" (
    set "wasOff="
    for /f "tokens=2*" %%A in ('reg query "%TK%" /v DefenderOff 2^>nul') do if /i "%%A"=="REG_SZ" set "wasOff=%%B"
    if not "!wasOff!"=="1" exit /b 0
)

:off
set "tamper="
for /f "tokens=2,3" %%A in ('reg query "HKLM\SOFTWARE\Microsoft\Windows Defender\Features" /v TamperProtection 2^>nul') do if /i "%%A"=="REG_DWORD" set "tamper=%%B"
:: Only an explicit "off" (0x0 or 0x4) lets it go on: on (0x5), absent, unreadable or anything else stops, here and at the sign-in hook.
set "tamperOff="
if /i "!tamper!"=="0x0" set "tamperOff=1"
if /i "!tamper!"=="0x4" set "tamperOff=1"
if not defined tamperOff (
    if /i "%action%"=="reapply" exit /b 0
    echo Tamper Protection is on or its state cannot be read: turn it off in Windows Security first, or Windows undoes this.
    exit /b 4
)
reg add "%POL%\Windows Defender" /v DisableAntiSpyware /t REG_DWORD /d 1 /f >nul
reg add "%POL%\Windows Defender" /v DisableRoutinelyTakingAction /t REG_DWORD /d 1 /f >nul
reg add "%POL%\Windows Defender" /v ServiceKeepAlive /t REG_DWORD /d 0 /f >nul
reg add "%POL%\Windows Defender\Real-Time Protection" /v DisableBehaviorMonitoring /t REG_DWORD /d 1 /f >nul
reg add "%POL%\Windows Defender\Real-Time Protection" /v DisableIOAVProtection /t REG_DWORD /d 1 /f >nul
reg add "%POL%\Windows Defender\Real-Time Protection" /v DisableOnAccessProtection /t REG_DWORD /d 1 /f >nul
reg add "%POL%\Windows Defender\Real-Time Protection" /v DisableRealtimeMonitoring /t REG_DWORD /d 1 /f >nul
reg add "%POL%\Windows\System" /v EnableSmartScreen /t REG_DWORD /d 0 /f >nul
reg add "%POL%\Windows Defender\SmartScreen" /v ConfigureAppInstallControlEnabled /t REG_DWORD /d 0 /f >nul
for %%S in (Sense WinDefend WdFilter WdBoot WdNisDrv WdNisSvc) do (
    reg query "%svc%\%%S" >nul 2>&1 && %SystemRoot%\superUser64.exe /ws Reg.exe add "%svc%\%%S" /v Start /t REG_DWORD /d 4 /f >nul 2>&1
)
sc stop WinDefend >nul 2>&1
reg add "%TK%" /v DefenderOff /t REG_SZ /d 1 /f >nul
exit /b 0

:on
reg delete "%POL%\Windows Defender" /v DisableAntiSpyware /f >nul 2>&1
reg delete "%POL%\Windows Defender" /v DisableRoutinelyTakingAction /f >nul 2>&1
reg delete "%POL%\Windows Defender" /v ServiceKeepAlive /f >nul 2>&1
reg delete "%POL%\Windows Defender\Real-Time Protection" /v DisableBehaviorMonitoring /f >nul 2>&1
reg delete "%POL%\Windows Defender\Real-Time Protection" /v DisableIOAVProtection /f >nul 2>&1
reg delete "%POL%\Windows Defender\Real-Time Protection" /v DisableOnAccessProtection /f >nul 2>&1
reg delete "%POL%\Windows Defender\Real-Time Protection" /v DisableRealtimeMonitoring /f >nul 2>&1
reg delete "%POL%\Windows\System" /v EnableSmartScreen /f >nul 2>&1
reg delete "%POL%\Windows Defender\SmartScreen" /v ConfigureAppInstallControlEnabled /f >nul 2>&1
:: Windows' own start values: WinDefend automatic, the two boot drivers at boot, the others on demand.
for %%P in (WinDefend:2 Sense:3 WdFilter:0 WdBoot:0 WdNisDrv:3 WdNisSvc:3) do for /f "tokens=1,2 delims=:" %%S in ("%%P") do (
    reg query "%svc%\%%S" >nul 2>&1 && %SystemRoot%\superUser64.exe /ws Reg.exe add "%svc%\%%S" /v Start /t REG_DWORD /d %%T /f >nul 2>&1
)
sc start WinDefend >nul 2>&1
reg add "%TK%" /v DefenderOff /t REG_SZ /d 0 /f >nul
exit /b 0
