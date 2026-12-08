using KosToolbox.Core.Latency;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Latency › Bufferbloat (ping idle and under the user's own download/upload).</summary>
public static partial class Txt
{
    public static string BloatNote => L("Bufferbloat is the lag a full connection adds: while something downloads or uploads, your packets wait in an over-long queue in the router or modem, and games and calls stutter. This test pings your router and a public server every 250 ms for 20 seconds per step. It sends nothing else and downloads nothing: you load the connection yourself. 1. Idle: stop downloads and streams, press Idle. 2. Start a big download (a game update, a speed test's download in the browser), press Download while it runs. 3. Optionally start an upload (a speed test's upload, a large file to the cloud) and press Upload.",
        "Bufferbloat é o atraso que uma conexão cheia adiciona: enquanto algo baixa ou envia, seus pacotes esperam numa fila longa demais no roteador ou no modem, e jogos e chamadas engasgam. Este teste faz ping no seu roteador e num servidor público a cada 250 ms, por 20 segundos em cada etapa. Ele não envia nem baixa mais nada: quem carrega a conexão é você. 1. Ocioso: pare downloads e streams e clique em Ocioso. 2. Comece um download grande (uma atualização de jogo, o download de um teste de velocidade no navegador) e clique em Download enquanto ele roda. 3. Se quiser, comece um upload (o upload de um teste de velocidade, um arquivo grande para a nuvem) e clique em Upload.");
    public static string BloatHostLabel => L("Public server", "Servidor público");
    public static string BloatIdle => L("Idle", "Ocioso");
    public static string BloatDownload => "Download";
    public static string BloatUpload => "Upload";
    public static string BloatStop => L("Stop", "Parar");
    public static string BloatResults => L("Results", "Resultados");
    public static string BloatAdvice => L("What to do", "O que fazer");
    public static string BloatNoRouter => L("No router found: only the public server is pinged.", "Nenhum roteador encontrado: só o servidor público recebe ping.");
    public static string BloatWaiting => L("Press Idle with nothing else using the connection.", "Clique em Ocioso sem nada mais usando a conexão.");
    public static string BloatNeedIdle => L("Measure Idle first: the grade compares each loaded step with it.", "Meça Ocioso primeiro: a nota compara cada etapa com carga com ele.");
    public static string BloatPhaseName(BloatPhase p) => p switch { BloatPhase.Idle => L("Idle", "Ocioso"), BloatPhase.Download => "Download", _ => "Upload" };
    public static string BloatRunning(BloatPhase p, int done, int of) => L($"{BloatPhaseName(p)}: {done} of {of} pings…", $"{BloatPhaseName(p)}: {done} de {of} pings…");
    public static string BloatPhaseDone(BloatPhase p) => p switch
    {
        BloatPhase.Idle => L("Idle measured. Now start a big download and press Download while it runs.", "Ocioso medido. Agora comece um download grande e clique em Download enquanto ele roda."),
        BloatPhase.Download => L("Download measured. Optionally start an upload and press Upload.", "Download medido. Se quiser, comece um upload e clique em Upload."),
        _ => L("Upload measured.", "Upload medido."),
    };
    public static string BloatNoReply(string host) => L($"{host} didn't answer a single ping: the server, the router or a firewall (KOS Firewall included) blocks ping (ICMP) for this program. Try another public server, or allow the KOS Toolbox in the firewall.",
        $"{host} não respondeu a nenhum ping: o servidor, o roteador ou um firewall (o KOS Firewall incluído) bloqueia o ping (ICMP) para este programa. Tente outro servidor público ou permita o KOS Toolbox no firewall.");
    public static string BloatStopped => L("Stopped: that step wasn't kept.", "Parado: essa etapa não foi guardada.");
    public static string BloatResolveFailed(string host, string error) => L($"{host} couldn't be resolved: {error}", $"Não foi possível resolver {host}: {error}");
    public static string BloatPhaseValue(BloatStats internet, BloatStats? router, double downMbps, double upMbps) =>
        L($"Internet {Ms(internet.MedianMs)} (95 %: {Ms(internet.P95Ms)}), {internet.LossPercent:0.#} % lost", $"Internet {Ms(internet.MedianMs)} (95 %: {Ms(internet.P95Ms)}), {internet.LossPercent:0.#} % perdidos")
        + (router is { } r ? L($" · router {Ms(r.MedianMs)} (95 %: {Ms(r.P95Ms)})", $" · roteador {Ms(r.MedianMs)} (95 %: {Ms(r.P95Ms)})") : "")
        + L($" · traffic {downMbps:0.#} Mbps down, {upMbps:0.#} Mbps up", $" · tráfego {downMbps:0.#} Mbps de download, {upMbps:0.#} Mbps de upload");
    static string Ms(double? v) => v is { } x ? $"{x:0.0} ms" : L("no reply", "sem resposta");
    public static string GradeName(BloatGrade g) => g == BloatGrade.APlus ? "A+" : g.ToString();
    public static string BloatGradeValue(BloatGrade g, double? added) => added is { } a
        ? L($"{GradeName(g)} (+{a:0} ms under load)", $"{GradeName(g)} (+{a:0} ms com carga)")
        : L($"{GradeName(g)} (no reply under load)", $"{GradeName(g)} (sem resposta com carga)");
    public static string BloatGradeLabel(BloatPhase p) => L($"Grade, {BloatPhaseName(p).ToLowerInvariant()}", $"Nota, {BloatPhaseName(p).ToLowerInvariant()}");
    public static string BloatNotLoaded(BloatPhase p, double mbps) => L($"The {BloatPhaseName(p).ToLowerInvariant()} moved only {mbps:0.#} Mbps: the connection wasn't loaded, so this step says nothing. Start the {BloatPhaseName(p).ToLowerInvariant()} first, then press the button while it runs.",
        $"O {BloatPhaseName(p).ToLowerInvariant()} moveu só {mbps:0.#} Mbps: a conexão não estava carregada, então esta etapa não diz nada. Comece o {BloatPhaseName(p).ToLowerInvariant()} primeiro e clique no botão enquanto ele roda.");
    public static string BloatGood => L("Your connection keeps its latency under load: nothing to fix.", "Sua conexão mantém a latência com carga: nada a corrigir.");
    public static string BloatFix => L("Turn on SQM (Smart Queue Management, with cake or fq_codel) or the router's own QoS / bandwidth control, set to about 85–95 % of the speeds you really get, then test again. Routers without it can often get it from a firmware update or OpenWrt; a modem in bridge mode behind such a router works too. Prioritising your PC in QoS doesn't fix bufferbloat by itself: the queue has to be kept short.",
        "Ligue o SQM (Smart Queue Management, com cake ou fq_codel) ou o QoS / controle de banda do próprio roteador, ajustado para cerca de 85–95 % das velocidades que você realmente tem, e teste de novo. Roteadores sem isso muitas vezes ganham o recurso com uma atualização de firmware ou com o OpenWrt; um modem em modo bridge atrás de um roteador assim também funciona. Priorizar o PC no QoS não resolve o bufferbloat sozinho: a fila precisa ficar curta.");
    public static string BloatLocal => L("The ping to your router rose too: the queue is on the link between this PC and the router. Use a cable instead of Wi-Fi, or a less crowded Wi-Fi channel, and check the network card's settings.",
        "O ping para o roteador também subiu: a fila está no link entre este PC e o roteador. Use cabo em vez de Wi-Fi, ou um canal de Wi-Fi menos congestionado, e confira as configurações da placa de rede.");
}
