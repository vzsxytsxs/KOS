# Turns a Microsoft install image into the KOS base (what an NTLite preset used to do by hand; data\image, parity in docs\image-components.md):
# removes the provisioned apps and capabilities of components.json, sets its optional features, writes registry.json's values into
# SOFTWARE, SYSTEM and the default user, and puts autounattend.xml at the root of the ISO. Every action is idempotent: a base that
# already had them (an NTLite base) changes nothing. Values marked only for defender=removed are left out of a Disabled build.
param([string]$Mount, [string]$Iso)
$c = Get-Content -Raw -LiteralPath (Join-Path $ImageData 'components.json') | ConvertFrom-Json
$values = Get-Content -Raw -LiteralPath (Join-Path $ImageData 'registry.json') | ConvertFrom-Json
$options = @{ defender = $(if ($env:KOS_DEFENDER_MODE) { $env:KOS_DEFENDER_MODE } else { 'removed' }) }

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
foreach ($p in 'Windows\System32\config\SOFTWARE', 'Windows\System32\config\SYSTEM', 'Users\Default\NTUSER.DAT', 'Windows\KOS-user-defaults.reg') {
    Assert-NoLinkInPath (Join-Path $Mount $p)
}
Edit-ImageRegistry $Mount 'SOFTWARE' { param($root)
    # an old NTLite base already carries Defender's "off" policy, which a Disabled build must not have
    if ($options.defender -eq 'disabled' -and $null -ne (Get-ItemProperty -LiteralPath "$root\Policies\Microsoft\Windows Defender" -Name DisableAntiSpyware -ErrorAction SilentlyContinue)) {
        throw 'This base already has the policy that turns Defender off (an NTLite base): build defender=disabled from Microsoft''s media.'
    }
    Set-ImageValues $root (Select-ImageValues $values 'SOFTWARE' $options) }
Edit-ImageRegistry $Mount 'SYSTEM' { param($root) Set-ImageValues $root (Select-ImageValues $values 'SYSTEM' $options) }
Edit-ImageRegistry $Mount 'DEFAULTUSER' { param($root) Set-ImageValues $root (Select-ImageValues $values 'DEFAULTUSER' $options) } 'Users\Default\NTUSER.DAT'
Write-Host "registry values written: $(@('SOFTWARE', 'SYSTEM', 'DEFAULTUSER' | ForEach-Object { Select-ImageValues $values $_ $options }).Count) (defender=$($options.defender))"
# each user's own values at first sign-in (registry.json's Active Setup entry imports this file once per user)
$logon = Select-ImageValues $values 'USERLOGON' $options
[IO.File]::WriteAllText((Join-Path $Mount 'Windows\KOS-user-defaults.reg'), (ConvertTo-UserRegFile $logon), [Text.Encoding]::Unicode)
Write-Host "first-sign-in values: $($logon.Count) (Windows\KOS-user-defaults.reg)"

Copy-Item -LiteralPath (Join-Path $ImageData 'autounattend.xml') -Destination (Join-Path $Iso 'autounattend.xml') -Force
