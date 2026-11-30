:: KOS post-setup module 78-vivetool (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "78-vivetool"

echo [K?] Windows Features (ViVeTool)
%windir%\ViVeTool /disable /name:SearchWebView2 >NUL 2>&1
%windir%\ViVeTool /disable /name:ExtendedTelemetry >NUL 2>&1
%windir%\ViVeTool /disable /name:CloudBackupRestoreSvc >NUL 2>&1
%windir%\ViVeTool /disable /name:SyncSettingForPersonalizationPolicy_42939444 >NUL 2>&1
%windir%\ViVeTool /disable /name:WindowsBackupComponent >NUL 2>&1
%windir%\ViVeTool /disable /name:TelemetryManager >NUL 2>&1
%windir%\ViVeTool /disable /name:SearchWebView2_Master >NUL 2>&1
%windir%\ViVeTool /disable /name:IrisBackupSignals_44597171 >NUL 2>&1
%windir%\ViVeTool /disable /name:EcoModeEnergySaver >NUL 2>&1
%windir%\ViVeTool /disable /name:EcoModeEnergySaver_AcOnly >NUL 2>&1
%windir%\ViVeTool /disable /name:DesktopSpotlightOEMContentDefaultImages >NUL 2>&1
%windir%\ViVeTool /disable /name:EcoModeEnergySaver_AcOnlyIcon >NUL 2>&1
%windir%\ViVeTool /disable /name:WingetUpdateInApplistBackup >NUL 2>&1
%windir%\ViVeTool /disable /name:OobePersonalizedOffers >NUL 2>&1
%windir%\ViVeTool /disable /name:POIrisClients >NUL 2>&1
%windir%\ViVeTool /disable /name:SettingsPersonalizedOffers >NUL 2>&1
%windir%\ViVeTool /disable /name:CopilotForImage >NUL 2>&1
%windir%\ViVeTool /disable /name:ConfigureRecallOC >NUL 2>&1
%windir%\ViVeTool /disable /name:HomepageCommercialSupport >NUL 2>&1
%windir%\ViVeTool /disable /name:HoverCards >NUL 2>&1
%windir%\ViVeTool /disable /name:MercuryADEPTAppBackup >NUL 2>&1
%windir%\ViVeTool /disable /name:Mercury_App_Backup_Shared >NUL 2>&1
%windir%\ViVeTool /disable /name:MercuryADEPTDeviceMetaDataBackup >NUL 2>&1
%windir%\ViVeTool /disable /name:MercuryADEPTUserIntentBackup >NUL 2>&1
%windir%\ViVeTool /disable /name:MercuryAppBackup_Post2309 >NUL 2>&1
%windir%\ViVeTool /disable /name:DirectCloudSync >NUL 2>&1
%windir%\ViVeTool /disable /name:OptimizationsInApplistBackup >NUL 2>&1
%windir%\ViVeTool /disable /name:SystrayCopilot_46874360 >NUL 2>&1
%windir%\ViVeTool /disable /name:GestureCopilot >NUL 2>&1
%windir%\ViVeTool /disable /name:IntelligenceInTextAndImage >NUL 2>&1
%windir%\ViVeTool /disable /name:SmartWorkflows >NUL 2>&1
%windir%\ViVeTool /disable /name:SmartWorkflowsAugLoopTelemetry >NUL 2>&1
%windir%\ViVeTool /disable /name:SpeakForMe >NUL 2>&1
%windir%\ViVeTool /disable /name:SystemLogEvents >NUL 2>&1
%windir%\ViVeTool /disable /name:ASRTest >NUL 2>&1
%windir%\ViVeTool /disable /name:WDSEnhancedData >NUL 2>&1
%windir%\ViVeTool /disable /name:FileExplorerInsights >NUL 2>&1
%windir%\ViVeTool /disable /id:56517033 >NUL 2>&1

exit /b 0
