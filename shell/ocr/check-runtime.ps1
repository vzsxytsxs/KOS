# The Visual C++ runtime copied beside KosOcr.exe comes from the Build Tools, not from a pinned download: each file must carry a valid Microsoft
# signature. Exit code = number of files that don't. Usage: check-runtime.ps1 <folder>
param([Parameter(Mandatory)][string]$Folder)
# Started from PowerShell 7 (CI), its module path hides Windows PowerShell's own Get-AuthenticodeSignature.
$env:PSModulePath = "$PSHOME\Modules"
$bad = 0
foreach ($name in 'msvcp140.dll', 'msvcp140_1.dll', 'vcruntime140.dll', 'vcruntime140_1.dll') {
    $s = Get-AuthenticodeSignature -LiteralPath (Join-Path $Folder $name)
    if ($s.Status -ne 'Valid' -or $s.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation(,|$)') { Write-Output "NOT SIGNED BY MICROSOFT ${name}: $($s.Status)"; $bad++ }
}
exit $bad
