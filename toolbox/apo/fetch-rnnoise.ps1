# Puts the pinned RNNoise release (KOS Mic's noise suppression) in apo\obj\rnnoise-<version>, for build.cmd. The tarball is kept in
# apo\obj and checked against its SHA-256 on every build: downloaded (https, github.com) only when it is missing or doesn't match, and
# nothing is unpacked from a file that doesn't match. The source is unpacked fresh each time, so it is always the pinned release's.
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Url,
    [Parameter(Mandatory)][string]$Sha256,
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
New-Item -ItemType Directory -Force $Out | Out-Null
$tarball = Join-Path $Out "rnnoise-$Version.tar.gz"
function Matches { (Test-Path $tarball) -and (Get-FileHash $tarball -Algorithm SHA256).Hash -eq $Sha256 }
if (-not (Matches)) {
    Write-Output "Downloading RNNoise $Version from $Url"
    Remove-Item $tarball -Force -ErrorAction SilentlyContinue
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -Uri $Url -OutFile $tarball -UseBasicParsing
    if (-not (Matches)) {
        $got = (Get-FileHash $tarball -Algorithm SHA256).Hash
        Remove-Item $tarball -Force
        throw "RNNoise $Version doesn't match its pinned SHA-256 (got $got); nothing was unpacked."
    }
}
$source = Join-Path $Out "rnnoise-$Version"
if (Test-Path $source) { Remove-Item $source -Recurse -Force }
# Windows' own tar (bsdtar): a Unix tar found first on PATH (Git's) reads "C:" as a remote host.
& (Join-Path $env:SystemRoot 'System32\tar.exe') -xzf $tarball -C $Out
if ($LASTEXITCODE -ne 0 -or -not (Test-Path (Join-Path $source 'src\denoise.c'))) { throw "RNNoise $Version didn't unpack into $source." }
