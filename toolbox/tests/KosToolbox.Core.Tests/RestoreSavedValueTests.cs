using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// "Restore original" puts back what a tweak's settings held before the first change, including a value that was ABSENT (it is deleted again) and a custom one, but only for the
/// settings the tweak itself writes and only for a value of the right shape: the saved values live in files that unelevated programs can edit (BUG-R1 of the harness, Phase 2).
/// </summary>
[Collection("AppPaths.DataRoot")] // the engine keeps its backups in a file under the data root: one class at a time
public class RestoreSavedValueTests
{
    static RegistrySetting Reg(RegistryValueKind kind) => new(Hive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "Test", kind);

    [Theory]
    [InlineData(RegistryValueKind.DWord, null, true)]       // absent: the value is deleted
    [InlineData(RegistryValueKind.DWord, "2", true)]        // a custom number
    [InlineData(RegistryValueKind.DWord, "4294967295", true)]
    [InlineData(RegistryValueKind.DWord, "abc", false)]
    [InlineData(RegistryValueKind.DWord, "-1", false)]
    [InlineData(RegistryValueKind.DWord, "4294967296", false)]
    [InlineData(RegistryValueKind.QWord, "18446744073709551615", true)]
    [InlineData(RegistryValueKind.QWord, "1.5", false)]
    [InlineData(RegistryValueKind.Binary, "0A1B", true)]
    [InlineData(RegistryValueKind.Binary, "0A1", false)]      // odd length
    [InlineData(RegistryValueKind.Binary, "0G", false)]
    [InlineData(RegistryValueKind.String, "Auto", true)]
    [InlineData(RegistryValueKind.String, "a\r\nb", false)]   // control characters
    [InlineData(RegistryValueKind.MultiString, "a\nb", true)]
    [InlineData(RegistryValueKind.MultiString, "a\u0001b", false)]
    public void ARegistrySettingAcceptsAbsentAndAWellFormedValueOfItsKind(RegistryValueKind kind, string? value, bool accepted)
    {
        var spec = new SettingSpec { Setting = Reg(kind), Targets = new Dictionary<string, Target> { [Tweak.On] = Target.Set("1"), [Tweak.Off] = Target.Set("0") } };
        Assert.Equal(accepted, TweakEngine.Restorable(spec, value));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("Auto", true)]
    [InlineData("Off", true)]
    [InlineData("SpecialMode", true)]
    [InlineData("Auto; calc", false)]
    [InlineData("a b", false)]
    [InlineData("", false)]
    [InlineData("{current}", false)]
    public void ABcdElementAcceptsAbsentAndOneSafeToken(string? value, bool accepted)
    {
        var spec = new SettingSpec { Setting = new BcdSetting("hypervisorlaunchtype"), Targets = new Dictionary<string, Target> { [Tweak.On] = Target.Set("Auto"), [Tweak.Off] = Target.Any } };
        Assert.Equal(accepted, TweakEngine.Restorable(spec, value));
        Assert.False(TweakEngine.Restorable(spec, new string('a', 65)));
    }

    [Fact]
    public void ASettingThatSaysNothingKeepsTheOldRule_OnlyItsOwnOptionValues()
    {
        var spec = new SettingSpec { Setting = new PlainMachineSetting("p"), Targets = new Dictionary<string, Target> { [Tweak.On] = Target.Set("1"), [Tweak.Off] = Target.Any } };
        Assert.True(TweakEngine.Restorable(spec, "1"));
        Assert.False(TweakEngine.Restorable(spec, null));
        Assert.False(TweakEngine.Restorable(spec, "7"));
    }

    /// <summary>A machine-wide setting whose saved values are accepted when they are absent or digits (what a DWORD setting says).</summary>
    sealed class NumberSetting(string key, string? value) : ISetting
    {
        public string? Value = value;
        public string Key => key;
        public string Display => key;
        public bool MachineWide => true;
        public string? Unavailable() => null;
        public string? Read() => Value;
        public void Write(string? v) => Value = v;
        public bool AcceptsSavedValue(string? v) => v is null || uint.TryParse(v, out _);
    }

    sealed class PlainMachineSetting(string key) : ISetting
    {
        public string Key => key;
        public string Display => key;
        public bool MachineWide => true;
        public string? Unavailable() => null;
        public string? Read() => null;
        public void Write(string? v) { }
    }

    static TweakEngine Engine() => new() { VerifyDelay = TimeSpan.Zero, IsAdmin = () => true };

    static Tweak Make(NumberSetting setting) =>
        Tweak.Toggle("r1-" + Guid.NewGuid().ToString("N"), "T", "d", "p").Add(setting, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));

    [Fact]
    public async Task AValueThatWasAbsentIsDeletedAgainByRestoreOriginal()
    {
        var setting = new NumberSetting("k", null);          // Windows default: the value is not there, and no option writes "absent"
        var tweak = Make(setting);
        var engine = Engine();
        var applied = await engine.ApplyAsync(tweak, Tweak.On);
        Assert.True(applied.Success, applied.Message);
        Assert.Equal("1", setting.Value);

        var restored = await engine.RestoreAsync(tweak, RestoreTarget.Original);
        Assert.True(restored.Success, restored.Message);
        Assert.Null(setting.Value);                          // deleted, and read back as absent
    }

    [Fact]
    public async Task ACustomValueIsPutBackToo()
    {
        var setting = new NumberSetting("k", "7");           // matches neither option
        var tweak = Make(setting);
        var engine = Engine();
        await engine.ApplyAsync(tweak, Tweak.Off);
        Assert.Equal("0", setting.Value);

        var restored = await engine.RestoreAsync(tweak, RestoreTarget.Original);
        Assert.True(restored.Success, restored.Message);
        Assert.Equal("7", setting.Value);
    }

    [Fact]
    public async Task ATamperedSavedValueOfTheWrongShapeIsRefusedAndNothingIsWritten()
    {
        var setting = new NumberSetting("k", null);
        var tweak = Make(setting);
        var engine = Engine();
        await engine.ApplyAsync(tweak, Tweak.On);
        // a program that can edit backups.json puts something that is not a number in the saved state
        var tampered = new Snapshot { TakenAt = DateTime.Now, Option = null };
        tampered.Values[setting.Key] = @"C:\Users\x\evil.dll";
        var all = engine.Backups.Load();
        all[tweak.Id].Original = tampered;                   // the saved original, as the file now says
        JsonFile.Save(AppPaths.Backups, all);

        var restored = await new TweakEngine { VerifyDelay = TimeSpan.Zero, IsAdmin = () => true }.RestoreAsync(tweak, RestoreTarget.Original);
        Assert.False(restored.Success);
        Assert.Equal("1", setting.Value);                    // not written
    }

    [Fact]
    public async Task ARestoreOnAMachineSettingStillNeedsAnElevatedToolbox()
    {
        var setting = new NumberSetting("k", null);
        var tweak = Make(setting);
        await Engine().ApplyAsync(tweak, Tweak.On);
        var notAdmin = new TweakEngine { VerifyDelay = TimeSpan.Zero, IsAdmin = () => false };
        var restored = await notAdmin.RestoreAsync(tweak, RestoreTarget.Original);
        Assert.False(restored.Success);
        Assert.Equal("1", setting.Value);
    }
}

/// <summary>A value that was absent and that an option counts as itself (gpu-tdr's TdrDelay) is deleted again by "restore original", not written as the option's value.</summary>
[Collection("AppPaths.DataRoot")] // the engine keeps its backups in a file under the data root: one class at a time
public class RestoreAbsentMatchedOptionTests
{
    sealed class Memory(string key, string? value, bool machine = false) : ISetting
    {
        public string? Value = value;
        public string Key => key;
        public string Display => key;
        public bool MachineWide => machine;
        public string? Unavailable() => null;
        public string? Read() => Value;
        public void Write(string? v) => Value = v;
        public bool AcceptsSavedValue(string? v) => v is null || uint.TryParse(v, out _);
    }

    static (Tweak, Memory, Memory) GpuTdrLike(bool machine = false)
    {
        var level = new Memory("level", null, machine);
        var delay = new Memory("delay", null, machine);
        var t = Tweak.Toggle("g1-" + Guid.NewGuid().ToString("N"), "T", "d", "p")
            .Add(level, (Tweak.On, Target.Delete), (Tweak.Off, Target.Set("0")))
            .Add(delay, (Tweak.On, Target.SetOrAbsent("8")), (Tweak.Off, Target.Any));   // absent counts as "on" (the Windows default, 2 s, is not 8)
        return (t, level, delay);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAbsentValueStaysAbsentAfterRestoreOriginal(bool machine)
    {
        var (tweak, level, delay) = GpuTdrLike(machine);
        var engine = new TweakEngine { VerifyDelay = TimeSpan.Zero, IsAdmin = () => true };
        Assert.Equal(Tweak.On, engine.Query(tweak).Option);            // the original: absent reads as "on"
        var off = await engine.ApplyAsync(tweak, Tweak.Off);
        Assert.True(off.Success, off.Message);
        Assert.Equal("0", level.Value);

        var restored = await engine.RestoreAsync(tweak, RestoreTarget.Original);
        Assert.True(restored.Success, restored.Message);
        Assert.Null(level.Value);
        Assert.Null(delay.Value);                                        // not "8"
        Assert.Equal(Tweak.On, engine.Query(tweak).Option);
    }

    [Fact]
    public async Task ASettingTheSavedOptionLeavesAloneIsPutBackWhenAnotherOptionChangedIt()
    {
        // the taskbar style: "blur" turns Windows transparency on, "Windows" (off) leaves that setting alone: restoring the original must put the transparency back to what it was
        var style = new Memory("style", null);
        var transparency = new Memory("transparency", "0");
        var tweak = Tweak.Choice("t1-" + Guid.NewGuid().ToString("N"), "T", "d", "p", null, null, (Tweak.Off, "Windows"), (Tweak.On, "Transparent"), ("blur", "Blur"))
            .Add(style, (Tweak.Off, Target.Delete), (Tweak.On, Target.Set("1")), ("blur", Target.Set("2")))
            .Add(transparency, (Tweak.Off, Target.Any), (Tweak.On, Target.Any), ("blur", Target.Set("1")));
        var engine = new TweakEngine { VerifyDelay = TimeSpan.Zero, IsAdmin = () => true };
        Assert.True((await engine.ApplyAsync(tweak, "blur")).Success);
        Assert.Equal("1", transparency.Value);

        var restored = await engine.RestoreAsync(tweak, RestoreTarget.Original);
        Assert.True(restored.Success, restored.Message);
        Assert.Null(style.Value);
        Assert.Equal("0", transparency.Value);                          // not left on
        Assert.Equal(Tweak.Off, engine.Query(tweak).Option);
    }

    [Fact]
    public void AnIgnoredSettingThatCannotBeReadIsNotJudgedChanged()
    {
        var unreadable = new Unreadable("u");
        var tweak = Tweak.Toggle("t1u", "T", "d", "p").Add(new Memory("k", "1"), (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")))
            .Add(unreadable, (Tweak.On, Target.Any), (Tweak.Off, Target.Any));
        var snap = new KosToolbox.Core.Persistence.Snapshot { Option = Tweak.On, Values = { ["k"] = "1", ["u"] = "5" } };
        Assert.False(TweakEngine.SavedIgnoredValueChanged(tweak, snap));
    }

    sealed class Unreadable(string key) : ISetting
    {
        public string Key => key;
        public string Display => key;
        public bool MachineWide => false;
        public string? Unavailable() => null;
        public string? Read() => throw new IOException("can't read");
        public void Write(string? v) { }
    }

    [Fact]
    public async Task ARestoreByValuesAsksTheTweaksRefusalAboutTheSavedOption()
    {
        var (tweak, level, delay) = GpuTdrLike();
        var engine = new TweakEngine { VerifyDelay = TimeSpan.Zero, IsAdmin = () => true };
        Assert.True((await engine.ApplyAsync(tweak, Tweak.Off)).Success);
        tweak.Refuse = o => o == Tweak.On ? "not while the driver is busy" : null;      // the saved option is "on"
        var restored = await engine.RestoreAsync(tweak, RestoreTarget.Original);
        Assert.False(restored.Success);
        Assert.Contains("driver is busy", restored.Message);
        Assert.Equal("0", level.Value);                                                    // nothing was written
    }

    [Fact]
    public async Task ASavedOptionWithItsOwnValuesIsStillReappliedAsTheOption()
    {
        var (tweak, level, delay) = GpuTdrLike();
        delay.Value = "8";                                               // the option's own value, written
        var engine = new TweakEngine { VerifyDelay = TimeSpan.Zero, IsAdmin = () => true };
        await engine.ApplyAsync(tweak, Tweak.Off);
        var restored = await engine.RestoreAsync(tweak, RestoreTarget.Original);
        Assert.True(restored.Success, restored.Message);
        Assert.Null(level.Value);
        Assert.Equal("8", delay.Value);
    }

    [Fact]
    public void OnlyAnAbsentValueThatTheOptionCountsAsItselfSendsTheRestoreByValues()
    {
        var (tweak, _, _) = GpuTdrLike();
        var absent = new KosToolbox.Core.Persistence.Snapshot { Option = Tweak.On, Values = { ["level"] = null, ["delay"] = null } };
        var own = new KosToolbox.Core.Persistence.Snapshot { Option = Tweak.On, Values = { ["level"] = null, ["delay"] = "8" } };
        Assert.True(TweakEngine.SavedAbsentMatchedTheOption(tweak, absent));
        Assert.False(TweakEngine.SavedAbsentMatchedTheOption(tweak, own));
        Assert.False(TweakEngine.SavedAbsentMatchedTheOption(tweak, new KosToolbox.Core.Persistence.Snapshot { Option = null, Values = { ["delay"] = null } }));

        // an option whose target is a plain value (absent does not count as it) never sends the restore by values
        var plain = Tweak.Toggle("g1p", "T", "d", "p").Add(new Memory("k", null), (Tweak.On, Target.Set("8")), (Tweak.Off, Target.Set("0")));
        Assert.False(TweakEngine.SavedAbsentMatchedTheOption(plain, new KosToolbox.Core.Persistence.Snapshot { Option = Tweak.On, Values = { ["k"] = null } }));
    }

    [Fact]
    public void ATweakAppliedByAScriptIsAlwaysRestoredByReapplyingTheOption()
    {
        var (tweak, _, _) = GpuTdrLike();
        var absent = new KosToolbox.Core.Persistence.Snapshot { Option = Tweak.On, Values = { ["level"] = null, ["delay"] = null } };
        Assert.True(TweakEngine.RestoresByValues(tweak, absent));
        tweak.Scripts[Tweak.On] = new KosToolbox.Core.Execution.ScriptRef(@"Setup\x.cmd", new string('A', 64));
        Assert.False(TweakEngine.RestoresByValues(tweak, absent));    // the script's effects are not in the values
    }

    [Fact]
    public async Task ARestoreByValuesDoesNotAskTheQuestionOfARiskyOptionWhenTheSavedOptionIsTheSafeOne()
    {
        var level = new Memory("level", null);
        var delay = new Memory("delay", null);
        var tweak = Tweak.Toggle("g1r-" + Guid.NewGuid().ToString("N"), "T", "d", "p")
            .Add(level, (Tweak.On, Target.Delete), (Tweak.Off, Target.Set("0")))
            .Add(delay, (Tweak.On, Target.SetOrAbsent("8")), (Tweak.Off, Target.Any));
        tweak.Risk = TweakRisk.High; tweak.RiskNote = "less protection"; tweak.LessSecureOption = Tweak.Off;
        var engine = new TweakEngine { VerifyDelay = TimeSpan.Zero, IsAdmin = () => true };
        Assert.True((await engine.ApplyAsync(tweak, Tweak.Off, confirmed: true)).Success);     // the risky option, confirmed
        var restored = await engine.RestoreAsync(tweak, RestoreTarget.Original);                // back to the safe one: no question, no confirmation given
        Assert.True(restored.Success, restored.Message);
        Assert.Null(delay.Value);
    }
}
