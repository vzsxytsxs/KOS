# The published text reader (engine\publish\win-x64\ocr) before a release packs it: every third-party file is the manifest's (SHA-256, section
# engineOcr), the Visual C++ runtime is signed by Microsoft, and there is no other file. Exit code = number of problems.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File scripts\check-ocr-files.ps1 -Folder <folder>
param([Parameter(Mandatory)][string]$Folder)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$manifest = Get-Content -LiteralPath (Join-Path $root 'manifests\dependencies.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$pinned = @($manifest.engineOcr | ForEach-Object { $_.files } | Where-Object { $_.path -notlike 'include/*' })
if ($pinned.Count -eq 0) { throw 'manifests\dependencies.json lists no file of the text reader.' }
$problems = 0
foreach ($f in $pinned) {
    $path = Join-Path $Folder $f.path
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { Write-Output "[FAIL] ocr\$($f.path): missing"; $problems++; continue }
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($path)
    try { $hash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') } finally { $stream.Dispose(); $sha.Dispose() }
    if ($hash -ne $f.sha256) { Write-Output "[FAIL] ocr\$($f.path): not the manifest's file"; $problems++ }
}
$known = @($pinned.path) + 'KosOcr.exe', 'PaddleOCR-LICENSE.txt', 'msvcp140.dll', 'msvcp140_1.dll', 'vcruntime140.dll', 'vcruntime140_1.dll'
foreach ($item in Get-ChildItem -LiteralPath $Folder -Force) {
    if ($item.PSIsContainer -or $known -notcontains $item.Name) { Write-Output "[FAIL] ocr\$($item.Name): not one of the text reader's files"; $problems++ }
}
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'shell\ocr\check-runtime.ps1') $Folder
$problems += $LASTEXITCODE
if ($problems -eq 0) { Write-Output '[OK]   ocr: the manifest''s files, a signed runtime, nothing else' }
exit $problems
