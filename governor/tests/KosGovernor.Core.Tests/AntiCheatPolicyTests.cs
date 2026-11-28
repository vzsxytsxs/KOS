using System.Text.RegularExpressions;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Anti-cheat compatibility in KOS Governor: with the switch on the engine acts on settings without its RTSS control, the thread director and the memory clean,
/// and on nothing else; with it off it acts on the profile's own settings. Pure: no engine, no registry.
/// </summary>
public class AntiCheatPolicyTests
{
    static GamemodeSystemSettings Everything() => new()
    {
        PowerPlan = true, StopWindowsUpdate = true, StopSearch = true, TransparencyOff = true, CStatesOff = true, PurgeStandby = true, KeepAwake = true, WifiLowLatency = true,
        RestrainBackground = true, LowLatencyAudio = true, DwmMmcss = true, BackgroundEfficiency = true, GameCores = true, GameCoresSpec = "p-cores",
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
            var file = Path.Combine(dir.FullName, "governor", "src", "KosGovernor.Core", "Engine.cs");
            if (File.Exists(file)) return File.ReadAllText(file);
        }
        throw new FileNotFoundException("governor/src/KosGovernor.Core/Engine.cs was not found above " + AppContext.BaseDirectory);
    }

    [Fact]
    public void TheEngineReadsGamemodeSettingsOnlyThroughTheSwitch()
    {
        var source = EngineSource();
        // Two reads of the profile's own settings: the definition of Sys, and the log line of what the switch skips. Everything else reads Sys,
        // so a gate can't be bypassed by a stray read of the raw settings.
        Assert.Equal(2, Regex.Matches(source, @"\.System\b(?!\w)").Count);
        Assert.Contains("AntiCheatPolicy.Effective(Config.Active.System, _compat)", source);
        Assert.Contains("AntiCheatPolicy.Skipped(Config.Active.System)", source);
        Assert.DoesNotContain("profile.System", source);
        // The switch is read when the configuration loads and when gamemode turns on, before the settings are used.
        Assert.Equal(2, Regex.Matches(source, @"\bRefreshCompat\(\);").Count);
        Assert.Contains("AntiCheatCompat.IsOn()", source);
        // Every gated feature reads Sys.
        foreach (var gated in new[] { "!Sys.RtssKeepRunning", "Gamemode && Sys.RtssOsd", "if (Sys.ThreadDirector) Direct(", "GamemodeSystem.Apply(Sys)", "_director.Tick(state, Sys,", "var s = Sys;" })
            Assert.Contains(gated, source);
        // The memory clean and the interrupt trace read it through "var s = Sys;" (both methods), not through the profile.
        Assert.Equal(2, Regex.Matches(source, @"var s = Sys;").Count);
    }
}
