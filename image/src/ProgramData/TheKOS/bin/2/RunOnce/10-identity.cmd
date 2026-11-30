:: KOS post-setup module 10-identity (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "10-identity"

setx POWERSHELL_TELEMETRY_OPTOUT 1 >NUL 2>&1
setx DOTNET_CLI_TELEMETRY_OPTOUT 1 >NUL 2>&1

taskkill /im explorer.exe /f >nul 2>&1
taskkill /im taskmgr.exe /f >nul 2>&1
Reg.exe add "HKCU\Control Panel\Desktop" /v "JPEGImportQuality" /t "REG_DWORD" /d "100" /f
Reg.exe add "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\taskmgr.exe" /v "Debugger" /t REG_SZ /d "." /f >nul 2>&1

:: label bcdedit and c:
Reg.exe add "HKLM\SOFTWARE\TheKOS" /v "currentver" /t REG_SZ /d "400" /f >nul 2>&1
label C: KOS-26H2-4.0.0
bcdedit /set {current} description "KOS-26H2-4.0.0"

:: oem info
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation"         /v "Model" /t REG_SZ /d "KOS-W11" /f
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation"         /v "Manufacturer" /t REG_SZ /d "made by sawkataz/k?" /f
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation"         /v "SupportURL" /t REG_SZ /d "https://github.com/vzsxytsxs" /f
reg add "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion"                     /v "EditionSubVersion" /t REG_SZ /d "KOS-W11" /f
reg add "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion"                     /v "RegisteredOrganization" /t REG_SZ /d "made by sawkataz/k?" /f
reg add "HKLM\System\CurrentControlSet\Control\ComputerName\ActiveComputerName" /v "ComputerName" /t REG_SZ /d "KOS-W11" /f
reg add "HKLM\System\CurrentControlSet\Control\ComputerName\ComputerName"       /v "ComputerName" /t REG_SZ /d "KOS-W11" /f
reg add "HKLM\System\CurrentControlSet\Services\Tcpip\Parameters"               /v "Hostname" /t REG_SZ /d "KOS-W11" /f
reg add "HKLM\System\CurrentControlSet\Services\Tcpip\Parameters"               /v "NV Hostname" /t REG_SZ /d "KOS-W11" /f
cls

exit /b 0
