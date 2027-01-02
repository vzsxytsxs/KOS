# KOS ISO verification: runs on a clean install (first boot, after restarting) and checks the state of the
# system against what KOS should have left behind. Read-only: changes nothing. One line per item: [OK], [FAIL] or [INFO].
# Functional tests (the Store installing an app, an image opening in Photo Viewer) remain manual.
# Usage (PowerShell as administrator):
#   powershell -NoProfile -ExecutionPolicy Bypass -File verify-iso.ps1 [-OutputPath report.txt] [-TestVm]
# Output: the exit code is the number of [FAIL] items (0 = all good). The report also goes to a file
# (by default %ProgramData%\TheKOS\Logs\verify-iso-<date>.txt).
# test-artifacts.ps1 must be next to this file. The test agent, automatic sign-in and the test accounts are a [FAIL]; -TestVm (a VM
# set up with scripts\vm, where they are expected) makes them [INFO].
param([string]$OutputPath = '', [switch]$TestVm)

$ErrorActionPreference = 'Continue'
if (-not $OutputPath) {
    $OutputPath = Join-Path $env:ProgramData ('TheKOS\Logs\verify-iso-{0}.txt' -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
}
$script:Lines = New-Object System.Collections.Generic.List[string]
$script:Failed = 0
$script:Passed = 0

function Write-Result([string]$Status, [string]$Area, [string]$Message) {
    $line = '{0,-9} {1}: {2}' -f "[$Status]", $Area, $Message
    $script:Lines.Add($line)
    $color = switch ($Status) { 'OK' { 'Green' } 'FAIL' { 'Red' } default { 'Gray' } }
    Write-Host $line -ForegroundColor $color
    if ($Status -eq 'FAIL') { $script:Failed++ } elseif ($Status -eq 'OK') { $script:Passed++ }
}
function Test-Item([string]$Area, [bool]$Ok, [string]$Message) { Write-Result ($(if ($Ok) { 'OK' } else { 'FAIL' })) $Area $Message }
function Get-Reg([string]$Path, [string]$Name) { (Get-ItemProperty -LiteralPath $Path -Name $Name -ErrorAction SilentlyContinue).$Name }
function Get-ServiceStart([string]$Name) { Get-Reg "HKLM:\SYSTEM\CurrentControlSet\Services\$Name" 'Start' }

# Each check runs in isolation: an unexpected error becomes [FAIL] for that area and does not stop the script.
function Invoke-Check([string]$Area, [scriptblock]$Check) {
    try { & $Check } catch { Write-Result 'FAIL' $Area "error while checking: $($_.Exception.Message)" }
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
Write-Result 'INFO' 'Environment' ("{0} build {1}.{2}, {3}, {4}" -f (Get-Reg 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' 'DisplayVersion'),
    (Get-Reg 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' 'CurrentBuild'), (Get-Reg 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' 'UBR'),
    $(if ($isAdmin) { 'administrator' } else { 'NOT administrator (some items may fail for lack of access)' }), (Get-Date -Format 'yyyy-MM-dd HH:mm'))

# Extras that building\build.ps1 removed from the image (edge-webview2, winre, winsxs): they change what is expected below
$buildExtras = @((Get-Reg 'HKLM:\SOFTWARE\TheKOS' 'BuildExtras') -split ',' | Where-Object { $_ })
Write-Result 'INFO' 'Build' ("build extras: {0}" -f $(if ($null -eq (Get-Reg 'HKLM:\SOFTWARE\TheKOS' 'BuildExtras')) { 'not recorded (ISO made without build.ps1)' } elseif ($buildExtras) { $buildExtras -join ', ' } else { 'none' }))
if ($buildExtras -contains 'winsxs') { Write-Result 'INFO' 'Build' 'WinSxS removed in the build: Windows Update, sfc, DISM /RestoreHealth and optional features do not work' }

# Options KOS Builder recorded (build.ps1 -Options): what was chosen must be what the image has
Invoke-Check 'Build options' {
    $area = 'Build options'
    $recorded = Get-Reg 'HKLM:\SOFTWARE\TheKOS' 'BuildOptions'
    if ($null -eq $recorded) { Write-Result 'INFO' $area 'not recorded (ISO made without -Options)'; return }
    Write-Result 'INFO' $area "recorded: $recorded"
    $opt = @{}
    foreach ($pair in $recorded -split ';') { if ($pair -match '^([a-z]+)=([a-z]+)$') { $opt[$Matches[1]] = $Matches[2] } }
    $profileName = Get-Reg 'HKLM:\SOFTWARE\TheKOS' 'Profile'
    if ($opt.profile -in 'basic', 'advanced') { Test-Item $area ($profileName -eq $opt.profile) "profile chosen in the build: $($opt.profile), saved profile: $profileName" }
    elseif ($opt.profile -eq 'ask') { Write-Result 'INFO' $area "profile asked at first sign-in: $profileName" }
    else { Test-Item $area $false "unknown profile option '$($opt.profile)'" }
    $compat = Get-Reg 'HKLM:\SOFTWARE\TheKOS' 'AntiCheatCompat'
    switch ($opt.anticheat) {
        'on' { Test-Item $area ($compat -eq 1) "anticheat compatibility on: AntiCheatCompat=$compat (expected 1)" }
        'off' { Test-Item $area ($compat -eq 0) "anticheat compatibility off: AntiCheatCompat=$compat (expected 0)" }
        'default' { Test-Item $area ($null -eq $compat) "anticheat compatibility follows the profile: AntiCheatCompat=$(if ($null -eq $compat) { 'absent' } else { $compat }) (expected absent until changed in the Toolbox)" }
        default { Test-Item $area $false "unknown anticheat option '$($opt.anticheat)'" }
    }
    # Defender (and SmartScreen with it): a KOS image always removes it (no build option)
    $mode = Get-Reg 'HKLM:\SOFTWARE\TheKOS' 'DefenderMode'
    $engine = Test-Path "$env:ProgramFiles\Windows Defender\MsMpEng.exe"
    $service = Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\WinDefend'
    Test-Item $area ($mode -eq 'Removed' -and -not $engine -and -not $service) "Defender removed: DefenderMode=$mode, MsMpEng.exe present=$engine, WinDefend service=$service"
    if ($null -ne $opt.defender) { Test-Item $area $false "a defender option is recorded ('$($opt.defender)'): there is none any more" }
    # Utilman: on = the accessibility button at the sign-in screen is cmd; off = Windows' own.
    $utilman = Get-Item "$env:windir\System32\Utilman.exe" -ErrorAction SilentlyContinue
    $cmd = Get-Item "$env:windir\System32\cmd.exe" -ErrorAction SilentlyContinue
    $isCmd = $utilman -and $cmd -and $utilman.Length -eq $cmd.Length -and (Get-FileHash $utilman.FullName).Hash -eq (Get-FileHash $cmd.FullName).Hash
    switch ($opt.utilman) {
        'on' { Test-Item $area $isCmd "Utilman replaced by cmd (build option): $isCmd" }
        'off' { Test-Item $area ($utilman -and -not $isCmd) "Utilman is Windows' own: present=$([bool]$utilman), cmd=$isCmd" }
        default { if ($null -ne $opt.utilman) { Test-Item $area $false "unknown utilman option '$($opt.utilman)'" } }
    }
}

Invoke-Check 'KOS version' {
    $ver = Get-Reg 'HKLM:\SOFTWARE\TheKOS' 'currentver'
    Test-Item 'KOS version' ($ver -eq '400') "HKLM\SOFTWARE\TheKOS currentver = $ver (expected 400)"
}

# superUser, the KOS scripts' and the Toolbox's way to TrustedInstaller: the pinned file, owned by administrators, and it really runs a command as
# TrustedInstaller, waits for it and returns its exit code (whoami's groups read back; a command that ends with 7 gives 7). Runs nothing that changes anything.
Invoke-Check 'superUser' {
    $area = 'superUser'
    $su = Join-Path $env:windir 'superUser64.exe'
    if (-not (Test-Path -LiteralPath $su)) { Test-Item $area $false "$su is missing"; return }
    $hash = (Get-FileHash -LiteralPath $su -Algorithm SHA256).Hash
    Test-Item $area ($hash -eq 'D077F8B5448EF64CB1DE5777B38996B09B99A4F0FDE002503E8839B72BDC394F') "$su SHA-256 $hash (superUser 6.2, manifests\dependencies.json)"
    $owner = (Get-Acl -LiteralPath $su).GetOwner([Security.Principal.SecurityIdentifier]).Value
    Test-Item $area ($owner -in 'S-1-5-32-544', 'S-1-5-18', 'S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464') "owner $owner (Administrators, SYSTEM or TrustedInstaller)"
    $groups = & $su /ws (Join-Path $env:windir 'System32\whoami.exe') /groups /fo csv /nh 2>&1 | Out-String
    $code = $LASTEXITCODE
    $ti = $groups -match 'S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464'
    Test-Item $area ($code -eq 0 -and $ti) "whoami /groups through superUser /ws: exit $code, TrustedInstaller group $(if ($ti) { 'present' } else { 'MISSING' })"
    & $su /ws (Join-Path $env:windir 'System32\cmd.exe') /d /c exit 7 | Out-Null
    Test-Item $area ($LASTEXITCODE -eq 7) "a command's exit code comes back through superUser /ws: $LASTEXITCODE (expected 7)"
}

# The legacy updater (it ran a script fetched from a mutable branch), the old NVIDIA tool (it downloaded an executable without a hash) and the Defender
# on/off script (KOS removes Defender; the script is only for the Toolbox on another Windows) are not in the image any more.
Invoke-Check 'Legacy updater' {
    foreach ($rel in 'Setup\3-Support\Windows Features\TheKOS Updater.cmd', 'Setup\2-Install-Drivers\Nvidia\nvidia_tool.cmd', 'bin\update.cmd', 'Setup\3-Support\Windows Features\Defender Enable-Disable.cmd', 'bin\2\legalnotice.reg') {
        Test-Item 'Legacy updater' (-not (Test-Path -LiteralPath (Join-Path $env:ProgramData ('TheKOS\' + $rel)))) "$rel is not on disk"
    }
}

# ---------- post-setup logs ----------
Invoke-Check 'Post-setup' {
    $root = Join-Path $env:ProgramData 'TheKOS\Logs\PostSetup'
    $run = Get-ChildItem -LiteralPath $root -Directory -Filter 'RunOnce-*' -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
    if (-not $run) { Test-Item 'Post-setup' $false "no RunOnce-* folder in $root"; return }
    $status = (Get-Content -LiteralPath (Join-Path $run.FullName 'status.txt') -ErrorAction SilentlyContinue | Select-Object -First 1)
    Test-Item 'Post-setup' ($status -like 'COMPLETED*') "$($run.Name): status.txt = $status"
    foreach ($line in Get-Content -LiteralPath (Join-Path $run.FullName 'runonce.log') -ErrorAction SilentlyContinue) {
        if ($line -match 'event=(\S+) status=(WARN|FAIL|ERROR) native_exit=(\S*) kos_code=(\S*) detail=(.*)$') {
            Write-Result 'FAIL' 'Post-setup' ("step {0}: {1} (KOS code {2}, native exit {3})" -f $Matches[1], $Matches[5], $Matches[4], $Matches[3])
        }
    }
    # The modules of RunOnce (bin\2\RunOnce) each log "event=module status=START detail=<NN-name>": all of them ran, once, in ascending order.
    $modules = @(Get-Content -LiteralPath (Join-Path $run.FullName 'runonce.log') -ErrorAction SilentlyContinue | ForEach-Object { if ($_ -match 'event=module status=START native_exit=0 kos_code= detail=(\d\d-[a-z0-9-]+)\s*$') { $Matches[1] } })
    # The list is pinned to the call lines of image\src\Windows\RunOnce.cmd by RunOnceModulesTests.
    $expectedModules = @('10-identity', '12-startup-task', '20-installers', '30-registry-import', '32-system-settings', '34-devices', '40-services-backup', '42-services-disable', '44-defender-services', '46-windows-update', '48-defender-policy', '50-installer-leftovers', '52-input-and-visuals', '54-network-audio', '56-power-profile', '58-scheduled-tasks', '60-nic', '62-shell-and-storage', '64-searchhost', '66-security-profile', '70-explorer-notepad', '72-onedrive', '74-ai-and-directx', '76-edge', '78-vivetool', '80-misc', '82-baseline', '84-first-boot')
    Test-Item 'Post-setup' (($modules -join ',') -ceq ($expectedModules -join ',')) "RunOnce modules: $($modules.Count) started of $($expectedModules.Count) expected, once each and in order ($($modules -join ', '))"
    foreach ($log in '7zip.msi.log', 'services-before.log', 'services-after.log', 'services-compare.log', 'onedrive.log') {
        Test-Item 'Post-setup' (Test-Path -LiteralPath (Join-Path $run.FullName $log)) "auxiliary log $log"
    }
}

# ---------- programs installed by the post-setup ----------
Invoke-Check 'Installers' {
    Test-Item 'Installers' (Test-Path "$env:ProgramFiles\7-Zip\7z.exe") '7-Zip (7z.exe)'
    Test-Item 'Installers' (-not (Test-Path "$env:ProgramFiles\VideoLAN\VLC")) 'no VLC (it left the image)'
    # KOS Start is the Start menu (Phase 10): Open-Shell left the image (the toolbox installs it on demand) and Windows' own Start menu is
    # renamed away (user decision, 2026-12-06: it never opens in KOS Start's place; until then it stayed behind KOS Start).
    Test-Item 'Installers' (-not (Test-Path "$env:ProgramFiles\Open-Shell")) 'no Open-Shell (it left the image)'
    Test-Item 'Installers' (-not (Get-ChildItem "$env:ProgramData\TheKOS\bin\1" -Filter 'OpenShellSetup*' -ErrorAction SilentlyContinue)) 'no Open-Shell setup in bin\1'
    $smeh = "$env:SystemRoot\SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy"
    Test-Item 'Installers' ((Test-Path "$smeh\StartMenuExperienceHost.old") -and -not (Test-Path "$smeh\StartMenuExperienceHost.exe")) "Windows' Start menu off (StartMenuExperienceHost.exe renamed to .old)"
    Test-Item 'Installers' ((Test-Path "$env:SystemRoot\System32\ShellHost.old") -and -not (Test-Path "$env:SystemRoot\System32\ShellHost.exe")) "Windows' quick settings off (ShellHost.exe renamed to .old)"
    $kosStart = Get-Reg 'HKCU:\Software\TheKOS\Start' 'Enabled'
    Test-Item 'Installers' ($kosStart -eq 1) "KOS Start is the Start menu (HKCU\Software\TheKOS\Start Enabled = $kosStart)"
    $menu = Get-Process KosStart -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq "$env:ProgramFiles\KOS\engine\KosStart.exe" }
    Test-Item 'Installers' ([bool]$menu) 'KOS Start running (KosStart.exe from Program Files\KOS\engine, started by KOS Engine)'
    # KOS Engine's screenshots take Win+Shift+S and Print Screen: the image frees them from Windows' own tool.
    $hot = Get-Reg 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'DisabledHotkeys'
    $prt = Get-Reg 'HKCU:\Control Panel\Keyboard' 'PrintScreenKeyForSnippingEnabled'
    Test-Item 'Installers' ("$hot" -match 'S' -and $prt -eq 0) "screenshot keys free for KOS Engine (DisabledHotkeys = $hot, PrintScreenKeyForSnippingEnabled = $prt)"
    Test-Item 'Installers' (-not (Test-Path "$env:ProgramFiles\Notepad++")) 'no Notepad++ (it left the image)'
}

# ---------- the KOS apps and the first boot ----------
Invoke-Check 'KOS apps' {
    # Copied by the build (steps\install\14-kos-apps.ps1) into KOS Setup's folders, without debug symbols.
    foreach ($app in @{ toolbox = 'KosToolbox.exe'; governor = 'KosGovernor.exe'; engine = 'KosEngine.exe'; firewall = 'KosFirewall.exe'; builder = 'KosBuilder.exe'; photos = 'KosPhotos.exe'; video = 'KosVideo.exe'; tasks = 'KosTasks.exe' }.GetEnumerator()) {
        Test-Item 'KOS apps' (Test-Path "$env:ProgramFiles\KOS\$($app.Key)\$($app.Value)") "Program Files\KOS\$($app.Key)\$($app.Value)"
    }
    # KOS Photos registered by RunOnce (84-first-boot: KosPhotos.exe --register): in "Open with" and in the Start menu, and not the app that opens .jpg.
    $photosOpenWith = (Get-Item 'HKLM:\SOFTWARE\Classes\.jpg\OpenWithProgids' -ErrorAction SilentlyContinue).Property -contains 'KOS.Photos.Image'
    Test-Item 'KOS apps' ($photosOpenWith -and (Test-Path 'HKLM:\SOFTWARE\Classes\Applications\KosPhotos.exe')) 'KOS Photos in "Open with" (.jpg)'
    Test-Item 'KOS apps' (Test-Path "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\KOS Photos.lnk") 'KOS Photos in the Start menu'
    $jpgChoice = (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.jpg\UserChoice' -ErrorAction SilentlyContinue).ProgId
    Test-Item 'KOS apps' ($jpgChoice -ne 'KOS.Photos.Image') "KOS Photos is not the default for .jpg (the user's choice: $jpgChoice)"
    # KOS Video: registered by the build and RunOnce, and, on a new install, the app that opens video files (default app associations).
    $videoOpenWith = (Get-Item 'HKLM:\SOFTWARE\Classes\.mp4\OpenWithProgids' -ErrorAction SilentlyContinue).Property -contains 'KOS.Video.File'
    Test-Item 'KOS apps' ($videoOpenWith -and (Test-Path 'HKLM:\SOFTWARE\Classes\Applications\KosVideo.exe')) 'KOS Video in "Open with" (.mp4)'
    Test-Item 'KOS apps' (Test-Path "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\KOS Video.lnk") 'KOS Video in the Start menu'
    Test-Item 'KOS apps' (Test-Path "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\KOS Tasks.lnk") 'KOS Tasks in the Start menu'
    foreach ($tool in 'NVIDIA Profile Inspector', 'Radeon Software Slimmer') {
        $link = "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\Tools\$tool.lnk"
        $target = if (Test-Path -LiteralPath $link) { (New-Object -ComObject WScript.Shell).CreateShortcut($link).TargetPath }
        Test-Item 'KOS apps' ($target -and (Test-Path -LiteralPath $target -PathType Leaf)) "$tool in the Start menu (Tools), pointing to the tool"
    }
    $vc = @(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | Where-Object DisplayName -match '^Microsoft Visual C\+\+ .*Redistributable')
    foreach ($year in '2005', '2008', '2010', '2012', '2013', '(2015|v14)') {
        $found = @($vc | Where-Object DisplayName -match "Visual C\+\+ $year")
        # 2005's 32-bit entry names no architecture
        Test-Item 'KOS apps' ([bool]($found | Where-Object DisplayName -match 'x64')) "Visual C++ $year x64 runtime (downloaded at first boot)"
        Test-Item 'KOS apps' ([bool]($found | Where-Object DisplayName -notmatch 'x64')) "Visual C++ $year x86 runtime (downloaded at first boot)"
    }
    Test-Item 'KOS apps' (Test-Path "$env:windir\System32\d3dx9_43.dll") 'DirectX June 2010 runtime (downloaded at first boot)'
    # The equalizer's audio effect beside KOS Toolbox (KOS Equalizer, its own app before Phase 17, is gone).
    Test-Item 'KOS apps' ((Test-Path "$env:ProgramFiles\KOS\toolbox\KosEqApo.dll") -and -not (Test-Path "$env:ProgramFiles\KOS\equalizer")) 'Program Files\KOS\toolbox\KosEqApo.dll, no KOS\equalizer'
    Test-Item 'KOS apps' (-not (Get-ChildItem "$env:ProgramFiles\KOS" -Recurse -Filter *.pdb -ErrorAction SilentlyContinue)) 'no debug symbols under Program Files\KOS'
    # RunOnce (84-first-boot): KOS Engine at sign-in, the .NET 8 Desktop Runtime the other apps need, and the assistant registered.
    $engineTask = Get-ScheduledTask -TaskName 'KOS Engine' -ErrorAction SilentlyContinue
    Test-Item 'KOS apps' ([bool]$engineTask) "KOS Engine sign-in task$(if ($engineTask) { ': ' + $engineTask.State })"
    Test-Item 'KOS apps' ([bool](Get-ChildItem "$env:ProgramFiles\dotnet\shared\Microsoft.WindowsDesktop.App" -Directory -Filter '8.0.*' -ErrorAction SilentlyContinue)) '.NET 8 Desktop Runtime'
    Test-Item 'KOS apps' ([bool](Get-Reg 'HKLM:\SOFTWARE\TheKOS' 'FirstBootReady')) 'first-boot assistant registered (HKLM\SOFTWARE\TheKOS\FirstBootReady)'
    Test-Item 'KOS apps' (Test-Path "$env:ProgramData\TheKOS\bin\3\first-boot.ps1") 'bin\3\first-boot.ps1'
}

# ---------- post-setup cleanup ----------
Invoke-Check 'Cleanup' {
    Test-Item 'Cleanup' (-not (Test-Path "$env:ProgramData\TheKOS\bin\1")) 'bin\1 removed'
    Test-Item 'Cleanup' (-not (Test-Path "$env:ProgramData\TheKOS\bin\2")) 'bin\2 removed'
    $task = Get-ScheduledTask -TaskPath '\TheKOS\' -TaskName 'Startup' -ErrorAction SilentlyContinue
    $taskOk = $task -and $task.Principal.RunLevel -eq 'Highest' -and $task.Actions[0].Arguments -like '*startup.vbs*' -and (Test-Path "$env:ProgramData\TheKOS\bin\3\startup.vbs")
    Test-Item 'Cleanup' $taskOk "logon task \TheKOS\Startup (startup.vbs, highest privileges)$(if ($task) { ': ' + $task.State })"
    Test-Item 'Cleanup' (-not (Get-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' 'KOS Cleanup')) "no old 'KOS Cleanup' value in the Run key (it does not elevate with UAC on)"
}

# ---------- Windows Update (forceDisableWup and the five services) ----------
Invoke-Check 'Windows Update' {
    $mode = Get-Reg 'HKLM:\SOFTWARE\TheKOS' 'forceDisableWup'
    $s = [ordered]@{}
    foreach ($n in 'wuauserv', 'bits', 'UsoSvc', 'WaaSMedicSvc', 'dosvc') { $s[$n] = Get-ServiceStart $n }
    $text = ($s.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ' '
    switch ($mode) {
        '1' { Test-Item 'Windows Update' (@($s.Values | Where-Object { $_ -ne 4 }).Count -eq 0) "mode 3 (strong block, KOS default): $text; expected all 4" }
        'store' {
            $ok = $s.wuauserv -eq 4 -and $s.WaaSMedicSvc -eq 4 -and $s.bits -eq 2 -and $s.UsoSvc -eq 2 -and $s.dosvc -in 2, 3
            Test-Item 'Windows Update' $ok "mode 4 (Store): $text; expected wuauserv/WaaSMedicSvc=4, bits/UsoSvc=2, dosvc=2 or 3"
        }
        '0' {
            $mode1 = $s.UsoSvc -eq 2 -and $s.wuauserv -eq 3 -and $s.bits -eq 3 -and $s.WaaSMedicSvc -eq 3 -and $s.dosvc -eq 3
            $mode2 = @($s.Values | Where-Object { $_ -ne 2 }).Count -eq 0
            Test-Item 'Windows Update' ($mode1 -or $mode2) "mode 1 or 2 (enabled/moderate): $text"
        }
        default { Test-Item 'Windows Update' $false "forceDisableWup = '$mode' (expected 1, 0 or store); $text" }
    }
}

# ---------- services backup ----------
Invoke-Check 'Services' {
    $dir = "$env:ProgramData\TheKOS\Setup\3-Support\Services\Backups"
    foreach ($name in 'Windows.Default.Services', 'TheKOS.services') {
        $json = Join-Path $dir "$name.json"
        $reg = Join-Path $dir "$name.reg"
        if (-not ((Test-Path $json) -and (Test-Path $reg))) { Test-Item 'Services' $false "snapshot $name (.json and .reg) in $dir"; continue }
        $count = (Get-Content -LiteralPath $json -Raw -Encoding UTF8 | ConvertFrom-Json).ServiceCount
        $starts = (Select-String -LiteralPath $reg -Pattern '^"Start"=dword:' -Encoding Unicode).Count
        Test-Item 'Services' ($count -gt 0 -and $count -eq $starts) "snapshot ${name}: $count services in the JSON, $starts Start entries in the .reg"
    }
    $csv = Join-Path $dir 'TheKOS.Services.Diff.csv'
    Test-Item 'Services' ((Test-Path $csv) -and @(Import-Csv -LiteralPath $csv).Count -gt 0) 'differences TheKOS.Services.Diff.csv'
}

# ---------- Photo Viewer ----------
Invoke-Check 'Photo Viewer' {
    if (-not ('KOSAssocQuery' -as [type])) {
        Add-Type @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class KOSAssocQuery {
    [DllImport("Shlwapi.dll", CharSet = CharSet.Unicode)]
    public static extern int AssocQueryString(int flags, int str, string assoc, string extra, StringBuilder output, ref int length);
}
'@
    }
    foreach ($ext in '.mp4', '.mkv', '.webm', '.avi', '.mov', '.ts') {
        $buffer = New-Object System.Text.StringBuilder 1024
        $length = $buffer.Capacity
        [void][KOSAssocQuery]::AssocQueryString(0, 20, $ext, $null, $buffer, [ref]$length) # ASSOCSTR_PROGID
        Test-Item 'KOS apps' ($buffer.ToString() -eq 'KOS.Video.File') "$ext opens with KOS Video ($($buffer.ToString()))"
    }
    foreach ($ext in '.jpg', '.png', '.gif', '.bmp', '.tif') {
        $buffer = New-Object System.Text.StringBuilder 1024
        $length = $buffer.Capacity
        [void][KOSAssocQuery]::AssocQueryString(0, 20, $ext, $null, $buffer, [ref]$length) # ASSOCSTR_PROGID
        $progId = $buffer.ToString()
        Test-Item 'Photo Viewer' ($progId -like 'PhotoViewer.FileAssoc*') "$ext opens with $progId"
    }
    # Text files open in Windows' own Notepad (Notepad-SetDefaults.ps1 for the first user, default-app-associations.xml for the others).
    foreach ($ext in '.txt', '.log', '.ini', '.cfg', '.json', '.xml') {
        $buffer = New-Object System.Text.StringBuilder 1024
        $length = $buffer.Capacity
        [void][KOSAssocQuery]::AssocQueryString(0, 20, $ext, $null, $buffer, [ref]$length) # ASSOCSTR_PROGID
        $progId = $buffer.ToString()
        Test-Item 'Notepad' ($progId -eq 'txtfilelegacy' -and (Test-Path "$env:windir\System32\notepad.exe")) "$ext opens with $progId (Windows Notepad)"
    }
}

# ---------- Edge and WebView2 ----------
Invoke-Check 'Edge/WebView2' {
    $ms = Join-Path ${env:ProgramFiles(x86)} 'Microsoft'
    Test-Item 'Edge/WebView2' (-not (Test-Path (Join-Path $ms 'Edge\Application\msedge.exe'))) 'Edge browser absent'
    $webView = @(Get-ChildItem -LiteralPath (Join-Path $ms 'EdgeWebView\Application') -Filter msedgewebview2.exe -Recurse -ErrorAction SilentlyContinue).Count -gt 0
    if ($buildExtras -contains 'edge-webview2') { Test-Item 'Edge/WebView2' (-not $webView) 'WebView2 absent (removed in the build, edge-webview2 extra)' }
    else { Test-Item 'Edge/WebView2' $webView 'WebView2 present (msedgewebview2.exe)' }
    foreach ($name in 'edgeupdate', 'edgeupdatem') {
        $svc = Get-CimInstance Win32_Service -Filter "Name='$name'" -ErrorAction SilentlyContinue
        Test-Item 'Edge/WebView2' (-not $svc -or $svc.StartMode -eq 'Disabled') "service ${name}: $(if ($svc) { $svc.StartMode } else { 'absent' })"
    }
    foreach ($task in @(Get-ScheduledTask -ErrorAction SilentlyContinue | Where-Object { $_.TaskName -like '*EdgeUpdate*' })) {
        Test-Item 'Edge/WebView2' ($task.State -eq 'Disabled') "task $($task.TaskName): $($task.State)"
    }
    $appx = Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Applications' -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -like 'Microsoft.MicrosoftEdge.Stable*' }
    if ($appx) { Write-Result 'INFO' 'Edge/WebView2' "leftover Appx entry: $($appx.PSChildName -join ', ') (roadmap: check whether it brings Edge back)" }
}

# ---------- OneDrive ----------
Invoke-Check 'OneDrive' {
    $clients = @("$env:ProgramFiles\Microsoft OneDrive\OneDrive.exe", "${env:ProgramFiles(x86)}\Microsoft OneDrive\OneDrive.exe", "$env:LOCALAPPDATA\Microsoft\OneDrive\OneDrive.exe") | Where-Object { Test-Path $_ }
    Test-Item 'OneDrive' (-not $clients) "client absent$(if ($clients) { ': found in ' + ($clients -join ', ') })"
    Test-Item 'OneDrive' (-not (Get-Reg 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' 'OneDrive')) 'no OneDrive entry at user logon'
    $tasks = @(Get-ScheduledTask -ErrorAction SilentlyContinue | Where-Object { $_.TaskName -like 'OneDrive*' })
    Test-Item 'OneDrive' ($tasks.Count -eq 0) "OneDrive tasks: $($tasks.Count)"
}

# ---------- WinRE ----------
Invoke-Check 'WinRE' {
    if ($buildExtras -contains 'winre') { Write-Result 'INFO' 'WinRE' 'removed in the build (winre extra)'; return }
    # ReAgent.xml does not depend on the Windows language (the reagentc /info text does).
    $xmlPath = "$env:windir\System32\Recovery\ReAgent.xml"
    if (-not (Test-Path $xmlPath)) { Test-Item 'WinRE' $false "$xmlPath absent"; return }
    $state = ([xml](Get-Content -LiteralPath $xmlPath -Raw)).WindowsRE.InstallState.state
    # The image path (\Recovery\WindowsRE) is not translated; without the image reagentc shows no location at all.
    $location = (reagentc.exe /info 2>$null | Select-String -Pattern '\\Recovery\\WindowsRE' | Select-Object -First 1).Line
    Test-Item 'WinRE' ($state -eq '1' -and $location) "recovery environment enabled (ReAgent.xml InstallState = $state; image: $(if ($location) { $location.Trim() } else { 'not found' }))"
}

# ---------- PowerShell logging ----------
Invoke-Check 'PowerShell logging' {
    $sb = Get-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\PowerShell\ScriptBlockLogging' 'EnableScriptBlockLogging'
    $ml = Get-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\PowerShell\ModuleLogging' 'EnableModuleLogging'
    Test-Item 'PowerShell logging' ($sb -eq 1 -and $ml -eq 1) "script block = $sb, module = $ml (KOS default: 1 and 1)"
}

# ---------- device profile ----------
Invoke-Check 'Device profile' {
    $chassis = @((Get-CimInstance Win32_SystemEnclosure).ChassisTypes)
    $laptop = @($chassis | Where-Object { $_ -in 8, 9, 10, 11, 14, 30, 31, 32 }).Count -gt 0
    $desktop = @($chassis | Where-Object { $_ -in 3, 4, 5, 6, 7, 13, 15, 16, 17, 23, 24 }).Count -gt 0
    $plan = (powercfg /getactivescheme) -replace '.*:\s*([0-9a-f-]{36}).*', '$1'
    $radios = "WlanSvc=$(Get-ServiceStart WlanSvc) vwififlt=$(Get-ServiceStart vwififlt) bthserv=$(Get-ServiceStart bthserv) BTHPORT=$(Get-ServiceStart BTHPORT)"
    if ($laptop) {
        $ok = (Get-ServiceStart WlanSvc) -eq 2 -and (Get-ServiceStart bthserv) -eq 3 -and (Get-ServiceStart BTHPORT) -eq 3
        Test-Item 'Device profile' $ok "laptop (chassis $($chassis -join ',')): Wi-Fi/Bluetooth on: $radios"
        Test-Item 'Device profile' ($plan -eq '381b4222-f694-41f0-9685-ff5bb260df2e') "laptop: active plan $plan (expected Balanced 381b4222-...)"
    } else {
        $ok = @('WlanSvc', 'vwififlt', 'bthserv', 'BTHPORT' | Where-Object { (Get-ServiceStart $_) -ne 4 }).Count -eq 0
        $kind = if ($desktop) { 'desktop' } else { 'unknown chassis, defaulting to desktop' }
        Test-Item 'Device profile' $ok "${kind} (chassis $($chassis -join ',')): Wi-Fi/Bluetooth off: $radios"
        # the KOS plans (data\power-plans.json); co.pow is for a processor with none of its own
        $kosPlans = [ordered]@{ 'c839b18e-817e-4824-836c-9a542f5363ed' = 'KOS Intel'; '383932db-8c26-4e36-a019-fcade574d574' = 'KOS Intel Hybrid'; '45dde93a-79d5-40f5-8949-22e02a817dc3' = 'KOS Ryzen'
            'dfbe58a9-60e0-4238-a2b8-4c4d133eaffe' = 'KOS Ryzen X3D' }
        $vendor = (Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\CentralProcessor\0').VendorIdentifier
        $cpuName = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name
        $right = switch ($vendor) { 'GenuineIntel' { $kosPlans[$plan] -like 'KOS Intel*' } 'AuthenticAMD' { $kosPlans[$plan] -like 'KOS Ryzen*' -or ($cpuName -notlike '*Ryzen*' -and $plan -eq 'b0a71852-3be4-43b1-9aff-70d3c8430794') } default { $plan -eq 'b0a71852-3be4-43b1-9aff-70d3c8430794' } }
        Test-Item 'Device profile' $right "${kind}, $vendor ($cpuName): active plan $plan $($kosPlans[$plan])"
    }
}

# ---------- security profile (Basic or Advanced) ----------
Invoke-Check 'Security profile' {
    $area = 'Security profile'
    $profileName = Get-Reg 'HKLM:\SOFTWARE\TheKOS' 'Profile'
    if ($profileName -notin 'basic', 'advanced', 'extreme') { Test-Item $area $false "HKLM\SOFTWARE\TheKOS Profile = '$profileName' (expected basic or advanced)"; return }
    Write-Result 'INFO' $area "saved profile: $profileName"
    $basic = $profileName -eq 'basic'
    $pol = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
    $lua = Get-Reg $pol 'EnableLUA'
    $consent = Get-Reg $pol 'ConsentPromptBehaviorAdmin'
    $luafv = Get-ServiceStart 'luafv'
    # UAC is off in both profiles (user decision 2026-12-13).
    Test-Item $area ($lua -eq 0 -and $consent -eq 0 -and $luafv -eq 4) "UAC off: EnableLUA=$lua ConsentPromptBehaviorAdmin=$consent luafv=$luafv"

    $bcd = bcdedit /enum '{current}'
    $nx = (($bcd | Select-String '^nx\s+(\S+)').Matches | Select-Object -First 1).Groups[1].Value
    $hv = (($bcd | Select-String '^hypervisorlaunchtype\s+(\S+)').Matches | Select-Object -First 1).Groups[1].Value
    Test-Item $area ($(if ($basic) { $nx -eq 'OptIn' } else { $nx -eq 'AlwaysOff' })) "DEP (bcdedit nx) = $nx"
    Test-Item $area ($(if ($basic) { $hv -in 'Auto', '' } else { $hv -eq 'Off' })) "hypervisorlaunchtype = $(if ($hv) { $hv } else { 'default' })"

    $cfg = try { (Get-ProcessMitigation -System -ErrorAction Stop).CFG.Enable.ToString() } catch { 'unavailable' }
    Test-Item $area ($(if ($basic) { $cfg -in 'ON', 'NOTSET' } else { $cfg -eq 'OFF' })) "system CFG = $cfg"

    $override = Get-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management' 'FeatureSettingsOverride'
    $intel = (Get-Reg 'HKLM:\HARDWARE\DESCRIPTION\System\CentralProcessor\0' 'VendorIdentifier') -eq 'GenuineIntel'
    # Basic writes the documented "mitigations on" values (override 0, mask 3); absent is the same.
    if ($basic) { Test-Item $area ($null -eq $override -or $override -eq 0) "Spectre/Meltdown on (FeatureSettingsOverride = $(if ($null -eq $override) { 'absent' } else { $override }))" }
    elseif ($intel) { Test-Item $area ($override -eq 3) "Spectre/Meltdown off (FeatureSettingsOverride = $override)" }

    $mask = Get-Reg 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\dwm.exe' 'MitigationOptions'
    Test-Item $area ($(if ($basic) { $null -eq $mask } else { $null -ne $mask })) "per-process mitigation mask (dwm.exe): $(if ($null -ne $mask) { 'present' } else { 'absent' })"

    $vbsPolicy = Get-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeviceGuard' 'EnableVirtualizationBasedSecurity'
    $dg = Get-CimInstance -Namespace 'root\Microsoft\Windows\DeviceGuard' -ClassName Win32_DeviceGuard -ErrorAction SilentlyContinue
    $hvci = if ($dg) { @($dg.SecurityServicesRunning) -contains 2 } else { 'unknown' } # 2 = memory integrity
    if ($basic) {
        Test-Item $area ($vbsPolicy -ne 0) "VBS without the KOS block (policy = $(if ($null -eq $vbsPolicy) { 'absent' } else { $vbsPolicy }))"
        Write-Result 'INFO' $area "memory integrity (HVCI) running: $hvci (on Basic it stays as Windows left it at OOBE)"
    } else {
        Test-Item $area ($vbsPolicy -eq 0 -and $hvci -ne $true) "VBS off (policy = $vbsPolicy, HVCI running = $hvci)"
    }

    $dma = @(reg query 'HKLM\SYSTEM\CurrentControlSet\Services' /s /v DmaRemappingCompatible 2>$null | Select-String 'REG_DWORD\s+(0x[0-9a-f]+)' | ForEach-Object { $_.Matches[0].Groups[1].Value })
    $nonZero = @($dma | Where-Object { $_ -ne '0x0' }).Count
    if ($basic) { Write-Result 'INFO' $area "DMA remapping: $($dma.Count) driver(s) declare the value, $nonZero with remapping allowed (driver default)" }
    else { Test-Item $area ($nonZero -eq 0) "DMA remapping off in $($dma.Count) driver(s) ($nonZero still with a non-zero value)" }

    $rules = (Get-Item 'HKLM:\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules' -ErrorAction SilentlyContinue).ValueCount
    if ($basic) { Test-Item $area ($rules -gt 50) "firewall rules kept: $rules" }
    else { Write-Result 'INFO' $area "firewall rules: $rules (Advanced deletes them all; Windows recreates some later)" }
}

# ---------- apps that come back through Windows Update (UScheduler) ----------
Invoke-Check 'UScheduler' {
    $left = foreach ($root in 'HKLM:\SOFTWARE\Microsoft\WindowsUpdate\Orchestrator\UScheduler_Oobe', 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Orchestrator\UScheduler') {
        foreach ($id in 'DevHomeUpdate', 'OutlookUpdate', 'CrossDeviceUpdate', 'EdgeUpdate', 'MS_AutoSuperRes') {
            if (Test-Path "$root\$id") { "$($root.Split('\')[-1])\$id" }
        }
    }
    Test-Item 'UScheduler' (-not $left) "reinstall entries removed$(if ($left) { '; remaining: ' + ($left -join ', ') })"
    $other = foreach ($root in 'HKLM:\SOFTWARE\Microsoft\WindowsUpdate\Orchestrator\UScheduler_Oobe', 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Orchestrator\UScheduler') {
        Get-ChildItem $root -ErrorAction SilentlyContinue | ForEach-Object { $_.PSChildName }
    }
    if ($other) { Write-Result 'INFO' 'UScheduler' "other entries (check whether they are bloatware):$(($other | Sort-Object -Unique) -join ', ')" }
}

Invoke-Check 'Test artifacts' {
    $helper = Join-Path $PSScriptRoot 'test-artifacts.ps1'
    if (-not (Test-Path -LiteralPath $helper)) { Write-Result 'FAIL' 'Test artifacts' "not checked: $helper is missing"; return }
    . $helper
    $answer = @(@("$env:SystemRoot\Panther\unattend.xml", "$env:SystemRoot\System32\Sysprep\unattend.xml") | Where-Object { Test-Path -LiteralPath $_ })
    $answer += @(Get-ChildItem -LiteralPath "$env:SystemRoot\Panther\Unattend" -Filter *.xml -File -ErrorAction SilentlyContinue | ForEach-Object FullName)
    $found = Find-TestArtifacts -Accounts @(Get-LocalUser -ErrorAction Stop | ForEach-Object Name) -Unattend $answer
    if (-not $found) { Write-Result 'OK' 'Test artifacts' 'no test agent, automatic sign-in or test account' }
    foreach ($f in $found) { Write-Result $(if ($TestVm) { 'INFO' } else { 'FAIL' }) 'Test artifacts' "$f$(if ($TestVm) { ' (test VM)' } else { ': must not be in a released image' })" }
}

# ---------- summary ----------
$summary = "Summary: $script:Passed OK, $script:Failed FAIL."
$script:Lines.Add('')
$script:Lines.Add($summary)
Write-Host ''
Write-Host $summary -ForegroundColor $(if ($script:Failed) { 'Red' } else { 'Green' })
try {
    New-Item -ItemType Directory -Path (Split-Path -Parent $OutputPath) -Force | Out-Null
    $script:Lines | Set-Content -LiteralPath $OutputPath -Encoding UTF8
    Write-Host "Report: $OutputPath"
} catch { Write-Host "Could not write the report to ${OutputPath}:$($_.Exception.Message)" -ForegroundColor Yellow }
exit [Math]::Min($script:Failed, 255)
