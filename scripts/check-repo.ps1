# Repository checks that run in CI and before a commit. Exit code = number of failed checks.
#  1. No third-party binary is tracked by Git (extensions below), except the allow-list.
#  2. manifests/dependencies.json is well formed: unique ids, SHA-256 on every file, no manifest path tracked by Git.
#  3. image/.gitignore ignores every path of the manifest (so a restore never shows up as changes).
#  4. THIRD-PARTY.md mentions every manifest id.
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
$binRe = '\.(exe|dll|sys|cab|msi|zip|pfs|skin7|pdb|lng|chm|cpl|7z|rar|pyc)$'
# PawnIO.Modules .bin files are LGPL-2.1 and embedded on purpose (toolbox/src/KosToolbox.Core/SystemInfo/PawnIO/COPYING): not matched here.
$bins = @($tracked | Where-Object { $_ -match $binRe })
Check 'no third-party binary is tracked' ($bins.Count -eq 0) ("-> " + ($bins | Select-Object -First 5) -join ', ')

# 1b: no key, certificate or token file is tracked
$secrets = @($tracked | Where-Object { $_ -match '\.(isprivatekey|pfx|p12|pem|key|snk)$' -or $_ -match '(^|/)token\.txt$' })
Check 'no key, certificate or token file is tracked' ($secrets.Count -eq 0) ("-> " + ($secrets | Select-Object -First 5) -join ', ')

# 2
$doc =Get-Content -LiteralPath (Join-Path $root 'manifests\dependencies.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$ids = @($doc.dependencies | ForEach-Object { $_.id })
Check 'manifest ids are unique' ($ids.Count -eq @($ids | Sort-Object -Unique).Count)
$allFiles = @($doc.dependencies | ForEach-Object { $_.files } | ForEach-Object { $_ })
$badHash = @($allFiles | Where-Object { $_.sha256 -notmatch '^[0-9a-f]{64}$' })
Check 'every manifest file has a SHA-256' ($badHash.Count -eq 0 -and $allFiles.Count -gt 0)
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

Write-Output "failed checks: $fail"
exit $fail
