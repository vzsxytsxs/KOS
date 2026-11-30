:: KOS post-setup module 40-services-backup (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "40-services-backup"

:: Backup Default Services
echo [K?] Backup Services
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%ProgramData%\TheKOS\Setup\3-Support\Services\ServiceBackup.ps1" -Mode Capture -Snapshot Windows.Default.Services -Full >"!KOS_LOG_DIR!\services-before.log" 2>&1
set "KOS_RC=!errorlevel!"
if not "!KOS_RC!"=="0" (
    call "%KOS_LIB%" --lib :KOSLog "services-before" "FAIL" "!KOS_RC!" "Default service capture failed" "301"
    echo [K?] WARNING: Services backup before tweaks failed.
) else (
    call "%KOS_LIB%" --lib :KOSLog "services-before" "OK" "0" "Default service capture completed" "0"
)

exit /b 0
