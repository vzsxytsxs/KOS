# defender=disabled only: the Defender this build keeps would quarantine RunOnce module 48 (its Defender-off policies, which a Disabled
# build skips anyway) before it runs; the image's copy loses that block (build-lib Remove-DefenderPolicyBlock). Default builds: nothing.
param([string]$Mount, [string]$Iso)
if ($env:KOS_DEFENDER_MODE -ne 'disabled') { Write-Host 'Defender removed in this build: module 48 unchanged.'; return }
$file = Join-Path $Mount 'ProgramData\TheKOS\bin\2\RunOnce\48-defender-policy.cmd'
Assert-NoLinkInPath $file
Remove-DefenderPolicyBlock $file
Write-Host 'module 48: Defender policy block removed (defender=disabled)'
