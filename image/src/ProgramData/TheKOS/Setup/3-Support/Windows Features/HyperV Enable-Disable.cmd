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
:: The whole Hyper-V stack (virtual machines, WSL 2, Docker, Android emulators), the same as the toolbox's "Hyper-V".
:: Usage: "HyperV Enable-Disable.cmd" on or off (with no argument it shows the menu). Restart afterwards.
:: Off also disables the Hyper-V guest drivers (keyboard, video, PCI): don't turn it off inside a Hyper-V virtual machine.
:: The KOS first boot disables gencounter, storflt, hvservice, HvHost and the infrastructure device; on brings them back.
set "input=%~1"
if defined input goto choose
echo [1] Enable Hyper-V
echo [2] Disable Hyper-V
set /p input=":"
:choose
if "%input%"=="1" set "input=on"
if "%input%"=="2" set "input=off"
if /i "%input%"=="on" goto on
if /i "%input%"=="off" goto off
exit /b 2

:on
:: DISM can't enable these features until the restart that finishes turning them off (they already read Disabled; error 14107, "One or more
:: required members of the transaction are not present"): stop before changing anything. VirtualMachinePlatform exists on every edition.
dism.exe /online /enable-feature /featurename:VirtualMachinePlatform /all /quiet /norestart >nul 2>&1
if %errorlevel%==14107 goto pending
for %%v in ("vid 1" "bttflt 0" "vpci 0" "gencounter 3" "hyperkbd 3" "hypervideo 3" "spaceparser 3" "storflt 3" "vmgid 3" "hvservice 3" "HvHost 3" "vdrvroot 3") do (
    for /f "tokens=1,2" %%a in (%%v) do call :svc %%a %%b
)
pnputil.exe /enable-device "ROOT\VID\0000" >nul 2>&1
pnputil.exe /enable-device "ROOT\VID\0001" >nul 2>&1
devmanview /enable "Microsoft Hyper-V Virtualization Infrastructure Driver" >nul 2>&1
devmanview /enable "ROOT\VID\*" /use_wildcard >nul 2>&1
devmanview /enable "Microsoft Virtual Drive Enumerator" >nul 2>&1
devmanview /enable "ROOT\VDRVROOT\*" /use_wildcard >nul 2>&1
bcdedit /set {current} hypervisorlaunchtype Auto >nul
:: Features that don't exist on this edition (Hyper-V on Home) just fail.
for %%F in (Microsoft-Hyper-V-All Microsoft-Hyper-V Microsoft-Hyper-V-Tools-All Microsoft-Hyper-V-Management-PowerShell Microsoft-Hyper-V-Hypervisor Microsoft-Hyper-V-Services Microsoft-Hyper-V-Management-Clients HypervisorPlatform VirtualMachinePlatform) do (
    dism.exe /online /enable-feature /featurename:%%F /all /quiet /norestart >nul 2>&1
)
goto done

:off
for %%F in (Microsoft-Hyper-V-All HypervisorPlatform VirtualMachinePlatform) do (
    dism.exe /online /disable-feature /featurename:%%F /quiet /norestart >nul 2>&1
)
pnputil.exe /disable-device "ROOT\VID\0000" >nul 2>&1
pnputil.exe /disable-device "ROOT\VID\0001" >nul 2>&1
for %%S in (vid bttflt vpci gencounter hyperkbd hypervideo spaceparser storflt vmgid hvservice HvHost) do call :svc %%S 4
:: "on" set hypervisorlaunchtype to Auto: off takes that back (the element is deleted: no hypervisor at boot, the Windows default) unless virtualization-based security,
:: Credential Guard or memory integrity are on or running, which need the hypervisor (VBS that Windows turns on by itself leaves no registry value: the running status is asked too).
set "needhv="
for %%K in ("HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard" "HKLM\SOFTWARE\Policies\Microsoft\Windows\DeviceGuard") do (
    for /f "tokens=3" %%V in ('reg query %%K /v EnableVirtualizationBasedSecurity 2^>nul ^| find "EnableVirtualizationBasedSecurity"') do if "%%V"=="0x1" set "needhv=1"
)
for /f "tokens=3" %%V in ('reg query "HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity" /v Enabled 2^>nul ^| find "Enabled"') do if "%%V"=="0x1" set "needhv=1"
for /f "tokens=3" %%V in ('reg query "HKLM\SYSTEM\CurrentControlSet\Control\Lsa" /v LsaCfgFlags 2^>nul ^| find "LsaCfgFlags"') do if not "%%V"=="0x0" set "needhv=1"
for /f %%V in ('powershell -NoProfile -Command "try { (Get-CimInstance -Namespace root\Microsoft\Windows\DeviceGuard -ClassName Win32_DeviceGuard).VirtualizationBasedSecurityStatus } catch { 0 }" 2^>nul') do if "%%V"=="2" set "needhv=1"
if not defined needhv bcdedit /deletevalue {current} hypervisorlaunchtype >nul 2>&1

:done
echo Done, restart your computer.
if "%~1"=="" pause
exit /b 0

:pending
echo Hyper-V was turned off and Windows hasn't restarted since: restart your computer, then turn Hyper-V on again.
if "%~1"=="" pause
exit /b 3

:: Start type of a Hyper-V driver or service, only where it exists; some are protected, hence superUser (TrustedInstaller).
:svc
reg query "HKLM\SYSTEM\CurrentControlSet\Services\%~1" >nul 2>&1 || exit /b 0
%SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\%~1" /v "Start" /t REG_DWORD /d "%~2" /f >nul 2>&1
exit /b 0
