using KosToolbox.Core.Latency;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Latency › Timer › Thread wake latency.</summary>
public static partial class Txt
{
    public const string WakeTitle = "Thread wake latency",
        WakeNote = "How late a thread wakes after the exact time it asked for, on every processor in turn: a thread pinned to one processor sleeps on a high-resolution timer until a precise moment, every millisecond, and each wake is timed. Drivers, interrupts and deep power states make it late; games, audio and input threads feel it. Only reads: no timer resolution is asked for and nothing else changes. Leave the PC alone while it runs (a second per processor for 1000 wakes).",
        WakeCountLabel = "Wakes per processor", WakeRunButton = "Run", WakeAll = "All processors", WakeWorst = "Worst processor",
        WakeRunning = "Measuring… leave the PC alone.";
    public static string WakeCount(int n) => $"{n:N0}";
    public static string WakeValue(WakeStats s) =>
        $"average {s.MeanUs:0.0} µs · median {s.P50Us:0.0} · 99 % {s.P99Us:0.0} · 99.9 % {s.P999Us:0.0} · worst {s.MaxUs:0.0} µs";
    public static string WakeCpu(int cpu) => $"CPU {cpu}";
    public static string WakeWorstValue(int cpu, WakeStats s) => $"CPU {cpu}: 99 % within {s.P99Us:0.0} µs, worst {s.MaxUs:0.0} µs";
    public static string WakeDone(int wakes, int cpus) => $"{wakes:N0} wakes on {cpus} processor{(cpus == 1 ? "" : "s")}.";
    public static string WakeFailed(string error) => $"The measurement stopped: {error}";
}
