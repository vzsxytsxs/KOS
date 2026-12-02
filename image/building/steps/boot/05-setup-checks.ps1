# Windows Setup (boot.wim's Setup index) without its TPM 2.0, Secure Boot, CPU and RAM checks, as the KOS base always had
# (data\image\registry.json, hive SETUP-SYSTEM): KOS installs on PCs and VMs that Windows 11's requirements turn away.
param([string]$Mount, [string]$Iso)
$values = Get-Content -Raw -LiteralPath (Join-Path $ImageData 'registry.json') | ConvertFrom-Json
Edit-ImageRegistry $Mount 'SYSTEM' { param($root) Set-ImageValues $root (Select-ImageValues $values 'SETUP-SYSTEM' @{}) }
Write-Host "Setup checks turned off: $(@(Select-ImageValues $values 'SETUP-SYSTEM' @{}).Count) values"
