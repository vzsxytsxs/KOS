$base = '__BASE__'     # filled in by server.py when it serves this file (the VMnet8 address and port)
$token = '__TOKEN__'   # likewise
$headers = @{ 'X-Token' = $token }
$dir = 'C:\kosagent'
while ($true) {
    try {
        $r = Invoke-WebRequest -UseBasicParsing "$base/next" -Headers $headers -TimeoutSec 10
        if ($r.StatusCode -eq 200) {
            $text = [string]$r.Content
            $nl = $text.IndexOf("`n")
            $id = $text.Substring(0, $nl).Trim()
            if ($id -notmatch '^[0-9A-Za-z_-]{1,64}$') { throw "bad job id" }   # the id becomes a file name: nothing else
            $f = "$dir\job-$id.ps1"
            [IO.File]::WriteAllText($f, $text.Substring($nl + 1), (New-Object Text.UTF8Encoding $true))
            # The job runs in its own PowerShell with the token as a default header, so its own Invoke-WebRequest calls to the
            # server (/f downloads, /up uploads) carry it without each script having to.
            $wrapper = "`$PSDefaultParameterValues['Invoke-WebRequest:Headers'] = @{ 'X-Token' = '$token' }; & '$f' *>&1 | Out-String -Width 400; exit `$LASTEXITCODE"   # formatted objects (select, Format-Table) must become text inside the job, or they are lost
            $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -Command $wrapper 2>&1 | Out-String -Width 400
            $out += "`nEXIT=$LASTEXITCODE"
            Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue   # a job file never stays around to be swapped or read
            Invoke-WebRequest -UseBasicParsing -Method Post "$base/result?id=$id" -Headers $headers -Body ([Text.Encoding]::UTF8.GetBytes($out)) -TimeoutSec 60 | Out-Null
        }
    } catch { Start-Sleep 3 }
    Start-Sleep -Milliseconds 700
}
