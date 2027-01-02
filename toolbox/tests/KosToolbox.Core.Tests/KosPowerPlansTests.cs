using KosToolbox.Core.Power;
using KosToolbox.Core.SystemInfo;
using Xunit;

namespace KosToolbox.Core.Tests;

public class KosPowerPlansTests
{
    static readonly Guid IdleDisable = new("5d76a2ca-e8c0-402f-a133-2158492d58ad"),
        MinCores = new("0cc5b647-c1df-4637-891a-dec35c318583"), MinCores1 = new("0cc5b647-c1df-4637-891a-dec35c318584"), MinState = new("893dee8e-2bef-41e0-89c6-b55d0929964c"),
        HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"), Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");

    static KosPowerPlan Plan(string id) => KosPowerPlans.All.Single(p => p.Id == id);
    static uint? Ac(KosPowerPlan plan, Guid setting, CpuType cpu) => plan.Settings.SingleOrDefault(s => s.Setting == setting)?.AcFor(cpu);

    /// <param name="idleDisabled">1 = C-states off; null = the plan leaves them as in its base.</param>
    [Theory]
    [InlineData(nameof(CpuSamples.I5_9400F), "intel", 1)]
    [InlineData(nameof(CpuSamples.I7_8700K), "intel", 0)]              // Hyper-Threading
    [InlineData(nameof(CpuSamples.I7_13700K), "intel-hybrid", 0)]
    [InlineData(nameof(CpuSamples.I7_13700K_ECoresOff), "intel", 0)]
    [InlineData(nameof(CpuSamples.N100), "intel-hybrid", 0)]           // one thread per core, and still on
    [InlineData(nameof(CpuSamples.R3700X), "ryzen", 0)]
    [InlineData(nameof(CpuSamples.R5800X), "ryzen", 0)]
    [InlineData(nameof(CpuSamples.R5800X3D), "ryzen", 0)]              // one CCD; SMT off in this sample
    [InlineData(nameof(CpuSamples.R7950X), "ryzen", 0)]                // two CCDs, no V-Cache
    [InlineData(nameof(CpuSamples.R7950X3D), "ryzen-x3d", null)]
    public void EachProcessorGetsItsPlanAndItsIdleStates(string sample, string plan, int? idleDisabled)
    {
        var cpu = CpuSamples.Get(sample);
        var chosen = KosPowerPlans.For(cpu, laptop: false);
        Assert.Equal(plan, chosen?.Id);
        Assert.Equal((uint?)idleDisabled, Ac(chosen!, IdleDisable, cpu));
        Assert.Null(KosPowerPlans.For(cpu, laptop: true));
    }

    [Theory]
    [InlineData(nameof(CpuSamples.Other))]
    [InlineData(nameof(CpuSamples.AmdOld))]
    [InlineData(nameof(CpuSamples.IntelUnreported))]
    public void AnUnknownProcessorGetsNone(string sample) => Assert.Null(KosPowerPlans.For(CpuSamples.Get(sample), laptop: false));

    [Fact]
    public void ARyzenWhoseCoresWindowsDidNotReportGetsNone() => Assert.Null(KosPowerPlans.For(new CpuType("AuthenticAMD", 0x19, 0x61), laptop: false));

    /// <summary>The plan can be used on another PC: the idle states of KOS Intel go off only where that was decided.</summary>
    [Fact]
    public void TheIntelPlanOnAnotherProcessorKeepsTheIdleStatesOn()
    {
        Assert.Equal(0u, Ac(Plan("intel"), IdleDisable, CpuSamples.R5800X3D));
        Assert.Equal(0u, Ac(Plan("intel"), IdleDisable, CpuSamples.N100));
    }

    [Fact]
    public void OnlyTheX3DPlanStartsFromBalancedAndAllowsParking()
    {
        foreach (var plan in KosPowerPlans.All)
        {
            var x3d = plan.Id == "ryzen-x3d";
            Assert.Equal(x3d ? Balanced : HighPerformance, plan.Base);
            Assert.Equal(x3d ? 0u : 100u, Ac(plan, MinCores, CpuSamples.Other));
            Assert.Equal(x3d ? null : 100u, Ac(plan, MinState, CpuSamples.Other));
            Assert.Equal(plan.Id == "intel-hybrid" ? 100u : null, Ac(plan, MinCores1, CpuSamples.Other));
        }
    }

    /// <summary>Same in the four, by the user's decision; the two settings a desktop needs to sleep and turn off are never touched.</summary>
    [Fact]
    public void TheCommonValuesAreInEveryPlan()
    {
        Assert.Equal(["KOS Intel", "KOS Intel Hybrid", "KOS Ryzen", "KOS Ryzen X3D"], KosPowerPlans.All.Select(p => p.Name));
        Assert.Equal(4, KosPowerPlans.All.Select(p => p.Scheme).Distinct().Count());
        foreach (var plan in KosPowerPlans.All)
        {
            Assert.Equal(plan.Settings.Count, plan.Settings.Select(s => s.Setting).Distinct().Count());
            foreach (var (setting, value) in new (string, uint)[]
            {
                ("48e6b7a6-50f5-4782-a5d4-53bb8f07e226", 0), ("d4e98f31-5ffe-4ce1-be31-1b38b384c009", 0), ("ee12f906-d277-404b-b6da-e5fa1a576df5", 0), // USB, USB 3 link, PCIe
                ("d639518a-e56d-4345-8af2-b9f32fb26109", 0), ("d3d55efd-c1ff-424e-9dc3-441be7833010", 0), ("0b2d69d7-a2a1-449c-9680-f91c70521c60", 0), // NVMe, SATA
                ("6738e2c4-e8a5-4a42-b16a-e040e769756e", 0), ("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e", 900), // hard disk, screen
            })
                Assert.Equal(value, Ac(plan, new Guid(setting), CpuSamples.Other));
            Assert.DoesNotContain(plan.Settings, s => s.Subgroup == new Guid("4f971e89-eebd-4455-a8de-9e59040e7347")); // power button and lid
            Assert.DoesNotContain(plan.Settings, s => s.Setting == new Guid("abfc2519-3608-4c2a-94ea-171b0ed546ab"));  // "Allow standby states"
        }
    }

    [Fact]
    public void EveryValueSaysWhyAndWhereItComesFrom()
    {
        foreach (var s in KosPowerPlans.All.SelectMany(p => p.Settings))
        {
            Assert.False(string.IsNullOrWhiteSpace(s.WhyEnglish), s.Name);
            Assert.NotEqual(s.WhyEnglish, s.WhyPortuguese);
            if (s.Setting == IdleDisable) Assert.StartsWith("KOS's own decision", s.Source);
            else Assert.StartsWith("https://learn.microsoft.com/en-us/", s.Source);
        }
    }

    /// <summary>Every value of every plan, by hand: a changed or mistyped id or value fails here. "subgroup setting plugged in/on battery", ! = with one thread per core, - = not written.</summary>
    [Theory]
    [InlineData("intel", "c839b18e-817e-4824-836c-9a542f5363ed", "54533251-82be-4824-96c1-47b60b740d00 5d76a2ca-e8c0-402f-a133-2158492d58ad 0/-!1", "54533251-82be-4824-96c1-47b60b740d00 893dee8e-2bef-41e0-89c6-b55d0929964c 100/-", "54533251-82be-4824-96c1-47b60b740d00 0cc5b647-c1df-4637-891a-dec35c318583 100/-")]
    [InlineData("intel-hybrid", "383932db-8c26-4e36-a019-fcade574d574", "54533251-82be-4824-96c1-47b60b740d00 5d76a2ca-e8c0-402f-a133-2158492d58ad 0/-", "54533251-82be-4824-96c1-47b60b740d00 893dee8e-2bef-41e0-89c6-b55d0929964c 100/-", "54533251-82be-4824-96c1-47b60b740d00 893dee8e-2bef-41e0-89c6-b55d0929964d 100/-",
        "54533251-82be-4824-96c1-47b60b740d00 893dee8e-2bef-41e0-89c6-b55d0929964e 100/-", "54533251-82be-4824-96c1-47b60b740d00 0cc5b647-c1df-4637-891a-dec35c318583 100/-", "54533251-82be-4824-96c1-47b60b740d00 0cc5b647-c1df-4637-891a-dec35c318584 100/-")]
    [InlineData("ryzen", "45dde93a-79d5-40f5-8949-22e02a817dc3", "54533251-82be-4824-96c1-47b60b740d00 5d76a2ca-e8c0-402f-a133-2158492d58ad 0/-", "54533251-82be-4824-96c1-47b60b740d00 893dee8e-2bef-41e0-89c6-b55d0929964c 100/-", "54533251-82be-4824-96c1-47b60b740d00 0cc5b647-c1df-4637-891a-dec35c318583 100/-")]
    [InlineData("ryzen-x3d", "dfbe58a9-60e0-4238-a2b8-4c4d133eaffe", "54533251-82be-4824-96c1-47b60b740d00 0cc5b647-c1df-4637-891a-dec35c318583 0/-", "238c9fa8-0aad-41ed-83f4-97be242c8f20 29f6c1db-86da-48c5-9fdb-f2b67b1f44da 0/-")]
    public void EveryValueIsTheOneDecided(string id, string scheme, params string[] own)
    {
        string[] common = ["2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0/0", "2a737441-1930-4402-8d77-b2bebba308a3 d4e98f31-5ffe-4ce1-be31-1b38b384c009 0/0", "501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 0/0", "0012ee47-9041-4b5d-9b77-535fba8b1442 d639518a-e56d-4345-8af2-b9f32fb26109 0/0",
            "0012ee47-9041-4b5d-9b77-535fba8b1442 d3d55efd-c1ff-424e-9dc3-441be7833010 0/0", "0012ee47-9041-4b5d-9b77-535fba8b1442 0b2d69d7-a2a1-449c-9680-f91c70521c60 0/0", "0012ee47-9041-4b5d-9b77-535fba8b1442 6738e2c4-e8a5-4a42-b16a-e040e769756e 0/0", "7516b95f-f776-4464-8c53-06167f40cc99 3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e 900/-"];
        var plan = Plan(id);
        Assert.Equal(new Guid(scheme), plan.Scheme);
        Assert.Equal([.. common, .. own], plan.Settings.Select(s => $"{s.Subgroup} {s.Setting} {s.Ac}/{s.Dc?.ToString() ?? "-"}{(s.AcOneThread is { } one ? $"!{one}" : "")}"));
    }

    /// <summary>A value outside the list would only show when the plan is made: checked against this Windows, where it has the setting.</summary>
    [Fact]
    public void WindowsAcceptsEveryValue()
    {
        var known = 0;
        foreach (var s in KosPowerPlans.All.SelectMany(p => p.Settings).DistinctBy(s => (s.Setting, s.Ac)))
        {
            var meta = PowerPlans.Metadata(s.Subgroup, s.Setting);
            if (meta.Kind == PowerValueKind.ReadOnly) continue; // not on this Windows
            known++;
            foreach (var value in new[] { s.Ac, s.Dc ?? s.Ac, s.AcOneThread ?? s.Ac }) Assert.Null(PowerPlans.Validate(meta, value));
        }
        Assert.True(known >= 5, $"Windows knows only {known} of the settings");
    }
}
