# Copies image\src\ProgramData\TheKOS\Setup to <Out>\Setup without the scripts KOS Toolbox pins (installer\pinned-scripts.ini): KOS Setup carries those itself and
# replaces one only when it is an older KOS version (RefreshPinnedScripts), so extracting the scripts part never overwrites a pinned script someone edited.
# Stops when a pinned script in image\src doesn't have its pin. Used by build-release.ps1 (the scripts part) and by tests.
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$theKos = Join-Path $root 'image\src\ProgramData\TheKOS'
$ini = Join-Path $PSScriptRoot 'pinned-scripts.ini'
$pins = @{}
$path = $null
foreach ($line in [IO.File]::ReadAllLines($ini)) {
    if ($line -match '^path=(.+)$') { $path = $Matches[1] }
    elseif ($path -and $line -match '^sha256=([0-9A-F]{64})$') { $pins[$path] = $Matches[1]; $path = $null }
}
if ($pins.Count -eq 0) { throw "$ini lists no pinned script." }
foreach ($p in $pins.Keys) {
    # .NET's SHA-256, not Get-FileHash: a Windows PowerShell started from pwsh (CI) may not find that module.
    $hash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([IO.File]::ReadAllBytes((Join-Path $theKos $p)))).Replace('-', '')
    if ($hash -ne $pins[$p]) { throw "image\src\ProgramData\TheKOS\$p doesn't have its pin (run installer\Update-PinnedScripts.ps1, or check it out again: CRLF)." }
}
if (Test-Path -LiteralPath $Out) { throw "$Out exists: give a new folder." }
New-Item -ItemType Directory -Path $Out | Out-Null
Copy-Item -LiteralPath (Join-Path $theKos 'Setup') -Destination (Join-Path $Out 'Setup') -Recurse -Force
foreach ($p in $pins.Keys) { if ($p.StartsWith('Setup\')) { Remove-Item -LiteralPath (Join-Path $Out $p) -Force } }
