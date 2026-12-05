# The KOS apps the image carries, in KOS Setup's folders (Program Files\KOS\<part>): each comes from <part>\publish\win-x64 of this checkout,
# which the /publish skill makes. Dot-sourced by preflight.ps1 (a build stops before mounting when one is missing) and by the install step
# 14-kos-apps.ps1 (which copies them).
$KosApps = [ordered]@{ toolbox = 'KosToolbox.exe'; governor = 'KosGovernor.exe'; engine = 'KosEngine.exe'; firewall = 'KosFirewall.exe'; equalizer = 'KosEqualizer.exe' }
$KosAppsRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))

function Get-KosAppSource([string]$Part) { Join-Path $KosAppsRoot "$Part\publish\win-x64" }

# The parts whose program isn't published.
function Get-MissingKosApps { @($KosApps.Keys | Where-Object { -not (Test-Path -LiteralPath (Join-Path (Get-KosAppSource $_) $KosApps[$_]) -PathType Leaf) }) }
