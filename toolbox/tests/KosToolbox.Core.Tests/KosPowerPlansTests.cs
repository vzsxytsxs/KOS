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

    /// <param name="idleDisabled">1 = C-states off.</param>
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
    [InlineData(nameof(CpuSamples.R7950X3D), "ryzen-x3d", 0)]
    public void EachProcessorGetsItsPlanAndItsIdleStates(string sample, string plan, int idleDisabled)
    {
        var cpu = CpuSamples.Get(sample);
        var chosen = KosPowerPlans.For(cpu, laptop: false);
        Assert.Equal(plan, chosen?.Id);
        Assert.Equal((uint)idleDisabled, Ac(chosen!, IdleDisable, cpu));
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

    /// <summary>Windows in memory: the two base plans, the older KOS plan active, and every setting the plans write except the ones in <see cref="Missing"/>.</summary>
    sealed class FakeStore : IPlanStore
    {
        public readonly Dictionary<(Guid Scheme, Guid Setting, bool Ac), uint> Values = [];
        public readonly HashSet<Guid> Plans = [HighPerformance, Balanced, KosPowerPlans.Previous];
        public readonly HashSet<Guid> Missing = [];
        public Guid? RefuseWrite, IgnoreWrite;
        public bool FailNaming, IgnoreActivate;
        public Guid ActivePlan = KosPowerPlans.Previous;
        public static readonly Guid Other = new("11111111-2222-3333-4444-555555555555"); // one no KOS plan writes
        static readonly List<(Guid Sub, Guid Setting)> Known = [.. KosPowerPlans.All.SelectMany(p => p.Settings).Select(s => (s.Subgroup, s.Setting)).Distinct(), (Guid.Empty, Other)];

        public FakeStore() { foreach (var p in Plans) foreach (var s in Known) { Values[(p, s.Setting, true)] = 7; Values[(p, s.Setting, false)] = 8; } }
        public void Duplicate(Guid source, Guid scheme, string name, string description)
        {
            Plans.Add(scheme);
            foreach (var v in Values.Where(v => v.Key.Scheme == source).ToList()) Values[(scheme, v.Key.Setting, v.Key.Ac)] = v.Value;
            if (FailNaming) throw new InvalidOperationException();
        }
        public void Delete(Guid scheme) => Plans.Remove(scheme);
        public bool Exists(Guid scheme) => Plans.Contains(scheme);
        public void Activate(Guid scheme) { if (!IgnoreActivate) ActivePlan = scheme; }
        public Guid Active() => ActivePlan;
        public bool Has(Guid sub, Guid setting) => !Missing.Contains(setting);
        public IEnumerable<(Guid Sub, Guid Setting)> Settings(Guid scheme) => Known.Where(s => Has(s.Sub, s.Setting));
        public void Write(IReadOnlyList<PowerWrite> writes)
        {
            foreach (var w in writes)
            {
                if (w.Setting == RefuseWrite) throw new UnauthorizedAccessException();
                Assert.True(Has(w.Subgroup, w.Setting), "a setting this Windows doesn't have was written");
                if (w.Setting != IgnoreWrite) Values[(w.Scheme, w.Setting, w.Ac)] = w.Value;
            }
        }
        public uint? Read(Guid scheme, Guid sub, Guid setting, bool ac) => Plans.Contains(scheme) ? Values[(scheme, setting, ac)] : null;
    }

    [Fact]
    public void MakingThePlanWritesItsValuesAndLeavesTheOthersAlone()
    {
        var store = new FakeStore();
        var before = store.Values.ToDictionary();
        var plan = Plan("intel");
        KosPowerPlans.Create(plan, store, CpuSamples.I5_9400F, null);

        Assert.Contains(plan.Scheme, store.Plans);
        Assert.Equal(1u, store.Values[(plan.Scheme, IdleDisable, true)]);
        Assert.Equal(8u, store.Values[(plan.Scheme, IdleDisable, false)]); // on battery: not written
        Assert.Equal(7u, store.Values[(plan.Scheme, FakeStore.Other, true)]);
        Assert.All(before, v => Assert.Equal(v.Value, store.Values[v.Key])); // Windows' plans and the older KOS plan
        Assert.Empty(KosPowerPlans.Differences(plan, store, CpuSamples.I5_9400F, null));
    }

    [Theory]
    [InlineData("on", nameof(CpuSamples.I5_9400F), 0)]
    [InlineData("off", nameof(CpuSamples.I7_8700K), 1)]
    [InlineData(null, nameof(CpuSamples.I7_8700K), 0)]
    public void TheUsersCStatesChoiceWinsOverTheTable(string? choice, string sample, int value)
    {
        var store = new FakeStore();
        KosPowerPlans.Create(Plan("intel"), store, CpuSamples.Get(sample), choice);
        Assert.Equal((uint)value, store.Values[(Plan("intel").Scheme, IdleDisable, true)]);
    }

    [Fact]
    public void ASettingThisWindowsDoesNotHaveIsSkippedAndNamed()
    {
        var store = new FakeStore();
        store.Missing.Add(MinCores1);
        KosPowerPlans.Create(Plan("intel-hybrid"), store, CpuSamples.I7_13700K, null);
        Assert.Equal(MinCores1, Assert.Single(KosPowerPlans.Skipped(Plan("intel-hybrid"), store)).Setting);
        Assert.Equal(100u, store.Values[(Plan("intel-hybrid").Scheme, MinCores, true)]);
    }

    [Theory]
    [InlineData(true)]  // Windows refuses a write
    [InlineData(false)] // or takes it and keeps the old value
    public void AFailureInTheMiddleLeavesNoHalfMadePlan(bool refused)
    {
        var store = new FakeStore();
        if (refused) store.RefuseWrite = MinCores; else store.IgnoreWrite = MinCores;
        Assert.ThrowsAny<Exception>(() => KosPowerPlans.Create(Plan("intel"), store, CpuSamples.I5_9400F, null));
        Assert.DoesNotContain(Plan("intel").Scheme, store.Plans);
        Assert.Contains(KosPowerPlans.Previous, store.Plans);
    }

    [Fact]
    public void ACopyThatCouldNotBeNamedIsDeleted()
    {
        var store = new FakeStore { FailNaming = true };
        Assert.Throws<InvalidOperationException>(() => KosPowerPlans.Create(Plan("intel"), store, CpuSamples.I5_9400F, null));
        Assert.DoesNotContain(Plan("intel").Scheme, store.Plans);
    }

    [Fact]
    public void APlanAlreadyInstalledIsNeitherMadeAgainNorDeleted()
    {
        var store = new FakeStore();
        KosPowerPlans.Create(Plan("intel"), store, CpuSamples.I5_9400F, null);
        store.Values[(Plan("intel").Scheme, MinState, true)] = 5;
        Assert.Throws<InvalidOperationException>(() => KosPowerPlans.Create(Plan("intel"), store, CpuSamples.I5_9400F, null));
        Assert.Equal(5u, store.Read(Plan("intel").Scheme, Guid.Empty, MinState, true));
    }

    /// <summary>The image's first boot, and the Desktop power profile.</summary>
    [Fact]
    public void TheDesktopProfileMakesThePlanOnceAndKeepsWhatWasEdited()
    {
        var store = new FakeStore();
        Assert.True(KosPowerPlans.UseForDesktop(store, CpuSamples.I5_9400F, null));
        Assert.Equal(Plan("intel").Scheme, store.ActivePlan);
        Assert.Equal(1u, store.Values[(Plan("intel").Scheme, IdleDisable, true)]);

        store.Values[(Plan("intel").Scheme, MinState, true)] = 5;
        store.ActivePlan = Balanced;
        Assert.True(KosPowerPlans.UseForDesktop(store, CpuSamples.I5_9400F, null));
        Assert.Equal(Plan("intel").Scheme, store.ActivePlan);
        Assert.Equal(5u, store.Values[(Plan("intel").Scheme, MinState, true)]);

        store = new FakeStore();
        Assert.False(KosPowerPlans.UseForDesktop(store, CpuSamples.Other, null)); // no plan for it: nothing made, nothing activated
        Assert.Equal((3, KosPowerPlans.Previous), (store.Plans.Count, store.ActivePlan));

        store = new FakeStore { IgnoreActivate = true };
        Assert.Throws<InvalidOperationException>(() => KosPowerPlans.UseForDesktop(store, CpuSamples.I5_9400F, null));
    }

    /// <summary>The script's own lines, with a stand-in for the engine and powercfg: only a made plan keeps the general one away.</summary>
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(3, true, false)]     // no plan for this processor
    [InlineData(1, true, true)]      // it failed: said
    [InlineData(-1073741819, true, true)] // it crashed
    [InlineData(null, true, false)]  // no engine
    public void TheScriptFallsBackToTheGeneralPlan(int? engineExit, bool general, bool warned)
    {
        var bat = File.ReadAllText(Path.Combine(RepoRoot(), @"image\src\ProgramData\TheKOS\Setup\4-Tweaking\Bats\Configure Powersavings.bat")).Replace("\r\n", "\n");
        var from = bat.IndexOf("set \"kosPlan=\"", StringComparison.Ordinal);
        var lines = bat[from..bat.IndexOf("powercfg /SETACVALUEINDEX", from, StringComparison.Ordinal)];
        const string engine = @"""%kosEngine%"" --setup", folder = @"=%%b\KOS\engine"; // %%b: Program Files, read from the registry
        Assert.Contains(engine, lines);
        Assert.Contains(folder, lines);
        Assert.DoesNotContain("%Program", lines); // a variable a user can change must not choose what runs as administrator
        lines = lines.Replace(engine, @"call ""%kosEngine:.exe=.cmd%"" --setup").Replace(folder, @"=%KOS_TEST%\KOS\engine").Replace("powercfg ", "call \"%~dp0plan.cmd\" ");
        var dir = Directory.CreateTempSubdirectory("kos-plan-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "test.bat"), $"@echo off\r\nset \"failed=\"\r\n{lines.Replace("\n", "\r\n")}\r\nif defined failed echo FAILED\r\nexit /b 0\r\n");
            File.WriteAllText(Path.Combine(dir, "plan.cmd"), "@echo PLAN %*\r\n@exit /b 0\r\n");
            File.WriteAllText(Path.Combine(dir, "co.pow"), "");
            if (engineExit is { } code)
            {
                Directory.CreateDirectory(Path.Combine(dir, @"KOS\engine"));
                File.WriteAllText(Path.Combine(dir, @"KOS\engine\KosEngine.exe"), ""); // only its presence is looked at
                File.WriteAllText(Path.Combine(dir, @"KOS\engine\KosEngine.cmd"), $"@exit /b {code}\r\n");
            }
            var info = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c \"{Path.Combine(dir, "test.bat")}\"")
                { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            info.Environment["KOS_TEST"] = dir;
            info.Environment["windir"] = dir;
            info.Environment["PATH"] = Environment.SystemDirectory; // findstr, reg
            using var p = System.Diagnostics.Process.Start(info)!;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            Assert.Equal(general, output.Contains("PLAN /setactive b0a71852"));
            Assert.Equal(!general, output.Contains("KOS power plan for this processor activated"));
            Assert.Equal(warned, output.Contains("[WARNING]"));
            Assert.DoesNotContain("FAILED", output);
        }
        finally { Directory.Delete(dir, true); }
    }

    static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, @"data\power-plans.json"))) dir = Path.GetDirectoryName(dir) ?? throw new InvalidOperationException("the repository wasn't found");
        return dir;
    }

    [Theory]
    [InlineData("auto", null)]
    [InlineData("on", "on")]
    [InlineData("off", "off")]
    [InlineData("0", "on")]  // a backup from when this was a plain plan setting
    [InlineData("1", "off")]
    public void AnOlderBackupOfTheCStatesIsStillRead(string value, string? choice) => Assert.Equal(choice, CStates.Choice(value));

    [Fact]
    public void AnUnknownCStatesValueIsRefused() => Assert.Throws<ArgumentException>(() => CStates.Choice("2"));

    [Fact]
    public void WhatWasEditedIsListedAndPutBack()
    {
        var store = new FakeStore();
        var plan = Plan("intel");
        KosPowerPlans.Create(plan, store, CpuSamples.I5_9400F, null);
        store.Values[(plan.Scheme, MinState, true)] = 5;          // a KOS value
        store.Values[(plan.Scheme, FakeStore.Other, false)] = 99; // one that comes from the base

        var found = KosPowerPlans.Differences(plan, store, CpuSamples.I5_9400F, null);
        Assert.Equal([(MinState, true, 5u, 100u), (FakeStore.Other, false, 99u, 8u)], found.Select(d => (d.Setting, d.Ac, d.Now, d.Original)).ToList());

        KosPowerPlans.Reset(plan, store, CpuSamples.I5_9400F, null);
        Assert.Empty(KosPowerPlans.Differences(plan, store, CpuSamples.I5_9400F, null));
        Assert.Equal(8u, store.Values[(plan.Scheme, FakeStore.Other, false)]);
    }

    [Theory]
    [InlineData(1, null, 1, "auto")]
    [InlineData(0, null, 0, "auto")]
    [InlineData(0, null, 1, "on")]   // the older KOS plan on an i5-9400F
    [InlineData(1, "off", 1, "off")] // chosen, though automatic is the same value
    [InlineData(1, "off", 0, "off")]
    [InlineData(0, "off", 0, "on")]  // another plan is active, or something else changed it
    public void TheCStatesOptionShown(int value, string? saved, int automatic, string option) => Assert.Equal(option, CStates.Option((uint)value, saved, (uint)automatic));

    [Fact]
    public void AutomaticCStatesFollowTheActiveKosPlanElseThePc()
    {
        Assert.Equal(1u, CStates.Automatic(Balanced, CpuSamples.I5_9400F, laptop: false));
        Assert.Equal(0u, CStates.Automatic(Balanced, CpuSamples.I5_9400F, laptop: true));
        Assert.Equal(0u, CStates.Automatic(Plan("ryzen").Scheme, CpuSamples.I5_9400F, laptop: false));
        Assert.Equal(0u, CStates.Automatic(Balanced, CpuSamples.Other, laptop: false));
    }

    [Theory]
    [InlineData(0x0A, true)]  // notebook
    [InlineData(0x8A, true)]  // the same, with the lock flag
    [InlineData(0x1F, true)]  // convertible
    [InlineData(0x03, false)] // desktop
    public void TheEnclosureSaysIfItIsALaptop(int type, bool laptop) =>
        Assert.Equal(laptop, Chassis.IsLaptop([new SmbiosStructure(3, [3, 9, 0, 0, 0, (byte)type, 0, 0, 0], [])]));

    [Fact]
    public void OnlyAKosPlanCanBeMadeOrPutBack()
    {
        foreach (var op in new[] { PowerPlanOp.CreateKos, PowerPlanOp.ResetKos })
        {
            PowerPlans.CheckShape(new PowerPlanOp { Op = op, Scheme = Plan("ryzen").Scheme });
            Assert.Throws<InvalidOperationException>(() => PowerPlans.CheckShape(new PowerPlanOp { Op = op, Scheme = KosPowerPlans.Previous }));
            Assert.Throws<InvalidOperationException>(() => PowerPlans.CheckShape(new PowerPlanOp { Op = op, Scheme = Plan("ryzen").Scheme, Name = "x" }));
        }
    }

    /// <summary>Every value of every plan, by hand: a changed or mistyped id or value fails here. "subgroup setting plugged in/on battery", ! = with one thread per core, - = not written.</summary>
    [Theory]
    [InlineData("intel", "c839b18e-817e-4824-836c-9a542f5363ed", "54533251-82be-4824-96c1-47b60b740d00 5d76a2ca-e8c0-402f-a133-2158492d58ad 0/-!1", "54533251-82be-4824-96c1-47b60b740d00 893dee8e-2bef-41e0-89c6-b55d0929964c 100/-", "54533251-82be-4824-96c1-47b60b740d00 0cc5b647-c1df-4637-891a-dec35c318583 100/-")]
    [InlineData("intel-hybrid", "383932db-8c26-4e36-a019-fcade574d574", "54533251-82be-4824-96c1-47b60b740d00 5d76a2ca-e8c0-402f-a133-2158492d58ad 0/-", "54533251-82be-4824-96c1-47b60b740d00 893dee8e-2bef-41e0-89c6-b55d0929964c 100/-", "54533251-82be-4824-96c1-47b60b740d00 893dee8e-2bef-41e0-89c6-b55d0929964d 100/-",
        "54533251-82be-4824-96c1-47b60b740d00 893dee8e-2bef-41e0-89c6-b55d0929964e 100/-", "54533251-82be-4824-96c1-47b60b740d00 0cc5b647-c1df-4637-891a-dec35c318583 100/-", "54533251-82be-4824-96c1-47b60b740d00 0cc5b647-c1df-4637-891a-dec35c318584 100/-")]
    [InlineData("ryzen", "45dde93a-79d5-40f5-8949-22e02a817dc3", "54533251-82be-4824-96c1-47b60b740d00 5d76a2ca-e8c0-402f-a133-2158492d58ad 0/-", "54533251-82be-4824-96c1-47b60b740d00 893dee8e-2bef-41e0-89c6-b55d0929964c 100/-", "54533251-82be-4824-96c1-47b60b740d00 0cc5b647-c1df-4637-891a-dec35c318583 100/-")]
    [InlineData("ryzen-x3d", "dfbe58a9-60e0-4238-a2b8-4c4d133eaffe", "54533251-82be-4824-96c1-47b60b740d00 5d76a2ca-e8c0-402f-a133-2158492d58ad 0/-", "54533251-82be-4824-96c1-47b60b740d00 0cc5b647-c1df-4637-891a-dec35c318583 0/-", "238c9fa8-0aad-41ed-83f4-97be242c8f20 29f6c1db-86da-48c5-9fdb-f2b67b1f44da 0/-")]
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
