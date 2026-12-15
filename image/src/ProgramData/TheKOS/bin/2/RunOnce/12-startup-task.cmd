:: KOS post-setup module 12-startup-task (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "12-startup-task"

:: startup scripts (bin\3\startup.vbs) at every logon: scheduled task with highest privileges. The Run key does not elevate
:: when UAC is on (both profiles leave it off, but the user can turn it on), and the startup scripts need administrator.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%programdata%\TheKOS\bin\2\Register-StartupTask.ps1" >nul 2>&1
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "startup-task" "!KOS_RC!" "213" "Startup logon task"
cls

exit /b 0
