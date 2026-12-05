using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The harness that runs in the VM (read, apply every option, read back, restore, read) is itself checked here with fakes: it must report a failed apply, a failed
/// restore, a refusal and an unavailable tweak, and it must refuse to run anywhere but a VMware test VM.
/// </summary>
public class TweakHarnessTests
{
    sealed class MemSetting(string key, string? value, string? unavailable = null) : ISetting
    {
        public string? Value = value;
        public string Key => key;
        public string Display => key;
        public bool MachineWide => false;
        public string? Unavailable() => unavailable;
        public string? Read() => Value;
        public void Write(string? v) => Value = v;
    }

    /// <summary>Applies by writing the targets, restores the raw values it saw first; each behaviour can be broken to see the harness notice.</summary>
    sealed class FakeOps : ITweakHarnessOps
    {
        public bool ApplyWritesNothing, RestoreWritesNothing, RefuseApply, Throw, RestoreRefuses, StateOddAfterRestore, RestoreWritesTheOptionExplicitly;
        public MemSetting? RestoreLeavesAnIgnoredSettingChanged;
        public bool RestoreDeletesTheValue;
        Dictionary<string, string?>? _original;
        bool _restored;

        public TweakState Query(Tweak tweak) => StateOddAfterRestore && _restored ? new TweakState(TweakStatus.Unknown, null, "odd") : TweakEvaluator.Evaluate(tweak);
        public Task<OperationResult> ApplyAsync(Tweak tweak, string option)
        {
            if (Throw) throw new InvalidOperationException("boom");
            if (RefuseApply) return Task.FromResult(new OperationResult(false, "refused: Tamper Protection is on", Query(tweak)));
            _original ??= tweak.Specs.ToDictionary(s => s.Setting.Key, s => s.Setting.Read());
            if (!ApplyWritesNothing)
                foreach (var s in tweak.Specs) if (s.Targets.TryGetValue(option, out var t) && !t.Ignore) s.Setting.Write(t.Value);
            return Task.FromResult(new OperationResult(true, "ok", Query(tweak)));
        }
        public Task<OperationResult> RestoreOriginalAsync(Tweak tweak)
        {
            if (RestoreRefuses) return Task.FromResult(new OperationResult(false, "can't restore", Query(tweak)));
            _restored = true;
            if (RestoreLeavesAnIgnoredSettingChanged is { } ignored)
            {
                foreach (var s in tweak.Specs) if (_original is not null && s.Setting is not MemSetting { Key: "other" }) s.Setting.Write(_original[s.Setting.Key]);
                if (RestoreWritesTheOptionExplicitly) foreach (var s in tweak.Specs) if (s.Targets.TryGetValue("off", out var t0) && !t0.Ignore) s.Setting.Write(t0.Value);
                ignored.Write("9");
            }
            else if (RestoreDeletesTheValue)
            {
                foreach (var s in tweak.Specs) s.Setting.Write(null);
            }
            else if (RestoreWritesTheOptionExplicitly)
            {
                // like TweakEngine re-applying the option that the absent original matched: the option's own value is written, where nothing was
                foreach (var s in tweak.Specs) if (s.Targets.TryGetValue("off", out var t) && !t.Ignore) s.Setting.Write(t.Value);
            }
            else if (!RestoreWritesNothing && _original is not null) foreach (var s in tweak.Specs) s.Setting.Write(_original[s.Setting.Key]);
            return Task.FromResult(new OperationResult(true, "restored", Query(tweak)));
        }
        public IReadOnlyDictionary<string, string?> ReadRaw(Tweak tweak) => TweakHarness.ReadRawFrom(tweak);
    }

    static Tweak Make(MemSetting a, MemSetting? b = null)
    {
        var t = Tweak.Toggle("t", "Test tweak", "d", "Windows").Add(a, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        if (b is not null) t.Add(b, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        return t;
    }

    [Fact]
    public async Task AWorkingTweakPassesAndEverythingIsPutBack()
    {
        var a = new MemSetting("k", "0");
        var row = await TweakHarness.RunOneAsync(Make(a), new FakeOps());
        Assert.Equal(HarnessStatus.Pass, row.Status);
        Assert.All(row.Options, o => Assert.Equal(HarnessStatus.Pass, o.Status));
        Assert.Equal(2, row.Options.Count);
        Assert.Equal("0", a.Value);                               // the original value is back
        Assert.StartsWith("restored", row.Restore);
    }

    [Fact]
    public async Task AnApplyThatChangesNothingIsAFailure()
    {
        var row = await TweakHarness.RunOneAsync(Make(new MemSetting("k", "0")), new FakeOps { ApplyWritesNothing = true });
        // "off" is already the state: nothing to prove there, but "on" is applied and read back as off.
        Assert.Equal(HarnessStatus.Fail, row.Status);
        Assert.Contains(row.Options, o => o.Option == "on" && o.Status == HarnessStatus.Fail && o.Detail.Contains("read"));
    }

    [Fact]
    public async Task ARestoreThatLeavesAValueChangedIsAFailureNamingTheSetting()
    {
        var a = new MemSetting("k", "0");
        var row = await TweakHarness.RunOneAsync(Make(a), new FakeOps { RestoreWritesNothing = true });
        Assert.Equal(HarnessStatus.Fail, row.Status);
        Assert.Contains("k: 0 -> ", row.Restore);
        Assert.NotEqual("0", a.Value);
    }

    [Fact]
    public async Task WithTwoSettingsADifferenceInOneIsNamedAndTheOtherIsNot()
    {
        var a = new MemSetting("a", "0");
        var b = new MemSetting("b", "0");
        var t = Make(a, b);
        var row = await TweakHarness.RunOneAsync(t, new FakeOps());
        Assert.Equal(HarnessStatus.Pass, row.Status);
        var before = TweakHarness.ReadRawFrom(t);
        b.Value = "9"; // the restore "forgot" b
        var diff = TweakHarness.Differences(before, TweakHarness.ReadRawFrom(t));
        Assert.Equal(["b: 0 -> 9"], diff);
    }

    [Fact]
    public async Task EqualValuesButAStateThatReadsDifferentlyAfterTheRestoreIsAFailure()
    {
        var row = await TweakHarness.RunOneAsync(Make(new MemSetting("k", "0")), new FakeOps { StateOddAfterRestore = true });
        Assert.Equal(HarnessStatus.Fail, row.Status);
        Assert.Contains("values equal but the state reads", row.Restore);
    }

    [Fact]
    public async Task ARestoredTweakWhoseStateReadsTheSameButWhoseValueChangedToAnotherValueIsAFailure()
    {
        // the hyper-v / transparent-taskbar pattern: the option's own setting reads the same, but another value was left at something else
        var a = new MemSetting("k", "0");
        var other = new MemSetting("other", "0");
        var tweak = Tweak.Toggle("t", "Test tweak", "d", "Windows").Add(a, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")))
            .Add(other, (Tweak.On, Target.Any), (Tweak.Off, Target.Any));
        var row = await TweakHarness.RunOneAsync(tweak, new FakeOps { RestoreLeavesAnIgnoredSettingChanged = other });
        Assert.Equal(HarnessStatus.Fail, row.Status);
        Assert.Contains("changed to another value", row.Restore);
        Assert.Contains("other: 0 -> 9", row.Restore);
    }

    [Fact]
    public async Task AFormOnlyDifferenceNextToARealChangeIsAFailureNotInexact()
    {
        // k: absent -> written explicitly as the option's own value (form only), and `other` (ignored by every option) moved from 0 to 9 in the same restore
        var k = new MemSetting("k", null);
        var other = new MemSetting("other", "0");
        var tweak = Tweak.Toggle("t", "Test tweak", "d", "Windows").Add(k, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.SetOrAbsent("0")))
            .Add(other, (Tweak.On, Target.Any), (Tweak.Off, Target.Any));
        var row = await TweakHarness.RunOneAsync(tweak, new FakeOps { RestoreLeavesAnIgnoredSettingChanged = other, RestoreWritesTheOptionExplicitly = true });
        Assert.Equal(HarnessStatus.Fail, row.Status);
        Assert.Contains("k: (absent) -> 0", row.Restore);
        Assert.Contains("other: 0 -> 9", row.Restore);
    }

    [Fact]
    public async Task ADeletedValueWhereTheOptionTreatsAbsentAsItselfIsInexactToo()
    {
        var k = new MemSetting("k", "0");   // the explicit value of the option
        var tweak = Tweak.Toggle("t", "Test tweak", "d", "Windows").Add(k, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.SetOrAbsent("0")));
        var row = await TweakHarness.RunOneAsync(tweak, new FakeOps { RestoreDeletesTheValue = true });
        Assert.Equal(HarnessStatus.Inexact, row.Status);
        Assert.Contains("k: 0 -> (absent)", row.Restore);
    }

    [Fact]
    public async Task AnOriginalThatMatchedNoOptionIsNeverJudgedAsInexact_AChangedIgnoredSettingIsAFailure()
    {
        var k = new MemSetting("k", null);            // nothing set: the state matches no option, so there is no option whose form could explain a difference
        var other = new MemSetting("other", "0");
        var tweak = Tweak.Toggle("t", "Test tweak", "d", "Windows").Add(k, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")))
            .Add(other, (Tweak.On, Target.Any), (Tweak.Off, Target.Any));
        var row = await TweakHarness.RunOneAsync(tweak, new FakeOps { RestoreLeavesAnIgnoredSettingChanged = other });
        Assert.Equal(HarnessStatus.Fail, row.Status);
        Assert.Contains("changed to another value", row.Restore);
    }

    [Fact]
    public async Task ARefusedRestoreOfARestorableTweakThatLeftValuesChangedIsAFailure()
    {
        var row = await TweakHarness.RunOneAsync(Make(new MemSetting("k", "0")), new FakeOps { RestoreRefuses = true });
        Assert.Equal(HarnessStatus.Fail, row.Status);
        Assert.Contains("restore refused", row.Restore);
        Assert.Contains("settings left changed", row.Restore);
    }

    /// <summary>A program one option installs (Open-Shell): unavailable until something is written, then readable.</summary>
    sealed class InstalledOnWrite(string key) : ISetting
    {
        public string? Value;
        public string Key => key;
        public string Display => key;
        public bool MachineWide => false;
        public string? Unavailable() => Value is null ? "not installed" : null;
        public string? Read() => Value;
        public void Write(string? v) => Value ??= v ?? "installed"; // installing is one-way: a later write doesn't remove it
    }

    static Tweak WithAnInstall(MemSetting main, ISetting installed, bool optional) =>
        Tweak.Toggle("t", "Test tweak", "d", "Windows").Add(main, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")))
            .AddSpec(installed, optional, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Any));

    [Fact]
    public async Task AnOptionalProgramAnOptionInstalled_StaysAfterTheRestore_AndIsInexactNotAFailure()
    {
        var row = await TweakHarness.RunOneAsync(WithAnInstall(new MemSetting("k", "0"), new InstalledOnWrite("app"), optional: true), new FakeOps());
        Assert.Equal(HarnessStatus.Inexact, row.Status);
        Assert.Contains("what an option installed stays installed", row.Restore);
        Assert.Contains("app: <unavailable: not installed> -> 1", row.Restore);
    }

    [Fact]
    public async Task AnOptionalSettingThatWasAvailable_AndTheRestoreChanged_IsStillAFailure()
    {
        // Reaches the restore check: the state reads the same (the optional setting's "off" is Any), but it was available, so its change is real.
        var app = new MemSetting("app", "0");
        var row = await TweakHarness.RunOneAsync(WithAnInstall(new MemSetting("k", "0"), app, optional: true), new FakeOps { RestoreLeavesAnIgnoredSettingChanged = app });
        Assert.Equal(HarnessStatus.Fail, row.Status);
        Assert.Contains("app: 0 -> 9", row.Restore);
    }

    [Fact]
    public void OnlyAnOptionalSettingThatWasUnavailableAndNowReadsAValue_CountsAsInstalled()
    {
        var t = WithAnInstall(new MemSetting("k", "0"), new InstalledOnWrite("app"), optional: true);
        Assert.True(TweakHarness.IsInstalledByAnOption(t, ("app", "<unavailable: x>", "off")));
        Assert.False(TweakHarness.IsInstalledByAnOption(t, ("app", "0", "1")));                          // was available: a real change
        Assert.False(TweakHarness.IsInstalledByAnOption(t, ("app", "<unavailable: x>", "<read error: y>"))); // unreadable after
        Assert.False(TweakHarness.IsInstalledByAnOption(t, ("app", "<unavailable: x>", null)));
        Assert.False(TweakHarness.IsInstalledByAnOption(t, ("k", "<unavailable: x>", "1")));              // not optional
    }

    [Fact]
    public async Task AnAbsentOriginalPutBackAsTheSameOptionWrittenExplicitlyIsInexactNotAFailure()
    {
        var a = new MemSetting("k", null); // absent: the "off" option also recognises it
        var tweak = Tweak.Toggle("t", "Test tweak", "d", "Windows").Add(a, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.SetOrAbsent("0")));
        var row = await TweakHarness.RunOneAsync(tweak, new FakeOps { RestoreWritesTheOptionExplicitly = true });
        Assert.Equal(HarnessStatus.Inexact, row.Status);
        Assert.Contains("inexact", row.Restore);
        Assert.Contains("k: (absent) -> 0", row.Restore);
    }

    [Fact]
    public async Task ARefusedOptionIsReportedAsRefusedNotAsAFailure_AndAnAllRefusedTweakRestoresNothing()
    {
        var a = new MemSetting("k", "0");
        var row = await TweakHarness.RunOneAsync(Make(a), new FakeOps { RefuseApply = true });
        Assert.Equal(HarnessStatus.Refused, row.Status);
        Assert.All(row.Options, o => Assert.Equal(HarnessStatus.Refused, o.Status));
        Assert.Contains("Tamper", row.Detail);
        Assert.Equal("nothing applied, nothing to restore", row.Restore);
        Assert.Equal("0", a.Value);
    }

    [Fact]
    public async Task AnUnavailableTweakIsListedWithTheReason()
    {
        var row = await TweakHarness.RunOneAsync(Make(new MemSetting("k", "0", unavailable: "the service isn't installed")), new FakeOps());
        Assert.Equal(HarnessStatus.Unavailable, row.Status);
        Assert.Contains("isn't installed", row.Detail);
    }

    [Fact]
    public async Task AnExceptionIsAnErrorRowNotACrash()
    {
        var row = await TweakHarness.RunOneAsync(Make(new MemSetting("k", "0")), new FakeOps { Throw = true });
        Assert.Equal(HarnessStatus.Error, row.Status);
        Assert.Contains("boom", row.Detail);
    }

    [Fact]
    public async Task ARestoreTheTweakDeclaresImpossibleIsNotCountedAsFailure_ButTheChangedValuesAreStillReported()
    {
        var a = new MemSetting("k", "0");
        var tweak = Make(a);
        tweak.Restorable = false;
        var row = await TweakHarness.RunOneAsync(tweak, new FakeOps { RestoreRefuses = true });
        Assert.NotEqual(HarnessStatus.Fail, row.Status);
        Assert.Contains("settings left changed", row.Restore);
    }

    [Fact]
    public void TheSummaryAndTheJsonLineCarryTheFailures()
    {
        var rows = new[]
        {
            new HarnessRow("a", "A", HarnessStatus.Pass, "", [], "restored"),
            new HarnessRow("b", "B", HarnessStatus.Fail, "on: Fail: applied, then read Unknown", [new("on", HarnessStatus.Fail, "x \"quoted\"")], "restore left settings changed: k: 0 -> 1"),
        };
        var summary = TweakHarness.Summary(rows);
        Assert.Contains("tweaks: 2", summary);
        Assert.Contains("Fail 1", summary);
        Assert.Contains("Fail: b:", summary);
        var line = TweakHarness.ToJsonLine(rows[1]);
        using var doc = System.Text.Json.JsonDocument.Parse(line);
        Assert.Equal("b", doc.RootElement.GetProperty("id").GetString());
        Assert.Equal("x \"quoted\"", doc.RootElement.GetProperty("options")[0].GetProperty("detail").GetString());
    }

    [Fact]
    public void TheFirewallTweakIsSkippedUnlessTheRunAllowsIt_OnlyTheTweaksThatSwitchTheKosFirewall()
    {
        var firewall = KosToolbox.Core.Catalog.KosCatalog.Find("firewall")!;
        Assert.Contains("VM job channel", TweakHarness.SkipReason(firewall, allowFirewall: false));
        Assert.Null(TweakHarness.SkipReason(firewall, allowFirewall: true));
        var other = KosToolbox.Core.Catalog.KosCatalog.Find("drive-remapping-mitigation")!;
        Assert.Null(TweakHarness.SkipReason(other, allowFirewall: false));
        // and nothing else in the catalog is held back by this rule
        var held = KosToolbox.Core.Catalog.KosCatalog.Tweaks.Where(t => TweakHarness.SkipReason(t, false) is not null).Select(t => t.Id).ToList();
        Assert.Equal(["firewall"], held);
    }

    [Theory]
    [InlineData("VMware, Inc.", true, true, null)]
    [InlineData("vmware, inc.", true, true, null)]
    [InlineData("ASUSTeK COMPUTER INC.", true, true, "not a VMware")]
    [InlineData(null, true, true, "not a VMware")]
    [InlineData("VMware, Inc.", false, true, "kosagent")]
    [InlineData("VMware, Inc.", true, false, "not elevated")]
    public void TheHarnessRunsOnlyInAVmwareTestVmWithTheAgent(string? manufacturer, bool agent, bool admin, string? problemContains)
    {
        var problem = HarnessGuard.Problem(manufacturer, agent, admin);
        if (problemContains is null) Assert.Null(problem);
        else Assert.Contains(problemContains, problem);
    }
}
