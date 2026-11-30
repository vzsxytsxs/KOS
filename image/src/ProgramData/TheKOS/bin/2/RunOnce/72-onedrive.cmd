:: KOS post-setup module 72-onedrive (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "72-onedrive"

:: OneDrive: removes the client, the packages and the startup entries of all profiles; synced data stays.
echo [K?] Remove OneDrive
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%programdata%\TheKOS\bin\2\Remove-OneDrive.ps1" -LogPath "!KOS_LOG_DIR!\onedrive.log" >nul 2>&1
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "onedrive" "!KOS_RC!" "404" "OneDrive removal; see onedrive.log"

exit /b 0
