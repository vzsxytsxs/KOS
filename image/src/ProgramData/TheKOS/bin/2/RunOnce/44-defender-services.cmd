:: KOS post-setup module 44-defender-services (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "44-defender-services"

:: KOS Builder records DefenderMode = Disabled in the image for a build that keeps Defender installed (prepareiso kept its files):
:: then nothing is removed and Defender is turned off with the same script the Toolbox uses. Any other value, or none, removes it.
set "KOS_DEFENDER_MODE=removed"
for /f "tokens=2*" %%A in ('reg query "HKLM\SOFTWARE\TheKOS" /v DefenderMode 2^>nul ^| findstr /i "REG_SZ"') do if /i "%%B"=="Disabled" set "KOS_DEFENDER_MODE=disabled"
if /i "%KOS_DEFENDER_MODE%"=="disabled" goto keepDefender


echo [K?] Deleting Windows Defender Services
for %%z in (
    Sense
    WinDefend
    MsSecCore
    wscsvc
    WdFilter
    WdBoot
    WdNisDrv
    WdNisSvc
    MsSecWfp
    MsSecFlt
    wtd
    webthreatdefusersvc
    webthreatdefsvc
    SecurityHealthService
) do ( 
    PowerRun.exe /SW:0 Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\%%z" /v "Start" /t REG_DWORD /d "4" /f
    PowerRun.exe /SW:0 Reg.exe delete "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\%%z" /f    
)
:: HKLM\SOFTWARE\TheKOS\DefenderMode: this image removes Defender (irreversible), so the Toolbox control is unavailable. A build that keeps Defender installed (off) has Disabled there (above).
reg add "HKLM\SOFTWARE\TheKOS" /v "DefenderMode" /t REG_SZ /d "Removed" /f >nul 2>&1
exit /b 0

:keepDefender
:: Tamper Protection is on in a fresh install: the script then refuses (4), Defender stays on, and the sign-in hook (reapply) turns it off
:: once Tamper Protection is turned off in Windows Security. Logged as a warning, not a failure: the image is as designed.
echo [K?] Keeping Windows Defender installed, turning it off
call "%ProgramData%\TheKOS\Setup\3-Support\Windows Features\Defender Enable-Disable.cmd" off
set "KOS_RC=!errorlevel!"
if "!KOS_RC!"=="4" (
    rem The script refused before writing DefenderOff: written here, so the sign-in hook (reapply) turns Defender off once Tamper Protection is off.
    reg add "HKLM\SOFTWARE\TheKOS" /v "DefenderOff" /t REG_SZ /d "1" /f >nul 2>&1
    call "%KOS_LIB%" --lib :KOSLog "defender-off" "WARN" "4" "Tamper Protection is on: Defender stays on until it is turned off in Windows Security" "214"
) else (
    call "%KOS_LIB%" --lib :KOSResult "defender-off" "!KOS_RC!" "214" "Defender kept installed and turned off"
)
exit /b 0
