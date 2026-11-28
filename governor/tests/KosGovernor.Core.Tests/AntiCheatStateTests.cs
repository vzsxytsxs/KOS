using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// What the engine acts on with the switch forced on or off, through the state the engine delegates to (<see cref="AntiCheatState"/>): what the gamemode apply,
/// RTSS keep-running and on-screen display, the thread director and the memory clean receive, after a configuration reload and after a profile switch,
/// and that a read that fails counts as on. No engine, no registry, nothing applied: <c>GamemodeSystem.Apply</c> returns before touching anything when
/// the settings it gets have nothing on (<c>!Any</c>), so "nothing on" is what is asserted, never a call.
/// </summary>
public class AntiCheatStateTests
{
    /// <summary>Only what the switch skips is on (and efficiency mode, on by default, is off): with the switch on there is nothing left for Apply to do.</summary>
    static GamemodeSystemSettings OnlyGated() => new()
    {
        BackgroundEfficiency = false, CleanMemory = true, ThreadDirector = true, RtssKeepRunning = true, RtssOsd = true, RtssFrameLimit = 144,
        RtssLimiterMode = RtssLimiterMode.Reflex, RtssGameLimits = new() { new RtssGameLimit { Exe = "game.exe", Fps = 60 } },
    };

    static readonly List<string> Info = new(), Warn = new();

    static AntiCheatState Forced(bool on, GamemodeSystemSettings profile)
    {
        var s = new AntiCheatState();
        s.Refresh(() => on, profile, Info.Add, Warn.Add);
        return s;
    }

    static void AssertSkipped(GamemodeSystemSettings e)
    {
        Assert.False(e.RtssKeepRunning);          // KeepRtss
        Assert.False(e.RtssOsd);                  // SyncOsd
        Assert.Equal(0, e.RtssFrameLimit);        // GamemodeSystem.Apply: the RTSS limits
        Assert.Equal(RtssLimiterMode.Own, e.RtssLimiterMode);
        Assert.Empty(e.RtssGameLimits);
        Assert.False(e.ThreadDirector);           // the thread director (Direct, SampleInterrupts)
        Assert.False(e.CleanMemory);              // Memory
    }

    [Fact]
    public void WithTheSwitchForcedOnEveryGatedFeatureGetsNothingAndApplyHasNothingToDo()
    {
        var raw = OnlyGated();
        var e = Forced(true, raw).Effective(raw);
        AssertSkipped(e);
        Assert.False(e.Any); // GamemodeSystem.Apply(e) returns null at once: no Windows change, no RTSS write
        Assert.True(raw.Any); // and the profile is as it was
        Assert.True(raw.CleanMemory && raw.ThreadDirector && raw.RtssKeepRunning);
    }

    [Fact]
    public void WithTheSwitchForcedOffNothingIsSkipped()
    {
        var raw = OnlyGated();
        var e = Forced(false, raw).Effective(raw);
        Assert.Same(raw, e);
        Assert.True(e.CleanMemory && e.ThreadDirector && e.RtssKeepRunning && e.RtssOsd);
        Assert.Equal(144, e.RtssFrameLimit);
        Assert.True(e.Any);
    }

    [Fact]
    public void AfterAConfigurationReloadTheNewSettingsAreUsedNotTheOldOnes()
    {
        var first = OnlyGated();
        var state = Forced(true, first);
        AssertSkipped(state.Effective(first));
        // The configuration is reloaded: new settings objects, the engine refreshes.
        var second = OnlyGated();
        second.PowerPlan = true;
        second.RtssFrameLimit = 60;
        state.Refresh(() => true, second, Info.Add);
        var e = state.Effective(second);
        Assert.True(e.PowerPlan, "the reloaded profile's own settings are what is acted on");
        AssertSkipped(e);
    }

    [Fact]
    public void AfterAProfileSwitchTheOtherProfilesSettingsAreUsed()
    {
        var shooter = OnlyGated();
        var quiet = new GamemodeSystemSettings { BackgroundEfficiency = false, KeepAwake = true };
        var state = Forced(true, shooter);
        Assert.False(state.Effective(shooter).ThreadDirector);
        state.Refresh(() => true, quiet, Info.Add); // the active profile changed: a configuration reload
        var e = state.Effective(quiet);
        Assert.True(e.KeepAwake);
        Assert.False(shooter.Equals(e));
        Assert.False(e.CleanMemory);
    }

    [Fact]
    public void TheSwitchChangingBetweenRefreshesTakesEffectAtTheNextRefreshOnly()
    {
        var raw = OnlyGated();
        var on = true;
        var state = new AntiCheatState();
        state.Refresh(() => on, raw, Info.Add);
        AssertSkipped(state.Effective(raw));
        on = false; // changed in the registry: not read yet
        AssertSkipped(state.Effective(raw));
        state.Refresh(() => on, raw, Info.Add); // the next gamemode start or reload
        Assert.Same(raw, state.Effective(raw));
        on = true;
        state.Refresh(() => on, raw, Info.Add);
        AssertSkipped(state.Effective(raw));
        Assert.NotSame(raw, state.Effective(raw));
    }

    [Fact]
    public void ARefreshThatFindsADifferentStateDropsTheOldSettingsEvenForTheSameProfile()
    {
        var raw = OnlyGated();
        var state = Forced(false, raw);
        Assert.True(state.Effective(raw).ThreadDirector);
        state.Refresh(() => true, raw, Info.Add);
        Assert.False(state.Effective(raw).ThreadDirector); // not the cached "off" answer
    }

    [Fact]
    public void ASwitchThatCannotBeReadCountsAsOnAndNeverThrows()
    {
        var raw = OnlyGated();
        var warnings = new List<string>();
        var state = new AntiCheatState();
        state.Refresh(() => throw new IOException("registry gone"), raw, _ => { }, warnings.Add);
        Assert.True(state.On);
        AssertSkipped(state.Effective(raw));
        Assert.Contains("registry gone", Assert.Single(warnings));
        Assert.Contains("counts as on", warnings[0]);
    }

    [Fact]
    public void BeforeTheFirstRefreshTheStateIsOn()
    {
        var raw = OnlyGated();
        var state = new AntiCheatState();
        Assert.True(state.On);
        AssertSkipped(state.Effective(raw));
    }

    [Fact]
    public void TheLogSaysWhatIsSkippedOncePerChange()
    {
        var raw = OnlyGated();
        var lines = new List<string>();
        var state = new AntiCheatState();
        state.Refresh(() => true, raw, lines.Add);
        state.Refresh(() => true, raw, lines.Add); // nothing changed: not logged again
        Assert.Single(lines);
        Assert.Contains("RTSS control", lines[0]);
        Assert.Contains("thread director", lines[0]);
        Assert.Contains("memory clean", lines[0]);
        state.Refresh(() => false, raw, lines.Add);
        Assert.Equal(2, lines.Count);
        Assert.Contains("is off", lines[1]);
        state.Refresh(() => false, raw, lines.Add);
        Assert.Equal(2, lines.Count);
        state.Refresh(() => true, new GamemodeSystemSettings(), lines.Add);
        Assert.Equal(3, lines.Count);
        Assert.Contains("nothing in this profile needs skipping", lines[2]);
    }

    [Fact]
    public void AnOffSwitchOnAFreshStateLogsNothing()
    {
        var lines = new List<string>();
        new AntiCheatState().Refresh(() => false, OnlyGated(), lines.Add);
        Assert.Empty(lines); // off from the start: nothing was skipped, so nothing to say
    }
}
