:: KOS post-setup module 50-installer-leftovers (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "50-installer-leftovers"

:: ?? random
net accounts /maxpwage:unlimited

:: Spectre/Meltdown: security profile.

:: cleaner
rd /s /q "%programdata%\Microsoft\Windows\Start Menu\Programs\7-Zip"
rd /s /q "%programdata%\Microsoft\Windows\Start Menu\Programs\Lightshot"
reg delete "HKLM\SOFTWARE\WOW6432Node\Skillbrains\Updater" /f
rd /s /q "%programfiles% (x86)\Skillbrains\Updater"
rd /s /q "%programdata%\Microsoft\Windows\Start Menu\Programs\Open-Shell"
del "%programfiles%\Open-Shell\Start Screen.lnk"
Reg.exe delete "HKLM\Software\Microsoft\Windows\CurrentVersion\Run" /v "Open-Shell Start Menu" /f >nul 2>&1
Reg.exe delete "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run" /v "Open-Shell Start Menu" /f >nul 2>&1
del "%systemdrive%\Users\Public\Desktop\VLC media player.lnk"

exit /b 0
