# Makes a base ISO folder from a Media Creation Tool ESD, with DISM only. The ESD is opened so nobody can write it, its SHA-256 is checked
# against -Sha256 (the catalog's) through that handle, and the handle stays open until DISM is done:
# index 1 (the setup media) applied to -Destination, index 2 (Windows PE) and index 3 (Windows Setup, bootable) exported into
# sources\boot.wim, and the Pro image (found by its EditionId, never by a fixed index) exported into sources\install.wim.
# -Destination must be new or empty, with no link in its path; it is made admin-only before anything is written. Writes -ResultFile (JSON): { destination, build, error }. Needs administrator.
param(
    [Parameter(Mandatory)][string]$Esd,
    [Parameter(Mandatory)][string]$Sha256,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$ResultFile
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'build-lib.ps1')
$result = [ordered]@{ destination = $null; build = $null; error = $null }
$lock = $null
$dism = Join-Path $env:SystemRoot 'System32\dism.exe'
function Dism { $code = Invoke-Native $dism $args; if ($code -notin 0, 3010) { throw "DISM exited with code $code." } }

try {
    $Esd = [IO.Path]::GetFullPath($Esd)
    $Destination = [IO.Path]::GetFullPath($Destination)
    if (-not (Test-Path -LiteralPath $Esd -PathType Leaf)) { throw "The ESD does not exist: $Esd" }
    if ((Test-Path -LiteralPath $Destination) -and @(Get-ChildItem -LiteralPath $Destination -Force).Count) {
        throw "The destination is not empty: $Destination. Choose a new folder (a base that was already built is changed in place)."
    }
    Assert-NoLinkInPath $Destination
    if ($Sha256 -notmatch '^[0-9a-f]{64}$') { throw 'The expected SHA-256 is not 64 hex digits.' }
    # Read-only and shared for reading only: nobody can change the ESD between this check and DISM's last read of it.
    $lock = [IO.File]::Open($Esd, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    $hash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($lock)).Replace('-', '').ToLowerInvariant()
    if ($hash -ne $Sha256) { throw "The ESD's SHA-256 is not the catalog's: refused." }
    $images = @(Get-WindowsImage -ImagePath $Esd)
    if ($images.Count -lt 4) { throw "This ESD has $($images.Count) images: not a Media Creation Tool ESD (setup media, Windows PE, Windows Setup, editions)." }
    $pro = @($images | Where-Object ImageIndex -ge 4 | ForEach-Object { Get-WindowsImage -ImagePath $Esd -Index $_.ImageIndex } | Where-Object EditionId -eq 'Professional') | Select-Object -First 1
    if (-not $pro) { throw 'This ESD has no Pro (Professional) edition.' }

    New-ProtectedFolder $Destination
    Dism /Apply-Image "/ImageFile:$Esd" /Index:1 "/ApplyDir:$Destination"
    $sources = Join-Path $Destination 'sources'
    New-Item -ItemType Directory -Force -Path $sources | Out-Null
    $boot = Join-Path $sources 'boot.wim'
    Dism /Export-Image "/SourceImageFile:$Esd" /SourceIndex:2 "/DestinationImageFile:$boot" /Compress:max /CheckIntegrity
    Dism /Export-Image "/SourceImageFile:$Esd" /SourceIndex:3 "/DestinationImageFile:$boot" /Bootable /CheckIntegrity
    Dism /Export-Image "/SourceImageFile:$Esd" "/SourceIndex:$($pro.ImageIndex)" "/DestinationImageFile:$(Join-Path $sources 'install.wim')" /Compress:max /CheckIntegrity
    foreach ($f in 'boot\etfsboot.com', 'efi\microsoft\boot\efisys.bin') {
        if (-not (Test-Path -LiteralPath (Join-Path $Destination $f))) { throw "The setup media has no $f." }
    }
    $v = [version]$pro.Version
    $result.build = '{0}.{1}' -f $v.Build, $pro.SPBuild
    $result.destination = $Destination
} catch { $result.error = $_.Exception.Message }
finally { if ($lock) { $lock.Dispose() } }
[IO.File]::WriteAllText($ResultFile, ($result | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
exit $(if ($result.error) { 1 } else { 0 })
