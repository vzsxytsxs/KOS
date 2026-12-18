:: KOS post-setup module 46-windows-update (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "46-windows-update"

:: Windows Update
echo [K?] Windows Update - VantageOS/RaxOS
Reg.exe add "HKLM\SOFTWARE\TheKOS" /v "forceDisableWup" /t REG_SZ /d "1" /f >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\Report policies" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\Schedule Maintenance Work" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\Schedule Scan" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\Schedule Scan Static Task" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\Schedule Wake To Work" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\Schedule Work" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\Start Oobe Expedite Work" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\StartOobeAppsScan_LicenseAccepted" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\StartOobeAppsScan_OobeAppReady" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\StartOobeAppsScanAfterUpdate" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\UIEOrchestrator" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\USO_UxBroker" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UpdateOrchestrator\UUS Failover Task" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\WindowsUpdate\Refresh Group Policy Cache" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\WindowsUpdate\Scheduled Start" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\WaaSMedic\PerformRemediation" >nul 2>&1
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate" /v DoNotConnectToWindowsUpdateInternetLocations /t REG_DWORD /d 1 /f >nul
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate" /v DisableWindowsUpdateAccess /t REG_DWORD /d 1 /f >nul
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v NoAutoUpdate /t REG_DWORD /d 1 /f >nul
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate" /v ExcludeWUDriversInQualityUpdate /t REG_DWORD /d 1 /f >nul
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\DriverSearching" /v SearchOrderConfig /t REG_DWORD /d 0 /f >nul
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching" /v SearchOrderConfig /t REG_DWORD /d 0 /f >nul
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Device Metadata" /v PreventDeviceMetadataFromNetwork /t REG_DWORD /d 1 /f >nul
:: The rest of the Off mode of Windows Update Enable-Disable.cmd (the toolbox's "Windows Update").
reg query "HKLM\SYSTEM\CurrentControlSet\Services\uhssvc" >nul 2>&1 && %SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\uhssvc" /v "Start" /t REG_DWORD /d "4" /f
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v AUOptions /t REG_DWORD /d 1 /f >nul
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v UseWUServer /t REG_DWORD /d 0 /f >nul
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization" /v DODownloadMode /t REG_DWORD /d 99 /f >nul
reg add "HKLM\SOFTWARE\Policies\Microsoft\WindowsStore" /v AutoDownload /t REG_DWORD /d 2 /f >nul
for %%v in (IsContinuousInnovationOptedIn AllowMUUpdateService IsExpedited) do reg add "HKLM\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings" /v %%v /t REG_DWORD /d 0 /f >nul
:: Feature update pin: if Windows Update is turned back on, it stays on this version (DisplayVersion, e.g. 26H2) instead of
:: upgrading to the next one, which would undo KOS. The toolbox's "Stay on this Windows version" turns it off.
set "kosRelease="
for /f "tokens=3" %%V in ('reg query "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion" /v DisplayVersion 2^>nul ^| findstr /i "DisplayVersion"') do set "kosRelease=%%V"
if defined kosRelease (
    reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate" /v TargetReleaseVersion /t REG_DWORD /d 1 /f >nul
    reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate" /v ProductVersion /t REG_SZ /d "Windows 11" /f >nul
    reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate" /v TargetReleaseVersionInfo /t REG_SZ /d "!kosRelease!" /f >nul
)

exit /b 0
