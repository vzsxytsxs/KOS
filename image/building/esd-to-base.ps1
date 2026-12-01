# Makes a base ISO folder from a Media Creation Tool ESD (already checked against its catalog SHA-256 by the caller), with DISM only:
# index 1 (the setup media) applied to -Destination, index 2 (Windows PE) and index 3 (Windows Setup, bootable) exported into
# sources\boot.wim, and the Pro image (found by its EditionId, never by a fixed index) exported into sources\install.wim.
# -Destination must be new or empty. Writes -ResultFile (JSON): { destination, build, error }. Needs administrator.
param(
    [Parameter(Mandatory)][string]$Esd,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$ResultFile
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'build-lib.ps1')
$result = [ordered]@{ destination = $null; build = $null; error = $null }
$dism = Join-Path $env:SystemRoot 'System32\dism.exe'
function Dism { $code = Invoke-Native $dism $args; if ($code -notin 0, 3010) { throw "DISM exited with code $code." } }

try {
    $Esd = [IO.Path]::GetFullPath($Esd)
    $Destination = [IO.Path]::GetFullPath($Destination)
    if (-not (Test-Path -LiteralPath $Esd -PathType Leaf)) { throw "The ESD does not exist: $Esd" }
    if ((Test-Path -LiteralPath $Destination) -and @(Get-ChildItem -LiteralPath $Destination -Force).Count) {
        throw "The destination is not empty: $Destination. Choose a new folder (a base that was already built is changed in place)."
    }
    if ((Test-Path -LiteralPath $Destination) -and ((Get-Item -LiteralPath $Destination -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "The destination is a link: $Destination"
    }
    $images = @(Get-WindowsImage -ImagePath $Esd)
    if ($images.Count -lt 4) { throw "This ESD has $($images.Count) images: not a Media Creation Tool ESD (setup media, Windows PE, Windows Setup, editions)." }
    $pro = @($images | Where-Object ImageIndex -ge 4 | ForEach-Object { Get-WindowsImage -ImagePath $Esd -Index $_.ImageIndex } | Where-Object EditionId -eq 'Professional') | Select-Object -First 1
    if (-not $pro) { throw 'This ESD has no Pro (Professional) edition.' }

    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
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
[IO.File]::WriteAllText($ResultFile, ($result | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
exit $(if ($result.error) { 1 } else { 0 })
