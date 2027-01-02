using System.Text.Json;
using KosToolbox.Core.Persistence;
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

/// <summary>A value of an installed KOS plan that isn't the one KOS wrote (or, for a setting KOS doesn't write, the base plan's).</summary>
public sealed record KosPlanDifference(Guid Subgroup, Guid Setting, bool Ac, uint Now, uint Original);

/// <summary>What making and comparing a plan needs from Windows; tests use one in memory.</summary>
internal interface IPlanStore
{
    void Duplicate(Guid source, Guid scheme, string name, string description);
    void Delete(Guid scheme);
    bool Exists(Guid scheme);
    void Activate(Guid scheme);
    Guid Active();
    /// <summary>This Windows has the setting.</summary>
    bool Has(Guid sub, Guid setting);
    IEnumerable<(Guid Sub, Guid Setting)> Settings(Guid scheme);
    void Write(IReadOnlyList<PowerWrite> writes);
    /// <summary>Null when it can't be read.</summary>
    uint? Read(Guid scheme, Guid sub, Guid setting, bool ac);
}

internal sealed class WindowsPlanStore : IPlanStore
{
    public void Duplicate(Guid source, Guid scheme, string name, string description)
    {
        PowerPlans.Run(new PowerPlanOp { Op = PowerPlanOp.Duplicate, Scheme = source, NewScheme = scheme, Name = name });
        try { PowerPlans.Run(new PowerPlanOp { Op = PowerPlanOp.Rename, Scheme = scheme, Description = description }); }
        catch (Exception ex) { Log.Warn($"Power: the description of {name} wasn't written: {ex.Message}"); } // the copy has the base plan's
    }
    public void Delete(Guid scheme) => PowerPlans.Run(new PowerPlanOp { Op = PowerPlanOp.Delete, Scheme = scheme });
    public bool Exists(Guid scheme) => PowerPlans.List().Any(p => p.Id == scheme);
    public void Activate(Guid scheme) => PowerPlans.Activate(scheme);
    public Guid Active() => PowerPlans.ActiveScheme();
    public bool Has(Guid sub, Guid setting) => PowerPlans.Metadata(sub, setting).Kind != PowerValueKind.ReadOnly;
    public IEnumerable<(Guid Sub, Guid Setting)> Settings(Guid scheme) => PowerPlans.Read(scheme).SelectMany(g => g.Settings).Where(s => s.Kind != PowerValueKind.ReadOnly).Select(s => (s.Subgroup, s.Setting));
    public void Write(IReadOnlyList<PowerWrite> writes) => PowerPlans.Apply(writes);
    public uint? Read(Guid scheme, Guid sub, Guid setting, bool ac) => PowerPlans.TryReadValue(scheme, sub, setting, ac);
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
    public static KosPowerPlan? Find(Guid scheme) => All.FirstOrDefault(p => p.Scheme == scheme);

    /// <summary>The single plan of the KOS versions before these (co.pow, also seen under the name it was exported with): never changed or deleted by KOS, offered a replacement.</summary>
    public static readonly Guid Previous = new("b0a71852-3be4-43b1-9aff-70d3c8430794");

    /// <summary>The plan made for this PC, read now.</summary>
    public static KosPowerPlan? ForThisPc() => For(CpuType.Current(), Chassis.IsLaptop());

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

    /// <summary>Makes (if it isn't there) and activates the plan for this desktop's processor; false = there is none for it.</summary>
    public static bool UseForDesktop() => UseForDesktop(new WindowsPlanStore(), CpuType.Current(), CStates.Saved());

    internal static bool UseForDesktop(IPlanStore store, CpuType cpu, string? cStates)
    {
        if (For(cpu, laptop: false) is not { } plan) return false;
        if (!store.Exists(plan.Scheme)) Create(plan, store, cpu, cStates);
        store.Activate(plan.Scheme);
        if (store.Active() != plan.Scheme) throw new InvalidOperationException(Txt.PlanNotConfirmed);
        return true;
    }

    public static IReadOnlyList<KosPlanSetting> Skipped(KosPowerPlan plan) => Skipped(plan, new WindowsPlanStore());
    public static IReadOnlyList<KosPlanDifference> Differences(KosPowerPlan plan) => Differences(plan, new WindowsPlanStore(), CpuType.Current(), CStates.Saved());

    /// <summary>The plan's settings this Windows doesn't have: they are not written.</summary>
    internal static IReadOnlyList<KosPlanSetting> Skipped(KosPowerPlan plan, IPlanStore store) => plan.Settings.Where(s => !store.Has(s.Subgroup, s.Setting)).ToList();

    /// <summary>What the plan holds on this processor; <paramref name="cStates"/> is the user's choice ("on", "off", null = automatic).</summary>
    internal static IEnumerable<(KosPlanSetting Setting, bool Ac, uint Value)> Values(KosPowerPlan plan, CpuType cpu, string? cStates)
    {
        foreach (var s in plan.Settings)
        {
            yield return (s, true, s.Setting == CStates.IdleDisable && cStates is not null ? CStates.Value(cStates) : s.AcFor(cpu));
            if (s.Dc is { } dc) yield return (s, false, dc);
        }
    }

    /// <summary>
    /// Makes the plan: a copy of its base, its name, its values, each read back. A setting this Windows doesn't have is skipped. Never activates it, so
    /// after a failure the plan that was active still is; what was made until then is deleted.
    /// </summary>
    internal static void Create(KosPowerPlan plan, IPlanStore store, CpuType cpu, string? cStates)
    {
        // checked first: the cleanup below must never delete a plan that was already here
        if (store.Exists(plan.Scheme)) throw new InvalidOperationException($"{plan.Name} is already installed.");
        try
        {
            store.Duplicate(plan.Base, plan.Scheme, plan.Name, plan.WhyEnglish); // can fail after the copy exists (naming it)
            var writes = Values(plan, cpu, cStates).Where(v => store.Has(v.Setting.Subgroup, v.Setting.Setting))
                .Select(v => new PowerWrite { Scheme = plan.Scheme, Subgroup = v.Setting.Subgroup, Setting = v.Setting.Setting, Ac = v.Ac, Value = v.Value }).ToList();
            WriteAndCheck(store, writes);
        }
        catch
        {
            try { if (store.Exists(plan.Scheme)) store.Delete(plan.Scheme); }
            catch (Exception ex) { Log.Error($"Power: the unfinished plan {plan.Name} couldn't be deleted", ex); }
            throw;
        }
    }

    /// <summary>Puts every value that differs (<see cref="Differences"/>) back to the KOS one, or to the base plan's for a setting KOS doesn't write.</summary>
    internal static void Reset(KosPowerPlan plan, IPlanStore store, CpuType cpu, string? cStates) =>
        WriteAndCheck(store, Differences(plan, store, cpu, cStates)
            .Select(d => new PowerWrite { Scheme = plan.Scheme, Subgroup = d.Subgroup, Setting = d.Setting, Ac = d.Ac, Value = d.Original }).ToList());

    static void WriteAndCheck(IPlanStore store, IReadOnlyList<PowerWrite> writes)
    {
        store.Write(writes);
        var wrong = writes.Where(w => store.Read(w.Scheme, w.Subgroup, w.Setting, w.Ac) != w.Value).ToList();
        if (wrong.Count > 0) throw new InvalidOperationException(Txt.PowerNotConfirmed(wrong.Count, writes.Count));
    }

    /// <summary>The installed plan against the one KOS makes: its own values, and the base plan's for the rest.</summary>
    internal static IReadOnlyList<KosPlanDifference> Differences(KosPowerPlan plan, IPlanStore store, CpuType cpu, string? cStates)
    {
        var own = Values(plan, cpu, cStates).ToDictionary(v => (v.Setting.Subgroup, v.Setting.Setting, v.Ac), v => v.Value);
        var list = new List<KosPlanDifference>();
        foreach (var (sub, setting) in store.Settings(plan.Scheme))
            foreach (var ac in new[] { true, false })
            {
                var original = own.TryGetValue((sub, setting, ac), out var v) ? v : store.Read(plan.Base, sub, setting, ac);
                if (original is { } o && store.Read(plan.Scheme, sub, setting, ac) is { } now && now != o) list.Add(new(sub, setting, ac, now, o));
            }
        return list;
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
