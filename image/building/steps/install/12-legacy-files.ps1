# Removes from the mounted image the files the repository stopped shipping. robocopy /E (10-copy-src) never deletes, so a base that an older build already filled keeps them.
# The list is tests\legacy-files.txt (relative to ProgramData\TheKOS): the same one tests\verify-iso.ps1 checks on a built image. Remove-ImageFiles comes from build.ps1.
param([string]$Mount, [string]$Iso)
$list = Join-Path $PSScriptRoot '..\..\..\tests\legacy-files.txt'
$legacy = @(Get-Content -LiteralPath $list -Encoding UTF8 | Where-Object { $_.Trim() -and -not $_.StartsWith('#') })
if (-not $legacy) { throw "$list is empty or missing." }
foreach ($rel in $legacy) {
    $file = Join-Path $Mount ('ProgramData\TheKOS\' + $rel)
    if (Test-Path -LiteralPath $file) {
        Write-Host "Removing the legacy file $rel"
        Remove-ImageFiles (Split-Path $file) @(Split-Path $file -Leaf)
    }
}
