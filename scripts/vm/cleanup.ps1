Stop-Process -Name KosToolbox -ErrorAction SilentlyContinue
Unregister-ScheduledTask -TaskName KosAgent -Confirm:$false -ErrorAction SilentlyContinue
$w = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
Set-ItemProperty $w AutoAdminLogon '0'
"KosAgent task: $([bool](Get-ScheduledTask -TaskName KosAgent -ErrorAction SilentlyContinue))  AutoAdminLogon: $((Get-ItemProperty $w).AutoAdminLogon)"
# The agent file holds the token: delete the folder a few seconds from now (this job's own file is in it and is open until the job ends),
# before the shutdown, so the token isn't left in the guest or in any later snapshot. Rotate token.txt on the host when a VM is retired.
Start-Process cmd.exe '/c ping -n 12 127.0.0.1 >nul & rmdir /s /q C:\kosagent' -WindowStyle Hidden
Start-Process shutdown.exe '/s /t 25'
"C:\kosagent is deleted in ~12 s; shutdown in 25 s"
