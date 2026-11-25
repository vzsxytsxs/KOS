# TEST VMs ONLY: this turns on passwordless autologon and a task that runs whatever the host queues. Never run it on a real PC
# or in an image that is released.
$base = '__BASE__'     # filled in by server.py when it serves this file (the VMnet8 address and port)
$token = '__TOKEN__'   # likewise
# Lock the folder first (administrators and SYSTEM only, inherited by every job file the agent writes), then put anything in it: under C:\
# a folder inherits "Authenticated Users: Modify", which would let a non-admin process swap the agent or a job before it runs at Highest.
New-Item -ItemType Directory -Force C:\kosagent | Out-Null
icacls C:\kosagent /inheritance:r /grant:r 'Administrators:(OI)(CI)F' 'SYSTEM:(OI)(CI)F' | Out-Null
Invoke-WebRequest -UseBasicParsing "$base/agent" -Headers @{ 'X-Token' = $token } -OutFile C:\kosagent\agent.ps1
$a = New-ScheduledTaskAction -Execute powershell.exe -Argument '-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File C:\kosagent\agent.ps1'
$t = New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME"
$p = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Highest
$s = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew
Register-ScheduledTask KosAgent -Action $a -Trigger $t -Principal $p -Settings $s -Force | Out-Null
# The agent file holds the token: the agent's own user needs to read it to start (the task runs as that user).
icacls C:\kosagent\agent.ps1 /inheritance:r /grant:r "${env:USERNAME}:(R)" "Administrators:(F)" "SYSTEM:(F)" | Out-Null
icacls C:\kosagent "/grant:r" "${env:USERNAME}:(RX)" | Out-Null
# Sign in to this passwordless account after a restart, so the agent comes back.
$w = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
Set-ItemProperty $w AutoAdminLogon '1'
Set-ItemProperty $w DefaultUserName $env:USERNAME
Set-ItemProperty $w DefaultDomainName $env:COMPUTERNAME
Start-ScheduledTask KosAgent
Write-Host 'agent started'
