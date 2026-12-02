# Compares D:\kosbuild\p4\diff\A (NTLite base) and \R (raw base): lists, files, and registry values; then matches each tweak of the
# applied preset to the registry values that differ. Output in D:\kosbuild\p4\diff\report\.
$ErrorActionPreference = 'Stop'
$d = 'D:\kosbuild\p4\diff'; $rep = Join-Path $d 'report'
New-Item -ItemType Directory $rep -Force | Out-Null
function SetDiff($name) {
    $a = @(Get-Content "$d\A\$name"); $r = @(Get-Content "$d\R\$name")
    $ha = [Collections.Generic.HashSet[string]]::new([string[]]$a, [StringComparer]::OrdinalIgnoreCase)
    $hr = [Collections.Generic.HashSet[string]]::new([string[]]$r, [StringComparer]::OrdinalIgnoreCase)
    ($r | Where-Object { -not $ha.Contains($_) }) | Set-Content "$rep\$name.only-raw.txt"
    ($a | Where-Object { -not $hr.Contains($_) }) | Set-Content "$rep\$name.only-ntlite.txt"
    "{0}: A {1}, R {2}, only raw {3}, only NTLite {4}" -f $name, $a.Count, $r.Count, @($r | Where-Object { -not $ha.Contains($_) }).Count, @($a | Where-Object { -not $hr.Contains($_) }).Count
}
$sum = foreach ($n in 'appx.txt', 'capabilities.txt', 'features.txt', 'packages.txt', 'files.txt', 'systemapps.txt', 'boot-indexes.txt', 'iso-root.txt', 'panther.txt') { SetDiff $n }

# registry: "key|name=data" lines
function Read-Reg([string]$File) {
    $map = @{}
    $key = $null; $pending = $null
    foreach ($line in [IO.File]::ReadLines($File, [Text.Encoding]::Unicode)) {
        if ($pending) { $pending += $line.TrimStart(); if ($pending.EndsWith('\')) { $pending = $pending.TrimEnd('\'); continue }; $line = $pending; $pending = $null }
        elseif ($line.EndsWith('\') -and $line -notmatch '^\[') { $pending = $line.TrimEnd('\'); continue }
        if ($line -match '^\[(.*)\]$') { $key = $Matches[1] -replace '^HKEY_LOCAL_MACHINE\\KOS_DIFF\\?', ''; $map["$key|"] = '(key)'; continue }
        if ($key -ne $null -and $line -match '^(@|"(?:[^"\\]|\\.)*")=(.*)$') { $map["$key|$($Matches[1])"] = $Matches[2] }
    }
    $map
}
foreach ($h in 'SOFTWARE', 'SYSTEM', 'DEFAULT', 'NTUSER', 'BOOT-SYSTEM', 'BOOT-SOFTWARE') {
    $a = Read-Reg "$d\A\$h.reg"; $r = Read-Reg "$d\R\$h.reg"
    $onlyA = foreach ($k in $a.Keys) { if (-not $r.ContainsKey($k)) { "+ $k = $($a[$k])" } elseif ($r[$k] -ne $a[$k]) { "~ $k = $($a[$k])   (raw: $($r[$k]))" } }
    $onlyR = foreach ($k in $r.Keys) { if (-not $a.ContainsKey($k)) { "- $k = $($r[$k])" } }
    ($onlyA + $onlyR) | Sort-Object { $_.Substring(2) } | Set-Content "$rep\reg-$h.txt"
    $sum += "reg $h : A $($a.Count), R $($r.Count), added/changed by NTLite $(@($onlyA).Count), removed $(@($onlyR).Count)"
}
$sum | Set-Content "$rep\summary.txt"

# preset tweaks -> matching registry lines (value name match, key ends with the tweak's key part)
[xml]$x = Get-Content -Raw 'D:\kosbuild\p3\base\Auto-saved dca7a99d.xml'
$ns = @{ n = 'urn:schemas-nliteos-com:pn.v1' }
$tw = Select-Xml -Xml $x -XPath '/n:Preset/n:Tweaks//n:Tweak' -Namespace $ns | ForEach-Object { $_.Node }
$all = foreach ($h in 'SOFTWARE', 'SYSTEM', 'DEFAULT', 'NTUSER', 'BOOT-SYSTEM', 'BOOT-SOFTWARE') { Get-Content "$rep\reg-$h.txt" | ForEach-Object { "$h $_" } }
$lines = foreach ($t in $tw) {
    $name = $t.GetAttribute('name'); $parts = $name -split '\\'; $v = $parts[-1]; $k = ($parts[0..($parts.Count - 2)] -join '\')
    $vq = if ($v) { '"' + $v + '"' } else { '@' }
    $hits = @($all | Where-Object { $_ -like "*\$k|$vq =*" -or ($k -eq '' -and $_ -like "*|$vq =*") })
    "{0} | {1} = {2}  ->  {3}" -f $t.ParentNode.GetAttribute('name'), $name, $t.InnerText, $(if ($hits) { $hits -join '  ||  ' } else { 'NO DIFF' })
}
$lines | Set-Content "$rep\tweaks-map.txt"
"tweaks: $(@($tw).Count), mapped: $(@($lines | Where-Object { $_ -notlike '*NO DIFF' }).Count)" | Add-Content "$rep\summary.txt"
