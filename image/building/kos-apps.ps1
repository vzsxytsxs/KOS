# The KOS apps the image carries, in KOS Setup's folders (Program Files\KOS\<part>): each comes from <part>\publish\win-x64 of this checkout,
# which the /publish skill makes. Dot-sourced by preflight.ps1 (a build stops before mounting when one is missing) and by the install step
# 14-kos-apps.ps1 (which copies them).
$KosApps = [ordered]@{ toolbox = 'KosToolbox.exe'; governor = 'KosGovernor.exe'; engine = 'KosEngine.exe'; firewall = 'KosFirewall.exe'; builder = 'KosBuilder.exe'; photos = 'KosPhotos.exe'; video = 'KosVideo.exe'; tasks = 'KosTasks.exe' }
$KosAppsRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))

function Get-KosAppSource([string]$Part) { Join-Path $KosAppsRoot "$Part\publish\win-x64" }

# A KosToolbox.exe published as a test build must never go into an image: the same check installer\build-release.ps1 makes before it zips one
# (the update, tweak-harness or kos-check test switches as UTF-16 text, or no KOS release key id). Null when it is a release build or isn't
# published (Get-MissingKosApps says that).
function Get-KosTestBuildProblem {
    $exe = Join-Path (Get-KosAppSource 'toolbox') 'KosToolbox.exe'
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { return $null }
    $keyId = Get-Content -LiteralPath (Join-Path $KosAppsRoot 'installer\kos-release.ispublickey') | Where-Object { $_ -like 'key-id *' } | Select-Object -First 1
    if (-not $keyId) { return 'installer\kos-release.ispublickey has no key id.' }
    $bytes = [IO.File]::ReadAllBytes($exe)
    $text = [Text.Encoding]::Unicode.GetString($bytes)
    foreach ($switch in 'KOS_UPDATE_SOURCE', '--update-test', '--tweak-harness', '--kos-check') {
        if ($text.Contains($switch)) { return "The published KosToolbox.exe is a test build (it contains $switch): publish it again without KosTestUpdate." }
    }
    if (-not [Text.Encoding]::GetEncoding(28591).GetString($bytes).Contains($keyId.Substring(7).Trim())) { return 'The published KosToolbox.exe does not embed the KOS release key: publish it again without KosReleaseKey/KosTestUpdate.' }
    $null
}

# The parts whose program isn't published.
function Get-MissingKosApps { @($KosApps.Keys | Where-Object { -not (Test-Path -LiteralPath (Join-Path (Get-KosAppSource $_) $KosApps[$_]) -PathType Leaf) }) }
