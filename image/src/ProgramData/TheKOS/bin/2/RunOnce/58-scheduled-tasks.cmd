:: KOS post-setup module 58-scheduled-tasks (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "58-scheduled-tasks"

:: Scheduled Tasks
echo [K?] Scheduled Tasks
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Diagnosis\Scheduled" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\DiskFootprint\Diagnostics" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\InstallService\ScanForUpdates" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\InstallService\ScanForUpdatesAsUser" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Registry\RegIdleBackup" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\StateRepository\MaintenanceTasks" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\SystemRestore\SR" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\WDI\ResolutionHost" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Windows Error Reporting\QueueReporting" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\ApplicationData\appuriverifierdaily" >nul 2>&11
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Application Experience\StartupAppTask" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Application Experience\MareBackup" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Application Experience\ProgramDataUpdater" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Autochk\Proxy" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Customer Experience Improvement Program\Consolidator" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Customer Experience Improvement Program\KernelCeipTask" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Device Information\Device User" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Device Information\Device" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Feedback\Siuf\DmClient" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Flighting\FeatureConfig\ReconcileFeatures" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Flighting\FeatureConfig\UsageDataFlushing" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Flighting\FeatureConfig\UsageDataReporting" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Input\InputSettingsRestoreDataAvailable" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Input\LocalUserSyncDataAvailable" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Input\MouseSyncDataAvailable" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Input\PenSyncDataAvailable" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Input\syncpensettings" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Input\TouchpadSyncDataAvailable" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Location\Notifications" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Location\WindowsActionDialog" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\ApplicationData\DsSvcCleanup" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\CloudExperienceHost\CreateObjectTask" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Maintenance\WinSAT" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\PI\Sqm-Tasks" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Power Efficiency Diagnostics\AnalyzeSystem" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Shell\IndexerAutomaticMaintenance" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Maps\MapsToastTask" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Maps\MapsUpdateTask" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\MemoryDiagnostic\ProcessMemoryDiagnosticEvents" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\MemoryDiagnostic\RunFullMemoryDiagnostic" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Sysmain\ResPriStaticDbSync" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Sysmain\WsSwapAssessmentTask" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /delete /f /tn "\Microsoft\Windows\TaskScheduler" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\BrokerInfrastructure\BgTaskRegistrationMaintenanceTask" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Chkdsk\ProactiveScan" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Chkdsk\SyspartRepair" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Data Integrity Scan\Data Integrity Scan" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Data Integrity Scan\Data Integrity Scan for Crash Recovery" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Defrag\ScheduledDefrag" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\DiskCleanup\SilentCleanup" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\DiskFootPrint\StorageSense" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\LanguageComponentsInstaller\Uninstallation" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Mobile Broadband Accounts\MNO Metadata Parser" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Time Synchronization\ForceSynchronizeTime" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Time Synchronization\SynchronizeTime" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Time Zone\SynchronizeTimeZone" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\UPnP\UPnPHostConfig" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\User Profile Service\HiveUploadTask" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Windows Filtering Platform\BfeOnServiceStartTypeChange" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\Wininet\CacheTask" >nul 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\Application Experience\PcaPatchDbTask" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\SoftwareProtectionPlatform\SvcRestartTaskNetwork" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\SoftwareProtectionPlatform\SvcRestartTaskLogon" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\RetailDemo\CleanupOfflineContent" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\InstallService\SmartRetry" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\International\Synchronize Language Settings" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\Multimedia\Microsoft\Windows\Multimedia" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\Printing\EduPrintProv" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\RemoteAssistance\RemoteAssistanceTask" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\Ras\MobilityManager" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\PushToInstall\LoginCheck" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "\Microsoft\Windows\Device Setup\Metadata Refresh" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "Microsoft\Windows\Customer Experience Improvement Program\Uploader" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "Microsoft\Windows\Shell\FamilySafetyRefresh" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "Microsoft\Windows\Shell\FamilySafetyUpload" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "Microsoft\Windows\Application Experience\AitAgent" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "Microsoft\Windows\AppID\SmartScreenSpecific" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "Microsoft\Windows\NetTrace\GatherNetworkInfo" >NUL 2>&1
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /Change /Disable /TN "Microsoft\Windows\FileHistory\File History (maintenance mode)" >NUL 2>&1
cls

exit /b 0
