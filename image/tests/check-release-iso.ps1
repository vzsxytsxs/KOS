# Checks a built KOS ISO, offline, for the test-only things of test-artifacts.ps1 (test agent, its task, automatic sign-in, test
# accounts in an answer file). Mounts the ISO and its install.wim read-only and loads a copy of the image's SOFTWARE hive; changes
# nothing in the ISO. Run before an ISO is released or installed in a VM.
# Usage (PowerShell as administrator): powershell -NoProfile -ExecutionPolicy Bypass -File check-release-iso.ps1 -Iso D:\out.iso
# Exit code: 0 nothing found, 1 something found (listed), 2 could not check.
param([Parameter(Mandatory)][string]$Iso)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test-artifacts.ps1')
$work = Join-Path $env:TEMP ('kos-isocheck-' + [guid]::NewGuid().ToString('N'))
$hive = 'KOS_ISOCHECK_' + [guid]::NewGuid().ToString('N').Substring(0, 8)
$mount = Join-Path $work 'mount'
$disk = $null; $mounted = $false; $loaded = $false
$code = 2
try {
    $disk = Mount-DiskImage -ImagePath (Resolve-Path -LiteralPath $Iso).Path -Access ReadOnly -StorageType ISO -PassThru
    $letter = (Get-DiskImage -ImagePath $disk.ImagePath | Get-Volume).DriveLetter
    if (-not $letter) { throw 'the ISO has no drive letter' }
    $isoRoot = "${letter}:\"
    $wim = Join-Path $isoRoot 'sources\install.wim'
    # shortcut: install.esd can't be mounted; such a build is checked through its WIM twin or after installing (verify-iso.ps1)
    if (-not (Test-Path -LiteralPath $wim)) { throw "no sources\install.wim on the ISO (an install.esd build can't be mounted read-only)" }
    New-Item -ItemType Directory -Path $mount -Force | Out-Null
    $images = @(Get-WindowsImage -ImagePath $wim)
    $found = New-Object System.Collections.Generic.List[string]
    # answer files Windows Setup reads from the medium
    $media = @('autounattend.xml', 'sources\autounattend.xml', 'sources\unattend.xml') | ForEach-Object { Join-Path $isoRoot $_ } | Where-Object { Test-Path -LiteralPath $_ }
    foreach ($f in (Find-TestArtifacts -Software 'HKLM:\KOS_NONE' -Root (Join-Path $work 'none') -Unattend $media)) { $found.Add("ISO: $f") }
    foreach ($img in $images) {
        Mount-WindowsImage -ImagePath $wim -Index $img.ImageIndex -Path $mount -ReadOnly | Out-Null; $mounted = $true
        $copy = Join-Path $work "SOFTWARE-$($img.ImageIndex)"
        Copy-Item -LiteralPath (Join-Path $mount 'Windows\System32\config\SOFTWARE') $copy
        & reg.exe load "HKLM\$hive" $copy 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "reg load of the image's SOFTWARE failed ($LASTEXITCODE)" }
        $loaded = $true
        $answer = @('Windows\Panther\unattend.xml', 'Windows\Panther\autounattend.xml', 'Windows\System32\Sysprep\unattend.xml') | ForEach-Object { Join-Path $mount $_ } | Where-Object { Test-Path -LiteralPath $_ }
        foreach ($f in (Find-TestArtifacts -Software "HKLM:\$hive" -Root $mount -Unattend $answer)) { $found.Add("install.wim index $($img.ImageIndex) ($($img.ImageName)): $f") }
        [GC]::Collect(); [GC]::WaitForPendingFinalizers()
        & reg.exe unload "HKLM\$hive" 2>&1 | Out-Null; $loaded = $false
        Dismount-WindowsImage -Path $mount -Discard | Out-Null; $mounted = $false
    }
    if ($found.Count) { $found | ForEach-Object { Write-Host "[FAIL] $_" }; $code = 1 }
    else { Write-Host "[OK] $Iso has no test agent, automatic sign-in or test account ($($images.Count) image(s) checked)"; $code = 0 }
} catch {
    Write-Host "[ERROR] not checked: $($_.Exception.Message)"
    $code = 2
} finally {
    if ($loaded) { [GC]::Collect(); [GC]::WaitForPendingFinalizers(); & reg.exe unload "HKLM\$hive" 2>&1 | Out-Null }
    if ($mounted) { Dismount-WindowsImage -Path $mount -Discard -ErrorAction SilentlyContinue | Out-Null }
    if ($disk) { Dismount-DiskImage -ImagePath $disk.ImagePath -ErrorAction SilentlyContinue | Out-Null }
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
exit $code
