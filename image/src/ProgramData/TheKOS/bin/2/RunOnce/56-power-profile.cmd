:: KOS post-setup module 56-power-profile (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "56-power-profile"

echo [K?] POW / Power Tweaks
:: Unhide All Pow Settings | VantageOS/RaxOS
Powershell -noprofile -executionpolicy bypass -file "%programdata%\TheKOS\bin\2\UnhideAllPowSettings.ps1"
cls

echo [K?] HiperBoot
Reg.exe add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power" /v "HiberbootEnabled" /t Reg_DWORD /d "0" /f  >nul 2>&1

call "%programdata%\TheKOS\bin\2\DeviceProfile.cmd"
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSLog "device-profile-type" "INFO" "0" "!KOS_DEVICE_TYPE!" "0"
call "%KOS_LIB%" --lib :KOSResult "device-profile" "!KOS_RC!" "211" "Laptop/desktop services and power defaults"
cls

exit /b 0
