using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KosToolbox.Core.Latency;

/// <summary>How late a thread woke after the exact time it asked for, in µs: the average, the percentiles and the worst.</summary>
public sealed record WakeStats(int Count, double MeanUs, double P50Us, double P99Us, double P999Us, double MaxUs);

/// <summary>One run: every processor's lateness (µs, in wake order) and the statistics of each and of all of them together.</summary>
public sealed record WakeRun(IReadOnlyList<(int Cpu, double[] LatenessUs)> PerCpu)
{
    public WakeStats? All => WakeLatency.Stats(PerCpu.SelectMany(c => c.LatenessUs).ToList());
    public IEnumerable<(int Cpu, WakeStats Stats)> Cpus => PerCpu.Select(c => (c.Cpu, WakeLatency.Stats(c.LatenessUs)!)).Where(c => c.Item2 is not null);
}

/// <summary>
/// Thread wake latency: a thread pinned to each processor in turn sleeps until exact times (a high-resolution waitable timer at an absolute
/// moment one period after the last) thousands of times, and each wake is stamped with the performance counter: how late it ran is
/// what drivers, interrupts and power states cost a game's or an audio thread's timing. Only reads: no timer resolution is asked for and
/// nothing global changes; only the measuring thread is pinned and raised, and it is a thread of its own that ends with the run.
/// </summary>
public static class WakeLatency
{
    public const int PeriodUs = 1000;

    public static WakeStats? Stats(IReadOnlyList<double> latenessUs)
    {
        if (latenessUs.Count == 0) return null;
        var s = latenessUs.Order().ToArray();
        return new WakeStats(s.Length, s.Average(), Bufferbloat.Percentile(s, 0.5), Bufferbloat.Percentile(s, 0.99), Bufferbloat.Percentile(s, 0.999), s[^1]);
    }

    /// <summary>
    /// <paramref name="wakesPerCpu"/> wakes on each processor (all of them unless <paramref name="cpus"/> says which), one every
    /// <see cref="PeriodUs"/>. Runs on its own thread; blocks until done or cancelled.
    /// </summary>
    public static WakeRun Run(int wakesPerCpu, CancellationToken ct, IReadOnlyList<int>? cpus = null)
    {
        if (wakesPerCpu is < 1 or > 100_000) throw new ArgumentOutOfRangeException(nameof(wakesPerCpu));
        var list = cpus ?? Enumerable.Range(0, Math.Min(Environment.ProcessorCount, 64)).ToList(); // one affinity mask: the first 64 processors
        var result = new List<(int, double[])>();
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { foreach (var cpu in list) { ct.ThrowIfCancellationRequested(); result.Add((cpu, OnCpu(cpu, wakesPerCpu, ct))); } }
            catch (Exception ex) { failure = ex; }
        }) { IsBackground = true, Name = "KOS wake latency", Priority = ThreadPriority.Highest };
        thread.Start();
        thread.Join();
        if (failure is OperationCanceledException) throw new OperationCanceledException(ct);
        if (failure is not null) throw new InvalidOperationException(failure.Message, failure);
        return new WakeRun(result);
    }

    static double[] OnCpu(int cpu, int count, CancellationToken ct)
    {
        var thread = GetCurrentThread();
        var previous = SetThreadAffinityMask(thread, (UIntPtr)(1UL << cpu));
        if (previous == UIntPtr.Zero) throw new InvalidOperationException($"This thread couldn't be moved to processor {cpu}.");
        var timer = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, HighResolution, TimerAllAccess);
        if (timer == IntPtr.Zero) { SetThreadAffinityMask(thread, previous); throw new InvalidOperationException("Windows refused a high-resolution timer."); }
        try
        {
            var lateness = new double[count];
            var tick = Stopwatch.Frequency / 1e6; // counter ticks per µs
            Thread.Sleep(1); // starts on the new processor
            var target = Stopwatch.GetTimestamp();
            for (var i = 0; i < count; i++)
            {
                if ((i & 63) == 0) ct.ThrowIfCancellationRequested();
                target += (long)(PeriodUs * tick);
                var now = Stopwatch.GetTimestamp();
                if (target <= now) target = now + (long)(PeriodUs * tick); // a wake so late it passed the next time: start the schedule again from now
                var due = -(long)((target - now) / tick * 10); // relative, in 100 ns units
                if (!SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) throw new InvalidOperationException("The timer couldn't be set.");
                WaitForSingleObject(timer, Infinite);
                lateness[i] = Math.Max(0, (Stopwatch.GetTimestamp() - target) / tick);
            }
            return lateness;
        }
        finally
        {
            CloseHandle(timer);
            SetThreadAffinityMask(thread, previous);
        }
    }

    const uint HighResolution = 0x00000002, TimerAllAccess = 0x1F0003, Infinite = 0xFFFFFFFF;

    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll", SetLastError = true)] static extern UIntPtr SetThreadAffinityMask(IntPtr thread, UIntPtr mask);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, IntPtr name, uint flags, uint access);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetWaitableTimer(IntPtr timer, ref long dueTime, int period, IntPtr completion, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
}
