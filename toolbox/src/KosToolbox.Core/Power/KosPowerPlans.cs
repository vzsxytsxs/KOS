using System.Text.Json;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Power;

/// <summary>A value a KOS plan writes over its base. <see cref="Dc"/> null = not written. <see cref="AcOneThread"/>: the plugged-in value on an Intel without E-cores and one thread per core.</summary>
public sealed record KosPlanSetting(string Name, Guid Subgroup, Guid Setting, uint Ac, uint? Dc, uint? AcOneThread, string WhyEnglish, string WhyPortuguese, string Source)
{
    public string Why => UiLanguage.Pick(WhyEnglish, WhyPortuguese);
    /// <summary>The plugged-in value on this processor.</summary>
    public uint AcFor(CpuType cpu) => cpu is { Kind: CpuKind.IntelNoECores, Smt: false } ? AcOneThread ?? Ac : Ac;
}

/// <summary>A KOS power plan: a copy of the Windows plan <see cref="Base"/>, under a fixed id, with <see cref="Settings"/> written over it.</summary>
public sealed record KosPowerPlan(string Id, Guid Scheme, string Name, Guid Base, string WhyEnglish, string WhyPortuguese, IReadOnlyList<KosPlanSetting> Settings)
{
    public string Why => UiLanguage.Pick(WhyEnglish, WhyPortuguese);
}

/// <summary>The KOS power plans (data\power-plans.json, embedded) and which one is for a processor.</summary>
public static class KosPowerPlans
{
    static readonly Lazy<IReadOnlyList<KosPowerPlan>> Lazy = new(() =>
    {
        using var stream = typeof(KosPowerPlans).Assembly.GetManifestResourceStream("power-plans.json")
            ?? throw new InvalidOperationException("power-plans.json isn't embedded in this build.");
        return Parse(stream);
    });

    public static IReadOnlyList<KosPowerPlan> All => Lazy.Value;

    /// <summary>The plan made for this PC; null = none: a laptop stays on Windows' Balanced, and an unrecognized processor on the plan it has.</summary>
    public static KosPowerPlan? For(CpuType cpu, bool laptop)
    {
        if (laptop || cpu.PCores + cpu.ECores == 0) return null; // without the cores, a Ryzen's CCDs aren't known
        var id = cpu.Kind switch
        {
            CpuKind.IntelNoECores => "intel",
            CpuKind.IntelHybrid => "intel-hybrid",
            CpuKind.Ryzen => cpu is { Ccds: >= 2, VCache: true } ? "ryzen-x3d" : "ryzen",
            _ => null,
        };
        return id is null ? null : All.Single(p => p.Id == id);
    }

    /// <summary>By hand, without reflection: Core is also used by the Native AOT engine.</summary>
    internal static IReadOnlyList<KosPowerPlan> Parse(Stream json)
    {
        using var doc = JsonDocument.Parse(json);
        static string Text(JsonElement e, string name) => e.GetProperty(name).GetString()!;
        static uint? Number(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetUInt32() : null;
        static List<KosPlanSetting> Settings(JsonElement list) => list.EnumerateArray().Select(s => new KosPlanSetting(Text(s, "name"),
            s.GetProperty("subgroup").GetGuid(), s.GetProperty("setting").GetGuid(), s.GetProperty("ac").GetUInt32(), Number(s, "dc"), Number(s, "acOneThread"),
            Text(s.GetProperty("why"), "en"), Text(s.GetProperty("why"), "pt"), Text(s, "source"))).ToList();
        var common = Settings(doc.RootElement.GetProperty("common"));
        return doc.RootElement.GetProperty("plans").EnumerateArray().Select(p => new KosPowerPlan(Text(p, "id"), p.GetProperty("guid").GetGuid(), Text(p, "name"),
            p.GetProperty("base").GetGuid(), Text(p.GetProperty("why"), "en"), Text(p.GetProperty("why"), "pt"), [.. common, .. Settings(p.GetProperty("settings"))])).ToList();
    }
}
