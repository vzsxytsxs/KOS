using System.Text.RegularExpressions;
using KosToolbox.Core.SystemInfo;

namespace KosGovernor.Core;

/// <summary>
/// GPU use and video memory of each process, from the counters Task Manager uses: "GPU Engine" (one instance per engine, named
/// pid_…_engtype_3D) and "GPU Process Memory". A process's GPU use is its busiest engine type, as in Task Manager.
/// </summary>
public sealed partial class ProcessGpu : IDisposable
{
    readonly Pdh _pdh = new();
    readonly IntPtr _engine, _local, _dedicated;

    public ProcessGpu()
    {
        _engine = _pdh.Add(@"\GPU Engine(*)\Utilization Percentage");
        // "Local Usage" is what Task Manager shows; "Dedicated Usage" can grow past the card's own size (dwm.exe), so it is only the limit
        _local = _pdh.Add(@"\GPU Process Memory(*)\Local Usage");
        _dedicated = _pdh.Add(@"\GPU Process Memory(*)\Dedicated Usage");
        _pdh.Collect(); // utilization is a rate: the first values come with the next collect
    }

    public (Dictionary<int, double> Percent, Dictionary<int, long> Vram) Read()
    {
        _pdh.Collect();
        var byType = new Dictionary<(int Pid, string Type), double>();
        if (_engine != IntPtr.Zero)
            foreach (var (name, value) in _pdh.Values(_engine))
                if (EngineName().Match(name) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var pid))
                    byType[(pid, m.Groups[2].Value)] = byType.GetValueOrDefault((pid, m.Groups[2].Value)) + value;
        var percent = byType.GroupBy(e => e.Key.Pid).ToDictionary(g => g.Key, g => Math.Min(100, g.Max(e => e.Value)));
        return (percent, Vram(_local == IntPtr.Zero ? [] : _pdh.Values(_local), _dedicated == IntPtr.Zero ? [] : _pdh.Values(_dedicated)));
    }

    /// <summary>Each process's local memory, never above its dedicated one: on a GPU without memory of its own, local is the PC's memory.</summary>
    internal static Dictionary<int, long> Vram(IEnumerable<KeyValuePair<string, double>> local, IEnumerable<KeyValuePair<string, double>> dedicated)
    {
        var limit = ByProcess(dedicated);
        return ByProcess(local).ToDictionary(e => e.Key, e => Math.Min(e.Value, limit.GetValueOrDefault(e.Key, long.MaxValue)));
    }

    static Dictionary<int, long> ByProcess(IEnumerable<KeyValuePair<string, double>> instances)
    {
        var bytes = new Dictionary<int, long>();
        foreach (var (name, value) in instances)
            if (MemoryName().Match(name) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var pid))
                bytes[pid] = bytes.GetValueOrDefault(pid) + (long)value;
        return bytes;
    }

    [GeneratedRegex(@"^pid_(\d+)_.*_engtype_(.+)$", RegexOptions.IgnoreCase)] internal static partial Regex EngineName();
    [GeneratedRegex(@"^pid_(\d+)_", RegexOptions.IgnoreCase)] internal static partial Regex MemoryName();

    public void Dispose() => _pdh.Dispose();
}

/// <summary>
/// The GPU's load as Task Manager shows it, for any vendor (NVIDIA, AMD, Intel): from Windows' "GPU Engine" counter, each engine's use is
/// the sum over the processes using it, and the GPU's load is its busiest engine. With several GPUs, the busiest one.
/// </summary>
public sealed partial class GpuEngineLoad : IDisposable
{
    readonly Pdh _pdh = new();
    readonly IntPtr _engine;

    public GpuEngineLoad()
    {
        _engine = _pdh.Add(@"\GPU Engine(*)\Utilization Percentage");
        _pdh.Collect(); // a rate: the first value comes with the next collect
    }

    /// <summary>Percent 0-100; null when Windows has no GPU engine counter (no WDDM 2 driver, counters off).</summary>
    public int? Read()
    {
        if (_engine == IntPtr.Zero) return null;
        _pdh.Collect();
        return Busiest(_pdh.Values(_engine));
    }

    /// <summary>The busiest engine's use (summed over processes), rounded and kept within 0-100; null with no engine instance.</summary>
    internal static int? Busiest(IEnumerable<KeyValuePair<string, double>> instances)
    {
        var engines = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in instances)
            if (Engine().Match(name) is { Success: true } m) engines[m.Value] = engines.GetValueOrDefault(m.Value) + value;
        return engines.Count == 0 ? null : (int)Math.Round(Math.Clamp(engines.Values.Max(), 0, 100));
    }

    // pid_1234_luid_0x00000000_0x0000C3A1_phys_0_eng_3_engtype_3D: one engine is luid + phys + eng, whatever the process
    [GeneratedRegex(@"luid_0x[0-9a-f]+_0x[0-9a-f]+_phys_\d+_eng_\d+", RegexOptions.IgnoreCase)] private static partial Regex Engine();

    public void Dispose() => _pdh.Dispose();
}
