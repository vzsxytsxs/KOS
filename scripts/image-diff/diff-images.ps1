# Item 6: dumps what NTLite changed. For two built bases (A = NTLite base + KOS build, R = raw Microsoft base + KOS build): provisioned apps,
# capabilities, optional features, packages, files (outside WinSxS), and reg exports of the offline hives; boot.wim's Setup index too.
# Read-only mounts, hive copies. Output in D:\kosbuild\p4\diff\<A|R>\.
$ErrorActionPreference = 'Stop'
$out = 'D:\kosbuild\p4\diff'
New-Item -ItemType Directory $out -Force | Out-Null
$log = Join-Path $out 'run.txt'
"start $(Get-Date -Format s)" | Set-Content $log
function Dump-Hive([string]$File, [string]$To) {
    $tmp = Join-Path $out ('h-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory $tmp | Out-Null
    $dir = Split-Path $File; $leaf = Split-Path -Leaf $File
    Get-ChildItem -LiteralPath $dir -Force -File | Where-Object { $_.Name -eq $leaf -or $_.Name -like "$leaf.LOG*" } | Copy-Item -Destination $tmp
    & reg.exe load HKLM\KOS_DIFF (Join-Path $tmp $leaf) | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "reg load $File failed" }
    & reg.exe export HKLM\KOS_DIFF $To /y | Out-Null
    [GC]::Collect(); Start-Sleep 1
    & reg.exe unload HKLM\KOS_DIFF | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "reg unload failed after $File" }
    Remove-Item -LiteralPath $tmp -Recurse -Force
}
foreach ($side in @(@{ N = 'A'; Base = 'D:\kosbuild\p4\isoA\base' }, @{ N = 'R'; Base = 'D:\kosbuild\p4\raw\base' })) {
    $d = Join-Path $out $side.N
    New-Item -ItemType Directory $d -Force | Out-Null
    $m = Join-Path $out "m$($side.N)"
    New-Item -ItemType Directory $m -Force | Out-Null
    Mount-WindowsImage -ImagePath "$($side.Base)\sources\install.wim" -Index 1 -Path $m -ReadOnly | Out-Null
    try {
        Get-WindowsImage -ImagePath "$($side.Base)\sources\install.wim" -Index 1 | Format-List * | Out-File "$d\image.txt"
        Get-AppxProvisionedPackage -Path $m | ForEach-Object { "$($_.DisplayName)|$($_.PackageName)" } | Sort-Object | Set-Content "$d\appx.txt"
        Get-WindowsCapability -Path $m | ForEach-Object { "$($_.Name)|$($_.State)" } | Sort-Object | Set-Content "$d\capabilities.txt"
        Get-WindowsOptionalFeature -Path $m | ForEach-Object { "$($_.FeatureName)|$($_.State)" } | Sort-Object | Set-Content "$d\features.txt"
        Get-WindowsPackage -Path $m | ForEach-Object { "$($_.PackageName)|$($_.PackageState)" } | Sort-Object | Set-Content "$d\packages.txt"
        $len = $m.Length + 1
        Get-ChildItem -LiteralPath $m -Recurse -Force -File -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notlike "$m\Windows\WinSxS\*" } |
            ForEach-Object { $_.FullName.Substring($len) } | Sort-Object | Set-Content "$d\files.txt"
        Get-ChildItem -LiteralPath "$m\Windows\SystemApps" -Directory | ForEach-Object Name | Sort-Object | Set-Content "$d\systemapps.txt"
        foreach ($h in 'SOFTWARE', 'SYSTEM', 'DEFAULT') { Dump-Hive "$m\Windows\System32\config\$h" "$d\$h.reg" }
        Dump-Hive "$m\Users\Default\NTUSER.DAT" "$d\NTUSER.reg"
        Get-ChildItem "$m\Windows\Panther", "$m\Windows\Setup\Scripts" -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object FullName | Set-Content "$d\panther.txt"
    } finally { Dismount-WindowsImage -Path $m -Discard | Out-Null }
    $bi = @(Get-WindowsImage -ImagePath "$($side.Base)\sources\boot.wim")
    $bi | ForEach-Object { "$($_.ImageIndex)|$($_.ImageName)" } | Set-Content "$d\boot-indexes.txt"
    $bm = Join-Path $out "b$($side.N)"
    New-Item -ItemType Directory $bm -Force | Out-Null
    Mount-WindowsImage -ImagePath "$($side.Base)\sources\boot.wim" -Index $bi[-1].ImageIndex -Path $bm -ReadOnly | Out-Null
    try { Dump-Hive "$bm\Windows\System32\config\SYSTEM" "$d\BOOT-SYSTEM.reg"; Dump-Hive "$bm\Windows\System32\config\SOFTWARE" "$d\BOOT-SOFTWARE.reg" }
    finally { Dismount-WindowsImage -Path $bm -Discard | Out-Null }
    Get-ChildItem -LiteralPath $side.Base -File | ForEach-Object Name | Set-Content "$d\iso-root.txt"
    "$($side.N) done $(Get-Date -Format s)" | Add-Content $log
}
"end $(Get-Date -Format s)" | Add-Content $log
