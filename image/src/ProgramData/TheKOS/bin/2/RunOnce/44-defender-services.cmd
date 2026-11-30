:: KOS post-setup module 44-defender-services (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "44-defender-services"

echo [K?] Deleting Windows Defender Services
for %%z in (
    Sense
    WinDefend
    MsSecCore
    wscsvc
    WdFilter
    WdBoot
    WdNisDrv
    WdNisSvc
    MsSecWfp
    MsSecFlt
    wtd
    webthreatdefusersvc
    webthreatdefsvc
    SecurityHealthService
) do ( 
    PowerRun.exe /SW:0 Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\%%z" /v "Start" /t REG_DWORD /d "4" /f
    PowerRun.exe /SW:0 Reg.exe delete "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\%%z" /f    
)
:: HKLM\SOFTWARE\TheKOS\DefenderMode: this image removes Defender (irreversible), so the Toolbox control is unavailable. A build that keeps Defender installed (off) sets it to Disabled instead (Phase 4: the builder, this removal and prepareiso.cmd must follow the marker).
reg add "HKLM\SOFTWARE\TheKOS" /v "DefenderMode" /t REG_SZ /d "Removed" /f >nul 2>&1

exit /b 0
