using System.Text;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Privacy;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Latency;

/// <summary>
/// "Why does it stutter": a Markdown file to share, from the Latency page's last DPC/ISR measurement and a fresh Diagnose › What's slow
/// sample. Names the drivers that ran for 1 ms or more and the processes that stand out (not responding, hanging often, most hard
/// pagefaults), each with a short reason. Window titles are never written (they carry document names and mail subjects).
/// </summary>
public static class StutterReport
{
    /// <summary>From 1 ms a DPC, an ISR or a thread's wait after its interrupt can cause audio dropouts and stutter.</summary>
    public const double SlowUs = 1000;
    const int TopDrivers = 15, TopFaults = 5;

    /// <summary>Samples What's slow now (3 s, blocking), builds the report and takes personal data out of all of it.</summary>
    public static string ForThisPc(LatencyReport latency)
    {
        SlowSample? sample = null;
        string? sampleError = null;
        try { sample = Slowness.Sample(TimeSpan.FromSeconds(3)); }
        catch (Exception ex) { sampleError = ex.Message; Log.Warn($"Stutter report: sampling failed: {ex.Message}"); }
        IReadOnlyList<HangGroup> hangs;
        try { hangs = Slowness.Group(Slowness.Hangs(), DateTime.Now); }
        catch (Exception ex) { hangs = Array.Empty<HangGroup>(); Log.Warn($"Stutter report: hang events couldn't be read: {ex.Message}"); }
        return Redactor.ForThisPc().Redact(Build(latency, sample, sampleError, hangs, DateTime.Now, Environment.OSVersion.Version.ToString()));
    }

    public static string Build(LatencyReport latency, SlowSample? slow, string? slowError, IReadOnlyList<HangGroup> hangs, DateTime now, string windows)
    {
        var md = new StringBuilder();
        md.AppendLine($"# {Txt.StutterTitle}").AppendLine();
        md.AppendLine(Txt.StutterHeader(now, windows, latency.Elapsed)).AppendLine();
        md.AppendLine(Txt.StutterPrivacy).AppendLine();

        md.AppendLine($"## {Txt.StutterVerdict}").AppendLine();
        var slowDrivers = latency.Drivers.Where(d => d.MaxUs >= SlowUs).ToList();
        md.AppendLine($"- {(slowDrivers.Count > 0 ? Txt.LatencySlowDriver(slowDrivers[0].Name, slowDrivers[0].MaxUs) : latency.TimerMaxUs >= SlowUs ? Txt.LatencySlowTimer(latency.TimerMaxUs) : Txt.LatencyGood)}");
        if (slow is not null)
            foreach (var line in Slowness.Verdict(slow.Hung, slow.Disks, slow.Memory, hangs)) md.AppendLine($"- {line}");
        md.AppendLine();

        md.AppendLine($"## {Txt.StutterDrivers}").AppendLine();
        if (slowDrivers.Count == 0) md.AppendLine(Txt.StutterNoSlowDriver);
        foreach (var d in slowDrivers)
            md.AppendLine($"- **{d.Name}**: {(d.Dpc.MaxUs >= d.Isr.MaxUs ? Txt.StutterDriverDpc(d.Dpc.MaxUs, d.Dpc.Count) : Txt.StutterDriverIsr(d.Isr.MaxUs, d.Isr.Count))}");
        md.AppendLine();

        md.AppendLine($"## {Txt.StutterProcesses}").AppendLine();
        var processes = new List<string>();
        if (slow is not null)
            processes.AddRange(slow.Hung.Select(h => h.Process).Distinct(StringComparer.OrdinalIgnoreCase).Select(p => $"- **{p}**: {Txt.StutterNotResponding}"));
        processes.AddRange(hangs.Where(h => h.Count >= Slowness.FrequentHangs).Select(h => $"- **{h.Program}**: {Txt.StutterHangsOften(h.Count)}"));
        processes.AddRange(latency.Faults.Where(f => f.Count > 0).Take(TopFaults).Select(f => $"- **{f.Process}**: {Txt.StutterHardFaults(f.Count)}"));
        md.AppendLine(processes.Count == 0 ? Txt.StutterNoProcess : string.Join(Environment.NewLine, processes));
        md.AppendLine();

        md.AppendLine($"## {Txt.StutterMeasurement}").AppendLine();
        md.AppendLine(latency.TimerSamples > 0 ? $"- {Txt.LatencyTimer}: {Txt.Microseconds(latency.TimerMaxUs)} ({Txt.LatencyAverage(latency.TimerAverageUs)})" : $"- {Txt.LatencyTimer}: –");
        md.AppendLine($"- {Txt.LatencyFaults}: {latency.HardFaults:N0}").AppendLine();
        md.AppendLine($"| {Txt.ColDriver} | {Txt.ColIsrs} | {Txt.ColIsrMax} | {Txt.ColIsrTotal} | {Txt.ColDpcs} | {Txt.ColDpcMax} | {Txt.ColDpcTotal} |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
        foreach (var d in latency.Drivers.Take(TopDrivers))
            md.AppendLine($"| {d.Name} | {d.Isr.Count:N0} | {Txt.Microseconds(d.Isr.MaxUs)} | {Txt.Milliseconds(d.Isr.TotalMs)} | {d.Dpc.Count:N0} | {Txt.Microseconds(d.Dpc.MaxUs)} | {Txt.Milliseconds(d.Dpc.TotalMs)} |");
        if (latency.Drivers.Count == 0) md.AppendLine("| – | | | | | | |");
        md.AppendLine();

        md.AppendLine($"## {Txt.StutterDisksMemory}").AppendLine();
        if (slow is null) md.AppendLine(Txt.StutterNoSample(slowError));
        else
        {
            foreach (var d in slow.Disks) md.AppendLine($"- {d.Name}: {Txt.SlowDiskSpeed(d.Speed)} · {Txt.SlowDiskDetail(d)}");
            if (slow.DisksNote is { } note) md.AppendLine($"- {note}");
            md.AppendLine($"- {Txt.SlowMemory(slow.Memory)}");
        }
        return md.ToString();
    }
}
