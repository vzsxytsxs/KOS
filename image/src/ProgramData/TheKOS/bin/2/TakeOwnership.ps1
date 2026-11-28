# Take Ownership: the Explorer context-menu verb of files, folders and drives (TheKOS_reg.reg, verbs named runas, so it starts elevated).
# The path is the ONE argument of -File: PowerShell never parses it as code, and cmd.exe is not involved (it would expand %NAME% in a
# folder name). Only a rooted path without a quote is accepted. -Plan prints the commands (program and arguments separated by tabs, UTF-8)
# and runs nothing: the toolbox tests use it (and dot-source the file for its functions: with no path it ends at the check below).
param([Parameter(Position = 0)][string]$Path = '', [switch]$Plan)
$ErrorActionPreference = 'Stop'
$sys = [Environment]::SystemDirectory

# takeown /d wants the "Yes" letter of the Windows language; choice prints it in its prompt ("[S,N]?") when it has no input. Y if that can't be read.
function Get-LetterFromPrompt([string]$text) {
    if ($text -match '^\s*\[(\w),') { return $Matches[1] }
    return 'Y'
}

function Get-YesLetter {
    try {
        $psi = New-Object Diagnostics.ProcessStartInfo (Join-Path $sys 'choice.exe')
        $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
        $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true
        $psi.StandardOutputEncoding = [Text.Encoding]::GetEncoding([Globalization.CultureInfo]::CurrentCulture.TextInfo.OEMCodePage)
        $p = [Diagnostics.Process]::Start($psi)
        $p.StandardInput.Close()
        $text = $p.StandardOutput.ReadToEnd()
        $null = $p.WaitForExit(10000)
        return Get-LetterFromPrompt $text
    }
    catch { return 'Y' }
}

# The two commands, each as its program and the list of its arguments (the path is one element of the list, never glued into a string).
function Get-Steps([string]$p, [string]$yes) {
    $isDir = $false
    try { $isDir = Test-Path -LiteralPath $p -PathType Container } catch { $isDir = $false } # an unreachable share is no folder: takeown then reports it
    # An argument with a space is put in quotes by PowerShell; a backslash right before the closing quote would escape it.
    $arg = if ($p.EndsWith('\') -and $p -match '\s') { $p + '\' } else { $p }
    $take = @('/f', $arg, '/a')
    $grant = @($arg, '/grant', '*S-1-5-32-544:F', '/t', '/c', '/l')
    if ($isDir) { $take += @('/r', '/d', $yes); $grant += '/q' }
    return @(
        @{ Exe = (Join-Path $sys 'takeown.exe'); Args = $take },
        @{ Exe = (Join-Path $sys 'icacls.exe'); Args = $grant })
}

function Invoke-Native([string]$exe, [string[]]$arguments) {
    $null | & $exe @arguments | Out-Host # the output only goes to the (hidden) console; the function returns just the exit code
    return $LASTEXITCODE
}

if ($Path.Length -eq 0 -or $Path.Contains('"') -or -not [IO.Path]::IsPathRooted($Path)) { exit 2 }
$steps = Get-Steps $Path (Get-YesLetter)
if ($Plan) {
    [Console]::OutputEncoding = [Text.Encoding]::UTF8
    foreach ($s in $steps) { Write-Output ((@($s.Exe) + $s.Args) -join "`t") }
    exit 0
}
# Like "takeown && icacls": the grant only when the ownership was taken.
foreach ($s in $steps) {
    $code = Invoke-Native $s.Exe $s.Args
    if ($code -ne 0) { exit $code }
}
exit 0
