# Compares the pairs of a results file (run.ps1 writes it): the n-th run with the director against the n-th without it, per scenario.
# A difference counts only when every pair goes the same way and the median is over 2 %: the rule was written before the first measurement.
#   compare.ps1 <results.csv>      compare.ps1 -SelfTest
param([string]$Csv, [switch]$SelfTest)
function Get-Verdict([double[]]$Without, [double[]]$With) {
    if ($Without.Count -ne $With.Count -or $Without.Count -lt 5) { return @{ Median = [double]::NaN; Text = 'not enough pairs' } }
    $d = @(for ($i = 0; $i -lt $With.Count; $i++) { ($With[$i] / $Without[$i] - 1) * 100 })
    $s = @($d | Sort-Object); $m = $s.Count; $median = if ($m % 2) { $s[($m - 1) / 2] } else { ($s[$m / 2 - 1] + $s[$m / 2]) / 2 }
    $same = @($d | Where-Object { $_ -gt 0 }).Count -eq $m -or @($d | Where-Object { $_ -lt 0 }).Count -eq $m
    @{ Median = $median; Text = $(if ($same -and [Math]::Abs($median) -gt 2) { if ($median -gt 0) { 'better' } else { 'worse' } } else { 'no difference' }) }
}
if ($SelfTest) {
    $base = 100, 100, 100, 100, 100
    $cases = @(@('better', (103, 104, 105, 103, 106)), @('worse', (97, 96, 95, 97, 90)), @('no difference', (101, 101, 101, 101, 101)), @('no difference', (110, 110, 110, 110, 99)), @('no difference', (100, 103, 104, 105, 106)), @('not enough pairs', (110, 110)))
    foreach ($c in $cases) { $got = (Get-Verdict $base[0..($c[1].Count - 1)] $c[1]).Text; if ($got -ne $c[0]) { "FAILED: $($c[1] -join ',') gave '$got', not '$($c[0])'"; exit 1 } }
    'self-test passed'; exit 0
}
$rows = @(Import-Csv $Csv -Header Scenario, Part, Label, Avg, Low1, Low01, Frames)
$inv = [Globalization.CultureInfo]::InvariantCulture
foreach ($g in $rows | Group-Object Scenario, Part | Sort-Object Name) {
    $line = '{0,-10}' -f ($g.Group[0].Scenario + ' ' + $g.Group[0].Part)
    foreach ($f in 'Avg', 'Low1', 'Low01') {
        $v = foreach ($l in 'off', 'on') { , [double[]]@($g.Group | Where-Object Label -eq $l | ForEach-Object { [double]::Parse($_.$f, $inv) }) }
        $r = Get-Verdict $v[0] $v[1]; $line += ' | {0,-5} {1,7:+0.0;-0.0;0.0} % {2,-16}' -f $f, $r.Median, $r.Text
    }
    $line
}
