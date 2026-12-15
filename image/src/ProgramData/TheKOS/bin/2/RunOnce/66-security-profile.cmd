:: KOS post-setup module 66-security-profile (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "66-security-profile"

:: Security profile chosen at the start. Before the services backup, so luafv gets into the diff. Both profiles
:: leave UAC off, as the image already has it, so the rest of RunOnce keeps running as administrator.
echo [K?] Security profile: !KOS_PROFILE!
call "%ProgramData%\TheKOS\Setup\3-Support\Windows Features\Security Profile Basic-Advanced.cmd" !KOS_PROFILE! --first-boot
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "security-profile" "!KOS_RC!" "212" "Security profile !KOS_PROFILE!"

:: Backup TheKOS Services
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%ProgramData%\TheKOS\Setup\3-Support\Services\ServiceBackup.ps1" -Mode Capture -Snapshot TheKOS.services >"!KOS_LOG_DIR!\services-after.log" 2>&1
set "KOS_RC=!errorlevel!"
if not "!KOS_RC!"=="0" (
    call "%KOS_LIB%" --lib :KOSLog "services-after" "FAIL" "!KOS_RC!" "TheKOS service capture failed" "302"
    echo [K?] WARNING: Services backup after tweaks failed.
) else (
    call "%KOS_LIB%" --lib :KOSLog "services-after" "OK" "0" "TheKOS service capture completed" "0"
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%ProgramData%\TheKOS\Setup\3-Support\Services\ServiceBackup.ps1" -Mode Compare >"!KOS_LOG_DIR!\services-compare.log" 2>&1
    set "KOS_RC=!errorlevel!"
    if not "!KOS_RC!"=="0" (
        call "%KOS_LIB%" --lib :KOSLog "services-compare" "WARN" "!KOS_RC!" "Service comparison failed" "303"
        echo [K?] WARNING: Services comparison failed.
    ) else (
        call "%KOS_LIB%" --lib :KOSLog "services-compare" "OK" "0" "Service comparison completed" "0"
    )
)

exit /b 0
