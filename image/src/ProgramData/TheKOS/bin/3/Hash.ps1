# Hash: the Explorer context-menu verbs of files (TheKOS_reg.reg, HKCR\*\shell\hash). The path is the ONE first argument of -File and the
# algorithm the second, from a fixed list: PowerShell never parses the file name as code (a name like a';calc;'.txt once broke out of the
# quoted literal of the old -Command line). Prints Get-FileHash | Format-List, one block per algorithm; All prints the seven in menu order.
param(
    [Parameter(Position = 0)][string]$Path = '',
    [Parameter(Position = 1)][ValidateSet('SHA1', 'SHA256', 'SHA384', 'SHA512', 'MACTripleDES', 'MD5', 'RIPEMD160', 'All')][string]$Algorithm = 'SHA256'
)
$env:PSModulePath = "$PSHOME\Modules" # an Explorer verb (no KOS environment): modules only from Windows' folders, never the user's
$ErrorActionPreference = 'Stop'
$list = if ($Algorithm -eq 'All') { 'SHA1', 'SHA256', 'SHA384', 'SHA512', 'MACTripleDES', 'MD5', 'RIPEMD160' } else { @($Algorithm) }
foreach ($a in $list) { Get-FileHash -LiteralPath $Path -Algorithm $a | Format-List }
