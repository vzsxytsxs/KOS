# Puts the ready-to-run latency test together, once: montar.ps1 -Bench <built KosBench.exe> -Destino <folder>. The one who runs it later builds nothing.
param([Parameter(Mandatory)][string]$Bench, [Parameter(Mandatory)][string]$Destino, [string]$Dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe")
$ErrorActionPreference = 'Stop'
$null = New-Item -ItemType Directory -Force "$Destino\programas\driver"
Copy-Item $Bench "$Destino\programas\KosBenchLatencia.exe" -Force # a name of its own: the NVIDIA setting reaches no other program
Copy-Item "$PSScriptRoot\medir-latencia.ps1" $Destino -Force
# To powershell.exe and not to a .cmd: on the PC this was made for, a double click on a .cmd opens "Open with".
$l = (New-Object -ComObject WScript.Shell).CreateShortcut("$Destino\Medir latencia (KOS).lnk")
$l.TargetPath = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"; $l.Arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$Destino\medir-latencia.ps1`""; $l.WorkingDirectory = $Destino; $l.Save()
$obra = Join-Path ([IO.Path]::GetTempPath()) "kos-latencia-$PID"
& $Dotnet publish "$PSScriptRoot\driver" -c Release -r win-x64 --self-contained true -m:2 -v q --nologo --artifacts-path $obra -o "$Destino\programas\driver"
$codigo = $LASTEXITCODE
Remove-Item $obra -Recurse -Force -ErrorAction SilentlyContinue
"publish=$codigo"; exit $codigo
