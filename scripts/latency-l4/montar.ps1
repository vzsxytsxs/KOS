# Puts the ready-to-run latency test together, once: montar.ps1 -Bench <built KosBench.exe> -Destino <folder>. The one who runs it later builds nothing.
param([Parameter(Mandatory)][string]$Bench, [Parameter(Mandatory)][string]$Destino, [string]$Dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe")
$ErrorActionPreference = 'Stop'
$null = New-Item -ItemType Directory -Force "$Destino\programas\driver"
Copy-Item $Bench "$Destino\programas\KosBenchLatencia.exe" -Force # a name of its own: the NVIDIA setting reaches no other program
Copy-Item "$PSScriptRoot\medir-latencia.ps1", "$PSScriptRoot\Medir latencia.cmd" $Destino -Force
$obra = Join-Path ([IO.Path]::GetTempPath()) "kos-latencia-$PID"
& $Dotnet publish "$PSScriptRoot\driver" -c Release -r win-x64 --self-contained true -m:2 -v q --nologo --artifacts-path $obra -o "$Destino\programas\driver"
$codigo = $LASTEXITCODE
Remove-Item $obra -Recurse -Force -ErrorAction SilentlyContinue
"publish=$codigo"; exit $codigo
