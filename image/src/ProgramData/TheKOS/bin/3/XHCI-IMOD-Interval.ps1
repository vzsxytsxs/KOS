# USB interrupt moderation off (XHCI IMOD) through RW. Opt-in: the KOS Toolbox option runs this script with -Mode Enable (installs the
# logon task \TheKOS\XhciImod and writes XhciImod = 1). Turning the option off is done by the toolbox itself (it deletes the task and Rw.exe
# and writes XhciImod = 0, which this script and the script of older images honour). The task runs this script with -Mode Apply
# at every sign-in. Rw.exe is not part of the image: the toolbox installs it on demand, and this script only starts the copy whose SHA-256
# is the one below. Rw.exe loads RwDrv.sys, which is on Microsoft's vulnerable driver blocklist, so Windows refuses it (and so do we) while
# the blocklist, Smart App Control, VBS or memory integrity is on, or when the Device Guard state can't be read.
param(
    [ValidateSet('Apply', 'Enable', 'Reason', 'XhciIds')] [string]$Mode = 'Apply',
    # Reason only (used by the toolbox tests): "blocklist,smartAppControl,isolation;..." with - for an absent value.
    # XhciIds only (used by the toolbox tests): the hardware and compatible ids of each controller separated by commas, controllers by ;.
    [string]$Cases = ''
)
$env:PSModulePath = "$PSHOME\Modules" # elevated through RunAs, a verb or a task (no KOS environment): modules only from Windows' folders, never the user's

$GLOBAL_INTERVAL = 0x0

$INDIVIDUAL_INTERVALS = @{}

# Where the toolbox installs Rw.exe (a folder only administrators can write) and the SHA-256 it must have (RwPackage in the toolbox).
$RWE_PATH = Join-Path $env:ProgramData "TheKOS\Toolbox\Rw\Rw.exe"
$RWE_SHA256 = "5e009cdfc283d7f0d3dd777d40bcd23ecd78d8d7e93fc9cedcfb6d9dbe0b7701"
$TASK_NAME = "\TheKOS\XhciImod"

function GetValueFromAddress($address) {
    # convert the hex value to string for RWE
    $address = "0x$(([uint64]$address).ToString("X2"))"

    $stdout = & $RWE_PATH /Min /NoLogo /Stdout /Command="R32 $address" | Out-String
    $split_string = $stdout -split " "
    return [uint64]$split_string[-1]
}

# The one place that decides whether Windows would refuse RW's driver (the same rules as RwDriver.Reason in the toolbox, which a test
# compares with this function). $Blocklist and $Sac are the registry values (null = absent), $Isolation is the first byte of
# SYSTEM_ISOLATED_USER_MODE_INFORMATION (bit 0 VBS, bit 1 HVCI; null = could not be read). Returns $null when RW may load, else a reason:
# blocklist (also Smart App Control, which forces it on), unreadable, hvci or vbs.
function Get-RwBlockReason($Blocklist, $Sac, $Isolation) {
    # Off only as a DWORD 0, like the toolbox reads it; Smart App Control (and S mode) force the blocklist on whatever this value says.
    if (-not ($Blocklist -is [int] -and $Blocklist -eq 0)) { return "blocklist" }
    if ($null -ne $Sac -and $Sac -ne 0) { return "blocklist" }
    if ($null -eq $Isolation) { return "unreadable" }
    if (($Isolation -band 2) -ne 0) { return "hvci" }
    if (($Isolation -band 1) -ne 0) { return "vbs" }
    return $null
}

function RwBlocked() {
    $blocklist = (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Control\CI\Config" -ErrorAction SilentlyContinue).VulnerableDriverBlocklistEnable
    $sac = (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy" -ErrorAction SilentlyContinue).VerifiedAndReputablePolicyState
    $isolation = $null
    $dg = Get-CimInstance -Namespace root\Microsoft\Windows\DeviceGuard -ClassName Win32_DeviceGuard -ErrorAction SilentlyContinue
    if ($dg -and $null -ne $dg.VirtualizationBasedSecurityStatus) {
        $isolation = 0
        if (@($dg.SecurityServicesRunning) -contains 2) { $isolation = $isolation -bor 2 }
        if ($dg.VirtualizationBasedSecurityStatus -eq 2) { $isolation = $isolation -bor 1 }
    }
    $reason = Get-RwBlockReason $blocklist $sac $isolation
    if (-not $reason) { return $null }
    return @{ blocklist = "vulnerable driver blocklist or Smart App Control on"; unreadable = "Device Guard state unreadable"; hvci = "memory integrity (HVCI) running"; vbs = "VBS running" }[$reason]
}

function RwFileProblem() {
    if (-not (Test-Path $RWE_PATH -PathType Leaf)) { return "$RWE_PATH is not installed (the KOS Toolbox installs it when the option is turned on)" }
    # Rw.exe runs as the system: its folder must be a real folder that only the system and administrators can write in (by SID, so it
    # doesn't depend on the language of Windows).
    $dir = Split-Path $RWE_PATH
    if ((Get-Item $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { return "$dir is a link" }
    $trusted = @('S-1-5-18', 'S-1-5-32-544', 'S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464', 'S-1-3-0')
    $acl = Get-Acl $dir
    $owner = $acl.GetOwner([Security.Principal.SecurityIdentifier]).Value
    if ($trusted -notcontains $owner) { return "$dir is owned by $owner" }
    $write = [Security.AccessControl.FileSystemRights]'WriteData, AppendData, Delete, DeleteSubdirectoriesAndFiles, ChangePermissions, TakeOwnership'
    foreach ($rule in $acl.GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier])) {
        if ($rule.AccessControlType -eq 'Allow' -and ($rule.FileSystemRights -band $write) -and ($trusted -notcontains $rule.IdentityReference.Value)) {
            return "$($rule.IdentityReference.Value) can write in $dir"
        }
    }
    if ((Get-FileHash $RWE_PATH -Algorithm SHA256).Hash -ne $RWE_SHA256) { return "$RWE_PATH is not the pinned Rw.exe (SHA-256 mismatch)" }
    return $null
}

# An xHCI controller is told by its PCI class code (CC_0C0330: serial bus, USB, xHCI), which Windows lists in the hardware or compatible ids of every
# such controller whatever the display language is. Its description is translated, and a vendor's may not say xHCI at all.
function Test-XhciIds($ids) {
    return @($ids | Where-Object { $_ -match '(^|[\\&])CC_0C0330($|&)' }).Count -gt 0
}

function Test-XhciClassCode($controller) {
    $ids = foreach ($key in 'DEVPKEY_Device_HardwareIds', 'DEVPKEY_Device_CompatibleIds') {
        (Get-PnpDeviceProperty -InstanceId $controller.PNPDeviceID -KeyName $key -ErrorAction SilentlyContinue).Data
    }
    return Test-XhciIds $ids
}

function Is-Admin() {
    $current_principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    return $current_principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Set-Flag($value) {
    New-Item -Path "HKLM:\SOFTWARE\TheKOS" -Force | Out-Null
    New-ItemProperty -Path "HKLM:\SOFTWARE\TheKOS" -Name XhciImod -Value $value -PropertyType DWord -Force | Out-Null
}

function Enable-Tweak() {
    $problem = RwBlocked
    if ($problem) { Write-Host "error: $problem"; return 1 }
    $problem = RwFileProblem
    if ($problem) { Write-Host "error: $problem"; return 1 }
    $powershell = Join-Path $env:SystemRoot "System32\WindowsPowerShell\v1.0\powershell.exe"
    $run = "`"$powershell`" -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    & schtasks.exe /Create /TN $TASK_NAME /SC ONLOGON /RU SYSTEM /RL HIGHEST /TR $run /F | Write-Host
    if ($LASTEXITCODE -ne 0) { Write-Host "error: schtasks /Create failed ($LASTEXITCODE)"; return 1 }
    Set-Flag 1
    Write-Host "turned on: $TASK_NAME runs at every sign-in"
    return 0
}

function main() {
    if (-not (Is-Admin)) {
        Write-Host "error: administrator privileges required"
        return 1
    }

    if ($Mode -eq 'Enable') { return Enable-Tweak }

    # Apply (the sign-in task): only when the user turned it on, and only when everything above still holds.
    if ((Get-ItemProperty "HKLM:\SOFTWARE\TheKOS" -ErrorAction SilentlyContinue).XhciImod -ne 1) {
        Write-Host "skipped: not turned on in the KOS Toolbox"
        return 0
    }

    $blocked = RwBlocked
    if ($blocked) {
        Write-Host "skipped: $blocked"
        return 0
    }

    $problem = RwFileProblem
    if ($problem) {
        Write-Host "skipped: $problem"
        return 1
    }

    # CLI will not work if Rw is already open
    Stop-Process -Name "Rw" -ErrorAction SilentlyContinue

    # get physical address of each device present in the system
    $device_map = @{}

    $resources = Get-WmiObject -Class Win32_PNPAllocatedResource -ComputerName LocalHost -Namespace root\CIMV2

    foreach ($resource in $resources) {
        $device_ID = $resource.Dependent.Split("=")[1].Replace('"', '').Replace("\\", "\")
        $physical_address = $resource.Antecedent.Split("=")[1].Replace('"', '')

        if (-not $device_map.ContainsKey($device_ID) -and $device_ID -and $physical_address) {
            $device_map[$device_ID] = [uint64]$physical_address
        }
    }

    foreach ($xhci_controller in Get-WmiObject Win32_USBController) {
        $is_disabled = $xhci_controller.ConfigManagerErrorCode -eq 22

        if ($is_disabled) {
            continue
        }

        $device_ID = $xhci_controller.DeviceID

        Write-Host "$($xhci_controller.Caption) - ${device_ID}"

        # Win32_USBController also lists UHCI and EHCI controllers, whose registers are laid out differently: the interrupter registers
        # below exist only on xHCI, and writing them through RW on another controller would write to the wrong physical addresses.
        if ($xhci_controller.Name -notmatch 'xHCI|eXtensible' -and -not (Test-XhciClassCode $xhci_controller)) {
            Write-Host "skipped: not an xHCI controller`n"
            continue
        }

        # skip if entry is null
        if (-not $device_map.Contains($device_ID)) {
            Write-Host "error: could not obtain base address`n"
            continue
        }

        # Nothing is written for a controller unless every value read from it is plausible; a failure never reuses a value of the previous one.
        try {
            $capability_address = $device_map[$device_ID]
            $HCSPARAMS_value = GetValueFromAddress($capability_address + 0x4)
            $HCSPARAMS_bitmask = [Convert]::ToString($HCSPARAMS_value, 2)
            if ($HCSPARAMS_bitmask.Length -lt 16) { throw "unexpected HCSPARAMS1 value $HCSPARAMS_value" }
            $max_intrs = [Convert]::ToInt32($HCSPARAMS_bitmask.Substring($HCSPARAMS_bitmask.Length - 16, 8), 2)
            $RTSOFF_value = GetValueFromAddress($capability_address + 0x18)
            if ($max_intrs -lt 1 -or $RTSOFF_value -eq 0 -or $RTSOFF_value -ge 0x100000 -or ($RTSOFF_value -band 0x1F) -ne 0) {
                throw "unexpected controller registers (interrupters $max_intrs, runtime offset $RTSOFF_value)"
            }
            $runtime_address = $capability_address + $RTSOFF_value

            $desired_interval = $GLOBAL_INTERVAL

            foreach ($hwid in $INDIVIDUAL_INTERVALS.Keys) {
                if ($device_ID -match $hwid) {
                    $desired_interval = $INDIVIDUAL_INTERVALS[$hwid]
                }
            }

            for ($i = 0; $i -lt $max_intrs; $i++) {
                # calculate address and convert address to hex string
                $interrupter_address = "0x$(([uint64]($runtime_address + 0x24 + (0x20 * $i))).ToString("X2"))"
                & $RWE_PATH /Min /NoLogo /Stdout /Command="W32 $interrupter_address $desired_interval" | Write-Host
            }
        }
        catch {
            Write-Host "error: $($_.Exception.Message); nothing more was written for this controller"
        }

        # new line
        Write-Host
    }

    return 0
}

if ($Mode -eq 'Reason') {
    # No system access: prints the reason for each case, one per line, so the toolbox tests can compare it with RwDriver.Reason.
    foreach ($case in $Cases.Split(';')) {
        $p = $case.Split(',')
        $v = @($p | ForEach-Object { if ($_ -eq '-') { $null } else { [int]$_ } })
        $r = Get-RwBlockReason $v[0] $v[1] $v[2]
        Write-Output ("{0}={1}" -f $case, $(if ($r) { $r } else { "ok" }))
    }
    exit 0
}

if ($Mode -eq 'XhciIds') {
    # No system access: prints yes or no for each case, so the toolbox tests can check how a controller is recognised.
    foreach ($case in $Cases.Split(';')) {
        Write-Output ("{0}={1}" -f $case, $(if (Test-XhciIds @($case.Split(','))) { "yes" } else { "no" }))
    }
    exit 0
}

exit main
