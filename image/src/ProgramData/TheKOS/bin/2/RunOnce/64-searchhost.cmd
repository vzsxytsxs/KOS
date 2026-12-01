:: KOS post-setup module 64-searchhost (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "64-searchhost"

:: cross-device resume off for this user (the shell stops starting it through the DisableCrossDeviceResume policy in TheKOS_reg.reg)
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration" /v "IsResumeAllowed" /t REG_DWORD /d "0" /f >nul 2>&1

:: ren searchhost
cd %systemdrive%\Windows\SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy
takeown /f "SearchHost.exe"
icacls "%systemdrive%\Windows\SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\SearchHost.exe" /grant *S-1-5-32-544:F
ren SearchHost.exe SearchHost.old
taskkill /f /im SearchHost.exe /t

exit /b 0
