:: KOS post-setup module 30-registry-import (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "30-registry-import"

:: TheKOS Reg 
cls
call "%KOS_LIB%" --lib :KOSLog "tweaks" "START" "0" "Registry and system tweaks started"
echo [K?] 7z Config
start /b /wait "" "%programdata%\TheKOS\bin\2\7zip-pexp.bat" >NUL 2>&1
regedit /s "%programdata%\TheKOS\bin\2\TheKOS_reg.reg"
regedit /s "%programdata%\TheKOS\bin\2\legalnotice.reg"

:: Process mitigations, DEP, hypervisor, Spectre/Meltdown, VBS, DMA remapping and firewall rules: security
:: profile (Setup\3-Support\Windows Features\Security Profile Basic-Advanced.cmd), called before the services backup.

exit /b 0
