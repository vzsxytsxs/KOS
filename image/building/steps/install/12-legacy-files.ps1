# Removes from the mounted image the files the repository stopped shipping. robocopy /E (10-copy-src) never deletes, so a base that an older build already filled keeps them.
# The list is tests\legacy-files.txt (relative to ProgramData\TheKOS): the same one tests\verify-iso.ps1 checks on a built image. Remove-ImageFiles comes from build.ps1.
param([string]$Mount, [string]$Iso)
$list = Join-Path $PSScriptRoot '..\..\..\tests\legacy-files.txt'
$legacy = @(Get-Content -LiteralPath $list -Encoding UTF8 | Where-Object { $_.Trim() -and -not $_.StartsWith('#') })
if (-not $legacy) { throw "$list is empty or missing." }
foreach ($rel in $legacy) {
    if ([IO.Path]::IsPathRooted($rel)) { throw "The legacy file entry '$rel' is outside ProgramData\TheKOS (it must be relative)." }
    $root = [IO.Path]::GetFullPath((Join-Path $Mount 'ProgramData\TheKOS')).TrimEnd('\') + '\'
    $file = [IO.Path]::GetFullPath((Join-Path $root $rel))
    # An entry with ..\ or a drive must not reach outside ProgramData\TheKOS of the image (the delete runs in backup mode on the build PC).
    if (-not $file.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { throw "The legacy file entry '$rel' is outside ProgramData\TheKOS." }
    # A junction or link in the folders above the file (ProgramData, TheKOS, bin...) would send robocopy's backup-mode delete to the build PC: refuse it.
    $mountFull = [IO.Path]::GetFullPath($Mount).TrimEnd('\')
    for ($walk = Split-Path $file; $walk.Length -gt $mountFull.Length; $walk = Split-Path $walk) {
        # Missing is fine (nothing to delete there); a folder that cannot be read is not: unreadable counts as a link.
        try { $item = Get-Item -LiteralPath $walk -Force -ErrorAction Stop }
        catch [System.Management.Automation.ItemNotFoundException] { continue }
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "The legacy file entry '$rel' is behind a link ($walk); refusing to delete through it." }
    }
    if (Test-Path -LiteralPath $file) {
        Write-Host "Removing the legacy file $rel"
        Remove-ImageFiles (Split-Path $file) @(Split-Path $file -Leaf)
    }
}
