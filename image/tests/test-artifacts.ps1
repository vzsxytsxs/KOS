# Test-only things that must never be in a released KOS image: the VM job-channel agent (scripts\vm\bootstrap.ps1) and its
# scheduled task, automatic sign-in (passwordless or with a stored password), the test VMs' accounts, and an answer file that signs
# in by itself, creates accounts or runs the agent. Dot-sourced by verify-iso.ps1 (an installed system) and check-release-iso.ps1
# (an ISO, offline). Read-only.

$TestAccounts = 'tester', 'jkhg'

# What was found, one line each; empty when nothing. $Software is the SOFTWARE hive as a PowerShell path (HKLM:\SOFTWARE, or a
# loaded offline copy), $Root the Windows drive (C:\, or a mounted image), $Accounts the local account names (none offline),
# $Unattend the answer files to read; -UnattendOnly reads only those (an ISO's own answer files). Throws when $Software or $Root
# isn't a Windows SOFTWARE hive and drive, so a wrong path can't come back as "nothing found".
function Find-TestArtifacts {
    param([string]$Software = 'HKLM:\SOFTWARE', [string]$Root = "$env:SystemDrive\", [string[]]$Accounts = @(), [string[]]$Unattend = @(), [switch]$UnattendOnly)
    $found = New-Object System.Collections.Generic.List[string]
    if (-not $UnattendOnly) {
        if (-not (Test-Path -LiteralPath "$Software\Microsoft\Windows NT\CurrentVersion\Winlogon")) { throw "$Software is not a Windows SOFTWARE hive (no Winlogon key)" }
        if (-not (Test-Path -LiteralPath (Join-Path $Root 'Windows\System32\Tasks'))) { throw "$Root is not a Windows drive (no Windows\System32\Tasks)" }
        if (Test-Path -LiteralPath (Join-Path $Root 'kosagent')) { $found.Add('the test agent folder kosagent') }
        if (Test-Path -LiteralPath (Join-Path $Root 'Windows\System32\Tasks\KosAgent')) { $found.Add('the KosAgent task file') }
        if (Test-Path -LiteralPath "$Software\Microsoft\Windows NT\CurrentVersion\Schedule\TaskCache\Tree\KosAgent") { $found.Add('the KosAgent scheduled task') }
        $w = Get-ItemProperty -LiteralPath "$Software\Microsoft\Windows NT\CurrentVersion\Winlogon" -ErrorAction SilentlyContinue
        if ($w -and "$($w.AutoAdminLogon)".Trim() -ne '' -and "$($w.AutoAdminLogon)".Trim() -ne '0') { $found.Add("automatic sign-in (AutoAdminLogon=$($w.AutoAdminLogon))") }
        if ($w -and $w.PSObject.Properties['DefaultPassword']) { $found.Add('a stored sign-in password (Winlogon DefaultPassword)') }
        foreach ($a in $Accounts) { if ($TestAccounts -contains $a) { $found.Add("the test account $a") } }
        # offline there is no account list: a test account that ever signed in has a profile folder and a ProfileList entry
        foreach ($a in $TestAccounts) { if (Test-Path -LiteralPath (Join-Path $Root "Users\$a")) { $found.Add("the profile folder of the test account $a") } }
        foreach ($p in Get-ChildItem -LiteralPath "$Software\Microsoft\Windows NT\CurrentVersion\ProfileList" -ErrorAction SilentlyContinue) {
            $leaf = Split-Path -Leaf "$((Get-ItemProperty -LiteralPath $p.PSPath -ErrorAction SilentlyContinue).ProfileImagePath)"
            if ($leaf -and $TestAccounts -contains $leaf) { $found.Add("the profile of the test account $leaf") }
        }
        # the agent started some other way: a Run/RunOnce value or SetupComplete.cmd
        foreach ($k in 'Microsoft\Windows\CurrentVersion\Run', 'Microsoft\Windows\CurrentVersion\RunOnce') {
            $v = Get-ItemProperty -LiteralPath "$Software\$k" -ErrorAction SilentlyContinue
            if ($v) { foreach ($pr in $v.PSObject.Properties) { if ($pr.Name -notin 'PSPath', 'PSParentPath', 'PSChildName', 'PSDrive', 'PSProvider' -and "$($pr.Value)" -match 'kosagent|bootstrap\.ps1') { $found.Add("the test agent in $k\$($pr.Name)") } } }
        }
        $setup = Join-Path $Root 'Windows\Setup\Scripts\SetupComplete.cmd'
        if ((Test-Path -LiteralPath $setup) -and [IO.File]::ReadAllText($setup) -match 'kosagent|bootstrap\.ps1') { $found.Add('the test agent in SetupComplete.cmd') }
    }
    foreach ($f in $Unattend) {
        $text = [IO.File]::ReadAllText($f)
        $name = Split-Path -Leaf $f
        # KOS's answer file only hides OOBE pages: the account is made by whoever installs, and nothing signs in by itself
        if ($text -match '<(\w+:)?AutoLogon\b') { $found.Add("automatic sign-in in $name") }
        if ($text -match '<(\w+:)?(LocalAccounts|AdministratorPassword)\b') { $found.Add("accounts or a password in $name") }
        if ($text -match 'kosagent|bootstrap\.ps1') { $found.Add("the test agent in $name") }
    }
    , $found.ToArray()
}
