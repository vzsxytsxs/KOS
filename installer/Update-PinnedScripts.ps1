# Writes installer\pinned-scripts.ini and installer\pinned-scripts.iss: the scripts the KOS Toolbox catalog pins by SHA-256 (new ScriptRef("path", "SHA-256") in
# toolbox\src\KosToolbox.Core), which KOS-Setup.exe carries and puts in ProgramData\TheKOS, and every older KOS version of each one. KOS Setup replaces a pinned
# script only when its SHA-256 is one of those older versions (never a file someone edited) and adds one that is missing.
# Older versions: every version in the history of this repository (all branches) and, with -OldRepo, of the KOS-W11 repository the image came from, each as
# stored and as checked out (CRLF); plus every older version the .ini already lists (never dropped) and the pin it lists now, when the pin changes.
# Run it after a pinned script changed (with its new pin in data\tweaks): powershell -NoProfile -File installer\Update-PinnedScripts.ps1 [-OldRepo <KOS-W11 checkout>]
# -AddOld <file>: also lists that file's SHA-256 as an older version of the pinned script with the same file name (a copy taken from an older install).
param([string]$OldRepo, [string[]]$AddOld = @())
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$ini = Join-Path $PSScriptRoot 'pinned-scripts.ini'
$iss = Join-Path $PSScriptRoot 'pinned-scripts.iss'

# The pins, from the catalog sources (generated and hand-written). ImageImportTests and InstallerPinnedScriptsTests check them against the live catalog.
$pins = [ordered]@{}
foreach ($f in Get-ChildItem -LiteralPath (Join-Path $root 'toolbox\src\KosToolbox.Core') -Recurse -Filter *.cs) {
    $text = [IO.File]::ReadAllText($f.FullName)
    # new ScriptRef("a\\b", "SHA"), new ScriptRef(@"a\b", "SHA") or new ScriptRef(Const + "b", "SHA") with const string Const = @"a\" in the same file.
    foreach ($m in [regex]::Matches($text, 'new ScriptRef\((?:(\w+) \+ )?(@?)"([^"]+)",\s*"([0-9A-Fa-f]{64})"')) {
        $path = $m.Groups[3].Value
        if (-not $m.Groups[2].Value) { $path = $path.Replace('\\', '\') }
        if ($m.Groups[1].Success) {
            $c = [regex]::Match($text, 'const string ' + $m.Groups[1].Value + ' = @"([^"]+)";')
            if (-not $c.Success) { throw "$($f.Name): the constant $($m.Groups[1].Value) is not a verbatim string here." }
            $path = $c.Groups[1].Value + $path
        }
        $sha = $m.Groups[4].Value.ToUpperInvariant()
        if ($pins.Contains($path) -and $pins[$path] -ne $sha) { throw "$path is pinned with two SHA-256s: $($pins[$path]) and $sha" }
        $pins[$path] = $sha
    }
}
if ($pins.Count -eq 0) { throw 'No pinned script found in the catalog sources.' }
# Carried too though KOS Toolbox doesn't run them: the scripts whose older KOS versions called PowerRun (gone since 2026-12-18; KOS Setup deletes an older
# install's PowerRun 1.6 whatever parts are picked), so an older install gets their superUser version, and startup.vbs, which now takes windir and SystemRoot
# from Windows before starting the logon scripts that run superUser. Pinned at what image\src has.
$wf = 'Setup\3-Support\Windows Features\'
foreach ($c in @('bin\3\windows-update-policy.cmd', 'bin\3\startup.vbs',"${wf}MS-Store Enable-Disable.cmd", "${wf}Safe FiveM-Minecraft Services.cmd", "${wf}Taskmgr Enable-Disable.bat", "${wf}TextInputHost Enable-Disable.bat")) { $pins[$c] = (Get-FileHash -LiteralPath (Join-Path $root "image\src\ProgramData\TheKOS\$c") -Algorithm SHA256).Hash }

# What the .ini lists now (older versions, and the pin, which becomes an older version when it changed).
$known = @{}
if (Test-Path -LiteralPath $ini) {
    $path = $null
    foreach ($line in [IO.File]::ReadAllLines($ini)) {
        if ($line -match '^\[(\d+)\]$') { $path = $null; continue }
        if ($line -match '^path=(.+)$') { $path = $Matches[1]; if (-not $known.Contains($path)) { $known[$path] = New-Object 'System.Collections.Generic.HashSet[string]' }; continue }
        if ($path -and $line -match '^(?:sha256=)?([0-9A-F]{64})(?:=old)?$') { [void]$known[$path].Add($Matches[1]) }
    }
}

function Get-Blob([string]$repo, [string]$spec, [switch]$Filters) {
    $p = New-Object System.Diagnostics.Process
    $p.StartInfo.FileName = 'git'
    $p.StartInfo.Arguments = "-C `"$repo`" cat-file $(if ($Filters) { '--filters' } else { 'blob' }) `"$spec`""
    $p.StartInfo.UseShellExecute = $false
    $p.StartInfo.RedirectStandardOutput = $true
    $p.StartInfo.RedirectStandardError = $true
    [void]$p.Start()
    $ms = New-Object IO.MemoryStream
    $p.StandardOutput.BaseStream.CopyTo($ms)
    [void]$p.StandardError.ReadToEnd()
    $p.WaitForExit()
    if ($p.ExitCode -ne 0) { return $null }
    ,$ms.ToArray()
}

function Sha([byte[]]$bytes) { -join ([Security.Cryptography.SHA256]::Create().ComputeHash($bytes) | ForEach-Object { $_.ToString('X2') }) }

# Every version of the file in a repository's history (all refs), as stored and as checked out there.
function Get-PinHistory([string]$repo, [string]$rel) {
    $out = @()
    foreach ($c in @(& git -C $repo log --all --format=%H -- $rel)) {
        foreach ($filters in $false, $true) {
            $b = Get-Blob $repo "${c}:$rel" -Filters:$filters
            if ($null -ne $b) { $out += Sha $b }
        }
    }
    $out
}

$lines = @('; Generated by installer\Update-PinnedScripts.ps1: never edit by hand. The scripts the KOS Toolbox catalog pins (path, SHA-256) and every older KOS',
    '; version of each one (<SHA-256>=old). KOS Setup replaces a pinned script in ProgramData\TheKOS only when it is an older version, adds a missing one,',
    '; and leaves any other file as it is. Read by KOS-Setup.iss.', '', '[pins]', "count=$($pins.Count)")
$files = @('; Generated by installer\Update-PinnedScripts.ps1: never edit by hand. The pinned scripts KOS Setup carries (pinned-scripts.ini).',
    '[Files]', 'Source: "pinned-scripts.ini"; DestDir: "{tmp}"; Flags: dontcopy')
$i = 0
foreach ($path in @($pins.Keys | Sort-Object)) {
    $i++
    $sha = $pins[$path]
    $file = Join-Path $root "image\src\ProgramData\TheKOS\$path"
    if (-not (Test-Path -LiteralPath $file)) { throw "Pinned but not in image\src: $path" }
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $sha) { throw "image\src\ProgramData\TheKOS\$path doesn't have its pin $sha (check it out again, CRLF)." }
    $old = New-Object 'System.Collections.Generic.HashSet[string]'
    if ($known.Contains($path)) { foreach ($h in $known[$path]) { [void]$old.Add($h) } }
    foreach ($h in Get-PinHistory $root ("image/src/ProgramData/TheKOS/" + $path.Replace('\', '/'))) { [void]$old.Add($h) }
    if ($OldRepo) { foreach ($h in Get-PinHistory $OldRepo ("src/ProgramData/TheKOS/" + $path.Replace('\', '/'))) { [void]$old.Add($h) } }
    foreach ($a in $AddOld) { if ((Split-Path $a -Leaf) -eq (Split-Path $path -Leaf)) { [void]$old.Add((Get-FileHash -LiteralPath $a -Algorithm SHA256).Hash) } }
    [void]$old.Remove($sha)
    [void]$old.Remove('E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855') # an empty file (a commit that only added the path) is no KOS version
    $lines += '', "[$i]", "path=$path", "sha256=$sha"
    $lines += @($old | Sort-Object | ForEach-Object { "$_=old" })
    $files += "Source: ""..\image\src\ProgramData\TheKOS\$path""; DestDir: ""{tmp}""; DestName: ""kos-pin-$i$([IO.Path]::GetExtension($path))""; Flags: dontcopy"
}
[IO.File]::WriteAllLines($ini, [string[]]$lines, (New-Object Text.UTF8Encoding $false))
[IO.File]::WriteAllLines($iss, [string[]]$files, (New-Object Text.UTF8Encoding $false))
"$($pins.Count) pinned scripts written to $ini and $iss"
