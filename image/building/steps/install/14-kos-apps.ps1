# Copies the KOS apps into the image (Program Files\KOS\<part>, the folders KOS Setup uses; kos-apps.ps1 lists them): the first-boot assistant
# is KOS Toolbox, and RunOnce (84-first-boot) turns KOS Engine's sign-in task on. A part that isn't published stops the build: an image
# without them has no assistant. Debug symbols stay out, as in the release zips. Nothing is recorded as installed by KOS Setup
# (HKLM\SOFTWARE\KOS\Installer): KOS Setup installs over these folders and then records its own release.
param([string]$Mount, [string]$Iso)
. (Join-Path $PSScriptRoot '..\..\kos-apps.ps1')
$missing = Get-MissingKosApps
if ($missing) { throw "Publish these first (the /publish skill): $($missing -join ', ') (<part>\publish\win-x64 in $KosAppsRoot)." }
if ($testBuild = Get-KosTestBuildProblem) { throw $testBuild }
foreach ($part in $KosApps.Keys) {
    $dest = Join-Path $Mount "Program Files\KOS\$part"
    Assert-NoLinkInPath $dest # a base with a link here would send the copy outside the image
    robocopy (Get-KosAppSource $part) $dest /E /B /R:0 /W:0 /NFL /NDL /NP /NJH /NJS /XF *.pdb
    if ($LASTEXITCODE -ge 8) { throw "robocopy of $part exited with code $LASTEXITCODE." }
    if (-not (Test-Path -LiteralPath (Join-Path $dest $KosApps[$part]) -PathType Leaf)) { throw "$($KosApps[$part]) is not in $dest after the copy." }
    Write-Host "  $part -> Program Files\KOS\$part"
}

# KOS Video opens video on a new install (data\image\default-app-associations.xml): Windows gives a type to a program at the user's first
# sign-in only if the program is already registered, and RunOnce (84-first-boot, KosVideo.exe --register) runs after that. The rest of the
# registration is RunOnce's. No UserChoice is written, and an existing install's choice is never changed.
$command = '"C:\Program Files\KOS\video\KosVideo.exe" "%1"'
$videoType = @(
    [pscustomobject]@{ key = 'Classes\KOS.Video.File\shell\open\command'; name = ''; type = 'string'; value = $command }
    [pscustomobject]@{ key = 'Classes\KOS.Video.File\DefaultIcon'; name = ''; type = 'expandstring'; value = '%SystemRoot%\System32\imageres.dll,-23' }
)
Assert-NoLinkInPath (Join-Path $Mount 'Windows\System32\config\SOFTWARE')
Edit-ImageRegistry $Mount 'SOFTWARE' { param($root) Set-ImageValues $root $videoType }
