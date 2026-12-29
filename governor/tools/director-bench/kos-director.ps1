# For run.ps1 -With: KOS's thread director on the bench until it ends. run.ps1's -Threads: 0 (Automatic) to 4. KOS_DIRECTOR_FRAME = 1 adds the option
# for the thread that delivers the frames. Build it first (README.md). Needs an administrator, like the engine.
param([Parameter(Mandatory)][int]$GameId)
$exe = "$PSScriptRoot\bin\kos-director\kos-director.exe"; $irq = "$PSScriptRoot\results\interrupts.json"
if ($env:DIRECTOR_BENCH_THREADS -notmatch '^[0-4]$') { throw 'Give run.ps1 -Threads 0 to 4.' }
if (-not (Test-Path $irq)) { throw "Take the interrupt trace first: kos-director.exe interrupts $irq" }
& $exe $GameId $env:DIRECTOR_BENCH_THREADS $irq $(if ($env:KOS_DIRECTOR_FRAME -eq '1') { 'frame' }) *>> "$PSScriptRoot\results\kos-director.log"
exit $LASTEXITCODE
