# Puts the third-party files listed in manifests/dependencies.json back under image/ from a source folder laid out like
# image/ (for example a checkout of the old KOS-W11 repository), checking every file's SHA-256 against the manifest.
# Nothing is downloaded here. A file is copied only when the source file's SHA-256 matches; anything else is reported.
# The restored paths are listed in image/.gitignore, so they never show up as changes and are never committed.
# Usage: scripts\restore-dependencies.ps1 -Source C:\path\to\KOS-W11 [-Only tools/Autoruns,presentmon] [-VerifyOnly]
#   -VerifyOnly: check what is already under image/ and copy nothing. Exit code = number of missing or mismatched files.
param(
    [string]$Source,
    [string[]]$Only,
    [switch]$VerifyOnly,
    [string]$Manifest = (Join-Path (Split-Path $PSScriptRoot) 'manifests\dependencies.json'),
    [string]$ImageRoot = (Join-Path (Split-Path $PSScriptRoot) 'image')
)
$ErrorActionPreference = 'Stop'
if (-not $VerifyOnly -and -not $Source) { throw 'Give -Source (a folder laid out like image/) or use -VerifyOnly.' }
$doc = Get-Content -LiteralPath $Manifest -Raw -Encoding UTF8 | ConvertFrom-Json
$problems = 0; $copied = 0; $already = 0
foreach ($dep in $doc.dependencies) {
    if ($Only -and $Only -notcontains $dep.id) { continue }
    foreach ($f in $dep.files) {
        $rel = $f.path -replace '/', '\'
        $dest = [IO.Path]::GetFullPath((Join-Path $ImageRoot $rel))
        if (-not $dest.StartsWith([IO.Path]::GetFullPath($ImageRoot).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { Write-Output "PATH OUTSIDE image\ $($f.path)"; $problems++; continue }
        if (Test-Path -LiteralPath $dest) {
            if ((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -eq $f.sha256) { $already++; continue }
            if ($VerifyOnly) { Write-Output "MISMATCH $($f.path)"; $problems++; continue }
        }
        elseif ($VerifyOnly) { Write-Output "MISSING  $($f.path)"; $problems++; continue }
        $src = Join-Path $Source $rel
        if (-not (Test-Path -LiteralPath $src)) { Write-Output "NOT IN SOURCE $($f.path)"; $problems++; continue }
        if ((Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash -ne $f.sha256) { Write-Output "SOURCE HASH DIFFERS $($f.path)"; $problems++; continue }
        New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
        [IO.File]::Copy($src, $dest, $true); $copied++
    }
}
Write-Output "restored: $copied, already correct: $already, problems: $problems"
exit $problems
