@echo off
:: PowerShell started from here loads modules only from Windows' folders, never from the user's (an elevated one would run them).
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
title credits to atlas and blitsos

set "___args="%~f0" %*"
fltmc > nul 2>&1 || (
	echo Administrator privileges are required.
	powershell -NoProfile -c "Start-Process -Verb RunAs -FilePath 'cmd' -ArgumentList """/c $env:___args"""" 2> nul || (
		echo You must run this script as admin.
		if "%*"=="" pause
		exit /b 1
	)
	exit /b
)

echo Applying changes...

:: The connected adapter, by PowerShell (netsh prints "Connected" in the language of Windows, and its fourth word is only the first word of a name with spaces).
for /f "delims=" %%a in ('powershell -NonI -NoP -C "@(Get-NetAdapter -Physical | Where-Object Status -eq 'Up')[-1].Name"') do set "DeviceName=%%a"
if "%DeviceName%"=="" (
	echo No connected network adapter was found, nothing was changed.
	pause
	exit /b 1
)

:: Set DHCP instead of Static IP
netsh int ipv4 set address name="%DeviceName%" dhcp > nul
netsh int ipv4 set dnsservers name="%DeviceName%" dhcp > nul
netsh int ipv4 show config "%DeviceName%" > nul

:: Enable Services
Reg.exe add "HKLM\System\CurrentControlSet\services\Netman" /v "Start" /t REG_DWORD /d "2" /f >nul 2>&1
Reg.exe add "HKLM\System\CurrentControlSet\services\NlaSvc" /v "Start" /t REG_DWORD /d "2" /f >nul 2>&1
Reg.exe add "HKLM\System\CurrentControlSet\services\Dhcp" /v "Start" /t REG_DWORD /d "2" /f >nul 2>&1

echo Finished, please reboot your device for changes to apply.
pause
exit /b