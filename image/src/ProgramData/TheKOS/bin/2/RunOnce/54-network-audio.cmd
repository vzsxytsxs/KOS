:: KOS post-setup module 54-network-audio (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "54-network-audio"

:: disable network adapters
echo [K?] Network Adapters
powershell -NoProfile -Command "Disable-NetAdapterBinding -Name "*" -ComponentID ms_tcpip6, ms_msclient, ms_server, ms_rspndr, ms_lltdio, ms_implat, ms_lldp" >nul 2>&1
cls

:: netbios
echo [K?] NetBIOS over TCP/IP
Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\NetBT\Parameters" /v "EnableLMHOSTS" /t REG_DWORD /d "0" /f
for /f "delims=" %%u in ('reg query "HKLM\SYSTEM\CurrentControlSet\Services\NetBT\Parameters\Interfaces" /s /f "NetbiosOptions" ^| findstr "HKEY"') do (
    reg add "%%u" /v "NetbiosOptions" /t REG_DWORD /d "2" /f
)
cls

:: Firewall rules: security profile (Advanced deletes them; Basic keeps the Windows ones and the KOS blocks).

:: autologgers
echo [K?] AutoLoggers and Firewall Rules
%SystemRoot%\superUser64.exe /ws "%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile $env:PSModulePath='%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules'; Remove-AutologgerConfig -Name "autologger-diagtrack-listener", "cellcore", "cloudexperiencehostoobe", "lwtnetlog", "mellanox-Kernel", "microsoft-windows-assignedaccess-trace", "microsoft-windows-rdp-graphics-rdpidd-trace"
cls

:: DMA remapping: security profile.

:: exclusive mode audio
echo [K?] Exclusive Mode On Audio Devices
for /f "delims=" %%a in ('reg query HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture') do %SystemRoot%\superUser64.exe /ws Reg.exe add "%%a\Properties" /v "{b3f8fa53-0004-438e-9003-51a46e139bfc},3" /t REG_DWORD /d "0" /f >nul 2>&1
for /f "delims=" %%a in ('reg query HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture') do %SystemRoot%\superUser64.exe /ws Reg.exe add "%%a\Properties" /v "{b3f8fa53-0004-438e-9003-51a46e139bfc},4" /t REG_DWORD /d "0" /f >nul 2>&1
for /f "delims=" %%a in ('reg query HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render') do %SystemRoot%\superUser64.exe /ws Reg.exe add "%%a\Properties" /v "{b3f8fa53-0004-438e-9003-51a46e139bfc},3" /t REG_DWORD /d "0" /f >nul 2>&1
for /f "delims=" %%a in ('reg query HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render') do %SystemRoot%\superUser64.exe /ws Reg.exe add "%%a\Properties" /v "{b3f8fa53-0004-438e-9003-51a46e139bfc},4" /t REG_DWORD /d "0" /f >nul 2>&1
cls

exit /b 0
