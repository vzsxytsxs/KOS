# Start menu shortcuts (all users, folder "Tools", as KOS Toolbox makes them for the tools it downloads) for the two tools the image carries,
# so Windows' and KOS Start's search find them. Run once by RunOnce (84-first-boot, elevated): a RunOnce module rather than the Toolbox's
# first opening, because a program that opens does not ask for administrator rights just to write two shortcuts.
$env:PSModulePath = "$PSHOME\Modules"
$tools = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'TheKOS\tools'
$folder = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'Tools'
$shell = New-Object -ComObject WScript.Shell
$failed = 0
foreach ($t in @(@('NVIDIA Profile Inspector', 'nvidiaProfileInspector\nvidiaProfileInspector.exe'), @('Radeon Software Slimmer', 'RadeonSoftwareSlimmer\RadeonSoftwareSlimmer.exe'))) {
    $target = Join-Path $tools $t[1]
    if (-not (Test-Path -LiteralPath $target -PathType Leaf)) { Write-Output "$($t[0]): $target is not there"; $failed = 1; continue }
    try {
        [void][IO.Directory]::CreateDirectory($folder)
        $link = $shell.CreateShortcut((Join-Path $folder "$($t[0]).lnk"))
        $link.TargetPath = $target
        $link.WorkingDirectory = Split-Path -Parent $target
        $link.Save()
        Write-Output "$($t[0]): shortcut made"
    } catch { Write-Output "$($t[0]): $($_.Exception.Message)"; $failed = 1 }
}
exit $failed
