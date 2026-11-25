# TEST VMs ONLY: this turns on passwordless autologon and a task that runs whatever the host queues. Never run it on a real PC
# or in an image that is released.
$ErrorActionPreference = 'Stop'
$base = '__BASE__'     # filled in by server.py when it serves this file (the VMnet8 address and port)
$token = '__TOKEN__'   # likewise
$dir = 'C:\kosagent'
function Icacls-Checked { & icacls.exe @args | Out-Null; if ($LASTEXITCODE -ne 0) { throw "icacls $args failed ($LASTEXITCODE)" } }

# Lock the folder first (administrators and SYSTEM only, by SID so it works on any language of Windows; inherited by every job file the agent
# writes), then put anything in it: under C:\ a folder inherits "Authenticated Users: Modify", which would let a non-admin process swap the
# agent or a job before it runs at Highest. A folder that already exists is refused: its creator could keep access to it.
if (Test-Path -LiteralPath $dir) { throw "$dir already exists: delete it (as an administrator) and run this again." }
New-Item -ItemType Directory $dir | Out-Null
Icacls-Checked $dir /setowner '*S-1-5-32-544'
Icacls-Checked $dir /inheritance:r /grant:r '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F'
$acl = (Get-Acl $dir).Access | ForEach-Object { $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value }
if (@($acl | Where-Object { $_ -notin 'S-1-5-32-544', 'S-1-5-18' }).Count -gt 0) { throw "$dir has an unexpected ACL entry: $($acl -join ', ')" }

Invoke-WebRequest -UseBasicParsing "$base/agent" -Headers @{ 'X-Token' = $token } -OutFile "$dir\agent.ps1"
$a = New-ScheduledTaskAction -Execute powershell.exe -Argument "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File $dir\agent.ps1"
$t = New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME"
$p = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Highest
$s = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew
Register-ScheduledTask KosAgent -Action $a -Trigger $t -Principal $p -Settings $s -Force | Out-Null
# Sign in to this passwordless account after a restart, so the agent comes back.
$w = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
Set-ItemProperty $w AutoAdminLogon '1'
Set-ItemProperty $w DefaultUserName $env:USERNAME
Set-ItemProperty $w DefaultDomainName $env:COMPUTERNAME
Start-ScheduledTask KosAgent
Write-Host 'agent started'
