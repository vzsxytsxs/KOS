# Makes a base ISO folder from a Windows ISO file: mounts the ISO read-only, copies everything into -Destination, which must be a
# new or empty folder (a base that builds already changed is never overwritten), and clears the read-only attribute the copy keeps.
# Writes -ResultFile (JSON): { sha256, destination, files, error }. The ISO's SHA-256 is computed here; whether it is a published one
# is for the caller to say. Nothing outside -Destination is written; the ISO is only attached while it is copied.
param(
    [Parameter(Mandatory)][string]$Iso,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$ResultFile
)

$ErrorActionPreference = 'Stop'
$result = [ordered]@{ sha256 = $null; destination = $null; files = 0; error = $null }
function Save { [IO.File]::WriteAllText($ResultFile, ($result | ConvertTo-Json), (New-Object Text.UTF8Encoding $false)) }

try {
    $Iso = [IO.Path]::GetFullPath($Iso)
    $Destination = [IO.Path]::GetFullPath($Destination)
    if (-not (Test-Path -LiteralPath $Iso -PathType Leaf)) { throw "The ISO file does not exist: $Iso" }
    if ([IO.Path]::GetExtension($Iso) -ne '.iso') { throw "Not an .iso file: $Iso" }
    if (Test-Path -LiteralPath $Destination -PathType Leaf) { throw "The destination is a file: $Destination" }
    if ((Test-Path -LiteralPath $Destination) -and @(Get-ChildItem -LiteralPath $Destination -Force).Count) {
        throw "The destination is not empty: $Destination. Choose a new folder (a base that was already built is changed in place)."
    }
    # A link as the destination would send the copy somewhere else.
    if ((Test-Path -LiteralPath $Destination) -and ((Get-Item -LiteralPath $Destination -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "The destination is a link: $Destination"
    }

    Write-Host "SHA-256 of $Iso..."
    $result.sha256 = (Get-FileHash -LiteralPath $Iso -Algorithm SHA256).Hash.ToLowerInvariant()

    $image = Mount-DiskImage -ImagePath $Iso -Access ReadOnly -StorageType ISO -PassThru
    try {
        $letter = ($image | Get-Volume).DriveLetter
        if (-not $letter) { throw 'The mounted ISO got no drive letter.' }
        $source = "${letter}:\"
        if (-not (Test-Path -LiteralPath (Join-Path $source 'sources\install.wim'))) {
            if (Test-Path -LiteralPath (Join-Path $source 'sources\install.esd')) { throw 'This ISO has sources\install.esd, which the build cannot mount: use an ISO with install.wim (Microsoft''s download page has one).' }
            throw 'This ISO has no sources\install.wim: not a Windows setup ISO.'
        }
        New-Item -ItemType Directory -Force -Path $Destination | Out-Null
        Write-Host "Copying $source to $Destination..."
        robocopy $source $Destination /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /NFL /NDL /NP /NJH /NJS | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "robocopy could not copy the ISO (code $LASTEXITCODE)." }
    } finally { Dismount-DiskImage -ImagePath $Iso | Out-Null }

    # Files copied from an ISO are read-only; the build edits and replaces them.
    Get-ChildItem -LiteralPath $Destination -Recurse -File -Force | Where-Object { $_.IsReadOnly } | ForEach-Object { $_.IsReadOnly = $false }
    $result.files = @(Get-ChildItem -LiteralPath $Destination -Recurse -File -Force).Count
    $result.destination = $Destination
} catch { $result.error = $_.Exception.Message }
Save
exit $(if ($result.error) { 1 } else { 0 })
