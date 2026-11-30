:: KOS post-setup module 82-baseline (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "82-baseline"

:: GDID tracking on (CDPSvc and wlidsvc at the Windows default: Microsoft account sign-in for the Store, Xbox and Minecraft);
:: GDID-Tracking.cmd / the toolbox turn it off.
Reg.exe add "HKLM\SOFTWARE\TheKOS" /v "GDIDTRACKING" /t REG_SZ /d "0" /f >nul 2>&1
:: %programdata%\TheKOS\bin\3\cleanup.cmd

:: Baseline for the KOS Toolbox's state check: what the KOS keys hold now, before bin\2 is deleted.
echo [K?] Saving the KOS baseline
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%ProgramData%\TheKOS\bin\2\Capture-KosBaseline.ps1" >"!KOS_LOG_DIR!\kos-baseline.log" 2>&1
set "KOS_RC=!errorlevel!"
if not "!KOS_RC!"=="0" (
    call "%KOS_LIB%" --lib :KOSLog "kos-baseline" "FAIL" "!KOS_RC!" "KOS baseline capture failed" "304"
) else (
    call "%KOS_LIB%" --lib :KOSLog "kos-baseline" "OK" "0" "KOS baseline saved" "0"
)

exit /b 0
