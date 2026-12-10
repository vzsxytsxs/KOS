namespace KosToolbox.Core.Text;

/// <summary>Texts for the Latency page (DPC/ISR per driver, timer delay, hard pagefaults).</summary>
public static partial class Txt
{
    public static string PageLatency => L("Latency", "Latência");
    public static string PageLatencySubtitle => L("How long drivers hold the processor (DPC and ISR), interrupt to thread latency and hard pagefaults.", "Quanto tempo os drivers prendem o processador (DPC e ISR), a latência da interrupção até a thread e as falhas de página graves.");
    public static string LatencyNote => L("Start, then use the PC as you normally do for a few minutes (play, listen to music, watch a video) and come back. Measuring only reads: nothing is changed. It keeps running on other pages and stops with Stop or when the toolbox closes.",
        "Clique em Iniciar e use o PC como de costume por alguns minutos (jogue, ouça música, assista a um vídeo) e volte. Medir só lê: nada é mudado. A medição continua em outras páginas e para com Parar ou quando o Toolbox fecha.");
    public static string LatencyNeedsAdmin => L("Measuring uses a kernel trace, which only an administrator can start.", "A medição usa um rastreamento do kernel, que só um administrador pode iniciar.");
    public static string LatencyStart => L("Start", "Iniciar");
    public static string LatencyNothingYet => L("Nothing measured yet. Press Start and use the PC as you normally do.", "Nada medido ainda. Aperte Iniciar e use o PC como de costume.");
    public static string LatencyAllColumns => L("All columns", "Todas as colunas");
    public static string LatencyFewerColumns => L("Fewer columns", "Menos colunas");
    public static string HowItWorks => L("How this test works", "Como este teste funciona");
    public static string LatencyStop => L("Stop", "Parar");
    public static string LatencyTimer => L("Interrupt to thread", "Interrupção até a thread");
    public static string LatencyDpc => L("Highest DPC", "Maior DPC");
    public static string LatencyIsr => L("Highest ISR", "Maior ISR");
    public static string LatencyFaults => L("Hard pagefaults", "Falhas de página graves");
    public static string LatencyTimerTip => L("How long a top-priority thread waited to run after the clock interrupt that expired its timer: the wait audio and games get on top of their own work.",
        "Quanto tempo uma thread de prioridade máxima esperou para rodar depois da interrupção do relógio que venceu o timer dela: a espera que áudio e jogos têm além do próprio trabalho.");
    public static string LatencyDpcTip => L("Deferred procedure call: work a driver does at high priority after its device interrupts. While it runs, no program runs on that processor.",
        "Deferred procedure call (chamada de procedimento adiada): trabalho que um driver faz em alta prioridade depois que o dispositivo dele interrompe. Enquanto roda, nenhum programa roda naquele processador.");
    public static string LatencyIsrTip => L("Interrupt service routine: a driver's first response to its device's interrupt, above everything else on that processor.",
        "Interrupt service routine (rotina de serviço de interrupção): a primeira resposta de um driver à interrupção do dispositivo dele, acima de tudo naquele processador.");
    public static string LatencyFaultsTip => L("Memory a program needed that had to be read back from disk (page file or the program's own files). Many while playing mean too little free memory.",
        "Memória de que um programa precisou e que teve de ser lida de volta do disco (arquivo de paginação ou os arquivos do próprio programa). Muitas durante o jogo indicam pouca memória livre.");
    public static string LatencyDrivers => "Drivers";
    public static string LatencyCpus => L("Processors", "Processadores");
    public static string LatencyProcesses => L("Hard pagefaults by process", "Falhas de página graves por processo");
    public static string ColDriver => "Driver";
    public static string ColRunsOn => L("Runs on CPU", "Roda na CPU");
    public static string ColProcessor => L("Processor", "Processador");
    public static string ColIsrs => "ISRs";
    public static string ColIsrMax => L("Highest ISR", "Maior ISR");
    public static string ColIsrTotal => L("ISR total", "Total de ISR");
    public static string ColDpcs => "DPCs";
    public static string ColDpcMax => L("Highest DPC", "Maior DPC");
    public static string ColDpcTotal => L("DPC total", "Total de DPC");
    public static string ColProcess => L("Process", "Processo");
    public static string ColHardFaults => L("Hard pagefaults", "Falhas de página graves");
    public static string LatencyGood => L("No driver ran for 1 ms or more at a time, and threads ran soon after their interrupt: nothing here points to audio dropouts or stutter.",
        "Nenhum driver rodou por 1 ms ou mais de uma vez, e as threads rodaram logo depois da interrupção: nada aqui aponta para falhas de áudio ou engasgos.");
    public static string LatencyTooShort => L("Keep it running for a few minutes while you use the PC: short spikes only show up over time.", "Deixe rodando por alguns minutos enquanto usa o PC: picos curtos só aparecem com o tempo.");
    public static string LatencyNoDriverNames => L("Windows didn't give the drivers' addresses, so DPCs and ISRs can't be tied to drivers. The processor totals are still right.",
        "O Windows não informou os endereços dos drivers, então os DPCs e ISRs não podem ser ligados a drivers. Os totais por processador continuam certos.");
    public static string LatencyNoFaults => L("None so far.", "Nenhuma até agora.");
    public static string LatencyElapsed(TimeSpan t, bool running) => L($"{(running ? "Measuring for" : "Measured for")} {t:hh\\:mm\\:ss}", $"{(running ? "Medindo há" : "Medido por")} {t:hh\\:mm\\:ss}");
    public static string Microseconds(double us) => $"{us:N0} µs";
    public static string Milliseconds(double ms) => $"{ms:N1} ms";
    public static string LatencyAverage(double us) => L($"average {us:N0} µs", $"média {us:N0} µs");
    public static string LatencyFaultsTop(string process) => L($"most: {process}", $"mais: {process}");
    public static string LatencySlowDriver(string driver, double us) => L($"{driver} ran for {us:N0} µs at once. From 1 ms (1,000 µs) on, a driver can cause audio dropouts, stutter and input lag: update or roll back the driver of the device that uses it, or disable that device to test.",
        $"{driver} rodou por {us:N0} µs de uma vez. A partir de 1 ms (1.000 µs), um driver pode causar falhas de áudio, engasgos e atraso de entrada: atualize ou reverta o driver do dispositivo que o usa, ou desative esse dispositivo para testar.");
    public static string LatencySlowTimer(double us) => L($"A top-priority thread waited up to {us:N0} µs to run after its interrupt, though no single driver ran for 1 ms: many short DPCs and ISRs together, or a power-saving processor waking up, can delay audio and games.",
        $"Uma thread de prioridade máxima esperou até {us:N0} µs para rodar depois da interrupção, embora nenhum driver sozinho tenha rodado por 1 ms: muitos DPCs e ISRs curtos juntos, ou um processador acordando da economia de energia, podem atrasar áudio e jogos.");
    public static string LatencyStartFailed(string message) => L($"The measurement couldn't start: {message}", $"Não foi possível iniciar a medição: {message}");

    // ---------- "Why does it stutter" report (DPC/ISR tab) ----------
    public static string StutterSave => L("Save stutter report…", "Salvar relatório de engasgos…");
    public static string StutterSaveTip => L("Writes a file to share for help: the drivers and processes that stand out, this measurement and a fresh What's slow sample. User and PC names, user folders, serial numbers, IP and MAC addresses and e-mail addresses are taken out.",
        "Grava um arquivo para compartilhar ao pedir ajuda: os drivers e processos que se destacam, esta medição e uma amostra nova de O que está lento. Nomes de usuário e do PC, pastas de usuário, números de série, endereços IP e MAC e endereços de e-mail são retirados.");
    public static string StutterTitle => L("Why does it stutter: KOS report", "Por que engasga: relatório do KOS");
    public static string StutterPrivacy => L("Personal data was taken out before saving: user and PC names, user folders, serial numbers, IP and MAC addresses and e-mail addresses read as <user>, <pc>, <serial>, <ip>, <mac> and <email>.",
        "Dados pessoais foram retirados antes de salvar: nomes de usuário e do PC, pastas de usuário, números de série, endereços IP e MAC e endereços de e-mail aparecem como <user>, <pc>, <serial>, <ip>, <mac> e <email>.");
    public static string StutterVerdict => L("Verdict", "Veredito");
    public static string StutterDrivers => L("Suspicious drivers", "Drivers suspeitos");
    public static string StutterProcesses => L("Suspicious processes", "Processos suspeitos");
    public static string StutterMeasurement => L("DPC / ISR measurement", "Medição de DPC / ISR");
    public static string StutterDisksMemory => L("Disks and memory (3 s sample)", "Discos e memória (amostra de 3 s)");
    public static string StutterNoSlowDriver => L("No driver ran for 1 ms or more at a time.", "Nenhum driver rodou por 1 ms ou mais de uma vez.");
    public static string StutterNoProcess => L("No process stands out: none is frozen, none hung often and no hard pagefaults were counted.", "Nenhum processo se destaca: nenhum está travado, nenhum travou com frequência e nenhuma falha de página grave foi contada.");
    public static string StutterNotResponding => L("not responding now (Windows marks its window as hung).", "sem resposta agora (o Windows marca a janela dele como travada).");
    public static string StutterHeader(DateTime at, string windows, TimeSpan measured) => L($"Made {at:yyyy-MM-dd HH:mm} · Windows {windows} · measured for {measured:hh\\:mm\\:ss}", $"Feito em {at:yyyy-MM-dd HH:mm} · Windows {windows} · medido por {measured:hh\\:mm\\:ss}");
    public static string StutterDriverDpc(double us, long count) => L($"a DPC ran for {us:N0} µs at once ({count:N0} DPCs). From 1 ms a driver can cause audio dropouts, stutter and input lag.",
        $"um DPC rodou por {us:N0} µs de uma vez ({count:N0} DPCs). A partir de 1 ms um driver pode causar falhas de áudio, engasgos e atraso de entrada.");
    public static string StutterDriverIsr(double us, long count) => L($"an ISR ran for {us:N0} µs at once ({count:N0} ISRs). From 1 ms a driver can cause audio dropouts, stutter and input lag.",
        $"um ISR rodou por {us:N0} µs de uma vez ({count:N0} ISRs). A partir de 1 ms um driver pode causar falhas de áudio, engasgos e atraso de entrada.");
    public static string StutterHangsOften(int count) => L($"stopped responding {count} times in the last 30 days.", $"parou de responder {count} vezes nos últimos 30 dias.");
    public static string StutterHardFaults(long count) => L($"{count:N0} hard pagefaults while measuring (memory read back from disk; many while playing mean too little free memory).",
        $"{count:N0} falhas de página graves durante a medição (memória lida de volta do disco; muitas durante o jogo indicam pouca memória livre).");
    public static string StutterNoSample(string? error) => L($"The sample couldn't be taken{(error is null ? "." : $": {error}")}", $"Não foi possível fazer a amostra{(error is null ? "." : $": {error}")}");
    public static string StutterSaved(string file) => L($"Stutter report saved to {file}. Personal data was taken out; read it before sharing.", $"Relatório de engasgos salvo em {file}. Os dados pessoais foram retirados; leia antes de compartilhar.");

    // ---------- Mouse tab (report rate test) ----------
    public static string MouseNote => L("Measures the rate your mouse really sends reports at and how steady it is, from the raw input Windows receives. Move the mouse quickly in circles: a slow mouse sends fewer reports. Keep this window in front, because Windows lowers the raw input rate of background windows. Polling rate, sensor and USB port problems show as a lower rate or scattered intervals.",
        "Mede a taxa real com que o mouse envia relatórios e o quanto ela é estável, a partir da entrada bruta que o Windows recebe. Mova o mouse rápido em círculos: um mouse lento envia menos relatórios. Mantenha esta janela na frente, porque o Windows reduz a taxa de entrada bruta de janelas em segundo plano. Problemas de polling rate, sensor e porta USB aparecem como uma taxa menor ou intervalos dispersos.");
    public static string MouseCancel => L("Cancel", "Cancelar");
    public static string MouseMeasure => L("Measure", "Medir");
    public static string MouseCollect => L("Collect", "Coletar");
    public static string MouseLog => L("Log", "Registrar");
    public static string MouseLogStop => L("Stop (F2)", "Parar (F2)");
    public static string MouseSave => L("Save CSV…", "Salvar CSV…");
    public static string MouseLoad => L("Load CSV…", "Carregar CSV…");
    public static string MouseDistance => L("Distance (cm)", "Distância (cm)");
    public static string MouseCpi => "CPI";
    public static string MouseGraphLabel => L("Graph", "Gráfico");
    public static string MouseStyleLabel => L("Style", "Estilo");
    public static string MouseStats => L("Statistics", "Estatísticas");
    public static string MouseRangeStart => L("From point", "Do ponto");
    public static string MouseRangeEnd => L("to point", "ao ponto");
    public static string MouseHideOutliers => L("Hide stray points", "Ocultar pontos fora da curva");
    public static string MouseHideOutliersTip => L("Keeps the few extreme points out of the view so the line isn't flattened (the statistics still count them).", "Deixa os poucos pontos extremos fora da vista para a linha não ficar achatada (as estatísticas ainda os contam).");
    public static string MouseRecordingNoLive => L("Recording: nothing is drawn until it stops, so the screen doesn't delay the mouse reports. Press F2 or the button to stop.", "Gravando: nada é desenhado até parar, para a tela não atrasar os relatórios do mouse. Aperte F2 ou o botão para parar.");
    public static string MouseOutside(int count) => L($"{count:N0} point{(count == 1 ? "" : "s")} outside the view.", $"{count:N0} {(count == 1 ? "ponto" : "pontos")} fora da vista.");
    public static string MouseRangeNote(int from, int to, int of) => L($"Points {from:N0} to {to:N0} of {of:N0}.", $"Pontos {from:N0} a {to:N0} de {of:N0}.");
    public static string MouseMeasureTip => L("Measures the CPI: enter a distance, press Measure, then hold the left button, move the mouse exactly that far to the right along a ruler and release.",
        "Mede o CPI: digite uma distância, clique em Medir, segure o botão esquerdo, mova o mouse exatamente essa distância para a direita ao longo de uma régua e solte.");
    public static string MouseCollectTip => L("Press Collect, then hold the left button and move the mouse; releasing the button stops.", "Clique em Coletar, segure o botão esquerdo e mova o mouse; soltar o botão para.");
    public static string MouseLogTip => L("Records every report until you press F2 or Stop, without holding a button.", "Grava todos os relatórios até você apertar F2 ou Parar, sem segurar um botão.");
    public static string MouseIdle => L("Choose Collect, Log or Measure.", "Escolha Coletar, Registrar ou Medir.");
    public static string MouseArmedCollect => L("Hold the left button and move the mouse quickly in circles; release to stop.", "Segure o botão esquerdo e mova o mouse rápido em círculos; solte para parar.");
    public static string MouseCollecting => L("Collecting… release the left button to stop.", "Coletando… solte o botão esquerdo para parar.");
    public static string MouseMeasuring => L("Measuring… move the mouse to the end of the distance, then release.", "Medindo… mova o mouse até o fim da distância e solte.");
    public static string MouseLogging => L("Logging every report… press F2 or Stop to finish.", "Registrando todos os relatórios… aperte F2 ou Parar para terminar.");
    public static string MouseNothing => L("Nothing was recorded: move the mouse while recording.", "Nada foi gravado: mova o mouse enquanto grava.");
    public static string MouseDistanceInvalid => L("Enter the distance in centimeters (up to 200).", "Digite a distância em centímetros (até 200).");
    public static string MouseArmedMeasure(string cm) => L($"Hold the left button and move the mouse {cm} cm to the right in a straight line, then release.", $"Segure o botão esquerdo, mova o mouse {cm} cm para a direita em linha reta e solte.");
    public static string MouseMeasured(double cpi) => L($"About {cpi:N0} CPI (counts per inch). Measure again a few times and average if the result moves.", $"Cerca de {cpi:N0} CPI (contagens por polegada). Meça mais algumas vezes e tire a média se o resultado variar.");
    public static string MouseDone(int count) => L($"{count:N0} reports recorded.", $"{count:N0} relatórios gravados.");
    public static string MouseLoaded(int count, string file) => L($"{count:N0} reports loaded from {file}.", $"{count:N0} relatórios carregados de {file}.");
    public static string MouseSaved(string file) => L($"Saved to {file}.", $"Salvo em {file}.");

    // ---------- Timer tab (Sleep(1) precision) ----------
    public static string TimerNote => L("Times many Sleep(1) calls, the wait games use between frames and inputs. With the resolution left as is, it shows what a program that asks for nothing gets now; KOS Governor's timer resolution only reaches every program with \"Global timer resolution requests\" on. Choosing a resolution asks for it during the run only, to compare values: the best one gives an average closest to 1 ms with the smallest spread.",
        "Cronometra muitas chamadas Sleep(1), a espera que os jogos usam entre quadros e entradas. Com a resolução deixada como está, mostra o que um programa que não pede nada recebe agora; a resolução do timer do KOS Governor só chega a todos os programas com \"Pedidos globais de resolução do timer\" ligado. Escolher uma resolução a pede só durante a execução, para comparar valores: a melhor dá a média mais perto de 1 ms com a menor dispersão.");
    public static string TimerAsIs => L("As it is now (no request)", "Como está agora (sem pedido)");
    public static string TimerRun => L("Run", "Executar");
    public static string TimerRequestLabel => L("Resolution", "Resolução");
    public static string TimerCountLabel => L("Calls", "Chamadas");
    public static string TimerAxisCall => L("Call", "Chamada");
    public static string TimerRuns => L("Runs", "Execuções");
    public static string TimerNow(double current, double finest, double coarsest) => L($"Timer resolution now {current:0.####} ms (finest {finest:0.####} ms, coarsest {coarsest:0.####} ms).",
        $"Resolução do timer agora {current:0.####} ms (mais fina {finest:0.####} ms, mais grossa {coarsest:0.####} ms).");
    public static string TimerRunLabel(string request, double resolution) => L($"{request} · {resolution:0.####} ms in effect", $"{request} · {resolution:0.####} ms em vigor");
    public static string TimerRunValue(double mean, double min, double max, double std) => L($"average {mean:0.0000} ms ({mean - 1:+0.0000;-0.0000} ms), {min:0.0000}–{max:0.0000} ms, spread {std:0.0000} ms",
        $"média {mean:0.0000} ms ({mean - 1:+0.0000;-0.0000} ms), {min:0.0000}–{max:0.0000} ms, dispersão {std:0.0000} ms");

    // ---------- Ping tab (round trip, jitter and loss) ----------
    public static string PingNote => L("Pings a host at a steady pace (a lost reply is waited for up to 1 s) and graphs every round trip (white), the jitter, how much each reply changed from the previous one (grey), and each lost reply (a mark across the graph). Ping your router first: losses or spikes there come from the cable, Wi-Fi or the PC itself. Then a public server shows the route to the internet. Many game servers don't answer pings, so one that never replies isn't necessarily down.",
        "Faz ping num host em ritmo constante (uma resposta perdida é esperada por até 1 s) e mostra no gráfico cada ida e volta (branco), o jitter, quanto cada resposta mudou em relação à anterior (cinza), e cada resposta perdida (uma marca atravessando o gráfico). Faça ping no roteador primeiro: perdas ou picos ali vêm do cabo, do Wi-Fi ou do próprio PC. Depois, um servidor público mostra a rota até a internet. Muitos servidores de jogos não respondem a ping, então um que nunca responde não está necessariamente fora do ar.");
    public static string PingHostLabel => "Host";
    public static string PingIntervalLabel => L("Every", "A cada");
    public static string PingDurationLabel => L("For", "Por");
    public static string PingStart => L("Start", "Iniciar");
    public static string PingStop => L("Stop", "Parar");
    public static string PingStats => L("Statistics", "Estatísticas");
    public static string PingGraphX => L("Seconds", "Segundos");
    public static string PingGraphY => L("Round trip (ms)", "Ida e volta (ms)");
    public static string PingRouter => L("Router", "Roteador");
    public static string PingInvalidHost => L("Enter a host name or an IP address, without a port.", "Digite um nome de host ou um endereço IP, sem porta.");
    public static string PingRepliesLabel => L("Replies", "Respostas");
    public static string PingRoundTripLabel => L("Round trip", "Ida e volta");
    public static string PingJitterLabel => "Jitter";
    public static string PingRunning(string host, string address, int sent, int total) => L($"Pinging {host}{(host == address ? "" : $" ({address})")}: {sent} of {total}.", $"Ping em {host}{(host == address ? "" : $" ({address})")}: {sent} de {total}.");
    public static string PingDone(string host, int sent) => L($"Done: {sent} pings to {host}.", $"Pronto: {sent} pings para {host}.");
    public static string PingStopped(int sent) => L($"Stopped after {sent} pings.", $"Parado depois de {sent} pings.");
    public static string PingResolveFailed(string host, string message) => L($"{host} couldn't be resolved: {message}", $"Não foi possível resolver {host}: {message}");
    public static string PingReplies(int received, int sent, double lossPercent) => L($"{received} of {sent} · {lossPercent:0.#}% lost", $"{received} de {sent} · {lossPercent:0.#}% perdidos");
    public static string PingRoundTrip(double min, double avg, double max) => L($"min {min:0.0} ms · average {avg:0.0} ms · max {max:0.0} ms", $"mín. {min:0.0} ms · média {avg:0.0} ms · máx. {max:0.0} ms");
    public static string PingJitter(double avg, double max) => L($"average {avg:0.00} ms · max {max:0.0} ms", $"média {avg:0.00} ms · máx. {max:0.0} ms");
}
