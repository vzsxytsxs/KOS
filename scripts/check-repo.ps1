# Repository checks that run in CI and before a commit. Exit code = number of failed checks.
#  1. No third-party binary is tracked by Git (extensions below), except the allow-list.
#  2. manifests/dependencies.json is well formed: unique ids, SHA-256 on every file, license data and an official source on every entry, no manifest path tracked by Git.
#  3. image/.gitignore ignores every path of the manifest (so a restore never shows up as changes).
#  4. THIRD-PARTY.md mentions every manifest id, and every pinned download of manifests\downloads.json.
#  Also: no key or token file is tracked (1b), tracked .lnk shortcuts carry nothing about the PC they were made on (1c), and no private note or folder is tracked (1d).
$ErrorActionPreference = 'Stop'
# git prints file names as UTF-8 (a few image files have non-ASCII names); Windows PowerShell would decode them with the OEM code page.
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
Set-Location $root
$fail = 0
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    if ($ok) { Write-Output "[OK]   $name" } else { Write-Output "[FAIL] $name $detail"; $script:fail++ }
}
$tracked = @(& git -c core.quotepath=off ls-files)

# 1
# jar/apk/aab: the phone app (phone/) has no Gradle wrapper jar in Git, and its builds stay out too.
$binRe = '\.(exe|dll|sys|cab|msi|zip|pfs|skin7|pdb|lng|chm|cpl|7z|rar|pyc|jar|apk|aab)$'
# PawnIO.Modules .bin files are LGPL-2.1 and embedded on purpose (toolbox/src/KosToolbox.Core/SystemInfo/PawnIO/COPYING): not matched here.
$bins = @($tracked | Where-Object { $_ -match $binRe })
Check 'no third-party binary is tracked' ($bins.Count -eq 0) ("-> " + ($bins | Select-Object -First 5) -join ', ')

# 1b: no key, certificate or token file is tracked
$secrets = @($tracked | Where-Object { $_ -match '\.(isprivatekey|pfx|p12|pem|key|snk|jks|keystore)$' -or $_ -match '(^|/)token\.txt$' })
Check 'no key, certificate or token file is tracked' ($secrets.Count -eq 0) ("-> " + ($secrets | Select-Object -First 5) -join ', ')
# 1d: nothing private is tracked (the private folders and notes that .gitignore keeps out; a forced add would still get in)
$private = @($tracked | Where-Object { $_ -match '^(KOS-private|decisions|design|research|\.claude)/' -or $_ -match '^(CLAUDE\.md|\.mcp\.json)$' -or $_ -match '(^|/)(HANDOFF|BACKLOG)\.md$' -or $_ -match '(^|/)prompt[^/]*\.md$' })
Check 'no private note or folder is tracked' ($private.Count -eq 0) ("-> " + ($private | Select-Object -First 5) -join ', ')

# 1c: shortcuts carry nothing about the PC they were made on (the repository is public): no TrackerDataBlock (machine name),
# no PropertyStoreDataBlock (cached paths, user SID), no volume serial or label and no network share in LinkInfo. A file that isn't
# a well-formed shell link (anything read past its end, no terminal block) is reported as malformed, never skipped.
function LnkProblem([byte[]]$d) {
    # Reads as Int64 so a huge offset can't overflow; anything past the end throws, and the caller reports the file as malformed.
    function U([long]$o, [int]$n) { if ($o -lt 0 -or $o + $n -gt $d.Length) { throw 'past the end' }; if ($n -eq 2) { [long][BitConverter]::ToUInt16($d, $o) } else { [long][BitConverter]::ToUInt32($d, $o) } }
    if ($d.Length -lt 0x4C -or (U 0 4) -ne 0x4C) { return 'not a shell link' }
    $flags = U 0x14 4; [long]$pos = 0x4C
    if ($flags -band 1) { $pos += 2 + (U $pos 2) }
    if ($flags -band 2) {
        $li = $pos; $pos += U $li 4
        $liFlags = U ($li + 8) 4
        if ($liFlags -band 2) { return 'network share' }
        if ($liFlags -band 1) {
            $vid = $li + (U ($li + 0x0C) 4); $vsize = U $vid 4
            $lab = U ($vid + 0x0C) 4; if ($lab -eq 0x14) { $lab = U ($vid + 0x10) 4 }
            if ($vsize -lt $lab -or $vid + $vsize -gt $d.Length) { throw 'volume id out of range' }
            if ((U ($vid + 8) 4) -ne 0) { return 'volume serial number' }
            for ($i = $vid + $lab; $i -lt $vid + $vsize; $i++) { if ($d[$i] -ne 0) { return 'volume label' } }
        }
    }
    foreach ($bit in 4, 8, 16, 32, 64) { if ($flags -band $bit) { $pos += 2 + (U $pos 2) * $(if ($flags -band 0x80) { 2 } else { 1 }) } }
    while ($true) {
        $size = U $pos 4; if ($size -lt 4) { return $null }   # the terminal block; a file that ends before it throws above
        if ($size -lt 8 -or $pos + $size -gt $d.Length) { throw 'extra data block out of range' }
        # As UInt32 values: PowerShell reads the literal 0xA0000003 as a negative Int32, which never equals what ToUInt32 returns.
        switch (U ($pos + 4) 4) { 2684354563 { return 'TrackerDataBlock' } 2684354569 { return 'PropertyStoreDataBlock' } }
        $pos += $size
    }
}
$badLnk = @($tracked | Where-Object { $_ -match '\.lnk$' } | ForEach-Object {
        $why = try { LnkProblem ([IO.File]::ReadAllBytes((Join-Path $root $_))) } catch { "malformed shell link: $($_.Exception.Message)" }
        if ($why) { "$_ ($why)" } })
Check 'shortcuts carry no machine name, cached path or volume id' ($badLnk.Count -eq 0) ("-> " + ($badLnk | Select-Object -First 3) -join ', ')

# 2
$doc =Get-Content -LiteralPath (Join-Path $root 'manifests\dependencies.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$ids = @(@($doc.dependencies) + @($doc.engineOcr) | ForEach-Object { $_.id })
Check 'manifest ids are unique' ($ids.Count -eq @($ids | Sort-Object -Unique).Count)
$allFiles = @($doc.dependencies | ForEach-Object { $_.files } | ForEach-Object { $_ })
$badHash = @($allFiles | Where-Object { $_.sha256 -notmatch '^[0-9a-f]{64}$' })
$ocrFiles = @($doc.engineOcr | ForEach-Object { $_.files } | ForEach-Object { $_ })
$badHash += @($ocrFiles | Where-Object { $_.sha256 -notmatch '^[0-9a-f]{64}$' -or $_.path -notmatch '^(include/)?[\w-][\w.-]*$' })
Check 'every manifest file has a SHA-256 (and the text reader''s stay in its folder)' ($badHash.Count -eq 0 -and $allFiles.Count -gt 0 -and $ocrFiles.Count -gt 0)
# 2c: nothing enters the image without its license checked: license, its link, the clause that allows shipping it, the check date and an
# official source (a versioned https download with its SHA-256, or a manual page for a vendor that forbids download tools or no longer offers the pinned version)
$badLic = @(@($doc.dependencies) + @($doc.engineOcr) | Where-Object {
        $d = $_.download
        -not ($_.license -and $_.licenseUrl -match '^https://' -and $_.redistribution -eq 'allowed' -and $_.redistributionTerms -and $_.checked -match '^\d{4}-\d{2}-\d{2}$' -and $d -and
            (($d.archive -in 'file', 'zip' -and $d.url -match '^https://' -and $d.sha256 -match '^[0-9a-f]{64}$' -and $d.size -gt 0) -or ($d.archive -eq 'manual' -and $d.page -match '^https://')))
    } | ForEach-Object { $_.id })
Check 'every manifest entry has its license, the clause that allows shipping it, the check date and an official source' ($badLic.Count -eq 0) ("-> " + ($badLic | Select-Object -First 5) -join ', ')
$trackedSet = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($t in $tracked) { [void]$trackedSet.Add($t) }
$inGit = @($allFiles | Where-Object { $trackedSet.Contains('image/' + $_.path) })
Check 'no manifest path is tracked by Git' ($inGit.Count -eq 0) ("-> " + ($inGit | Select-Object -First 3 | ForEach-Object { $_.path }) -join ', ')

$badPath = @($allFiles | Where-Object { $_.path -match '(^|/)\.\.(/|$)' -or $_.path -match '^[/\\]' -or $_.path -match ':' -or $_.path -match '\\' })
Check 'manifest paths are relative and stay inside image/' ($badPath.Count -eq 0) ("-> " + ($badPath | Select-Object -First 3 | ForEach-Object { $_.path }) -join ', ')

# 2b: first-party binaries (tracked on purpose) must still be what the manifest says
$bad1p = @($doc.firstParty | Where-Object {
        $p = Join-Path $root ('image\' + ($_.path -replace '/', '\'))
        -not ((Test-Path -LiteralPath $p) -and $trackedSet.Contains('image/' + $_.path) -and ((Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant() -eq $_.sha256))
    })
Check 'first-party binaries are tracked and match the manifest' ($bad1p.Count -eq 0 -and @($doc.firstParty).Count -gt 0) ("-> " + ($bad1p | ForEach-Object { $_.path }) -join ', ')

# 3a: whatever Git ignores under image/ on this disk must be a manifest path (an ignored stray file would be zipped into a release unseen)
$manifestSet = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($f in $allFiles) { [void]$manifestSet.Add('image/' + $f.path) }
$strays = @(& git -c core.quotepath=off ls-files --others --ignored --exclude-standard -- image | Where-Object { -not $manifestSet.Contains($_) })
Check 'every ignored file under image/ is a manifest path' ($strays.Count -eq 0) ("-> " + ($strays | Select-Object -First 3) -join ', ')
# 3a2: an untracked binary that isn't ignored either (one the manifest dropped, left on this disk) would go into the ISO just the same
$loose = @(& git -c core.quotepath=off ls-files --others --exclude-standard -- image | Where-Object { $_ -match $binRe -and -not $manifestSet.Contains($_) })
Check 'no untracked binary under image/ outside the manifest' ($loose.Count -eq 0) ("-> " + ($loose | Select-Object -First 3) -join ', ')

# 3: ask git itself, with NUL-separated paths (PowerShell pipes would add CR characters).
$psi = New-Object Diagnostics.ProcessStartInfo 'git', 'check-ignore --no-index --stdin -z'
$psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.UseShellExecute = $false; $psi.WorkingDirectory = $root
$psi.StandardOutputEncoding = [Text.Encoding]::UTF8
$p = [Diagnostics.Process]::Start($psi)
$reader = $p.StandardOutput.ReadToEndAsync() # read while writing: both pipes fill up otherwise and git and this script wait for each other
$bytes = [Text.Encoding]::UTF8.GetBytes((($allFiles | ForEach-Object { 'image/' + $_.path }) -join "`0") + "`0")
$p.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length); $p.StandardInput.Close()
$ignored = @($reader.Result -split "`0" | Where-Object { $_ })
$p.WaitForExit()
$ignoredSet = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($i in $ignored) { [void]$ignoredSet.Add($i.TrimStart([char]0xFEFF)) }
# The batch call can drop the first path (the process's stdin preamble); anything it did not report is asked again alone.
$notIgnored = @($allFiles | ForEach-Object { 'image/' + $_.path } | Where-Object { -not $ignoredSet.Contains($_) } |
    Where-Object { & git check-ignore --no-index -q -- $_; $LASTEXITCODE -ne 0 })
Check 'image/.gitignore ignores every manifest path' ($notIgnored.Count -eq 0) ("-> " + ($notIgnored | Select-Object -First 3) -join ', ')

# 4
$tp = Get-Content -LiteralPath (Join-Path $root 'THIRD-PARTY.md') -Raw -Encoding UTF8
$missing = @($ids | Where-Object { $tp.IndexOf('`' + $_ + '`') -lt 0 })
Check 'THIRD-PARTY.md lists every manifest id' ($missing.Count -eq 0) ("-> " + ($missing | Select-Object -First 5) -join ', ')
# The pinned downloads (manifests\downloads.json entries with a SHA-256; the others are only links) too: what the user's PC downloads and runs is listed with what KOS ships.
$downloadIds = @((Get-Content -LiteralPath (Join-Path $root 'manifests\downloads.json') -Raw -Encoding UTF8 | ConvertFrom-Json).entries | Where-Object { $_.sha256 } | ForEach-Object { $_.id })
$missingDownloads = @($downloadIds | Where-Object { $tp.IndexOf('`' + $_ + '`') -lt 0 })
Check 'THIRD-PARTY.md lists every pinned download' ($downloadIds.Count -gt 0 -and $missingDownloads.Count -eq 0) ("-> " + ($missingDownloads | Select-Object -First 5) -join ', ')
# Source compiled into a KOS binary at build time (manifests\dependencies.json compiledIn): its build script pins the same URL and SHA-256, and THIRD-PARTY.md names it.
$badCompiled = @($doc.compiledIn | Where-Object {
        $pin = Join-Path $root ($_.pinnedIn -replace '/', '\')
        $text = if (Test-Path -LiteralPath $pin) { Get-Content -LiteralPath $pin -Raw } else { '' }
        # the "set RN_URL=" / "set RN_SHA256=" lines build.cmd passes to the fetch, not the text anywhere (a comment would do then)
        $url = [regex]::Match($text, '(?m)^set RN_URL=(\S+)\s*$').Groups[1].Value
        $sha = [regex]::Match($text, '(?m)^set RN_SHA256=([0-9A-Fa-f]{64})\s*$').Groups[1].Value.ToLowerInvariant()
        -not ($_.download.sha256 -match '^[0-9a-f]{64}$' -and $_.download.url -match '^https://' -and $url -eq $_.download.url -and
            $sha -eq $_.download.sha256 -and $tp.Contains($_.download.sha256) -and $_.license -and $_.redistributionTerms)
    } | ForEach-Object { $_.id })
Check 'compiled-in source: its build pins the manifest''s URL and SHA-256, and THIRD-PARTY.md lists it' (@($doc.compiledIn).Count -gt 0 -and $badCompiled.Count -eq 0) ("-> " + ($badCompiled -join ', '))

Write-Output "failed checks: $fail"
exit $fail
