# Compiles release-checks-test.iss (Inno Setup 6, as build-release.ps1 finds it) and runs it: the real Pascal of installer\release-checks.iss on fixed
# cases. Nothing is installed (the test setup stops in InitializeSetup). Exit 0 when every answer is what KOS Setup must do. CI has no Inno Setup: run it
# here after a change to release-checks.iss.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\Test-ReleaseChecks.ps1
$ErrorActionPreference = 'Stop'
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 (ISCC.exe) not found.' }
$work = Join-Path ([IO.Path]::GetTempPath()) ('kos-release-checks-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
try {
    & $iscc /Q "/O$work" (Join-Path $PSScriptRoot 'release-checks-test.iss')
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)" }
    $out = Join-Path $work 'answers.txt'
    $p = Start-Process (Join-Path $work 'release-checks-test.exe') -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', "/OUT=$out" -Wait -PassThru
    if (-not (Test-Path $out)) { throw "the test setup wrote nothing (exit $($p.ExitCode))" }
    $answers = @{}
    foreach ($line in Get-Content -LiteralPath $out -Encoding UTF8) { $i = $line.IndexOf('='); $answers[$line.Substring(0, $i)] = $line.Substring($i + 1) }
    # '' = accepted; otherwise a word the refusal must contain.
    $expected = [ordered]@{
        'fresh' = ''; 'same' = ''; 'newer' = ''; 'newer-fourth' = ''; 'installed-garbage' = ''; 'last-day' = ''
        'older' = 'never installs an older release'; 'older-numeric' = 'never installs an older release'; 'older-than-fourth' = 'never installs an older release'
        'expired' = 'expired on 2026-12-06'; 'expired-year' = 'expired on 2026-12-31'
        'no-expiry' = 'no valid expiry date'; 'bad-month' = 'no valid expiry date'; 'bad-format' = 'no valid expiry date'; 'long-date' = 'no valid expiry date'
        'feb-29-common' = 'no valid expiry date'; 'feb-29-leap' = ''; 'apr-31' = 'no valid expiry date'; 'day-00' = 'no valid expiry date'
        'no-version' = 'no valid release version'; 'bad-version' = 'no valid release version'; 'one-part' = 'no valid release version'
        'five-parts' = 'no valid release version'; 'long-part' = 'no valid release version'; 'trailing-dot' = 'no valid release version'
    }
    $failed = 0
    $today = (Get-Date).ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
    $okToday = $answers['today'] -eq $today
    if (-not $okToday) { $failed++ }
    '{0} {1,-18} {2}' -f $(if ($okToday) { 'ok  ' } else { 'FAIL' }), 'today', "$($answers['today']) (expected $today)"
    $answers.Remove('today')
    $total = $expected.Count + 1   # the cases and today's date
    foreach ($k in $expected.Keys) {
        $got = $answers[$k]
        $ok = if ($expected[$k] -eq '') { $got -eq '' } else { $got -and $got.Contains($expected[$k]) }
        if (-not $ok) { $failed++ }
        '{0} {1,-18} {2}' -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $k, $(if ($got) { $got } else { '(accepted)' })
    }
    if ($answers.Count -ne $expected.Count) { $failed++; "FAIL the setup answered $($answers.Count) cases, $($expected.Count) expected" }
    "$($total - $failed)/$total passed"
    exit [int]($failed -gt 0)
}
finally { Remove-Item -LiteralPath $work -Recurse -Force }
