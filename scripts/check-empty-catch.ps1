# Fails on a C# `catch` block that does nothing and says nothing: no statement and no comment. An empty catch is allowed only with its
# reason beside it (`catch (IOException) { } // already deleted`, or a comment inside the braces); otherwise handle the error or log it.
# Checks every tracked .cs file outside bin/obj. Exit code = number of offending blocks. Usage: powershell -File scripts\check-empty-catch.ps1
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot
Set-Location $root
# catch [(type [name])] [when (...)] { <only whitespace, or one comment> } [// trailing comment]
# The filter's parentheses may nest: when (F(ex)) / when (ex is A or B && !g()) (a balancing group counts them).
$pattern = '(?s)\bcatch\b\s*(\([^)]*\))?\s*(when\s*\((?>[^()]+|\((?<d>)|\)(?<-d>))*(?(d)(?!))\)\s*)?\{\s*(//[^\r\n]*|/\*.*?\*/)?\s*\}([ \t]*//[^\r\n]*)?'
$bad = 0; $total = 0
foreach ($f in (& git -c core.quotepath=off ls-files -- '*.cs')) {
    if ($f -match '(^|/)(bin|obj)/') { continue }
    $text = [IO.File]::ReadAllText((Join-Path $root ($f -replace '/', '\')))
    foreach ($m in [regex]::Matches($text, $pattern)) {
        $total++
        if ($m.Groups[3].Value -or $m.Groups[4].Value) { continue }
        $line = ($text.Substring(0, $m.Index) -split "`n").Count
        '[FAIL] {0}:{1}  empty catch without a reason: {2}' -f $f, $line, ($m.Value -replace '\s+', ' ')
        $bad++
    }
}
"empty catch blocks: $total (all justified except $bad)"
exit $bad
