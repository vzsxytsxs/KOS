namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Latency › A/B (measure → apply → measure) ----------
    public static string AbNote => L("Measures a tweak's effect: the chosen measurement runs several times, the option is applied once, the measurement runs the same number of times again, and the medians are compared. \"Better\" or \"worse\" only when the difference is beyond the run-to-run noise (95 %) and at least 2 %; otherwise \"no measurable difference\". Keep the PC as it is during the runs (same game, scene and settings). Only the tweaks that can change performance or latency are listed. One that needs a restart is measured across it: the runs before, the apply, a restart, then the Toolbox offers the runs after.",
        "Mede o efeito de um ajuste: a medição escolhida roda várias vezes, a opção é aplicada uma vez, a medição roda de novo o mesmo número de vezes, e as medianas são comparadas. \"Melhor\" ou \"pior\" só quando a diferença passa do ruído entre rodadas (95 %) e é de pelo menos 2 %; senão, \"nenhuma diferença mensurável\". Deixe o PC como está durante as rodadas (mesmo jogo, cena e configurações). Só os ajustes que podem mudar o desempenho ou a latência aparecem. Um que precisa reiniciar é medido através do reinício: as rodadas antes, a aplicação, um reinício, e então o Toolbox oferece as rodadas depois.");
    public static string AbContinue => L("Measure after the restart", "Medir depois do reinício");
    public static string AbDiscard => L("Discard the saved session", "Descartar a sessão salva");
    public static string AbRestartNow => L("Restart now", "Reiniciar agora");
    public static string AbPendingNotRestarted => L("Windows hasn't restarted since the option was applied: restart first, then measure after.", "O Windows não reiniciou desde que a opção foi aplicada: reinicie primeiro, depois meça.");
    public static string AbPendingOtherVersion => L("A saved A/B session is from another Toolbox version and can't be used: discard it.", "Uma sessão A/B salva é de outra versão do Toolbox e não pode ser usada: descarte-a.");
    public static string AbPendingCancelled => L("Cancelled: the saved session stays, measure after the restart again when ready.", "Cancelado: a sessão salva continua; meça depois do reinício de novo quando quiser.");
    public static string AbDiscarded => L("The saved A/B session was discarded. The tweak keeps its current state: restore the previous one from here or from its card.", "A sessão A/B salva foi descartada. O ajuste mantém o estado atual: restaure o anterior por aqui ou pelo cartão dele.");
    public static string AbPendingUnreadable(string why) => L($"A saved A/B session can't be used ({why}): discard it.", $"Uma sessão A/B salva não pode ser usada ({why}): descarte-a.");
    public static string AbPendingUnknownTweak(string id) => L($"The saved A/B session names a tweak this Toolbox doesn't have ({id}): discard it.", $"A sessão A/B salva cita um ajuste que este Toolbox não tem ({id}): descarte-a.");
    public static string AbPendingNotApplied(string now) => L($"After the restart the tweak reads \"{now}\", not the option the A/B applied: the runs after would measure something else. Discard the session and check the tweak.", $"Depois do reinício o ajuste lê \"{now}\", não a opção que o A/B aplicou: as rodadas depois mediriam outra coisa. Descarte a sessão e confira o ajuste.");
    public static string AbPendingWaiting(string tweak, string option, string before, DateTime applied) => L($"A/B of {tweak}: \"{before}\" → \"{option}\", applied {applied:g}. The runs before are saved; after a restart, measure after with the same settings.", $"A/B de {tweak}: \"{before}\" → \"{option}\", aplicado em {applied:g}. As rodadas antes estão salvas; depois de reiniciar, meça com as mesmas configurações.");
    public static string AbRestartToContinue(string tweak, string option) => L($"{tweak} is now \"{option}\" and takes effect after a restart. Restart Windows and open the Toolbox: Latency › A/B offers the runs after.", $"{tweak} agora está em \"{option}\" e vale depois de reiniciar. Reinicie o Windows e abra o Toolbox: Latência › A/B oferece as rodadas depois.");
    public static string AbRestoredRestart(string tweak, string now) => L($"{tweak}: {now}. Restart Windows for it to take effect.", $"{tweak}: {now}. Reinicie o Windows para valer.");
    public static string AbTweak => L("Tweak", "Ajuste");
    public static string AbOption => L("Apply", "Aplicar");
    public static string AbSource => L("Measure", "Medir");
    public static string AbProgram => L("Program", "Programa");
    public static string AbSeconds => L("Each run", "Cada rodada");
    public static string AbRuns => L("Runs (before and after)", "Rodadas (antes e depois)");
    public static string AbStart => L("Measure, apply, measure", "Medir, aplicar, medir");
    public static string AbCancel => L("Cancel", "Cancelar");
    public static string AbRestore => L("Restore the previous state", "Restaurar o estado anterior");
    public static string AbCopy => L("Copy evidence for the catalog", "Copiar evidência para o catálogo");
    public static string AbSourceWake => L("Thread wake: how late threads wake on every processor", "Despertar de threads: o atraso com que as threads acordam em cada processador");
    public static string AbMetricWakeP99 => L("Thread wake, 99 % of wakes within", "Despertar de threads, 99 % dentro de");
    public static string AbMetricWakeMean => L("Thread wake, average lateness", "Despertar de threads, atraso médio");
    public static string AbLabelWake(int wakes) => L($"thread wake, {wakes} per processor", $"despertar de threads, {wakes} por processador");
    public static string AbSourceTimer => L("Timer: Sleep(1) precision", "Timer: precisão do Sleep(1)");
    public static string AbSourceFrames => L("Frames: a game's FPS (PresentMon)", "Quadros: o FPS de um jogo (PresentMon)");
    public static string AbSourceDpc => L("DPC / ISR: the longest routine (administrator)", "DPC / ISR: a rotina mais longa (administrador)");
    public static string AbResults => L("Result", "Resultado");
    public static string AbMetric => L("Metric", "Métrica");
    public static string AbBefore => L("Before (median ± spread)", "Antes (mediana ± dispersão)");
    public static string AbAfter => L("After", "Depois");
    public static string AbChange => L("Change (95 % interval)", "Mudança (intervalo de 95 %)");
    public static string AbVerdictHeader => L("Verdict", "Veredito");
    public static string AbNoProgram => L("Start the game first and choose it.", "Abra o jogo primeiro e escolha-o.");
    public static string AbNeedsAdmin => L("Measuring DPC/ISR needs the toolbox as administrator.", "Medir DPC/ISR precisa do Toolbox como administrador.");
    public static string AbNoPresentMon => L("PresentMon isn't in the KOS tools folder.", "O PresentMon não está na pasta de ferramentas do KOS.");
    public static string AbNotApplied => L("Nothing was applied: the A/B stopped after the first runs.", "Nada foi aplicado: o A/B parou depois das primeiras rodadas.");
    public static string AbCancelled => L("A/B cancelled.", "A/B cancelado.");
    public static string AbCancelledApplied => L("A/B cancelled after applying: the option stays applied. Restore the previous state if you don't keep it.", "A/B cancelado depois de aplicar: a opção continua aplicada. Restaure o estado anterior se não for ficar com ela.");
    public static string LatencyTraceBusy => L("A latency trace is already running in the toolbox (Latency › DPC / ISR or an A/B run): stop it first.", "Um rastreamento de latência já está rodando no Toolbox (Latência › DPC / ISR ou uma rodada A/B): pare-o primeiro.");
    public static string AbDeclined => L("Not started: the confirmation was declined.", "Não iniciado: a confirmação foi recusada.");
    public static string AbMetricAvgFps => L("Average FPS", "FPS médio");
    public static string AbMetricLow1 => L("1 % low FPS", "FPS 1 % low");
    public static string AbMetricLow01 => L("0.1 % low FPS", "FPS 0.1 % low");
    public static string AbMetricFrameTime => L("Median frame time", "Tempo de quadro mediano");
    public static string AbMetricDpc => L("Highest DPC/ISR time", "Maior tempo de DPC/ISR");
    public static string AbMetricSleep1 => L("Sleep(1) mean", "Média do Sleep(1)");
    public static string AbLabelTimer => "Sleep(1) × 1000";
    public static string AbLabelFrames(string program, int seconds) => L($"{program}, {seconds} s each", $"{program}, {seconds} s cada");
    public static string AbLabelDpc(int seconds) => L($"DPC/ISR, {seconds} s each", $"DPC/ISR, {seconds} s cada");
    public static string AbSecondsChoice(int seconds) => $"{seconds} s";
    public static string AbAlreadySet(string option) => L($"Not started: the tweak is already \"{option}\". Choose the option it isn't set to.", $"Não iniciado: o ajuste já está em \"{option}\". Escolha a opção em que ele não está.");
    public static string AbCantChange(string why) => L($"Not started: the tweak can't be changed now ({why}).", $"Não iniciado: o ajuste não pode ser mudado agora ({why}).");
    public static string AbNotConfirmed(string now) => L($"The tweak was changed but doesn't read back as the chosen option (it reads \"{now}\" now): the A/B stopped. Restore the previous state.", $"O ajuste foi mudado, mas a releitura não mostra a opção escolhida (agora lê \"{now}\"): o A/B parou. Restaure o estado anterior.");
    public static string AbFailedApplied(string error) => L($"{error} The option stays applied: restore the previous state if you don't keep it.", $"{error} A opção continua aplicada: restaure o estado anterior se não for ficar com ela.");
    public static string AbRestored(string tweak, string now) => $"{tweak}: {now}";
    public static string AbCopied => L("The evidence line was copied: paste it into the entry in data\\tweaks and run data\\Generate-Catalog.ps1.", "A linha de evidência foi copiada: cole-a na entrada em data\\tweaks e execute data\\Generate-Catalog.ps1.");
    public static string AbProgress(string step) => step == "applying" ? L("Applying…", "Aplicando…") : L($"Measuring: {step}", $"Medindo: {step}");
    public static string AbVerdict(Latency.AbVerdict v) => v switch
    {
        Latency.AbVerdict.Better => L("Better", "Melhor"),
        Latency.AbVerdict.Worse => L("Worse", "Pior"),
        Latency.AbVerdict.NoDifference => L("No measurable difference", "Nenhuma diferença mensurável"),
        _ => L("Not enough runs", "Rodadas insuficientes"),
    };
    public static string AbEvidence(Tweaks.Evidence e) => e switch
    {
        Tweaks.Evidence.Proven => L("Evidence: proven (a clear gain, 5 % or more)", "Evidência: comprovado (um ganho claro, 5 % ou mais)"),
        Tweaks.Evidence.Marginal => L("Evidence: marginal (a real but small gain)", "Evidência: marginal (um ganho real, mas pequeno)"),
        Tweaks.Evidence.Placebo => L("Evidence: placebo (no measurable gain, or something got worse)", "Evidência: placebo (nenhum ganho mensurável, ou algo piorou)"),
        _ => L("Evidence: not measured", "Evidência: não medido"),
    };
    public static string AbDone(string tweak, string option) => L($"A/B finished: {tweak} is now \"{option}\". Keep it, or restore the previous state.", $"A/B concluído: {tweak} agora está em \"{option}\". Mantenha, ou restaure o estado anterior.");
}
