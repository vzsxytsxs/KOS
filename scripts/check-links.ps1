# Checks the relative links of the repository's Markdown files (everything tracked except image/): the target file or folder must
# exist, and an #anchor into a Markdown file must match one of its headings (GitHub's slug rules). External links are not fetched.
# Exit code = number of broken links. Usage: powershell -File scripts\check-links.ps1
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
Set-Location $root
$files = @(& git -c core.quotepath=off ls-files -- '*.md' | Where-Object { $_ -notmatch '^image/' })

function Get-Slug([string]$heading) {
    # GitHub: lower case, drop everything but letters, digits, spaces, hyphens and underscores, then spaces -> hyphens.
    $h = $heading.Trim().ToLowerInvariant()
    $h = [regex]::Replace($h, '[`*_~]', { param($m) if ($m.Value -eq '_') { '_' } else { '' } })
    $h = [regex]::Replace($h, '[^\p{L}\p{N}\s_-]', '')
    $h -replace '\s', '-'
}
$anchorCache = @{}
function Get-Anchors([string]$path) {
    if ($anchorCache.ContainsKey($path)) { return $anchorCache[$path] }
    $set = New-Object 'System.Collections.Generic.HashSet[string]'
    $seen = @{}
    $inFence = $false
    foreach ($line in [IO.File]::ReadAllLines($path, [Text.Encoding]::UTF8)) {
        if ($line -match '^\s*(```|~~~)') { $inFence = -not $inFence; continue }
        if ($inFence) { continue }
        if ($line -match '^#{1,6}\s+(.+?)\s*#*\s*$') {
            $slug = Get-Slug $Matches[1]
            $n = if ($seen.ContainsKey($slug)) { $seen[$slug] + 1 } else { 0 }
            $seen[$slug] = $n
            [void]$set.Add($(if ($n -eq 0) { $slug } else { "$slug-$n" }))
        }
        foreach ($m in [regex]::Matches($line, '<a\s+(?:name|id)="([^"]+)"')) { [void]$set.Add($m.Groups[1].Value) }
    }
    $anchorCache[$path] = $set
    $set
}

$broken = 0; $checked = 0
foreach ($f in $files) {
    $full = Join-Path $root ($f -replace '/', '\')
    $dir = Split-Path $full
    $inFence = $false; $n = 0
    foreach ($line in [IO.File]::ReadAllLines($full, [Text.Encoding]::UTF8)) {
        $n++
        if ($line -match '^\s*(```|~~~)') { $inFence = -not $inFence; continue }
        if ($inFence) { continue }
        $line = [regex]::Replace($line, '`[^`]*`', '')   # inline code is not a link
        $targets = @([regex]::Matches($line, '\]\(([^)\s]+)(?:\s+"[^"]*")?\)') | ForEach-Object { $_.Groups[1].Value }) +
                   @([regex]::Matches($line, '(?:src|href)="([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
        foreach ($t in $targets) {
            if ($t -match '^(https?:|mailto:|data:)' -or $t.StartsWith('<')) { continue }
            $checked++
            $pathPart, $anchor = $t -split '#', 2
            $pathPart = [Uri]::UnescapeDataString(($pathPart -split '\?')[0])
            $target = if ($pathPart -eq '') { $full } else { [IO.Path]::GetFullPath((Join-Path $dir ($pathPart -replace '/', '\'))) }
            if (-not (Test-Path -LiteralPath $target)) { "[FAIL] ${f}:$n  missing target: $t"; $broken++; continue }
            if ($anchor -and $target -like '*.md' -and (Test-Path -LiteralPath $target -PathType Leaf)) {
                if (-not (Get-Anchors $target).Contains($anchor.ToLowerInvariant())) { "[FAIL] ${f}:$n  no heading for anchor: $t"; $broken++ }
            }
        }
    }
}
"links checked: $checked in $($files.Count) files; broken: $broken"
exit $broken
