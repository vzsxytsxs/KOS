# Puts the third-party files listed in manifests/dependencies.json under image/, checking every file's SHA-256 against the manifest.
# Two sources:
#   -Source <folder laid out like image/>  copies from a local folder (for example an older checkout).
#   -Download                             downloads each entry's official file (download.url, https only), checks the downloaded
#                                         file's size and SHA-256 first, then extracts what the image needs and checks every
#                                         extracted file's SHA-256 too. Fails closed: a file is placed only when its own hash
#                                         matches, and nothing else is written.
# An entry whose download is "manual" is never downloaded (its vendor forbids downloaders, or no longer offers the pinned version): the
# script names the official page, or says what download.manual says. A file placed by hand is checked against the manifest like any other.
# If the entry is "optional", the build works without it and that is not counted as a problem.
# The restored paths are listed in image/.gitignore, so they never show up as changes and are never committed.
# Network: only the download.url of each entry (see docs/network.md). Nothing runs from what is downloaded.
# Usage: scripts\restore-dependencies.ps1 (-Source <folder> | -Download | -VerifyOnly) [-Only id1,id2] [-Cache <folder>]
#   -VerifyOnly: check what is already under image/ and copy nothing. Exit code = number of missing or mismatched files.
param(
    [string]$Source,
    [switch]$Download,
    [string[]]$Only,
    [switch]$VerifyOnly,
    [string]$Cache = (Join-Path $env:TEMP 'kos-dependencies'),
    [string]$Manifest = (Join-Path (Split-Path $PSScriptRoot) 'manifests\dependencies.json'),
    [string]$ImageRoot = (Join-Path (Split-Path $PSScriptRoot) 'image'),
    # Which list of the manifest: the image's, or engineOcr (KosOcr.exe's library and models: shell\build.cmd gives -ImageRoot shell\bin\ocr).
    [ValidateSet('dependencies', 'engineOcr')][string]$Section = 'dependencies',
    # Tests only: accept file:// links (a local folder stands in for the vendor).
    [switch]$AllowFileUrls
)
$ErrorActionPreference = 'Stop'
if (@([bool]$Source, [bool]$Download, [bool]$VerifyOnly).Where({ $_ }).Count -ne 1) { throw 'Give exactly one of -Source <folder>, -Download or -VerifyOnly.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$doc = Get-Content -LiteralPath $Manifest -Raw -Encoding UTF8 | ConvertFrom-Json
$root = [IO.Path]::GetFullPath($ImageRoot).TrimEnd('\') + '\'
$problems = 0; $copied = 0; $already = 0; $manual = 0
# Fetch reports through Write-Host: anything it wrote to the output stream would become part of its return value.

function Sha256Of([string]$path) { $f = [IO.File]::OpenRead($path); try { Sha256OfStream $f } finally { $f.Dispose() } }
function Sha256OfStream([IO.Stream]$s) { $h = [Security.Cryptography.SHA256]::Create(); try { ([BitConverter]::ToString($h.ComputeHash($s)) -replace '-', '') } finally { $h.Dispose() } }
function Target([string]$rel) {
    $dest = [IO.Path]::GetFullPath((Join-Path $ImageRoot ($rel -replace '/', '\')))
    if (-not $dest.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { throw "path outside image\: $rel" }
    $dest
}
# Writes the bytes to a temporary file beside the target, checks them, then moves them in: a wrong file never sits at the target.
function Place([byte[]]$bytes, [string]$dest, [string]$sha256) {
    $hash = Sha256OfStream ([IO.MemoryStream]::new($bytes))
    if ($hash -ne $sha256) { return "hash $hash, manifest $sha256" }
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    $tmp = "$dest.kos-tmp"
    [IO.File]::WriteAllBytes($tmp, $bytes)
    Move-Item -LiteralPath $tmp -Destination $dest -Force
    $null
}
# The official file, from the cache when it is already there and correct; otherwise downloaded and checked. Null on any mismatch.
function Fetch($dep) {
    $d = $dep.download
    $uri = [Uri]$d.url
    if (-not ($uri.Scheme -eq 'https' -or ($AllowFileUrls -and $uri.Scheme -eq 'file'))) { Write-Host "NOT HTTPS $($dep.id): $($d.url)"; return $null }
    New-Item -ItemType Directory -Force $Cache | Out-Null
    $file = Join-Path $Cache ("$($dep.id -replace '[^\w.-]', '_')-$($d.sha256.Substring(0, 12))")
    if ((Test-Path -LiteralPath $file) -and (Sha256Of $file) -eq $d.sha256) { return $file }
    $part = "$file.part"
    try { (New-Object Net.WebClient).DownloadFile($uri, $part) } catch { Remove-Item -LiteralPath $part -Force -ErrorAction SilentlyContinue; Write-Host "DOWNLOAD FAILED $($dep.id): $($_.Exception.Message)"; return $null }
    $size = (Get-Item -LiteralPath $part).Length; $hash = Sha256Of $part
    if ($size -ne [long]$d.size -or $hash -ne $d.sha256) {
        Remove-Item -LiteralPath $part -Force
        Write-Host "DOWNLOAD MISMATCH $($dep.id): $size bytes, $hash (manifest: $($d.size) bytes, $($d.sha256))"
        return $null
    }
    Move-Item -LiteralPath $part -Destination $file -Force
    $file
}

foreach ($dep in $doc.$Section) {
    if ($Only -and $Only -notcontains $dep.id) { continue }
    $missing = @()
    foreach ($f in $dep.files) {
        try { $dest = Target $f.path } catch { Write-Output "PATH OUTSIDE image\ $($f.path)"; $problems++; continue }
        if ((Test-Path -LiteralPath $dest) -and (Sha256Of $dest) -eq $f.sha256) { $already++; continue }
        $missing += , @($f, $dest)
    }
    if ($missing.Count -eq 0) { continue }
    if ($VerifyOnly) {
        foreach ($m in $missing) { if (-not $dep.optional) { Write-Output "$(if (Test-Path -LiteralPath $m[1]) { 'MISMATCH' } else { 'MISSING ' }) $($m[0].path)"; $problems++ } }
        continue
    }
    if ($Source) {
        foreach ($m in $missing) {
            $src = Join-Path $Source ($m[0].path -replace '/', '\')
            if (-not (Test-Path -LiteralPath $src)) { Write-Output "NOT IN SOURCE $($m[0].path)"; $problems++; continue }
            if ($r = Place ([IO.File]::ReadAllBytes($src)) $m[1] $m[0].sha256) { Write-Output "SOURCE HASH DIFFERS $($m[0].path): $r"; $problems++ } else { $copied++ }
        }
        continue
    }
    # -Download
    if (-not $dep.download -or $dep.download.archive -eq 'manual') {
        $page = if ($dep.download) { $dep.download.page } else { $dep.url }
        $how = if ($dep.download -and $dep.download.manual) { $dep.download.manual } else { "get it from $page and run with -Source (its terms forbid automatic downloads)" }
        Write-Output "MANUAL $($dep.id): $how$(if ($dep.optional) { '; optional, the build works without it' })"
        $manual++; if (-not $dep.optional) { $problems += $missing.Count }
        continue
    }
    $file = Fetch $dep
    if (-not $file) { $problems += $missing.Count; continue }
    if ($dep.download.archive -eq 'file') {
        if ($dep.files.Count -ne 1) { Write-Output "BAD ENTRY $($dep.id): a single-file download needs exactly one file"; $problems += $missing.Count; continue }
        if ($r = Place ([IO.File]::ReadAllBytes($file)) $missing[0][1] $missing[0][0].sha256) { Write-Output "FILE HASH DIFFERS $($missing[0][0].path): $r"; $problems++ } else { $copied++ }
        continue
    }
    if ($dep.download.archive -ne 'zip') { Write-Output "BAD ENTRY $($dep.id): unknown archive '$($dep.download.archive)'"; $problems += $missing.Count; continue }
    $zip = [IO.Compression.ZipFile]::OpenRead($file)
    try {
        foreach ($m in $missing) {
            # The entry comes from the manifest's map, never from the archive's own names (no path inside the zip decides where a file goes).
            $entryName = $dep.download.entries.PSObject.Properties | Where-Object { $_.Value -eq $m[0].path } | Select-Object -First 1 -ExpandProperty Name
            $entry = if ($entryName) { $zip.GetEntry($entryName) }
            if (-not $entry) { Write-Output "NOT IN ARCHIVE $($dep.id): $($m[0].path)"; $problems++; continue }
            $buf = [IO.MemoryStream]::new(); $s = $entry.Open(); try { $s.CopyTo($buf) } finally { $s.Dispose() }
            if ($r = Place $buf.ToArray() $m[1] $m[0].sha256) { Write-Output "FILE HASH DIFFERS $($m[0].path): $r"; $problems++ } else { $copied++ }
        }
    } finally { $zip.Dispose() }
}
Write-Output "restored: $copied, already correct: $already, manual: $manual, problems: $problems"
exit $problems
