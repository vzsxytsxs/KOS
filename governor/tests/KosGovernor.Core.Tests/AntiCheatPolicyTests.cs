using System.Text.RegularExpressions;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Anti-cheat compatibility in KOS Governor: with the switch on the engine acts on settings without its RTSS control, the thread director and the memory clean,
/// and on nothing else; with it off it acts on the profile's own settings. Pure: no engine, no registry.
/// </summary>
public class AntiCheatPolicyTests
{
    internal static GamemodeSystemSettings Everything() => new()
    {
        PowerPlan = true, StopWindowsUpdate = true, StopSearch = true, TransparencyOff = true, CStatesOff = true, PurgeStandby = true, KeepAwake = true, WifiLowLatency = true,
        RestrainBackground = true, BackgroundLowDiskMemory = true, MoveBackgroundAlone = true, LowLatencyAudio = true, DwmMmcss = true, BackgroundEfficiency = true, GameCores = true, GameCoresSpec = "p-cores",
        HeavyThreads = 3, MoveBackground = true, NormalizePriorities = true, AvoidInterrupts = true,
        // what the switch skips
        CleanMemory = true, ThreadDirector = true,
        RtssKeepRunning = true, RtssOsd = true, RtssFrameLimit = 144, RtssLimiterMode = RtssLimiterMode.BackEdgeSync, RtssGameLimits = new() { new RtssGameLimit { Exe = "game.exe", Fps = 60 } },
        RtssOsdItems = RtssOsdItems.All, RtssOsdCompact = true, RtssOsdColor = RtssOsdColor.HotPink, RtssOsdStyle = RtssOsdStyle.Steam,
    };

    static readonly string[] Skipped = { nameof(GamemodeSystemSettings.RtssKeepRunning), nameof(GamemodeSystemSettings.RtssOsd), nameof(GamemodeSystemSettings.RtssFrameLimit),
        nameof(GamemodeSystemSettings.RtssLimiterMode), nameof(GamemodeSystemSettings.RtssGameLimits), nameof(GamemodeSystemSettings.ThreadDirector), nameof(GamemodeSystemSettings.CleanMemory) };

    [Fact]
    public void WithTheSwitchOffTheProfilesOwnSettingsAreUsed()
    {
        var s = Everything();
        Assert.Same(s, AntiCheatPolicy.Effective(s, compat: false));
    }

    [Fact]
    public void WithTheSwitchOnRtssTheThreadDirectorAndTheMemoryCleanAreOff()
    {
        var e = AntiCheatPolicy.Effective(Everything(), compat: true);
        Assert.False(e.RtssKeepRunning);
        Assert.False(e.RtssOsd);
        Assert.Equal(0, e.RtssFrameLimit);
        Assert.Equal(RtssLimiterMode.Own, e.RtssLimiterMode);
        Assert.Empty(e.RtssGameLimits);
        Assert.False(e.ThreadDirector);
        Assert.False(e.CleanMemory);
    }

    [Fact]
    public void WithTheSwitchOnNothingElseChanges()
    {
        var s = Everything();
        var e = AntiCheatPolicy.Effective(s, compat: true);
        var props = typeof(GamemodeSystemSettings).GetProperties().Where(p => p.CanRead && p.CanWrite && !Skipped.Contains(p.Name)).ToList();
        Assert.True(props.Count > 20, "expected every gamemode setting to be compared");
        foreach (var p in props) Assert.Equal(p.GetValue(s), p.GetValue(e));
        // The ones a game's own rules and the other gamemode changes rely on, by name.
        Assert.True(e.GameCores); Assert.Equal("p-cores", e.GameCoresSpec); Assert.True(e.PowerPlan); Assert.True(e.BackgroundEfficiency);
        Assert.True(e.BackgroundLowDiskMemory && e.MoveBackgroundAlone); // they never touch the game
        Assert.True(e.RestrainBackground); Assert.True(e.PurgeStandby); Assert.True(e.DwmMmcss); Assert.True(e.LowLatencyAudio); Assert.True(e.KeepAwake);
    }

    [Fact]
    public void TheProfileIsNotChangedByTheCopy()
    {
        var s = Everything();
        _ = AntiCheatPolicy.Effective(s, compat: true);
        Assert.True(s.ThreadDirector); Assert.True(s.CleanMemory); Assert.True(s.RtssKeepRunning); Assert.True(s.RtssOsd);
        Assert.Equal(144, s.RtssFrameLimit);
        Assert.Single(s.RtssGameLimits);
    }

    [Fact]
    public void ADefaultProfileHasNothingToSkipAndStaysWorking()
    {
        var s = new GamemodeSystemSettings();
        Assert.Empty(AntiCheatPolicy.Skipped(s));
        Assert.Equal(s.Any, AntiCheatPolicy.Effective(s, compat: true).Any);
    }

    [Theory]
    [InlineData("RtssKeepRunning", "RTSS control")]
    [InlineData("RtssOsd", "RTSS control")]
    [InlineData("RtssFrameLimit", "RTSS control")]
    [InlineData("RtssLimiterMode", "RTSS control")]
    [InlineData("RtssGameLimits", "RTSS control")]
    [InlineData("ThreadDirector", "thread director")]
    [InlineData("CleanMemory", "memory clean")]
    public void EachSkippedFeatureIsNamedWhenItIsOn(string setting, string name)
    {
        var s = new GamemodeSystemSettings();
        switch (setting)
        {
            case "RtssKeepRunning": s.RtssKeepRunning = true; break;
            case "RtssOsd": s.RtssOsd = true; break;
            case "RtssFrameLimit": s.RtssFrameLimit = 60; break;
            case "RtssLimiterMode": s.RtssLimiterMode = RtssLimiterMode.Reflex; break;
            case "RtssGameLimits": s.RtssGameLimits.Add(new RtssGameLimit { Exe = "a.exe", Fps = 30 }); break;
            case "ThreadDirector": s.ThreadDirector = true; break;
            case "CleanMemory": s.CleanMemory = true; break;
        }
        Assert.Equal(new[] { name }, AntiCheatPolicy.Skipped(s));
        // And with the switch on, what Skipped named is no longer on.
        Assert.Empty(AntiCheatPolicy.Skipped(AntiCheatPolicy.Effective(s, compat: true)));
    }

    [Fact]
    public void TheLogLineNamesWhatIsSkippedAndSaysTheGameRulesStay()
    {
        var line = AntiCheatPolicy.LogLine(AntiCheatPolicy.Skipped(Everything()));
        Assert.Contains("RTSS control", line);
        Assert.Contains("thread director", line);
        Assert.Contains("memory clean", line);
        Assert.Contains("priority or CPU sets", line);
        Assert.Contains("still apply as configured", line);
        Assert.Contains("nothing in this profile needs skipping", AntiCheatPolicy.LogLine(Array.Empty<string>()));
    }

    // ---------- the engine reads the settings only through the switch ----------

    static string EngineSource()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "governor", "src", "KosGovernor.Core", "Engine", "Engine.cs");
            if (File.Exists(file)) return File.ReadAllText(file);
        }
        throw new FileNotFoundException("governor/src/KosGovernor.Core/Engine/Engine.cs was not found above " + AppContext.BaseDirectory);
    }

    [Fact]
    public void TheEngineReadsGamemodeSettingsOnlyThroughTheSwitch()
    {
        var source = EngineSource();
        // Five reads of the profile's own settings: the definition of Sys, the log line of what the switch skips, the interrupt trace with no game open (Automatic), a game's own profile (held in
        // _sessionSystem, which only those two and EffectiveSystem's null check read) and the phone's view of the active profile through the
        // same policy. Everything else reads Sys, so a gate can't be bypassed by a stray read of the raw settings.
        Assert.Equal(5, Regex.Matches(source, @"\.System\b(?!\w)").Count);
        Assert.Contains("_anti.Effective(_sessionSystem ?? Config.Active.System)", source);
        Assert.Contains("}, _sessionSystem ?? Config.Active.System, m => Log.Info(m), m => Log.Warn(m), () => why);", source);
        Assert.Contains("return _compat == AntiCheatMode.Auto && Config.Active.System is { ThreadDirector: true, AvoidInterrupts: true }", source);
        Assert.Contains("_sessionSystem = WithGame((profile ?? Config.Active).System, g);", source);
        Assert.Contains("_sessionSystem is null ? Sys : AntiCheatPolicy.Effective(Config.Active.System, _anti.On)", source);
        Assert.Equal(6, Regex.Matches(source, @"\b_sessionSystem\b").Count); // declared, set twice, read in the three places above
        Assert.DoesNotContain("profile.System", source);
        // The switch is read when the configuration loads, when gamemode turns on and when a game's own profile ends, before the settings are used.
        Assert.Equal(3, Regex.Matches(source, @"\bRefreshCompat\((starting: true)?\);").Count);
        // And on Automatic every tick, before the hotkey, automatic gamemode or anything else changes something.
        var tick = source[source.IndexOf("public void Tick()", StringComparison.Ordinal)..];
        Assert.InRange(tick.IndexOf("SyncCompat(snapshot);", StringComparison.Ordinal), 1, tick.IndexOf("if (_toggle)", StringComparison.Ordinal));
        Assert.InRange(tick.IndexOf("if (_toggle)", StringComparison.Ordinal), 1, tick.IndexOf("Automatic(snapshot);", StringComparison.Ordinal));
        // The director's changes go before the programs behind the game are looked at, and theirs before the director moves any.
        Assert.InRange(tick.IndexOf("_director.Stop(stopped)", StringComparison.Ordinal), 1, tick.IndexOf("Behind(snapshot);", StringComparison.Ordinal));
        Assert.InRange(tick.IndexOf("Behind(snapshot);", StringComparison.Ordinal), 1, tick.IndexOf("Direct(directed,", StringComparison.Ordinal));
        // Every gated feature reads Sys.
        foreach (var gated in new[] { "!Sys.RtssKeepRunning", "Gamemode && Sys.RtssOsd", "if (Sys.ThreadDirector) Direct(", "GamemodeSystem.Apply(Sys)", "_director.Tick(state, Sys,", "var s = Sys;" })
            Assert.Contains(gated, source);
        // The memory clean and what changes the programs behind the game read it through "var s = Sys;" (both methods).
        Assert.Equal(2, Regex.Matches(source, @"var s = Sys;").Count);
    }
}
