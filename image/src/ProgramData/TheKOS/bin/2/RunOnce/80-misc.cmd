:: KOS post-setup module 80-misc (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "80-misc"

echo [K?] Misc
reg add "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon" /v "WinStationsDisabled" /t REG_SZ /d "1" /f >NUL 2>&1
:: GPU hang recovery (TDR) stays on, with 8 s instead of 2 before a busy GPU counts as hung: with TdrLevel 0 (no recovery)
:: a driver hang froze the whole PC instead of restarting the driver.
reg add "HKLM\SYSTEM\ControlSet001\Control\GraphicsDrivers" /v "TdrDelay" /t REG_DWORD /d "8" /f >NUL 2>&1
:: WPAD (proxy auto-discovery) off: no discovery lookups, and no spoofed proxy from the local network.
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Internet Settings\WinHttp" /v "DisableWpad" /t REG_DWORD /d "1" /f >NUL 2>&1
:: A failed DNS lookup is remembered for 5 s instead of minutes (a site that was down works again right away).
reg add "HKLM\SYSTEM\CurrentControlSet\Services\Dnscache\Parameters" /v "MaxNegativeCacheTtl" /t REG_DWORD /d "5" /f >NUL 2>&1
:: IPv6 off the supported way (every interface, the loopback ::1 stays): the Tcpip6 driver itself keeps running.
reg add "HKLM\SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters" /v "DisabledComponents" /t REG_DWORD /d "255" /f >NUL 2>&1

:: Last Good Known Config Creation
reg add "HKLM\Software\Microsoft\Windows NT\CurrentVersion\Winlogon" /v "ReportBootOk" /t REG_SZ /d "0" /f >NUL 2>&1

:: Media Player Usage Tracking
reg add "HKEY_CURRENT_USER\SOFTWARE\Microsoft\MediaPlayer\Preferences" /v "UsageTracking" /t REG_DWORD /d 0 /f >NUL 2>&1

:: Microsoft Diagnostic Tool from Registry
:: Mitigate CVE-2022-30190
reg delete "HKEY_CLASSES_ROOT\ms-msdt" /f >NUL 2>&1

:: Windows Security's tray icon stays in a build that keeps Defender: it shows Defender's state there.
set "KOS_DEFENDER_MODE=removed"
for /f "tokens=2*" %%A in ('reg query "HKLM\SOFTWARE\TheKOS" /v DefenderMode 2^>nul ^| findstr /i "REG_SZ"') do if /i "%%B"=="Disabled" set "KOS_DEFENDER_MODE=disabled"
if /i not "%KOS_DEFENDER_MODE%"=="disabled" reg delete "HKLM\Software\Microsoft\Windows\CurrentVersion\Run" /v "SecurityHealth" /f >NUL 2>&1
:: disable phishing protection
reg add "HKLM\Software\Microsoft\Windows\CurrentVersion\WTDS\Components" /v "ServiceEnabled" /t REG_DWORD /d "0" /f >NUL 2>&1

:: Password Expiration on Local Accounts
powershell "Get-LocalUser | Set-LocalUser -PasswordNeverExpires $true" >NUL 2>&1

:: UserAssist Hashes (TrackProgs)
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced" /v "Start_TrackDocs" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced" /v "Start_TrackProgs" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\Advanced" /v "Start_TrackDocs" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\Advanced" /v "Start_TrackProgs" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer" /v "ShowRecommendations" /t REG_DWORD /d "0" /f >NUL 2>&1
for /f "tokens=*" %%k in ('reg query "HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist"') do (
	reg delete "%%k" /f >NUL 2>&1
)

powershell "Get-AppxPackage -AllUsers -PackageTypeFilter Bundle -Name "*Windows.DevHome*" | Remove-AppxPackage -AllUsers"
powershell "Get-AppxPackage -AllUsers | Where-Object {$_.Name -Like '*OutlookForWindows*'} | Remove-AppxPackage -AllUsers -ErrorAction Continue"
powershell "Get-AppxPackage -AllUsers | Where-Object {$_.Name -Like '*Microsoft.Edge.GameAssist*'} | Remove-AppxPackage -AllUsers -ErrorAction Continue"
powershell "Get-AppxPackage -AllUsers | Where-Object {$_.Name -Like '*Microsoft.Services.Store.Engagement*'} | Remove-AppxPackage -AllUsers -ErrorAction Continue"
powershell "Get-AppxPackage -AllUsers | Where-Object {$_.Name -Like '*Microsoft.Advertising.Xaml*'} | Remove-AppxPackage -AllUsers -ErrorAction Continue"
powershell "Get-AppxPackage -AllUsers | Where-Object {$_.Name -Like '*Microsoft.AutoSuperResolution*'} | Remove-AppxPackage -AllUsers -ErrorAction Continue"

:: re-enable taskmgr
reg delete "HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\taskmgr.exe" /f 

echo [K?] Replacing Screen Sketch with Lightshot 
:: disabling win shift s hotkeys
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" /v "DisabledHotkeys" /t REG_SZ /d "S" /f 
reg add "HKCU\Control Panel\Keyboard"                                      /v "PrintScreenKeyForSnippingEnabled" /t REG_DWORD /d "0" /f
:: config lightshot to use win shift s
reg add "HKCU\Software\SkillBrains\Lightshot"                              /v "Hotkey_main_mod"  /t REG_DWORD /d "12" /f 
reg add "HKCU\Software\SkillBrains\Lightshot"                              /v "Hotkey_main_vk"   /t REG_DWORD /d "83" /f 
reg add "HKCU\Software\SkillBrains\Lightshot"                              /v "JpegQuality"      /t REG_DWORD /d "100" /f 
reg add "HKCU\Software\SkillBrains\Lightshot"                              /v "CaptureCursor"    /t REG_DWORD /d "0" /f 

:: explorer titlebar full path
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState" /v "FullPath" /t REG_DWORD /d 1 /f

echo [K?] Suspend ctfmon fix 
:: https://ctfmon.vercel.app/
reg add "HKLM\Software\Microsoft\Input" /v "InputServiceEnabled" /t REG_DWORD /d "0" /f
reg add "HKLM\Software\Microsoft\Input" /v "InputServiceEnabledForCCI" /t REG_DWORD /d "0" /f

:: Utilman at the sign-in screen replaced by cmd, only when KOS Builder recorded Utilman = 1 (a build option, off by default; High risk:
:: anyone at the sign-in screen gets a SYSTEM prompt). The same script as the Toolbox's switch, which turns it back.
set "KOS_UTILMAN=off"
for /f "tokens=3" %%A in ('reg query "HKLM\SOFTWARE\TheKOS" /v Utilman 2^>nul ^| findstr /i "REG_DWORD"') do if /i "%%A"=="0x1" set "KOS_UTILMAN=on"
if /i not "%KOS_UTILMAN%"=="on" goto skipUtilman
echo [K?] Utilman: cmd at the sign-in screen (build option)
call "%ProgramData%\TheKOS\Setup\3-Support\Windows Features\Utilman Enable-Disable.cmd" on
set "KOS_RC=!errorlevel!"
call "%KOS_LIB%" --lib :KOSResult "utilman" "!KOS_RC!" "215" "Utilman replaced by cmd (build option)"
:skipUtilman

exit /b 0
