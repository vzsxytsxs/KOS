using KosToolbox.Core.SystemInfo;

namespace KosGovernor.Core;

/// <summary>An interrupt or deferred routine of a driver on one processor (times in ms of the performance counter, as everywhere here).</summary>
internal readonly record struct Routine(double Start, double End, int Cpu, string Driver);
/// <summary>A disk operation a thread of the game asked for.</summary>
internal readonly record struct DiskOp(double Start, double End);
/// <summary>CPU use between two process lists: all of it, and the programs outside the game with the most.</summary>
internal sealed record CpuSlice(double From, double To, double Total, IReadOnlyList<(string Name, double Percent)> Programs);
/// <param name="GpuReasons">The driver's clock limit reasons (NVML's bits); null = not read.</param>
/// <param name="PagesIn">Pages read back from disk a second.</param>
internal sealed record PcSample(double At, ulong? GpuReasons = null, double? GpuMhz = null, double? GpuLoad = null, bool? CpuHot = null, double FreePercent = 100, double FreeMb = 0, double PagesIn = 0);
/// <param name="Target">"" = the router; else the address the user chose.</param>
/// <param name="Ms">Null = no reply.</param>
internal readonly record struct Probe(double At, string Target, double? Ms);

/// <summary>
/// What the engine saw around a stutter, and the rules that say which of it is evidence. A source is named only when it was out of its own
/// normal of the seconds before during the stutter; one that is missing or can't be compared is never named.
/// </summary>
internal sealed class StutterEvidence
{
    /// <summary>From where the interrupt and disk record reaches back; what is older wasn't seen.</summary>
    public double TraceFrom = double.PositiveInfinity;
    public List<Routine> Routines = new();
    public List<DiskOp> Disk = new();
    public List<CpuSlice> Cpu = new();
    public List<PcSample> Pc = new();
    public List<Probe> Probes = new();

    internal const double Unusual = 3, BeforeMs = 3000, MinBeforeMs = 500, NearMs = 1200, FarMs = 10_000;
    /// <summary>Thermal limits, a hardware slowdown and the power supply's brake (<see cref="SessionRecorder.GpuReasons"/>).</summary>
    const ulong GpuTooHot = 0x8 | 0x20 | 0x40 | 0x80, GpuPower = 0x4;

    public List<StutterReason> Judge(FoundStutter s)
    {
        var reasons = new List<StutterReason>();
        void Add(StutterReason? r) { if (r is not null) reasons.Add(r); }
        Add(Interrupts(s));
        Add(AtTheDisk(s));
        Add(LowMemory(s));
        Add(Gpu(s));
        Add(CpuHeat(s));
        Add(Program(s));
        Add(Network(s));
        return reasons;
    }

    static double Overlap(double aFrom, double aTo, double bFrom, double bTo) => Math.Max(0, Math.Min(aTo, bTo) - Math.Max(aFrom, bFrom));

    /// <summary>One driver held one processor for a quarter of the stutter, far more than it did before.</summary>
    StutterReason? Interrupts(FoundStutter s)
    {
        var from = Math.Max(TraceFrom, s.Start - BeforeMs);
        if (s.Start - from < MinBeforeMs) return null;
        var worst = Routines.GroupBy(r => (r.Cpu, r.Driver)).Select(g => (g.Key.Driver,
                Ms: g.Sum(r => Overlap(r.Start, r.End, s.Start, s.End)), Before: g.Sum(r => Overlap(r.Start, r.End, from, s.Start)) / (s.Start - from)))
            .Where(r => r.Ms >= 5 && r.Ms / (s.End - s.Start) is var share && share >= 0.25 && share >= r.Before * Unusual)
            .OrderByDescending(r => r.Ms).FirstOrDefault();
        return worst.Driver is null ? null : new(StutterCause.Interrupts, worst.Driver, Math.Round(worst.Ms));
    }

    /// <summary>
    /// The game was at the disk for half of the stutter, far more than before. Added up, because Windows splits one big read into many short
    /// operations; operations at the same time count once.
    /// </summary>
    StutterReason? AtTheDisk(FoundStutter s)
    {
        var from = Math.Max(TraceFrom, s.Start - BeforeMs);
        if (s.Start - from < MinBeforeMs) return null;
        var ms = Covered(s.Start, s.End);
        var share = ms / (s.End - s.Start);
        return share >= 0.5 && share >= Covered(from, s.Start) / (s.Start - from) * Unusual ? new(StutterCause.Disk, "", Math.Round(ms)) : null;

        double Covered(double a, double b)
        {
            double sum = 0, reached = a;
            foreach (var d in Disk.OrderBy(d => d.Start))
            {
                sum += Overlap(Math.Max(d.Start, reached), d.End, a, b);
                reached = Math.Max(reached, d.End);
            }
            return sum;
        }
    }

    (List<PcSample> Near, List<PcSample> Before) Around(FoundStutter s) =>
        (Pc.Where(p => p.At >= s.Start - NearMs && p.At <= s.End + NearMs).ToList(), Pc.Where(p => p.At < s.Start - NearMs && p.At >= s.Start - FarMs).ToList());

    StutterReason? LowMemory(FoundStutter s)
    {
        var (near, before) = Around(s);
        var low = near.Where(p => p.FreePercent < 5 && p.PagesIn >= 1000).OrderBy(p => p.FreeMb).FirstOrDefault();
        if (low is null || before.Count < 3 || low.PagesIn < StutterFinder.Median(before.Select(p => p.PagesIn).ToList()) * Unusual) return null;
        return new(StutterCause.Memory, "", Math.Round(low.FreeMb));
    }

    /// <summary>Heat started to hold the card back, or its power limit cut the clock by a fifth (that limit alone is normal under load).</summary>
    StutterReason? Gpu(FoundStutter s)
    {
        var (near, before) = Around(s);
        before = before.Where(p => p.GpuReasons is not null).ToList();
        if (before.Count < 3) return null;
        bool Hot(PcSample p) => (p.GpuReasons & GpuTooHot) is > 0;
        if (near.Any(Hot) && before.Count(Hot) * 2 < before.Count) return new(StutterCause.GpuLimit, "heat");
        var clock = StutterFinder.Median(before.Where(p => p.GpuLoad >= 50 && p.GpuMhz is not null).Select(p => p.GpuMhz!.Value).ToList());
        return near.Any(p => (p.GpuReasons & GpuPower) is > 0 && p.GpuLoad >= 50 && p.GpuMhz < clock * 0.8) ? new(StutterCause.GpuLimit, "power") : null;
    }

    StutterReason? CpuHeat(FoundStutter s)
    {
        var (near, before) = Around(s);
        before = before.Where(p => p.CpuHot is not null).ToList();
        return before.Count >= 3 && near.Any(p => p.CpuHot == true) && before.Count(p => p.CpuHot == true) * 2 < before.Count ? new(StutterCause.CpuLimit) : null;
    }

    /// <summary>The processor was full, and a program outside the game had a fifth of it, at least twice what it had before. One that is like
    /// that all session isn't about this stutter: the report's busy programs already show it.</summary>
    StutterReason? Program(FoundStutter s)
    {
        var before = Cpu.Where(c => c.To <= s.Start && c.From >= s.Start - FarMs).ToList();
        if (before.Count < 4) return null;
        double Usual(string name) => StutterFinder.Median(before.Select(c => c.Programs.FirstOrDefault(p => p.Name == name).Percent).ToList());
        var top = Cpu.Where(c => Overlap(c.From, c.To, s.Start, s.End) > 0 && c.Total >= 90).SelectMany(c => c.Programs)
            .Where(p => p.Percent >= 20 && p.Percent >= Usual(p.Name) * 2).OrderByDescending(p => p.Percent).FirstOrDefault();
        return top.Name is null ? null : new(StutterCause.Program, top.Name, Math.Round(top.Percent));
    }

    /// <summary>Replies that came until then stopped, or one took longer than any before it. A connection that loses or delays packets all the
    /// time isn't about this stutter, and a ping that never worked (a firewall, a router that doesn't answer) is no loss.</summary>
    StutterReason? Network(FoundStutter s)
    {
        foreach (var target in Probes.GroupBy(p => p.Target).OrderBy(g => g.Key.Length)) // the router first: a loss there explains the one behind it
        {
            var before = target.Where(p => p.At < s.Start - 1000 && p.At >= s.Start - FarMs).ToList();
            var replies = before.Where(p => p.Ms is not null).Select(p => p.Ms!.Value).ToList();
            if (before.Count < 8 || replies.Count < before.Count * 0.8) continue;
            var near = target.Where(p => p.At >= s.Start - 1000 && p.At <= s.End + 1000).ToList();
            var lost = near.Count(p => p.Ms is null);
            if (lost >= 2 && (double)lost / near.Count >= (double)(before.Count - replies.Count) / before.Count * Unusual) return new(StutterCause.Network, target.Key, lost);
            var worst = replies.Max();
            if (near.Max(p => p.Ms) is { } slow && slow > worst && slow >= StutterFinder.Median(replies) * Unusual && slow - worst >= 50) return new(StutterCause.Network, target.Key + "|slow", Math.Round(slow));
        }
        return null;
    }

    /// <summary>Drops what no stutter still to be judged can need.</summary>
    public void Trim(double now)
    {
        var from = now - 30_000;
        Cpu.RemoveAll(c => c.To < from);
        Pc.RemoveAll(p => p.At < from);
        Probes.RemoveAll(p => p.At < from);
    }
}

/// <summary>The session's stutters, with the causes only known later (a device or link the engine saw drop, the System log's driver resets).</summary>
internal sealed class StutterLog
{
    /// <summary>Stutters kept with their causes while playing (more are only counted), and those the report lists.</summary>
    internal const int MaxKept = 500, MaxListed = 40;
    readonly List<(FoundStutter At, List<StutterReason> Reasons)> _all = new();
    readonly List<(double From, double To, StutterReason What)> _drops = new();
    int _more;
    bool _unplaced;

    public void Add(FoundStutter s, List<StutterReason> reasons)
    {
        if (_all.Count < MaxKept) _all.Add((s, reasons));
        else if (!s.Frozen) _more++;
    }

    /// <summary>Between two looks further apart than this, a drop can't be placed near a stutter.</summary>
    internal const double DropMs = 5000;

    /// <summary>A device or network link that dropped some time between the two moments.</summary>
    public void Dropped(double from, double to, string name, bool link)
    {
        if (to - from > DropMs) _unplaced = true;
        else if (_drops.Count < MaxKept) _drops.Add((from, to, link ? new(StutterCause.Network, name + "|down") : new(StutterCause.Device, name)));
    }

    /// <param name="driverResets">When the display driver was reset, on the same clock.</param>
    public SessionStutters Report(bool measured, StutterPing ping, IReadOnlyList<double> driverResets, Func<double, DateTime> clock)
    {
        var report = new SessionStutters { Measured = measured, Ping = ping };
        if (!measured) return report;
        if (_unplaced) report.NotWatched.Add(StutterCause.Device);
        var list = new List<SessionStutter>();
        foreach (var (s, seen) in _all)
        {
            var reasons = seen.ToList();
            if (driverResets.Any(r => r >= s.Start - 1000 && r <= s.End + 5000)) reasons.Insert(0, new(StutterCause.DriverReset)); // logged once it recovered
            if (_drops.FirstOrDefault(d => d.To >= s.Start - 500 && d.From <= s.End + 500) is { What: not null } drop) reasons.Add(drop.What);
            // Seconds without a frame are what a loading screen looks like: only something that did break makes it a stutter.
            if (s.Frozen && !reasons.Any(r => r.Cause is StutterCause.DriverReset or StutterCause.Device || r.Name.EndsWith("|down", StringComparison.Ordinal))) continue;
            list.Add(new SessionStutter { Time = clock(s.Start), Ms = (int)Math.Round(s.Ms), Reasons = reasons });
        }
        report.Count = list.Count + _more;
        report.Causes = list.SelectMany(s => s.Reasons.Select(r => r.Cause).Distinct()).GroupBy(c => c)
            .Select(g => new StutterCount { Cause = g.Key, Count = g.Count() }).OrderByDescending(c => c.Count).ThenBy(c => c.Cause).ToList();
        report.List = list.OrderByDescending(s => s.Ms).Take(MaxListed).OrderBy(s => s.Time).ToList();
        return report;
    }
}
