# Checks, before a build, that it can run: administrator, DISM, oscdimg, the base ISO folder, free space, the 2023 boot files in
# boot.wim, the Windows build of install.wim and the published KOS apps. Only reads: nothing is mounted, written or changed (except the result file).
# The result goes to -ResultFile as JSON: { checks: [ { id, status: ok|warn|fail|skip, detail } ], build, edition }.
# Whether the Windows build is a validated one is decided by the caller (KOS Builder reads data\validated-windows-builds.json).
# build.ps1 runs it before a T or R build and stops when a check fails; KOS Builder runs it and shows the list.
param(
    [string]$IsoDir = 'C:\base',
    [string]$MountDir = (Join-Path $env:TEMP 'MOUNT_DIR'),
    [string]$OutIso = 'C:\Final.iso',
    [string]$Oscdimg = (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\amd64\Oscdimg\oscdimg.exe'),
    [Parameter(Mandatory)][string]$ResultFile,
    # Free space a mounted install.wim needs (the mount, its scratch and the steps' temporary files).
    [double]$MountSpaceGB = 25
)

$ErrorActionPreference = 'Stop'
$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Id, [string]$Status, [string]$Detail) { $checks.Add([ordered]@{ id = $Id; status = $Status; detail = $Detail }) }
$build = $null
$edition = $null
$languages = @()

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
Add-Check 'admin' $(if ($admin) { 'ok' } else { 'fail' }) $(if ($admin) { 'Running as administrator.' } else { 'DISM needs administrator.' })

$dism = Join-Path $env:SystemRoot 'System32\dism.exe'
Add-Check 'dism' $(if (Test-Path -LiteralPath $dism -PathType Leaf) { 'ok' } else { 'fail' }) $dism
Add-Check 'oscdimg' $(if (Test-Path -LiteralPath $Oscdimg -PathType Leaf) { 'ok' } else { 'fail' }) $(if (Test-Path -LiteralPath $Oscdimg -PathType Leaf) { $Oscdimg } else { "Not found (Windows ADK, Deployment Tools): $Oscdimg" })

$wim = Join-Path $IsoDir 'sources\install.wim'
$esd = Join-Path $IsoDir 'sources\install.esd'
$bootWim = Join-Path $IsoDir 'sources\boot.wim'
$hasWim = Test-Path -LiteralPath $wim -PathType Leaf
$hasEsd = Test-Path -LiteralPath $esd -PathType Leaf
# The build mounts install.wim: DISM cannot mount install.esd for editing, and with both the export at the end refuses to run.
$install = if ($hasWim -and -not $hasEsd) { $wim } else { $null }
$missing = @(foreach ($f in 'sources\boot.wim', 'boot\etfsboot.com', 'efi\microsoft\boot\efisys.bin') { if (-not (Test-Path -LiteralPath (Join-Path $IsoDir $f) -PathType Leaf)) { $f } })
if (-not $hasWim -and -not $hasEsd) { $missing = @('sources\install.wim') + $missing }
if (-not (Test-Path -LiteralPath $IsoDir -PathType Container)) { Add-Check 'base' 'fail' "The base ISO folder does not exist: $IsoDir" }
elseif ($missing) { Add-Check 'base' 'fail' "Missing in ${IsoDir}: $($missing -join ', ')" }
elseif ($hasWim -and $hasEsd) { Add-Check 'base' 'fail' 'Both sources\install.wim and sources\install.esd exist: delete the one left over from an earlier build.' }
elseif ($hasEsd) { Add-Check 'base' 'fail' 'Only sources\install.esd exists, and DISM cannot mount it for editing: export it to install.wim first (build.cmd, option 7).' }
else { Add-Check 'base' 'ok' $IsoDir }

# Free space per drive: the mount, the ISO written next to the base folder's size, and a second copy of install.wim while it is exported.
function Get-Drive([string]$Path) { [IO.Path]::GetPathRoot([IO.Path]::GetFullPath($Path)) }
$need = @{}
function Add-Need([string]$Path, [double]$Bytes, [string]$What) {
    $d = Get-Drive $Path
    if (-not $need.ContainsKey($d)) { $need[$d] = @{ Bytes = 0.0; What = @() } }
    $need[$d].Bytes += $Bytes
    $need[$d].What += $What
}
$isoBytes = if (Test-Path -LiteralPath $IsoDir -PathType Container) { [double](Get-ChildItem -LiteralPath $IsoDir -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum } else { 0.0 }
Add-Need $MountDir ($MountSpaceGB * 1GB) 'mount'
Add-Need $OutIso ($isoBytes + 1GB) 'ISO'
if ($install) { Add-Need $IsoDir ([double](Get-Item -LiteralPath $install).Length) 'install image export' }
foreach ($d in $need.Keys | Sort-Object) {
    $free = try { [double]([IO.DriveInfo]::new($d).AvailableFreeSpace) } catch { -1.0 }
    $text = '{0} {1:N1} GB free, {2:N1} GB needed ({3})' -f $d, ($free / 1GB), ($need[$d].Bytes / 1GB), ($need[$d].What -join ', ')
    if ($free -lt 0) { Add-Check "space $d" 'fail' "$d cannot be read." }
    else { Add-Check "space $d" $(if ($free -ge $need[$d].Bytes) { 'ok' } else { 'fail' }) $text }
}

# Reading inside the images needs administrator (the DISM module); without it these two are skipped, the admin check already fails.
$bootStep = Join-Path $PSScriptRoot 'steps\boot\40-boot-2023.ps1'
if (-not (Test-Path -LiteralPath $bootStep)) { Add-Check 'boot-2023' 'skip' 'The 2023 boot step is turned off (40-boot-2023 is not .ps1).' }
elseif (-not $admin) { Add-Check 'boot-2023' 'skip' 'Needs administrator.' }
elseif (-not (Test-Path -LiteralPath $bootWim -PathType Leaf)) { Add-Check 'boot-2023' 'skip' 'No boot.wim.' }
else {
    try {
        $index = @(Get-WindowsImage -ImagePath $bootWim)[-1].ImageIndex
        $names = @(Get-WindowsImageContent -ImagePath $bootWim -Index $index)
        $absent = @(foreach ($dir in 'EFI_EX', 'FONTS_EX', 'DVD_EX') { if (-not ($names -like "*Windows\Boot\$dir\*")) { $dir } })
        if ($absent) { Add-Check 'boot-2023' 'fail' "boot.wim has no Windows\Boot\$($absent -join ', '): the base ISO needs the April 2024 updates or newer." }
        else { Add-Check 'boot-2023' 'ok' 'boot.wim has EFI_EX, FONTS_EX and DVD_EX.' }
    } catch { Add-Check 'boot-2023' 'fail' "boot.wim could not be read: $($_.Exception.Message)" }
}

# Something else mounted where the build mounts install.wim stops the build; this install.wim mounted there is a build that stopped.
if (-not $admin) { Add-Check 'mount' 'skip' 'Needs administrator.' }
else {
    try {
        $full = [IO.Path]::GetFullPath($MountDir).TrimEnd('\')
        $m = @(Get-WindowsImage -Mounted | Where-Object { $_.Path.TrimEnd('\') -eq $full }) | Select-Object -First 1
        if (-not $m) { Add-Check 'mount' 'ok' "Nothing is mounted at $full." }
        elseif ($install -and $m.ImagePath -eq $install) { Add-Check 'mount' 'warn' "This install.wim is already mounted at $full ($($m.MountStatus)): a build that stopped." }
        else { Add-Check 'mount' 'fail' "Another image is mounted at ${full}: $($m.ImagePath). Unmount it first (build.cmd, option 4 or 5)." }
    } catch { Add-Check 'mount' 'fail' "The mounted images could not be read: $($_.Exception.Message)" }
}

if (-not $install) { Add-Check 'image' 'skip' 'No install.wim the build can use.' }
elseif (-not $admin) { Add-Check 'image' 'skip' 'Needs administrator.' }
else {
    try {
        $pro = @(Get-WindowsImage -ImagePath $install | ForEach-Object { Get-WindowsImage -ImagePath $install -Index $_.ImageIndex } | Where-Object EditionId -eq 'Professional') | Select-Object -First 1
        if (-not $pro) { Add-Check 'image' 'fail' "$(Split-Path $install -Leaf) has no Pro (Professional) edition." }
        else {
            $v = [version]$pro.Version
            $build = '{0}.{1}' -f $v.Build, $pro.SPBuild
            $edition = $pro.EditionId
            $languages = @($pro.Languages)
            Add-Check 'image' 'ok' "$($pro.ImageName), build $build, $($pro.Languages -join ', ')"
        }
    } catch { Add-Check 'image' 'fail' "$(Split-Path $install -Leaf) could not be read: $($_.Exception.Message)" }
}

# The KOS apps the image carries (kos-apps.ps1), published in this checkout.
. (Join-Path $PSScriptRoot 'kos-apps.ps1')
$missingApps = Get-MissingKosApps
if ($missingApps) { Add-Check 'apps' 'fail' "Not published (the /publish skill): $($missingApps -join ', ')." }
elseif ($testBuild = Get-KosTestBuildProblem) { Add-Check 'apps' 'fail' $testBuild }
else { Add-Check 'apps' 'ok' "Published in $KosAppsRoot." }

$result = [ordered]@{ checks = $checks; build = $build; edition = $edition; languages = @($languages) }
[IO.File]::WriteAllText($ResultFile, ($result | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding $false))
exit 0
