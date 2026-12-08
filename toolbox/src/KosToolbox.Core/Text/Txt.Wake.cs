using KosToolbox.Core.Latency;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Latency › Timer › Thread wake latency.</summary>
public static partial class Txt
{
    public static string WakeTitle => L("Thread wake latency", "Latência de despertar de threads");
    public static string WakeNote => L("How late a thread wakes after the exact time it asked for, on every processor in turn: a thread pinned to one processor sleeps on a high-resolution timer until a precise moment, every millisecond, and each wake is timed. Drivers, interrupts and deep power states make it late; games, audio and input threads feel it. Only reads: no timer resolution is asked for and nothing else changes. Leave the PC alone while it runs (a second per processor for 1000 wakes).", "Quanto uma thread acorda atrasada em relação ao momento exato que pediu, em cada processador por vez: uma thread presa a um processador dorme num timer de alta resolução até um momento preciso, a cada milissegundo, e cada despertar é cronometrado. Drivers, interrupções e estados de energia profundos causam atraso; threads de jogos, áudio e entrada sentem isso. Só lê: nenhuma resolução de timer é pedida e nada mais muda. Não mexa no PC enquanto roda (um segundo por processador para 1000 despertares).");
    public static string WakeCountLabel => L("Wakes per processor", "Despertares por processador");
    public static string WakeRunButton => L("Run", "Executar");
    public static string WakeAll => L("All processors", "Todos os processadores");
    public static string WakeWorst => L("Worst processor", "Pior processador");
    public static string WakeRunning => L("Measuring… leave the PC alone.", "Medindo… não mexa no PC.");
    public static string WakeCount(int n) => $"{n:N0}";
    public static string WakeValue(WakeStats s) => L($"average {s.MeanUs:0.0} µs · median {s.P50Us:0.0} · 99 % {s.P99Us:0.0} · 99.9 % {s.P999Us:0.0} · worst {s.MaxUs:0.0} µs", $"média {s.MeanUs:0.0} µs · mediana {s.P50Us:0.0} · 99 % {s.P99Us:0.0} · 99.9 % {s.P999Us:0.0} · pior {s.MaxUs:0.0} µs");
    public static string WakeCpu(int cpu) => $"CPU {cpu}";
    public static string WakeWorstValue(int cpu, WakeStats s) => L($"CPU {cpu}: 99 % within {s.P99Us:0.0} µs, worst {s.MaxUs:0.0} µs", $"CPU {cpu}: 99 % em até {s.P99Us:0.0} µs, pior {s.MaxUs:0.0} µs");
    public static string WakeDone(int wakes, int cpus) => L($"{wakes:N0} wakes on {cpus} processor{(cpus == 1 ? "" : "s")}.", $"{wakes:N0} despertares em {cpus} processador{(cpus == 1 ? "" : "es")}.");
    public static string WakeFailed(string error) => L($"The measurement stopped: {error}", $"A medição parou: {error}");
}
