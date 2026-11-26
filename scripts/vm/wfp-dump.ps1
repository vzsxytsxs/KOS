# Host-side WFP diagnostics for the VM channel work (for example, whether the vmallow permit is in place). `netsh wfp show ...` writes
# its file into the CURRENT folder when given a bare name, which in a repository leaves filters.xml and wfpstate.xml behind: this script
# is the only way these dumps are made. They go to <KOSVM_STATE>\dumps (default ~\Documents\KOS-private\vm\dumps), and it refuses a state
# folder inside the repository, like server.py does. Needs an elevated shell, except with -PathOnly (prints the folder and exits).
param(
    [ValidateSet('filters', 'state')] [string[]]$What = @('filters', 'state'),
    [switch]$PathOnly
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Split-Path (Split-Path $PSScriptRoot))).TrimEnd('\') + '\'
$state = if ($env:KOSVM_STATE) { $env:KOSVM_STATE } else { Join-Path $HOME 'Documents\KOS-private\vm' }
$dir = [IO.Path]::GetFullPath((Join-Path $state 'dumps')).TrimEnd('\')
if (($dir + '\').StartsWith($repo, [StringComparison]::OrdinalIgnoreCase)) {
    Write-Error "The dumps folder $dir is inside the repository ($repo): set KOSVM_STATE to a folder outside it."
    exit 2
}
if ($PathOnly) { $dir; exit 0 }
New-Item -ItemType Directory -Force $dir | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
foreach ($w in $What) {
    $file = Join-Path $dir "wfp-$w-$stamp.xml"
    & netsh.exe wfp show $w file="$file" | Out-Null
    if ($LASTEXITCODE -ne 0) { Write-Error "netsh wfp show $w failed ($LASTEXITCODE): is this shell elevated?"; exit 1 }
    $file
}
