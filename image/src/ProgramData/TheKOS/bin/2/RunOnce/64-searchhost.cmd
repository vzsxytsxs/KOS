:: KOS post-setup module 64-searchhost (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "64-searchhost"

:: cross-device resume off for this user. DisableCrossDeviceResume is a user policy: before it starts CrossDeviceResume.exe at sign-in, the shell reads it only under
:: PolicyManager\current\<user SID>, and only counts it as set with _ProviderSet (current\device is never read for it). Only this account gets it: any other one turns it off in KOS Toolbox.
for /f "tokens=2 delims=," %%S in ('%SystemRoot%\System32\whoami.exe /user /fo csv /nh') do (
	reg add "HKLM\SOFTWARE\Microsoft\PolicyManager\current\%%~S\Connectivity" /v "DisableCrossDeviceResume" /t REG_DWORD /d "1" /f >nul 2>&1
	reg add "HKLM\SOFTWARE\Microsoft\PolicyManager\current\%%~S\Connectivity" /v "DisableCrossDeviceResume_ProviderSet" /t REG_DWORD /d "1" /f >nul 2>&1
)
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration" /v "IsResumeAllowed" /t REG_DWORD /d "0" /f >nul 2>&1

:: ren searchhost
cd %systemdrive%\Windows\SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy
takeown /f "SearchHost.exe"
icacls "%systemdrive%\Windows\SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\SearchHost.exe" /grant *S-1-5-32-544:F
ren SearchHost.exe SearchHost.old
taskkill /f /im SearchHost.exe /t

exit /b 0
