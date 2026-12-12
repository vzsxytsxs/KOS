# Checks a built KOS ISO, offline, for the test-only things of test-artifacts.ps1 (test agent, its task, automatic sign-in, test
# accounts, an answer file or start-up script that signs in or runs the agent). Mounts the ISO and its install image read-only (an
# install.esd is exported to a WIM first) and loads a copy of each image's SOFTWARE hive; changes nothing in the ISO. Also fails when what
# the build put in the image names an account of the build PC as owner or in its permissions (image-owners.ps1). Not checked:
# boot.wim (Setup's own environment). Run before an ISO is released or installed in a VM; anything but exit 0 is not a pass.
# Usage (PowerShell as administrator): powershell -NoProfile -ExecutionPolicy Bypass -File check-release-iso.ps1 -Iso D:\out.iso
# Exit code: 0 nothing found, 1 something found (listed), 2 could not check.
param([Parameter(Mandatory)][string]$Iso)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test-artifacts.ps1')
. (Join-Path $PSScriptRoot 'image-owners.ps1')
$work = Join-Path $env:TEMP ('kos-isocheck-' + [guid]::NewGuid().ToString('N'))
$hive = 'KOS_ISOCHECK_' + [guid]::NewGuid().ToString('N').Substring(0, 8)
$mount = Join-Path $work 'mount'
$disk = $null; $mounted = $false; $loaded = $false
$code = 2
function Icacls-Checked { & icacls.exe @args | Out-Null; if ($LASTEXITCODE -ne 0) { throw "icacls $args failed ($LASTEXITCODE)" } }
function Unload-Hive {
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    for ($i = 0; $i -lt 5; $i++) { & reg.exe unload "HKLM\$hive" 2>&1 | Out-Null; if ($LASTEXITCODE -eq 0) { return }; Start-Sleep 1 }
    throw "could not unload HKLM\${hive}: run 'reg unload HKLM\$hive'"
}
try {
    # admin-only work folder (by SID, as scripts\vm\bootstrap.ps1): the user's unelevated processes can't swap the hive copy or the mount
    New-Item -ItemType Directory -Path $work | Out-Null
    Icacls-Checked $work /setowner '*S-1-5-32-544'
    Icacls-Checked $work /inheritance:r /grant:r '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F'
    $sids = (Get-Acl -LiteralPath $work).Access | ForEach-Object { $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value }
    if (@($sids | Where-Object { $_ -notin 'S-1-5-32-544', 'S-1-5-18' }).Count) { throw "$work has an unexpected ACL entry: $($sids -join ', ')" }

    $disk = Mount-DiskImage -ImagePath (Resolve-Path -LiteralPath $Iso).Path -Access ReadOnly -StorageType ISO -PassThru
    $letter = (Get-DiskImage -ImagePath $disk.ImagePath | Get-Volume).DriveLetter
    if (-not $letter) { throw 'the ISO has no drive letter' }
    $isoRoot = "${letter}:\"
    $found = New-Object System.Collections.Generic.List[string]
    $wims = @()
    if (Test-Path -LiteralPath (Join-Path $isoRoot 'sources\install.wim')) {
        $wims = @(Get-WindowsImage -ImagePath (Join-Path $isoRoot 'sources\install.wim') | ForEach-Object { @{ Path = $_.ImagePath; Index = $_.ImageIndex; Name = $_.ImageName } })
    } elseif (Test-Path -LiteralPath (Join-Path $isoRoot 'sources\install.esd')) {
        # an ESD can't be mounted: each index exported to a WIM in the work folder
        foreach ($img in Get-WindowsImage -ImagePath (Join-Path $isoRoot 'sources\install.esd')) {
            $out = Join-Path $work "install-$($img.ImageIndex).wim"
            Export-WindowsImage -SourceImagePath $img.ImagePath -SourceIndex $img.ImageIndex -DestinationImagePath $out -CompressionType max | Out-Null
            $wims += @{ Path = $out; Index = 1; Name = $img.ImageName }
        }
    } else { throw 'no sources\install.wim or install.esd on the ISO' }
    if (-not $wims) { throw 'the install image has no images' }

    # answer files and files Setup copies from the medium ($OEM$)
    $media = @(@('autounattend.xml', 'sources\autounattend.xml', 'sources\unattend.xml') | ForEach-Object { Join-Path $isoRoot $_ } | Where-Object { Test-Path -LiteralPath $_ })
    $oem = Join-Path $isoRoot 'sources\$OEM$'
    if (Test-Path -LiteralPath $oem) { $media += @(Get-ChildItem -LiteralPath $oem -Recurse -File -Include *.xml, *.cmd, *.bat, *.ps1 | ForEach-Object FullName) }
    foreach ($f in (Find-TestArtifacts -UnattendOnly -Unattend $media)) { $found.Add("ISO: $f") }

    New-Item -ItemType Directory -Path $mount | Out-Null
    foreach ($img in $wims) {
        $mounted = $true   # before the mount: one that fails half-way is still discarded
        Mount-WindowsImage -ImagePath $img.Path -Index $img.Index -Path $mount -ReadOnly | Out-Null
        $copy = Join-Path $work "hive-$($img.Index)-$([guid]::NewGuid().ToString('N').Substring(0, 6))"
        New-Item -ItemType Directory -Path $copy | Out-Null
        # with its transaction logs, so a hive left dirty loads with its last changes
        Get-ChildItem -LiteralPath (Join-Path $mount 'Windows\System32\config') -Filter 'SOFTWARE*' -File | Where-Object { $_.Name -match '^SOFTWARE(\.LOG\d?)?$' } | Copy-Item -Destination $copy
        & reg.exe load "HKLM\$hive" (Join-Path $copy 'SOFTWARE') 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "reg load of the image's SOFTWARE failed ($LASTEXITCODE)" }
        $loaded = $true
        $answer = @(@('Windows\Panther\unattend.xml', 'Windows\Panther\autounattend.xml', 'Windows\System32\Sysprep\unattend.xml') | ForEach-Object { Join-Path $mount $_ } | Where-Object { Test-Path -LiteralPath $_ })
        $answer += @(Get-ChildItem -LiteralPath (Join-Path $mount 'Windows\Panther\Unattend') -Filter *.xml -File -ErrorAction SilentlyContinue | ForEach-Object FullName)
        foreach ($f in (Find-TestArtifacts -Software "HKLM:\$hive" -Root $mount -Unattend $answer)) { $found.Add("install image $($img.Name): $f") }
        # the checkout's src tells which of Windows' own folders the build copied into; the first findings are enough to refuse the ISO
        $owners = @(Find-ImageOwners -Root $mount -Src (Join-Path $PSScriptRoot '..\src') -Software "HKLM:\$hive")
        foreach ($f in ($owners | Select-Object -First 15)) { $found.Add("install image $($img.Name): $f") }
        if ($owners.Count -gt 15) { $found.Add("install image $($img.Name): and $($owners.Count - 15) more findings like these") }
        Unload-Hive; $loaded = $false
        Dismount-WindowsImage -Path $mount -Discard | Out-Null; $mounted = $false
    }
    if ($found.Count) { $found | ForEach-Object { Write-Host "[FAIL] $_" }; $code = 1 }
    else { Write-Host "[OK] $Iso has no test agent, automatic sign-in, test account or test answer file, and names no account of the build PC ($($wims.Count) image(s) checked)"; $code = 0 }
} catch {
    Write-Host "[ERROR] not checked: $($_.Exception.Message)"
    $code = 2
} finally {
    if ($loaded) { try { Unload-Hive } catch { Write-Host "[ERROR] $($_.Exception.Message)"; $code = 2 } }
    if ($mounted) { Dismount-WindowsImage -Path $mount -Discard -ErrorAction SilentlyContinue | Out-Null }
    if ($disk) { Dismount-DiskImage -ImagePath $disk.ImagePath -ErrorAction SilentlyContinue | Out-Null }
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
exit $code
