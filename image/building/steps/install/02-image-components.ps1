# Turns a Microsoft install image into the KOS base (what an NTLite preset used to do by hand; data\image, parity in docs\image-components.md):
# removes the provisioned apps and capabilities of components.json, sets its optional features, writes registry.json's values into
# SOFTWARE, SYSTEM and the default user, and puts autounattend.xml at the root of the ISO. Every action is idempotent: a base that
# already had them (an NTLite base) changes nothing.
param([string]$Mount, [string]$Iso)
$c = Get-Content -Raw -LiteralPath (Join-Path $ImageData 'components.json') | ConvertFrom-Json
$values = Get-Content -Raw -LiteralPath (Join-Path $ImageData 'registry.json') | ConvertFrom-Json

$provisioned = @(Get-AppxProvisionedPackage -Path $Mount)
foreach ($a in $c.appx) {
    foreach ($p in $provisioned | Where-Object DisplayName -eq $a.displayName) {
        Remove-AppxProvisionedPackage -Path $Mount -PackageName $p.PackageName | Out-Null
        Write-Host "app removed: $($p.DisplayName)"
    }
}
$installed = @(Get-WindowsCapability -Path $Mount | Where-Object State -eq 'Installed')
foreach ($p in $c.capabilities) {
    foreach ($cap in $installed | Where-Object Name -like $p.pattern) {
        Remove-WindowsCapability -Path $Mount -Name $cap.Name | Out-Null
        Write-Host "capability removed: $($cap.Name)"
    }
}
$features = @(Get-WindowsOptionalFeature -Path $Mount)
foreach ($f in $c.features) {
    $now = $features | Where-Object FeatureName -eq $f.name
    if (-not $now) { Write-Host "feature not in this image: $($f.name)"; continue }
    if ($f.enabled) {
        if ($now.State -ne 'Enabled') { Enable-WindowsOptionalFeature -Path $Mount -FeatureName $f.name -All -LimitAccess | Out-Null; Write-Host "feature enabled: $($f.name)" }
    } elseif ($now.State -eq 'Enabled' -or ($f.removePayload -and $now.State -ne 'DisabledWithPayloadRemoved')) {
        Disable-WindowsOptionalFeature -Path $Mount -FeatureName $f.name -Remove:([bool]$f.removePayload) | Out-Null
        Write-Host "feature disabled: $($f.name)$(if ($f.removePayload) { ' (payload removed)' })"
    }
}
# a base with a link where these writes go would send them outside the image (a hand-made base, not Microsoft's media)
foreach ($p in 'Windows\System32\config\SOFTWARE', 'Windows\System32\config\SYSTEM', 'Users\Default\NTUSER.DAT', 'Windows\KOS-user-defaults.reg',
    'Windows\KOS-openshell.xml', 'Users\Default\AppData\Roaming\Notepad++\config.xml') {
    Assert-NoLinkInPath (Join-Path $Mount $p)
}
# Windows components that are whole servicing packages (the NTLite base was missing them): made removable (Unlock-ImagePackages) and
# removed with DISM, so the servicing stack knows they are gone (sfc doesn't report them; a later cumulative update installing is not verified). A package another one already took
# with it is skipped; a family with nothing in this image is reported. After the link check above: these are backup-mode writes.
$families = @($c.packages | ForEach-Object { $_.families })
$names = Edit-ImageRegistry $Mount 'SOFTWARE' { param($root) Unlock-ImagePackages $root $families }
foreach ($f in $families | Where-Object { -not (Select-PackageKeys @($names) @($_)) }) { Write-Host "package family not in this image: $f" }
foreach ($n in @($names) | Sort-Object { $_ -notmatch '~[a-z]{2}-[A-Z]{2}~' }) {   # language packages first
    if ($n -notin @(Get-WindowsPackage -Path $Mount | ForEach-Object PackageName)) { continue }
    Dism /Image:$Mount /Remove-Package /PackageName:$n /NoRestart
    Write-Host "package removed: $n"
}
Edit-ImageRegistry $Mount 'SOFTWARE' { param($root) Set-ImageValues $root (Select-ImageValues $values 'SOFTWARE') }
Edit-ImageRegistry $Mount 'SYSTEM' { param($root) Set-ImageValues $root (Select-ImageValues $values 'SYSTEM') }
Edit-ImageRegistry $Mount 'DEFAULTUSER' { param($root) Set-ImageValues $root (Select-ImageValues $values 'DEFAULTUSER') } 'Users\Default\NTUSER.DAT'
Write-Host "registry values written: $(@('SOFTWARE', 'SYSTEM', 'DEFAULTUSER' | ForEach-Object { Select-ImageValues $values $_ }).Count)"
# Every user's own settings at first sign-in (registry.json's Active Setup entries import them once per user; RunOnce's scripts only
# reach the first user, and bin\2 is gone after RunOnce): the image's USERLOGON values plus the per-user state KOS's scripts leave
# (kos-expected.json), Open-Shell's settings, Notepad++'s settings (the Default profile) and the default file associations.
$src = [IO.Path]::GetFullPath((Join-Path $ImageData '..\..\image\src\ProgramData\TheKOS\bin\2'))
$expected = Get-Content -Raw -LiteralPath (Join-Path $src 'kos-expected.json') | ConvertFrom-Json
$logon = Get-UserDefaults (Select-ImageValues $values 'USERLOGON') $expected
# Software\Classes lives in each user's UsrClass.dat (Active Setup imports it); the rest goes into the default profile's hive, which
# every new profile copies (a standard user's token can't write HKCU\Software\Policies, so an import at sign-in would be refused there).
$classes = @($logon | Where-Object { $_.key -match '^Software\\Classes\\' })
$profileValues = @($logon | Where-Object { $_.key -notmatch '^Software\\Classes\\' })
Edit-ImageRegistry $Mount 'DEFAULTUSER' { param($root) Set-DefaultProfileValues $root $profileValues } 'Users\Default\NTUSER.DAT'
[IO.File]::WriteAllText((Join-Path $Mount 'Windows\KOS-user-defaults.reg'), (ConvertTo-UserRegFile $classes), [Text.Encoding]::Unicode)
Write-Host "first-sign-in values: $($profileValues.Count) in the default profile, $($classes.Count) in Windows\KOS-user-defaults.reg"
Copy-Item -LiteralPath (Join-Path $src 'config.xml') -Destination (Join-Path $Mount 'Windows\KOS-openshell.xml') -Force
$npp = Join-Path $Mount 'Users\Default\AppData\Roaming\Notepad++'
New-Item -ItemType Directory -Path $npp -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $src 'notepadpp-config.xml') -Destination (Join-Path $npp 'config.xml') -Force
Dism /Image:$Mount /Import-DefaultAppAssociations:"$(Join-Path $ImageData 'default-app-associations.xml')"   # throws on failure

Copy-Item -LiteralPath (Join-Path $ImageData 'autounattend.xml') -Destination (Join-Path $Iso 'autounattend.xml') -Force
