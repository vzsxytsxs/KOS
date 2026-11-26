# Summarises the coverlet (Cobertura) reports found under a folder: line and branch coverage per test project and per assembly.
# It only reports what was measured: there is no threshold and nothing here fails the build. In CI the table goes to the job summary.
# Usage: powershell -File scripts\coverage-summary.ps1 -Root coverage [-SummaryFile $env:GITHUB_STEP_SUMMARY]
param([string]$Root = 'coverage', [string]$SummaryFile)
$ErrorActionPreference = 'Stop'
$reports = @(Get-ChildItem -LiteralPath $Root -Recurse -Filter 'coverage.cobertura.xml' -File -ErrorAction SilentlyContinue)
if ($reports.Count -eq 0) { throw "No coverage.cobertura.xml under $Root." }
$lines = @('## Code coverage (coverlet, line and branch; measured, no target set)', '', '| Report | Lines | Line coverage | Branch coverage |', '|---|---|---|---|')
foreach ($r in $reports) {
    [xml]$x = Get-Content -LiteralPath $r.FullName -Raw
    $c = $x.coverage
    $rootFull = (Resolve-Path -LiteralPath $Root).Path.TrimEnd('\')
    $label = ($r.FullName.Substring($rootFull.Length + 1) -split '\\')[0]   # coverage/<test project>/<guid>/coverage.cobertura.xml
    $lines += ('| `{0}` | {1} / {2} | {3:P1} | {4:P1} |' -f $label,$c.'lines-covered', $c.'lines-valid', [double]$c.'line-rate', [double]$c.'branch-rate')
    foreach ($p in $x.coverage.packages.package) {
        $valid = @($p.classes.class.lines.line).Count
        $hit = @($p.classes.class.lines.line | Where-Object { [int]$_.hits -gt 0 }).Count
        if ($valid -gt 0) { $lines += ('|   `{0}` | {1} / {2} | {3:P1} | |' -f $p.name, $hit, $valid, ($hit / $valid)) }
    }
}
$lines | ForEach-Object { Write-Output $_ }
if ($SummaryFile) { $lines | Add-Content -LiteralPath $SummaryFile -Encoding UTF8 }
