# Opens KOS Toolbox's first-boot assistant once, at the first sign-in after the post-setup restart.
# -Register (RunOnce, 84-first-boot, elevated as the user who installed): records when it was registered (HKLM\SOFTWARE\TheKOS\FirstBootReady) and
#   adds a Run entry of that user (KOSFirstBoot) that starts this script without -Register at each sign-in until the assistant opened.
# Without -Register (at sign-in, not elevated): does nothing in the session RunOnce runs in (it restarts the PC right after, which would close the
#   assistant); then, if the .NET 8 Desktop Runtime is missing (no network during RunOnce), offers to install it (one administrator prompt) and
#   keeps the entry until it is there; then starts KosToolbox.exe --first-boot and removes the entry. The assistant itself remembers that it
#   was shown (it never opens by itself twice) and can be opened again from KOS Toolbox > Settings.
param([switch]$Register)
$env:PSModulePath = "$PSHOME\Modules" # elevated through RunAs, a verb or a task (no KOS environment): modules only from Windows' folders, never the user's

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$kosKey = 'HKLM:\SOFTWARE\TheKOS'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$ps = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe' # never one found through PATH

if ($Register) {
    # never New-Item -Force on a key that exists: the registry provider recreates it empty (currentver, Profile, forceDisableWup were lost)
    if (-not (Test-Path -Path $kosKey)) { New-Item -Path $kosKey | Out-Null }
    Set-ItemProperty -Path $kosKey -Name 'FirstBootReady' -Value ([DateTime]::UtcNow.Ticks.ToString())
    $script = Join-Path $here 'first-boot.ps1'
    Set-ItemProperty -Path $runKey -Name 'KOSFirstBoot' -Value "`"$ps`" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$script`""
    Write-Output 'First-boot assistant registered for the next sign-in'
    exit 0
}

$ready = (Get-ItemProperty -Path $kosKey -Name 'FirstBootReady' -ErrorAction SilentlyContinue).FirstBootReady
$boot = (Get-CimInstance Win32_OperatingSystem).LastBootUpTime.ToUniversalTime().Ticks
if (-not $ready -or $boot -le [long]$ready) { exit 0 } # still the RunOnce session

$toolbox = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'KOS\toolbox\KosToolbox.exe'
if (-not (Test-Path -LiteralPath $toolbox -PathType Leaf)) { Remove-ItemProperty -Path $runKey -Name 'KOSFirstBoot' -ErrorAction SilentlyContinue; exit 0 }

$runtime = Join-Path $here 'dotnet-runtime.ps1'
& $ps -NoProfile -ExecutionPolicy Bypass -File $runtime | Out-Null
if ($LASTEXITCODE -ne 0) {
    Add-Type -AssemblyName System.Windows.Forms
    $title = 'KOS'
    $answer = [Windows.Forms.MessageBox]::Show(
        "KOS Toolbox needs Microsoft's .NET 8 Desktop Runtime, which couldn't be installed during setup (probably no internet connection then).`n`nDownload and install it now from Microsoft? Windows will ask for administrator rights.",
        $title, 'YesNo', 'Information')
    if ($answer -ne 'Yes') { exit 0 } # asked again at the next sign-in
    try { $p = Start-Process $ps -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$runtime`"", '-Install' -Verb RunAs -WindowStyle Hidden -Wait -PassThru; $code = $p.ExitCode }
    catch { $code = -1 } # the administrator prompt was refused
    if ($code -ne 0) {
        [Windows.Forms.MessageBox]::Show("The .NET 8 Desktop Runtime wasn't installed. Check the internet connection; KOS will ask again at the next sign-in.", $title, 'OK', 'Warning') | Out-Null
        exit 0
    }
}

# Visual C++ and DirectX, if RunOnce had no network: before the assistant, so two installs never run at once. What is still missing keeps
# trying at later sign-ins through its own Run entry (the assistant opens only once).
$runtimes = Join-Path $here 'game-runtimes.ps1'
& $ps -NoProfile -ExecutionPolicy Bypass -File $runtimes -AtSignIn | Out-Null
if ($LASTEXITCODE -ne 0) { Set-ItemProperty -Path $runKey -Name 'KOSGameRuntimes' -Value "`"$ps`" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$runtimes`" -AtSignIn" }

Start-Process -FilePath $toolbox -ArgumentList '--first-boot'
Remove-ItemProperty -Path $runKey -Name 'KOSFirstBoot' -ErrorAction SilentlyContinue
exit 0
