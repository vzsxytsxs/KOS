using KosToolbox.Core.Latency;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Latency › Timer › Thread wake latency.</summary>
public static partial class Txt
{
    public static string WakeTitle => L("Thread wake latency", "Thread wake latency");
    public static string WakeNote => L("How late a thread wakes after the exact time it asked for, on every processor in turn: a thread pinned to one processor sleeps on a high-resolution timer until a precise moment, every millisecond, and each wake is timed. Drivers, interrupts and deep power states make it late; games, audio and input threads feel it. Only reads: no timer resolution is asked for and nothing else changes. Leave the PC alone while it runs (a second per processor for 1000 wakes).", "How late a thread wakes after the exact time it asked for, on every processor in turn: a thread pinned to one processor sleeps on a high-resolution timer until a precise moment, every millisecond, and each wake is timed. Drivers, interrupts and deep power states make it late; games, audio and input threads feel it. Only reads: no timer resolution is asked for and nothing else changes. Leave the PC alone while it runs (a second per processor for 1000 wakes).");
    public static string WakeCountLabel => L("Wakes per processor", "Wakes per processor");
    public static string WakeRunButton => L("Run", "Run");
    public static string WakeAll => L("All processors", "All processors");
    public static string WakeWorst => L("Worst processor", "Worst processor");
    public static string WakeRunning => L("Measuring… leave the PC alone.", "Measuring… leave the PC alone.");
    public static string WakeCount(int n) => L($"{n:N0}", $"{n:N0}");
    public static string WakeValue(WakeStats s) => L($"average {s.MeanUs:0.0} µs · median {s.P50Us:0.0} · 99 % {s.P99Us:0.0} · 99.9 % {s.P999Us:0.0} · worst {s.MaxUs:0.0} µs", $"average {s.MeanUs:0.0} µs · median {s.P50Us:0.0} · 99 % {s.P99Us:0.0} · 99.9 % {s.P999Us:0.0} · worst {s.MaxUs:0.0} µs");
    public static string WakeCpu(int cpu) => L($"CPU {cpu}", $"CPU {cpu}");
    public static string WakeWorstValue(int cpu, WakeStats s) => L($"CPU {cpu}: 99 % within {s.P99Us:0.0} µs, worst {s.MaxUs:0.0} µs", $"CPU {cpu}: 99 % within {s.P99Us:0.0} µs, worst {s.MaxUs:0.0} µs");
    public static string WakeDone(int wakes, int cpus) => L($"{wakes:N0} wakes on {cpus} processor{(cpus == 1 ? "" : "s")}.", $"{wakes:N0} wakes on {cpus} processor{(cpus == 1 ? "" : "s")}.");
    public static string WakeFailed(string error) => L($"The measurement stopped: {error}", $"The measurement stopped: {error}");
}
