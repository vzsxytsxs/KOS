# Builds a KOS release into release\: one zip per part, kos-release.ini (each part's file, SHA-256, size and content id) and
# KOS-Setup.exe (Inno Setup 6.7, installer\KOS-Setup.iss). The apps come from their publish folders: run the /publish skill
# first. The KOS scripts and tools come from image\src\ProgramData\TheKOS in this repository
# (the third-party files there are not in Git: scripts\restore-dependencies.ps1 puts them back and this script checks them).
# The content id is a SHA-256 over every file's path and SHA-256: the installer downloads a part again only when it changed
# (a zip's own hash changes with every build).
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File installer\build-release.ps1 -SigningKey <key file> [-Version 2026.11.22]
# kos-release.ini is signed with the private key given in -SigningKey (never in the repository). -SigningKey has no default: without
# it the script stops before reading or writing anything, so nothing signs with the release key unless it is named. -TestBuild: an installer that also
# takes an http or local /SOURCE (VM tests); never publish it.
# What's new: -NotesFile is a text file, one note per line (ASCII, at most 300 characters each), shown by the Toolbox's update notice; it is part of the signed
# manifest. The .NET Desktop Runtime the installer may download: -RuntimeUrl (a versioned https link, not aka.ms), -RuntimeSha256 and -RuntimeSigner (the exact
# signer's certificate name, its SimpleName: ".NET" for the 8.0.x runtimes, the dotnet-8 entry of manifests\downloads.json) are written to the signed manifest; verify them against Microsoft's page yourself: nothing here guesses them. Without them the
# release lists no runtime and the installer refuses to download one (it tells the user to install it).
# -ValidDays (1-730, default 365): the signed manifest carries expires=<today + ValidDays>; after that day the Toolbox and KOS Setup refuse it, so an
# old manifest replayed by a mirror or a network can't hide newer releases forever. Publish a release (or re-sign the manifest) before it runs out.
param([string]$Version = (Get-Date -Format 'yyyy.M.d'),
    [string]$SigningKey, [switch]$TestBuild, [int]$ValidDays = 365,
    [string]$NotesFile, [string]$RuntimeUrl, [string]$RuntimeSha256, [string]$RuntimeSigner = '.NET')
# First, before anything is read, built or written: the key is always named (the release key only for a real release).
if (-not $SigningKey) { throw '-SigningKey is required: the key file that signs kos-release.ini (the KOS release key only for a real release, a throwaway test key otherwise). Nothing was built.' }
if (-not (Test-Path -LiteralPath $SigningKey -PathType Leaf)) { throw "-SigningKey: there is no key file at $SigningKey. Nothing was built." }
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
# \z, not $: $ also matches before a final newline.
if ($ValidDays -lt 1 -or $ValidDays -gt 730) { throw "-ValidDays must be 1 to 730: $ValidDays" }
if ($Version -notmatch '^[0-9]{1,4}(\.[0-9]{1,4}){1,3}\z') { throw "-Version must be two to four numbers separated by dots (the Toolbox and KOS Setup refuse anything else): $Version" }
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'release'
$theKos = Join-Path $root 'image\src\ProgramData\TheKOS'
if (-not (Test-Path $theKos)) { throw "image folder not found: $theKos" }
# Nothing third-party is shipped unless it is exactly what the dependency manifest lists (SHA-256 of every file).
& (Join-Path $root 'scripts\restore-dependencies.ps1') -VerifyOnly
if ($LASTEXITCODE -ne 0) { throw "The third-party files under image\ don't match manifests\dependencies.json: run scripts\restore-dependencies.ps1 -Source <folder>." }
# -VerifyOnly only walks the manifest. The zips take the WHOLE Setup and tools folders (git-ignored in part), so every file in them must be
# either tracked by Git with no local change, or a manifest path (hash checked above). Anything else, and any link, stops the release.
$manifest = Get-Content -LiteralPath (Join-Path $root 'manifests\dependencies.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$manifestPaths = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($d in $manifest.dependencies) { foreach ($f in $d.files) { [void]$manifestPaths.Add('image/' + $f.path) } }
if ($manifestPaths.Count -eq 0) { throw 'manifests\dependencies.json lists no files.' }
$trackedPaths = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
[Console]::OutputEncoding = [Text.Encoding]::UTF8   # git prints names as UTF-8
$listed = @(& git -C $root -c core.quotepath=off ls-files -- image/src/ProgramData/TheKOS)
if ($LASTEXITCODE -ne 0 -or $listed.Count -eq 0) { throw "git ls-files failed ($LASTEXITCODE): the release can't tell which files are tracked." }
foreach ($t in $listed) { [void]$trackedPaths.Add($t) }
$dirty = @(& git -C $root -c core.quotepath=off status --porcelain -- image/src)
if ($LASTEXITCODE -ne 0) { throw "git status failed ($LASTEXITCODE): the release can't tell whether image\src is clean." }
if ($dirty.Count -gt 0) { throw "image\src has uncommitted changes (a release is built from committed scripts):`n$($dirty -join "`n")" }
foreach ($dir in 'Setup', 'tools') {
    $base = Join-Path $theKos $dir
    if (-not (Test-Path $base)) { continue }
    foreach ($item in (Get-ChildItem -LiteralPath $base -Recurse -Force)) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "A link is not allowed in a release folder: $($item.FullName)" }
        if ($item.PSIsContainer) { continue }
        $rel =$item.FullName.Substring($root.Length + 1).Replace('\', '/')
        if (-not ($trackedPaths.Contains($rel) -or $manifestPaths.Contains($rel))) { throw "Not in Git and not in the dependency manifest, so it will not be released: $rel" }
    }
}
# A test build (an installer that takes an http or local source and skips the signature there; a Toolbox that trusts another key) must never be signed with
# the release key, and a release must never contain the test switches: both are checked, not assumed.
$prodKeyId = ((Get-Content -LiteralPath (Join-Path $PSScriptRoot 'kos-release.ispublickey') -Raw) -split "\r?\n" | Where-Object { $_ -like 'key-id *' } | Select-Object -First 1).Substring(7).Trim()
if ($TestBuild) {
    $pubTmp = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N') + '.ispublickey')
    try {
        & (Join-Path (Split-Path (@("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1)) 'ISSigTool.exe') "--key-file=$SigningKey" export-public-key $pubTmp | Out-Null
        if ((Get-Content -LiteralPath $pubTmp -Raw) -match "key-id $prodKeyId") { throw 'A -TestBuild is signed with the KOS release key: use a throwaway test key (-SigningKey).' }
    } finally { Remove-Item -LiteralPath $pubTmp -ErrorAction SilentlyContinue }
} else {
    $exe = Join-Path $root 'toolbox\publish\win-x64\KosToolbox.exe'
    if (-not (Test-Path $exe)) { throw "$exe is missing (publish first)." }
    # The test switches are looked for as UTF-16 text, which works while the single-file bundle is not compressed (the publish profile sets EnableCompressionInSingleFile=false); the key id check below fails closed either way.
    $bytes = [IO.File]::ReadAllBytes($exe)
    if ([Text.Encoding]::Unicode.GetString($bytes).Contains('KOS_UPDATE_SOURCE') -or [Text.Encoding]::Unicode.GetString($bytes).Contains('--update-test') -or [Text.Encoding]::Unicode.GetString($bytes).Contains('--tweak-harness') -or [Text.Encoding]::Unicode.GetString($bytes).Contains('--kos-check')) { throw 'The published KosToolbox.exe is a test build (it contains the update, tweak-harness or kos-check test switches): publish it again without KosTestUpdate.' }
    if (-not [Text.Encoding]::GetEncoding(28591).GetString($bytes).Contains($prodKeyId)) { throw 'The published KosToolbox.exe does not embed the KOS release key: publish it again without KosReleaseKey/KosTestUpdate.' }
}
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 (ISCC.exe) not found.' }

# The scripts part leaves out the scripts KOS Toolbox pins: KOS-Setup.exe carries them (pinned-scripts.iss) and replaces only an older KOS version, never an
# edited one (Stage-ScriptsPart.ps1 also stops when one doesn't have its pin).
$stage = Join-Path ([IO.Path]::GetTempPath()) ('kos-scripts-' + [Guid]::NewGuid().ToString('N'))
& (Join-Path $PSScriptRoot 'Stage-ScriptsPart.ps1') -Out $stage

# Key, display name, source folder, zip name; Base = the folder itself goes in the zip (ProgramData\TheKOS\<folder>).
$parts = @(
    @{ Key = 'toolbox'; Name = 'KOS Toolbox'; Src = Join-Path $root 'toolbox\publish\win-x64'; Zip = 'KosToolbox.zip' },
    @{ Key = 'scripts'; Name = 'KOS scripts'; Src = Join-Path $stage 'Setup'; Zip = 'TheKOS-Setup.zip'; Base = $true },
    @{ Key = 'tools'; Name = 'KOS tools'; Src = Join-Path $theKos 'tools'; Zip = 'TheKOS-tools.zip'; Base = $true },
    @{ Key = 'governor'; Name = 'KOS Governor'; Src = Join-Path $root 'governor\publish\win-x64'; Zip = 'KosGovernor.zip' },
    @{ Key = 'engine'; Name = 'KOS Engine'; Src = Join-Path $root 'engine\publish\win-x64'; Zip = 'KosEngine.zip' },
    @{ Key = 'firewall'; Name = 'KOS Firewall'; Src = Join-Path $root 'firewall\publish\win-x64'; Zip = 'KosFirewall.zip' },
    @{ Key = 'builder'; Name = 'KOS Builder'; Src = Join-Path $root 'builder\publish\win-x64'; Zip = 'KosBuilder.zip' },
    @{ Key = 'photos'; Name = 'KOS Photos'; Src = Join-Path $root 'photos\publish\win-x64'; Zip = 'KosPhotos.zip' },
    @{ Key = 'video'; Name = 'KOS Video'; Src = Join-Path $root 'video\publish\win-x64'; Zip = 'KosVideo.zip' },
    @{ Key = 'tasks'; Name = 'KOS Tasks'; Src = Join-Path $root 'tasks\publish\win-x64'; Zip = 'KosTasks.zip' }
)

function Get-ContentId([string]$dir) {
    $lines = Get-ChildItem -LiteralPath $dir -Recurse -File -Force | Sort-Object FullName | ForEach-Object {
        $_.FullName.Substring($dir.Length).TrimStart('\').ToLowerInvariant() + ':' + (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    -join ($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($lines -join "`n")) | ForEach-Object { $_.ToString('x2') })
}

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
New-Item -ItemType Directory $out | Out-Null
$ini = @('[release]', "version=$Version", "expires=$((Get-Date).AddDays($ValidDays).ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture))", '')
foreach ($p in $parts) {
    if (-not (Test-Path $p.Src)) { throw "$($p.Name): $($p.Src) is missing (publish first)." }
    if ($p.Key -eq 'engine') {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'scripts\check-ocr-files.ps1') -Folder (Join-Path $p.Src 'ocr')
        if ($LASTEXITCODE -ne 0) { throw 'KOS Engine: the text reader''s files are not what the dependency manifest lists (above). Nothing was packed from it.' }
    }
    # Debug symbols of the referenced Core projects come along with the publish: not shipped.
    if (-not $p.Base) { Get-ChildItem $p.Src -Filter *.pdb | Remove-Item }
    $zip = Join-Path $out $p.Zip
    [IO.Compression.ZipFile]::CreateFromDirectory($p.Src, $zip, [IO.Compression.CompressionLevel]::Optimal, [bool]$p.Base)
    $file = Get-Item $zip
    $ini += "[$($p.Key)]", "name=$($p.Name)", "file=$($p.Zip)", "sha256=$((Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant())",
        "size=$($file.Length)", "id=$(Get-ContentId $p.Src)"
    if ($p.Base) { $ini += "folder=$(Split-Path $p.Src -Leaf)" }
    $ini += ''
    Write-Output ("{0,-10} {1,12:N0} bytes  {2}" -f $p.Key, $file.Length, $p.Zip)
}
# The installer is compiled first: its SHA-256 and size go into the signed manifest (KOS-Setup.exe has no Authenticode signature; the manifest's signature is
# what the Toolbox's update trusts it by). It does not embed the manifest, so the order costs nothing.
$defines = @("/DSetupVersion=$Version") + $(if ($TestBuild) { @('/DTestBuild') } else { @() })
& $iscc /Q @defines (Join-Path $PSScriptRoot 'KOS-Setup.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)." }
$setup = Get-Item (Join-Path $out 'KOS-Setup.exe')
$extra = @('', '[installer]', 'file=KOS-Setup.exe', "sha256=$((Get-FileHash $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant())", "size=$($setup.Length)", '')
if ($RuntimeUrl -or $RuntimeSha256) {
    if ($RuntimeUrl -notmatch '^https://[!-~]+$' -or $RuntimeUrl -match 'aka\.ms' -or $RuntimeSha256 -notmatch '^[0-9a-fA-F]{64}$' -or $RuntimeSigner -notmatch '^[A-Za-z0-9 .,&()\-]{1,100}$') { throw '-RuntimeUrl must be a versioned https link without spaces (not aka.ms), -RuntimeSha256 64 hex digits and -RuntimeSigner a plain certificate name (letters, digits, space . , & ( ) -).' }
    $extra += '[runtime]', "url=$RuntimeUrl", "sha256=$($RuntimeSha256.ToLowerInvariant())", "signer=$RuntimeSigner", ''
}
if ($NotesFile) {
    $notes = @(Get-Content -LiteralPath $NotesFile -Encoding UTF8 | Where-Object { $_.Trim() })
    if ($notes.Count -eq 0 -or $notes.Count -gt 60) { throw '-NotesFile needs 1 to 60 non-empty lines.' }
    $extra += '[notes]'
    for ($i = 0; $i -lt $notes.Count; $i++) {
        if ($notes[$i] -notmatch '^[\x20-\x7E]{1,300}$') { throw "Note $($i + 1) must be printable ASCII, 1 to 300 characters." }
        $extra += "$($i + 1)=$($notes[$i].Trim())"
    }
    $extra += ''
}
$ini = $ini[0..1] + $extra + $ini[2..($ini.Count - 1)]
Set-Content -Path (Join-Path $out 'kos-release.ini') -Value $ini -Encoding ASCII
# The installer and the Toolbox take only a manifest signed with this key (its public half: installer\kos-release.ispublickey).
& (Join-Path (Split-Path $iscc) 'ISSigTool.exe') "--key-file=$SigningKey" sign (Join-Path $out 'kos-release.ini')
if ($LASTEXITCODE -ne 0) { throw "Signing kos-release.ini failed ($LASTEXITCODE)." }
Remove-Item -LiteralPath $stage -Recurse -Force
Get-ChildItem $out | Select-Object Name, Length | Format-Table -AutoSize | Out-String | Write-Output
