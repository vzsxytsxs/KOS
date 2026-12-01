# Functions build.ps1 loads (dot-sourced) and the tests load on their own: native commands that can't end the build through their
# stderr, the stage markers KOS Builder reads, and the state file a stopped build is resumed from.

# Runs a native command and shows its output (stderr included) as text; returns its exit code. Windows PowerShell 5.1 turns each stderr
# line into an error when the build's output is redirected inside PowerShell (*>, 2>&1), and with ErrorActionPreference Stop the first
# one ended the build: oscdimg writes its progress to stderr. Here stderr is only text, and the caller decides on the exit code.
function Invoke-Native([string]$Exe, [string[]]$Arguments, [switch]$Quiet) {
    $ErrorActionPreference = 'Continue'
    & $Exe @Arguments 2>&1 | ForEach-Object { if (-not $Quiet) { Write-Host "$_" } }
    return $LASTEXITCODE
}

# Throws when the path or any folder above it is a link (junction, symbolic link, mount point): an elevated write would follow it.
function Assert-NoLinkInPath([string]$Path) {
    $p = [IO.Path]::GetFullPath($Path)
    while ($p) {
        if ((Test-Path -LiteralPath $p) -and ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "$p is a link: refused." }
        $parent = [IO.Path]::GetDirectoryName($p)
        if ($parent -eq $p) { break }
        $p = $parent
    }
}

# A new folder only administrators can write (owner Administrators, no inherited rights; SYSTEM and Administrators full, Users read):
# made before anything elevated writes into it, so a standard user's program can't plant a link inside while DISM or a copy runs.
function New-ProtectedFolder([string]$Path) {
    Assert-NoLinkInPath $Path
    New-Item -ItemType Directory -Force -Path $Path | Out-Null
    $code = Invoke-Native (Join-Path $env:SystemRoot 'System32\icacls.exe') @($Path, '/setowner', '*S-1-5-32-544', '/Q') -Quiet
    if ($code) { throw "icacls could not set the owner of $Path (code $code)." }
    $code = Invoke-Native (Join-Path $env:SystemRoot 'System32\icacls.exe') @($Path, '/inheritance:r', '/grant:r', '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F', '*S-1-5-32-545:(OI)(CI)RX', '/Q') -Quiet
    if ($code) { throw "icacls could not protect $Path (code $code)." }
    Assert-NoLinkInPath $Path
}

# A line KOS Builder reads to split the log by stage and show progress: "##kos stage <id> start|done|skip|fail".
function Write-StageMark([string]$Id, [string]$What) { Write-Host "##kos stage $Id $What" }

# --- State of a whole build (T or R), to resume it from the stage that stopped -----------------------------------------------------
# The file lists the stages done and, after each one, a stamp of what the build works on: the DISM mount (its id changes with every
# mount), install.wim/esd, boot.wim and the ISO (size and time). Resuming needs the same paths, kind and extras and an unchanged stamp:
# an image mounted again, or one of those files changed by hand or by a stage that failed half-way, refuses to resume. What a failed
# install step changed inside the mounted image is not in the stamp: resuming runs that step again on top of it (the steps delete,
# copy and set values, so running one twice gives the same result).

# The DISM mount at $MountDir: the key DISM keeps for each mounted image (a new name for every mount), or '' when nothing is mounted there.
$script:MountIdReader = {
    param([string]$MountDir)
    $full = [IO.Path]::GetFullPath($MountDir).TrimEnd('\')
    foreach ($k in Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\WIMMount\Mounted Images' -ErrorAction SilentlyContinue) {
        $path = (Get-ItemProperty -LiteralPath $k.PSPath -ErrorAction SilentlyContinue).'Mount Path'
        if ($path -and $path.TrimEnd('\') -eq $full) { return $k.PSChildName }
    }
    ''
}

function Get-FileStamp([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return '-' }
    $f = Get-Item -LiteralPath $Path -Force
    '{0}@{1}' -f $f.Length, $f.LastWriteTimeUtc.Ticks
}

function Get-BuildStamp([string]$IsoDir, [string]$MountDir, [string]$OutIso) {
    @(
        "mount=$(& $script:MountIdReader $MountDir)",
        "wim=$(Get-FileStamp (Join-Path $IsoDir 'sources\install.wim'))",
        "esd=$(Get-FileStamp (Join-Path $IsoDir 'sources\install.esd'))",
        "boot=$(Get-FileStamp (Join-Path $IsoDir 'sources\boot.wim'))",
        "iso=$(Get-FileStamp $OutIso)"
    ) -join ';'
}

function New-BuildState([string]$Kind, [string]$IsoDir, [string]$MountDir, [string]$OutIso, [string[]]$Extras) {
    [pscustomobject]@{ version = 1; kind = $Kind; isoDir = $IsoDir; mountDir = $MountDir; outIso = $OutIso; extras = @($Extras); done = @(); stamp = '' }
}

function Read-BuildState([string]$File) {
    if (-not (Test-Path -LiteralPath $File -PathType Leaf)) { return $null }
    $s = Get-Content -Raw -LiteralPath $File | ConvertFrom-Json
    if ($s.version -ne 1) { throw "The build state $File has an unknown version ($($s.version))." }
    $s.done = @($s.done | Where-Object { $_ })
    $s.extras = @($s.extras | Where-Object { $_ })
    $s
}

function Save-BuildState($State, [string]$File) {
    $tmp = "$File.tmp"
    [IO.File]::WriteAllText($tmp, ($State | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding $false))
    Move-Item -LiteralPath $tmp -Destination $File -Force
}

# The state to resume, checked against this build; throws with the reason when it can't be resumed.
function Resolve-Resume([string]$File, [string]$Kind, [string]$IsoDir, [string]$MountDir, [string]$OutIso, [string[]]$Extras, [bool]$ExtrasGiven) {
    $s = Read-BuildState $File
    if (-not $s) { throw "There is no stopped build to resume ($File)." }
    foreach ($p in @(@('kind', $Kind), @('isoDir', $IsoDir), @('mountDir', $MountDir), @('outIso', $OutIso))) {
        if ($s.($p[0]) -ne $p[1]) { throw "The stopped build used another $($p[0]) ($($s.($p[0])), now $($p[1])): start a new build." }
    }
    if ($ExtrasGiven -and ((@($Extras) | Sort-Object) -join ',') -ne ((@($s.extras) | Sort-Object) -join ',')) {
        throw "The stopped build used other extras ($($s.extras -join ', ')): resume without -Extras or start a new build."
    }
    $now = Get-BuildStamp $IsoDir $MountDir $OutIso
    if ($s.stamp -ne $now) { throw "What the build works on changed since it stopped (was $($s.stamp), now $now): start a new build." }
    $s
}

# Runs one stage of a whole build: skipped when the state says it's done, marked and recorded otherwise.
function Invoke-Stage([string]$Id, [scriptblock]$Body) {
    if ($script:State.done -contains $Id) { Write-StageMark $Id 'skip'; return }
    Write-StageMark $Id 'start'
    try { & $Body }
    catch { Write-StageMark $Id 'fail'; throw }
    $script:State.done = @($script:State.done) + $Id
    $script:State.stamp = Get-BuildStamp $script:State.isoDir $script:State.mountDir $script:State.outIso
    Save-BuildState $script:State $script:StateFile
    Write-StageMark $Id 'done'
}
