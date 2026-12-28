# Measures one thread director: pairs of runs without it and with it, alternating which goes first. Opens a window; use the PC for nothing else meanwhile.
#   run.ps1 -Name <what is measured> [-Scenarios A,B,...] [-Pairs 5] -With <script that directs the process id it is given, until that process ends>
#   run.ps1 -Name <...> -ByName      for a director that picks games by program name: tell it to direct director-bench-on.exe, and not director-bench.exe
# Before measuring: restart the PC, no other director on, and the same number of threads with a core of their own (-Threads) in every director compared.
param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][string]$Threads, [string[]]$Scenarios = @('A', 'B', 'C', 'D', 'E', 'F', 'G', 'H'), [int]$Pairs = 5, [string]$With, [switch]$ByName,
    [string]$Bin = "$PSScriptRoot\bin", [string]$Out = "$PSScriptRoot\results")
$ErrorActionPreference = 'Stop'
if ([bool]$With -eq [bool]$ByName) { throw 'Give -With or -ByName, one of the two.' }
if ($With) { $With = (Resolve-Path $With).Path }
$env:DIRECTOR_BENCH_THREADS = $Threads # for the script of -With, so what the log says is what ran
New-Item -ItemType Directory $Out -Force | Out-Null
$bench = "$Bin\director-bench.exe"; $on = "$Bin\director-bench-on.exe"; Copy-Item $bench $on -Force
$cal = "$Out\calibration.txt"
if (-not (Test-Path $cal)) { & $bench calibrate $cal; if ($LASTEXITCODE) { throw 'The calibration failed.' } } # once per PC: every run after it does the same work
$file = $Name -replace '[^\w-]', '_'; $csv = "$Out\$file.csv"; $log = "$Out\$file.log"
if (Test-Path $csv) { throw "$csv exists: another name, or move it away." }
$up = (Get-Date) - (Get-CimInstance Win32_OperatingSystem).LastBootUpTime
if ($up.TotalHours -gt 2) { Write-Warning "The PC started $([int]$up.TotalHours) hours ago: restart it first, so interrupts are where they belong." }
"$Name, threads with a core of their own: $Threads, PC on for $([int]$up.TotalMinutes) min, $(Get-Date -Format s), $((Get-CimInstance Win32_Processor | Select-Object -First 1).Name), calibration: $(Get-Content $cal)" | Set-Content $log -Encoding utf8
function Invoke-Bench([string]$Scenario, [string]$Kind, [string]$More) {
    $tmp = "$Out\run.tmp"
    $p = Start-Process $(if ($Kind -eq 'on') { $on } else { $bench }) "run `"$cal`" $Scenario $More" -PassThru -RedirectStandardOutput $tmp; $null = $p.Handle
    $d = if ($Kind -eq 'on' -and $With) { Start-Process powershell.exe "-NoProfile -ExecutionPolicy Bypass -File `"$With`" $($p.Id)" -PassThru -WindowStyle Hidden }
    if ($d) { $null = $d.Handle }
    $p.WaitForExit(); if ($d -and -not $d.WaitForExit(15000)) { throw 'The director did not end with the bench.' }
    if ($d -and $d.ExitCode) { throw "The director failed (exit code $($d.ExitCode)) in scenario $Scenario. Nothing measured under this name counts." }
    $text = @(Get-Content $tmp); Remove-Item $tmp; $text | Add-Content $log -Encoding utf8
    if ($p.ExitCode) { throw "Scenario $Scenario ($Kind) was not valid: see the end of $log." }
    if ($Kind -eq 'off' -and $text -match '^PLACED yes') { throw "Something placed the bench's threads in a run without the director: another one is on, or a rule. Nothing after this counts." }
    Start-Sleep 2; [bool]($text -match '^PLACED yes')
}
# A director can be open and do nothing (after a crash, say): before every scenario it has to be seen acting on a heavy thread, or nothing is measured.
foreach ($s in $Scenarios) {
    if (-not (Invoke-Bench D on '--seconds 14 --warmup 2')) { throw "The director did nothing in the check before scenario ${s}: restart it, then measure again." }
    $acted = 0
    for ($i = 0; $i -lt $Pairs; $i++) {
        foreach ($k in $(if ($i % 2) { 'on', 'off' } else { 'off', 'on' })) { if (Invoke-Bench $s $k "--csv `"$csv`" --label $k") { $acted++ } }
        "$s pair $($i + 1) of $Pairs"
    }
    "$s`: the director acted in $acted of $Pairs runs" | Tee-Object -Variable seen; $seen | Add-Content $log -Encoding utf8 # it may rightly do nothing in E, for one
}
& "$PSScriptRoot\compare.ps1" $csv | Tee-Object -Variable table; $table | Add-Content $log -Encoding utf8
