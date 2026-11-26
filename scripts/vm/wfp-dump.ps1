# Host-side WFP diagnostics for the VM channel work (for example, whether the vmallow permit is in place). `netsh wfp show ...` writes
# its file into the CURRENT folder when given a bare name, which in a repository leaves filters.xml and wfpstate.xml behind: this script
# is the only way these dumps are made. They go to <KOSVM_STATE>\dumps (default ~\Documents\KOS-private\vm\dumps), and it refuses a state
# folder inside the repository, like server.py does, and a state or dumps folder that is a link (a junction could aim an elevated
# netsh at another folder). Needs an elevated shell, except with -PathOnly (prints the folder and exits).
# shortcut: the "inside the repository" test compares full paths as text, so an 8.3 short name or a subst drive is not seen; dev tool, upgrade if it is ever run unattended.
param(
    [ValidateSet('filters', 'state')] [string[]]$What = @('filters', 'state'),
    [switch]$PathOnly
)
$ErrorActionPreference = 'Stop'

function Refuse($message, $code) { [Console]::Error.WriteLine($message); exit $code }

$repo = [IO.Path]::GetFullPath((Split-Path (Split-Path $PSScriptRoot))).TrimEnd('\') + '\'
$state = if ($env:KOSVM_STATE) { $env:KOSVM_STATE } else { Join-Path $HOME 'Documents\KOS-private\vm' }
$dir = [IO.Path]::GetFullPath((Join-Path $state 'dumps')).TrimEnd('\')
if (($dir + '\').StartsWith($repo, [StringComparison]::OrdinalIgnoreCase)) {
    Refuse "The dumps folder $dir is inside the repository ($repo): set KOSVM_STATE to a folder outside it." 2
}
foreach ($existing in @($state, $dir)) {
    if ((Test-Path -LiteralPath $existing) -and ((Get-Item -LiteralPath $existing -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Refuse "$existing is a link: the dumps are not written through links." 3
    }
}
if ($PathOnly) { $dir; exit 0 }
New-Item -ItemType Directory -Force $dir | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
foreach ($w in $What) {
    $file = Join-Path $dir "wfp-$w-$stamp.xml"
    & netsh.exe wfp show $w file="$file" | Out-Null
    if ($LASTEXITCODE -ne 0) { Refuse "netsh wfp show $w failed ($LASTEXITCODE): is this shell elevated?" 1 }
    $file
}
