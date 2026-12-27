# Mede, com o monitor ligado, quanto tempo um quadro leva até aparecer na tela, com e sem a baixa latência da NVIDIA. Um clique: o atalho que montar.ps1 faz.
# Só muda o ajuste da NVIDIA do próprio programa de teste (KosBenchLatencia.exe). Um vigia, em outro processo, devolve tudo se a janela for fechada no meio.
# -Ensaio (só para testar este script com o monitor desligado): pula a pergunta e o monitor, e não mede tela. -SemTrava: quem chama já tem a vez.
param([switch]$Ensaio, [switch]$SemTrava, [int]$Vigia = 0, [int]$Rodadas = 4, [int]$Segundos = 15)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8 # os acentos na janela
$aqui = $PSScriptRoot
$bench = "$aqui\programas\KosBenchLatencia.exe"
$driver = "$aqui\programas\driver\KosLatencyDriver.exe"
$marca = "$aqui\em-andamento.txt" # existe = há o que devolver; o conteúdo diz se o diário do KOS já existia
$diario = "$env:ProgramData\TheKOS\Governor\nvidia-low-latency.json"
$titulo = 'KOS: medir latência'
$sessao = 'KosLatenciaTeste'

if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $mais = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    if ($Ensaio) { $mais += '-Ensaio' }; if ($SemTrava) { $mais += '-SemTrava' }
    try { Start-Process powershell.exe -Verb RunAs -ArgumentList $mais } catch { 'O Windows não deu permissão de administrador. Nada mudou.'; Start-Sleep 5 }
    exit
}

function Get-PresentMon {
    Get-ChildItem "$env:ProgramData\TheKOS\bin\3\PresentMon" -Filter 'PresentMon*.exe' -ErrorAction SilentlyContinue | Sort-Object Name -Descending |
        Where-Object { (New-Object Security.Principal.NTAccount((Get-Acl $_.FullName).Owner)).Translate([Security.Principal.SecurityIdentifier]).Value -in 'S-1-5-18', 'S-1-5-32-544' } |
        Select-Object -First 1 -ExpandProperty FullName
}

# Devolve o que o teste mudou. Pode rodar mais de uma vez. $true = tudo de volta.
function Restore-Tudo {
    if (-not (Test-Path $marca)) { return $true }
    $tinha = (Get-Content $marca -TotalCount 1) -eq 'diario existia'
    $saida = & $driver default
    if ($LASTEXITCODE -ne 0) { Write-Host "A NVIDIA não devolveu o ajuste do programa de teste: $saida"; return $false }
    if (-not $tinha -and (Test-Path $diario) -and @((Get-Content $diario -Raw | ConvertFrom-Json).Profiles.PSObject.Properties).Count -eq 0) { Remove-Item $diario }
    Remove-Item $marca
    return $true
}

function Wait-Bench { foreach ($p in Get-Process KosBenchLatencia -ErrorAction SilentlyContinue) { $null = $p.CloseMainWindow(); $null = $p.WaitForExit(60000) } } # pede para fechar e espera; nunca à força

if ($Vigia) {
    try { (Get-Process -Id $Vigia -ErrorAction Stop).WaitForExit() } catch { } # já fechou: segue e devolve
    Wait-Bench
    if (Test-Path $marca) { $null = Restore-Tudo }
    exit
}

Add-Type @'
using System; using System.Runtime.InteropServices; using System.Threading;
public static class KosTela {
    delegate uint Chamada(IntPtr c, uint t, IntPtr s);
    [StructLayout(LayoutKind.Sequential)] struct Param { public Chamada F; public IntPtr C; }
    [DllImport("powrprof.dll")] static extern uint PowerSettingRegisterNotification(ref Guid g, uint f, ref Param p, out IntPtr h);
    [DllImport("powrprof.dll")] static extern uint PowerSettingUnregisterNotification(IntPtr h);
    [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint f);
    static Chamada _f;
    /// 0 = o Windows apagou a tela, 1 = ligada, 2 = escurecida, -1 = não disse. Um monitor desligado no botão também dá 1.
    public static int Estado() {
        int r = -1; _f = (c, t, s) => { r = Marshal.ReadInt32(s, 20); return 0; };
        var p = new Param { F = _f }; var g = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"); IntPtr h;
        if (PowerSettingRegisterNotification(ref g, 2, ref p, out h) != 0) return -1;
        for (int i = 0; i < 50 && r < 0; i++) Thread.Sleep(20);
        PowerSettingUnregisterNotification(h); return r;
    }
    delegate bool Cada(IntPtr m, IntPtr d, IntPtr r, IntPtr p);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Fisico { public IntPtr H; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string N; }
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr a, IntPtr b, Cada c, IntPtr d);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] Fisico[] a);
    [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte c, IntPtr t, out uint v, out uint x);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(IntPtr h);
    /// Algum monitor respondeu pelo cabo que está em espera ou desligado (e nenhum que está ligado).
    public static bool DizDesligado() {
        bool ligado = false, desligado = false;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, d, r, p) => {
            var a = new Fisico[1]; uint v, x;
            if (GetPhysicalMonitorsFromHMONITOR(m, 1, a)) { if (GetVCPFeatureAndVCPFeatureReply(a[0].H, 0xD6, IntPtr.Zero, out v, out x)) { if ((v & 0xFF) == 1) ligado = true; else if ((v & 0xFF) > 1) desligado = true; } DestroyPhysicalMonitor(a[0].H); }
            return true; }, IntPtr.Zero);
        return desligado && !ligado;
    }
}
'@

# $null = há um monitor ligado; senão, o motivo.
function Get-MotivoTela {
    if ([KosTela]::Estado() -eq 0) { return 'o Windows apagou a tela' }
    if (-not @(Get-CimInstance -Namespace root\wmi -ClassName WmiMonitorID -ErrorAction SilentlyContinue | Where-Object Active).Count) { return 'o Windows não encontrou nenhum monitor ligado no cabo' }
    if ([KosTela]::DizDesligado()) { return 'o monitor respondeu que está desligado ou em espera' }
}

# Uma janela de aviso que some sozinha: ninguém na frente do PC não trava nada. 1 = OK.
function Show-Aviso([string]$texto, [int]$segundos, [int]$tipo) { (New-Object -ComObject WScript.Shell).Popup($texto, $segundos, $titulo, $tipo + 0x10000) }
function Exit-Sem([string]$porque) { Write-Host "`n$porque"; if (-not $Ensaio) { $null = Show-Aviso $porque 20 48 }; exit 2 }

# Uma rodada: abre o teste, espera assentar, captura e deixa o teste fechar sozinho.
function Measure-Rodada([int]$carga, [int]$seg, [string]$csv, [string]$opcoes) {
    # Sem console: um console novo cobriria a tela, um escondido esconde também a janela do teste, e o desta janela o fecharia à força junto com ela.
    $i = New-Object Diagnostics.ProcessStartInfo $bench, "--mode windowed --load $carga --seconds $($seg + 6)"
    $i.UseShellExecute = $false; $i.CreateNoWindow = $true; $i.RedirectStandardOutput = $true
    $p = [Diagnostics.Process]::Start($i)
    Start-Sleep 3
    $arg = "--process_name KosBenchLatencia.exe --output_file `"$csv`" --timed $seg --terminate_after_timed --no_console_stats --no_track_input --stop_existing_session --session_name $sessao $opcoes"
    $m = Start-Process $presentMon -ArgumentList $arg -PassThru -WindowStyle Hidden
    $null = $m.Handle
    if (-not $m.WaitForExit(($seg + 30) * 1000)) { $null = Start-Process $presentMon -ArgumentList "--terminate_existing_session --session_name $sessao" -WindowStyle Hidden -PassThru -Wait }
    if (-not $p.WaitForExit(60000)) { Wait-Bench }
    if ($p.HasExited) { $p.StandardOutput.ReadToEnd() | Set-Content "$csv.bench.txt" }
    $r = [pscustomobject]@{ Quadros = 0; NaTela = 0; Fps = 0.0; Latencia = $null; P95 = $null; Modo = '' }
    if (-not (Test-Path $csv)) { return $r }
    $linhas = @(Import-Csv $csv)
    if (-not $linhas.Count) { return $r }
    $inv = [Globalization.CultureInfo]::InvariantCulture; $n = 0.0
    $tempo = 0.0; $lat = New-Object Collections.Generic.List[double]
    foreach ($l in $linhas) {
        $quadro = if ($null -ne $l.FrameTime) { $l.FrameTime } else { $l.MsBetweenPresents }
        if ([double]::TryParse($quadro, 'Float', $inv, [ref]$n)) { $tempo += $n }
        # Do início do quadro até a tela: direto (DisplayLatency) ou somado (trabalho da CPU até entregar + da entrega até a tela).
        if ($Ensaio) { if ([double]::TryParse($quadro, 'Float', $inv, [ref]$n) -and $n -gt 0) { $lat.Add($n) } }
        elseif ($null -ne $l.DisplayLatency) { if ([double]::TryParse($l.DisplayLatency, 'Float', $inv, [ref]$n) -and $n -gt 0) { $lat.Add($n) } }
        else { $antes = 0.0; if ([double]::TryParse($l.MsUntilDisplayed, 'Float', $inv, [ref]$n) -and $n -gt 0 -and [double]::TryParse($l.MsCPUBusy, 'Float', $inv, [ref]$antes)) { $lat.Add($n + $antes) } }
    }
    $lat.Sort()
    $r.Quadros = $linhas.Count; $r.NaTela = $lat.Count
    if ($tempo -gt 0) { $r.Fps = 1000 * $linhas.Count / $tempo }
    if ($lat.Count -ge 100) { $r.Latencia = $lat[[int]($lat.Count * 0.5)]; $r.P95 = $lat[[int]($lat.Count * 0.95)] }
    $r.Modo = "$(($linhas | Group-Object PresentMode | Sort-Object Count -Descending | Select-Object -First 1).Name)"
    $r
}

# ---------- antes de mudar qualquer coisa ----------
Write-Host "$titulo`n"
if (-not $Ensaio -and ($motivo = Get-MotivoTela)) { Exit-Sem "O monitor está desligado: $motivo.`n`nNada foi mudado. Ligue o monitor e abra este atalho de novo." }
$presentMon = Get-PresentMon
if (-not $presentMon) { Exit-Sem 'Não achei o PresentMon do KOS (C:\ProgramData\TheKOS\bin\3\PresentMon). Nada foi mudado.' }
foreach ($f in $bench, $driver) { if (-not (Test-Path $f)) { Exit-Sem "Falta um arquivo do teste: $f. Nada foi mudado." } }
if (Get-Process KosBenchLatencia -ErrorAction SilentlyContinue) { Exit-Sem 'O teste já está aberto. Espere ele acabar. Nada foi mudado.' }

$vez = New-Object Threading.Mutex($false, 'Local\KosTrabalhoPesado'); $minha = $false
$ok = $false; $interrompido = $true; $pasta = $null; $semLatencia = $null
try {
    if (-not $SemTrava) {
        try { $minha = $vez.WaitOne(0) } catch [Threading.AbandonedMutexException] { $minha = $true }
        if (-not $minha) { $interrompido = $false; Exit-Sem 'O PC está ocupado com outro trabalho pesado do KOS, e isso estragaria a medição. Nada foi mudado. Tente de novo daqui a pouco.' }
    }
    if (-not (Restore-Tudo)) { $interrompido = $false; Exit-Sem 'Um teste anterior parou no meio e o ajuste da NVIDIA do programa de teste ainda não voltou. Nada novo foi feito.' }
    $minutos = [math]::Ceiling((2 * $Rodadas + 1) * ($Segundos + 10) / 60)
    if (-not $Ensaio) {
        $r = Show-Aviso ("Este teste mede quanto tempo um quadro leva até aparecer na tela.`n`n1. Feche jogos e programas pesados.`n2. Clique em OK.`n3. Uma janela colorida vai abrir e fechar $(2 * $Rodadas + 1) vezes. Não mexa no mouse nem no teclado.`n4. Em cerca de $minutos minutos aparece um aviso de que acabou.`n`nPara desistir, clique em Cancelar.") 120 (1 + 64)
        if ($r -ne 1) { $interrompido = $false; Exit-Sem 'Teste cancelado. Nada foi mudado.' }
    }
    $null = [KosTela]::SetThreadExecutionState([uint32]2147483651) # a tela não apaga durante o teste; acaba com este processo
    $pasta = "$aqui\resultados\$(if ($Ensaio) { 'ensaio' } else { 'latencia' })-$(Get-Date -Format 'yyyy-MM-dd-HHmm')"
    $null = New-Item -ItemType Directory -Force $pasta

    # Primeiro, sem mudar nada: dá para medir a tela? E qual carga ocupa a placa de vídeo como um jogo a uns 120 FPS?
    Write-Host 'Preparando...'
    $carga = 400
    $semTela = '--no_track_display --no_track_gpu' # só o tempo entre quadros
    $k = 0
    foreach ($opcoes in $(if ($Ensaio) { $semTela } else { '--v2_metrics', '--no_track_gpu' })) { $prova = Measure-Rodada $carga 5 "$pasta\prova-$((++$k)).csv" $opcoes; if ($null -ne $prova.Latencia) { break } }
    if ($null -eq $prova.Latencia) { $semLatencia = $prova; $prova = Measure-Rodada $carga 5 "$pasta\prova-sem-tela.csv" $semTela }
    if (-not $prova.Quadros) { throw 'O PresentMon não viu nenhum quadro do teste, nem sem medir a tela.' }
    $texto = @("KOS: medição de latência, $(Get-Date -Format 'dd/MM/yyyy HH:mm')")
    if ($Ensaio) { $texto += 'ENSAIO: monitor desligado, sem medir a tela. Os números abaixo são só o tempo entre quadros e NÃO são latência.' }
    if ($semLatencia -and -not $Ensaio) {
        $interrompido = $false
        $texto += '', 'RESULTADO: neste Windows, mesmo com o monitor ligado, o PresentMon não informa quando o quadro aparece na tela.', "Quadros vistos: $($prova.Quadros). Com tempo até a tela: $($semLatencia.NaTela).", 'Sem isso não há latência de verdade para comparar. Nada foi mudado.'
    }
    else {
        $carga = [int][math]::Min(20000, [math]::Max(50, $carga * $prova.Fps / 120))
        # O vigia começa antes da primeira mudança, com console próprio: fechar esta janela não o fecha.
        $null = Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Vigia', $PID
        Set-Content $marca $(if (Test-Path $diario) { 'diario existia' } else { 'diario nao existia' })
        $res = @()
        for ($i = 0; $i -lt 2 * $Rodadas; $i++) {
            $ligado = ($i % 4) -in 1, 2 # desligado, ligado, ligado, desligado...: o aquecimento da placa pesa igual nos dois
            if (-not $Ensaio -and ($motivo = Get-MotivoTela)) { throw "O monitor foi desligado no meio do teste: $motivo." }
            Write-Host ("Rodada {0} de {1}..." -f ($i + 1), (2 * $Rodadas))
            $saida = & $driver $(if ($ligado) { 'on' } else { 'default' })
            if ($LASTEXITCODE -ne 0) { throw "A NVIDIA recusou o ajuste: $saida" }
            $m = Measure-Rodada $carga $Segundos "$pasta\rodada-$($i + 1)-$(if ($ligado) { 'ligado' } else { 'padrao' }).csv" $opcoes
            if ($null -eq $m.Latencia) { throw "A rodada $($i + 1) não teve quadros suficientes na tela ($($m.NaTela) de $($m.Quadros))." }
            $res += [pscustomobject]@{ Ligado = $ligado; Lat = $m.Latencia; P95 = $m.P95; Fps = $m.Fps; Modo = $m.Modo }
        }
        $a = @($res | Where-Object { -not $_.Ligado }); $b = @($res | Where-Object Ligado)
        $ma = $a | Measure-Object Lat -Average -Minimum -Maximum; $mb = $b | Measure-Object Lat -Average -Minimum -Maximum
        $dif = $mb.Average - $ma.Average
        # Só conta como mudança se nenhuma rodada de um lado cair na faixa do outro, e por meio milissegundo ou mais.
        $separado = $mb.Maximum -lt $ma.Minimum -or $mb.Minimum -gt $ma.Maximum
        $frase = if (-not $separado -or [math]::Abs($dif) -lt 0.5) { 'não mudou nada (a diferença cabe na variação entre as rodadas)' }
                 elseif ($dif -lt 0) { 'BAIXOU a latência em {0:n1} ms ({1:n0} %)' -f -$dif, (-100 * $dif / $ma.Average) } else { 'AUMENTOU a latência em {0:n1} ms ({1:n0} %)' -f $dif, (100 * $dif / $ma.Average) }
        $texto += '', "RESULTADO: a baixa latência da NVIDIA $frase.", '',
            ('Padrão:  {0:n1} ms do início do quadro até a tela (de {1:n1} a {2:n1}), {3:n0} FPS' -f $ma.Average, $ma.Minimum, $ma.Maximum, ($a | Measure-Object Fps -Average).Average),
            ('Ligado:  {0:n1} ms do início do quadro até a tela (de {1:n1} a {2:n1}), {3:n0} FPS' -f $mb.Average, $mb.Minimum, $mb.Maximum, ($b | Measure-Object Fps -Average).Average), '',
            'Vale para um programa DirectX 11 em janela, com a placa de vídeo no limite. Não inclui o mouse nem o próprio monitor, e não diz nada de DirectX 12, Vulkan ou Reflex.', '', 'Rodadas:'
        $k = 0; foreach ($x in $res) { $k++; $texto += ('{0}. {1,-7} mediana {2,6:n2} ms, 95 % até {3,6:n2} ms, {4,4:n0} FPS, {5}' -f $k, $(if ($x.Ligado) { 'ligado' } else { 'padrão' }), $x.Lat, $x.P95, $x.Fps, $x.Modo) }
        $interrompido = $false
    }
    $ok = $true
}
catch { $interrompido = $false; $texto = @($texto) + '', "O TESTE PAROU: $($_.Exception.Message)" }
finally {
    # Também com Ctrl+C. Se a janela for fechada no X, quem faz isto é o vigia.
    Wait-Bench
    $voltou = Restore-Tudo
    if ($pasta) {
        if ($interrompido) { $texto = @($texto) + '', 'O teste foi interrompido antes do fim.' }
        $texto += '', $(if ($voltou) { 'Tudo o que o teste mudou voltou ao que era.' } else { 'ATENÇÃO: o ajuste da NVIDIA do programa de teste (KosBenchLatencia.exe) não voltou. Ele não afeta nenhum jogo. Abra o atalho de novo para tentar outra vez.' })
        $texto | Set-Content "$pasta\resultado.txt" -Encoding UTF8
    }
    if ($minha) { $vez.ReleaseMutex() }; $vez.Dispose()
}
Write-Host ("`n" + ($texto -join "`n"))
if (-not $Ensaio) {
    $null = Show-Aviso ("$(if ($ok) { 'ACABOU. Pode usar o PC.' } else { 'O teste parou antes do fim. Pode usar o PC.' })`n`n" + (($texto | Select-Object -Skip 1 -First 6) -join "`n") + "`n`nO resultado ficou em:`n$pasta\resultado.txt") 600 64
    if ($pasta) { Start-Process notepad.exe "`"$pasta\resultado.txt`"" }
}
exit $(if ($ok) { 0 } else { 1 })
