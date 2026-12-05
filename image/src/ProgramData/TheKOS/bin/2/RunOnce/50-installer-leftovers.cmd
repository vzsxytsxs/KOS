:: KOS post-setup module 50-installer-leftovers (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "50-installer-leftovers"

:: ?? random
net accounts /maxpwage:unlimited

:: Spectre/Meltdown: security profile.

:: cleaner
rd /s /q "%programdata%\Microsoft\Windows\Start Menu\Programs\7-Zip"

exit /b 0
