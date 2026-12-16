setlocal EnableExtensions
:: cmd skips the current folder when looking for programs: a powershell.exe or reg.bat dropped next to this script is not run.
set "NoDefaultCurrentDirectoryInExePath=1"
:: PowerShell started from here loads modules only from Windows' folders, never from the user's (an elevated one would run them).
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
fltmc >nul 2>&1 && goto KOS_ADMIN
set "KOS_SCRIPT=%~f0"
set "KOS_SCRIPT_ARGS=%*"
powershell.exe -NoProfile -Command "try { $a=@{}; if ($env:KOS_SCRIPT_ARGS) { $a.ArgumentList=$env:KOS_SCRIPT_ARGS }; $p=Start-Process -FilePath $env:KOS_SCRIPT -Verb RunAs -Wait -PassThru @a; exit $p.ExitCode } catch { exit 1 }"
exit /b %errorlevel%
:KOS_ADMIN
powershell.exe -NoProfile Set-NetOffloadGlobalSetting -Chimney Disabled
powershell.exe -NoProfile Set-NetOffloadGlobalSetting -NetworkDirect Enabled
powershell.exe -NoProfile Set-NetOffloadGlobalSetting -NetworkDirectAcrossIPSubnets Allowed
powershell.exe -NoProfile Set-NetOffloadGlobalSetting -PacketCoalescingFilter Disabled
powershell.exe -NoProfile Set-NetOffloadGlobalSetting -ReceiveSegmentCoalescing Disabled
powershell.exe -NoProfile Set-NetOffloadGlobalSetting -ReceiveSideScaling Enabled
powershell.exe -NoProfile Set-NetOffloadGlobalSetting -TaskOffload Disabled

netsh interface ipv6 set disabled
netsh interface 6to4 set state state=disabled undoonstop=enabled
netsh interface isatap set state disabled
netsh interface teredo set state disabled

netsh interface tcp set global rss=enabled
netsh interface tcp set global autotuninglevel=disabled
netsh interface tcp set global ecncapability=enabled
netsh interface tcp set global timestamps=disabled
netsh interface tcp set global initialrto=300
netsh interface tcp set global rsc=disabled
netsh interface tcp set global nonsackrttresiliency=enabled
netsh interface tcp set global maxsynretransmissions=2
netsh interface tcp set global fastopen=enabled
netsh interface tcp set global fastopenfallback=disabled
netsh interface tcp set global hystart=disabled
netsh interface tcp set global prr=enabled
netsh interface tcp set global pacingprofile=off

netsh int tcp set heuristics wsh=default forcews=default
netsh int tcp set security mpp=disabled profiles=disabled

netsh int udp set global uro=disabled
netsh int udp set global uso=disabled

netsh winsock set autotuning off

powershell.exe -NoProfile Disable-NetAdapterChecksumOffload -Name "*" -IncludeHidden -IpIPv4 -TcpIPv4 -TcpIPv6 -UdpIPv4 -UdpIPv6
powershell.exe -NoProfile Disable-NetAdapterEncapsulatedPacketTaskOffload -Name "*" -IncludeHidden
powershell.exe -NoProfile Disable-NetAdapterIPsecOffload -Name "*" -IncludeHidden
powershell.exe -NoProfile Disable-NetAdapterLso -Name "*" -IncludeHidden -IPv4 -IPv6
powershell.exe -NoProfile Disable-NetAdapterPowerManagement -Name "*" -IncludeHidden -ArpOffload -D0PacketCoalescing -DeviceSleepOnDisconnect -NSOffload -RsnRekeyOffload -SelectiveSuspend -WakeOnMagicPacket -WakeOnPattern
powershell.exe -NoProfile Disable-NetAdapterQos -Name "*" -IncludeHidden
powershell.exe -NoProfile Enable-NetAdapterRdma -Name "*" -IncludeHidden
powershell.exe -NoProfile Disable-NetAdapterRsc -Name "*" -IncludeHidden -IPv4 -IPv6
powershell.exe -NoProfile Enable-NetAdapterRss -Name "*" -IncludeHidden
powershell.exe -NoProfile Disable-NetAdapterSriov -Name "*" -IncludeHidden
powershell.exe -NoProfile Disable-NetAdapterUso -Name "*" -IncludeHidden -IPv4 -IPv6
powershell.exe -NoProfile Disable-NetAdapterVmq -Name "*" -IncludeHidden -IPv4 -IPv6

pause
