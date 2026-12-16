# Take Ownership: the Explorer context-menu verb of files, folders and drives (TheKOS_reg.reg). The folder and drive verbs are named runas, so they start
# elevated; the file verb is not (a file type's own runas would hide it), so this script asks for administrator rights itself.
# The path is the ONE argument of -File: PowerShell never parses it as code, and cmd.exe is not involved (it would expand %NAME% in a
# folder name). Only a rooted path without a quote is accepted. -Plan prints the commands (program and arguments separated by tabs, UTF-8)
# and runs nothing: the toolbox tests use it (and dot-source the file for its functions: with no path it ends at the check below).
param([Parameter(Position = 0)][string]$Path = '', [switch]$Plan, [switch]$Elevated)
$env:PSModulePath = "$PSHOME\Modules" # elevated through RunAs, a verb or a task (no KOS environment): modules only from Windows' folders, never the user's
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

# The command line that starts this script again as administrator: the path has no quote (checked below), and a backslash at its end is doubled so it can't escape the closing quote.
function Get-ElevationArguments([string]$self, [string]$p) {
    $q = if ($p.EndsWith('\')) { $p + '\' } else { $p }
    return '-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + $self + '" "' + $q + '" -Elevated'
}

function Invoke-Native([string]$exe, [string[]]$arguments) {
    $null | & $exe @arguments | Out-Host # the output only goes to the (hidden) console; the function returns just the exit code
    return $LASTEXITCODE
}

if ($Path.Length -eq 0 -or $Path.Contains('"') -or -not [IO.Path]::IsPathRooted($Path)) { exit 2 }
if (-not $Plan -and -not $Elevated -and -not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    # -Elevated stops a loop if the new process still isn't an administrator; the user closing the UAC prompt ends here with 1
    try { Start-Process -FilePath (Join-Path $sys 'WindowsPowerShell\v1.0\powershell.exe') -ArgumentList (Get-ElevationArguments $PSCommandPath $Path) -Verb RunAs -WindowStyle Hidden; exit 0 }
    catch { exit 1 }
}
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
