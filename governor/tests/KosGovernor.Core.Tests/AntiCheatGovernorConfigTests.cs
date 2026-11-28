using System.Text.Json;
using KosToolbox.Core.SystemInfo;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The toolbox's check reads KOS Governor's config.json with a small parser (<c>SystemReader.ParseGovernor</c>). These tests serialise a real
/// <see cref="GovernorConfig"/> through <see cref="GovernorJson"/> (the way the Governor writes it) and parse that, so a rename of a setting in the Governor
/// can't make the check go quiet without a test failing.
/// </summary>
public class AntiCheatGovernorConfigTests
{
    /// <summary>The active profile has only <paramref name="set"/> on; the other profile has everything the check looks at on, so reading the wrong one would show.</summary>
    static GovernorUse Parse(Action<GamemodeSystemSettings> set, int active)
    {
        var config = new GovernorConfig { Profiles = new() { new Profile { Name = "A" }, new Profile { Name = "B" } }, ActiveProfile = active };
        var other = config.Profiles[1 - active].System;
        (other.CleanMemory, other.ThreadDirector, other.RtssOsd, other.RtssKeepRunning) = (true, true, true, true);
        set(config.Profiles[active].System);
        return SystemReader.ParseGovernor(JsonSerializer.Serialize(config, GovernorJson.Default.GovernorConfig));
    }

    public static TheoryData<string> Settings => new() { "nothing", "RtssKeepRunning", "RtssOsd", "RtssFrameLimit", "RtssLimiterMode", "RtssGameLimits", "ThreadDirector", "CleanMemory" };

    [Theory]
    [MemberData(nameof(Settings))]
    public void EachSettingTheCheckLooksAtIsReadFromTheRealFormat(string setting)
    {
        void Set(GamemodeSystemSettings s)
        {
            switch (setting)
            {
                case "RtssKeepRunning": s.RtssKeepRunning = true; break;
                case "RtssOsd": s.RtssOsd = true; break;
                case "RtssFrameLimit": s.RtssFrameLimit = 144; break;
                case "RtssLimiterMode": s.RtssLimiterMode = RtssLimiterMode.Reflex; break;
                case "RtssGameLimits": s.RtssGameLimits.Add(new RtssGameLimit { Exe = "game.exe", Fps = 60 }); break;
                case "ThreadDirector": s.ThreadDirector = true; break;
                case "CleanMemory": s.CleanMemory = true; break;
            }
        }
        var expected = setting switch
        {
            "nothing" => new GovernorUse(false, false, false),
            "ThreadDirector" => new GovernorUse(false, true, false),
            "CleanMemory" => new GovernorUse(false, false, true),
            _ => new GovernorUse(true, false, false),
        };
        foreach (var active in new[] { 0, 1 }) Assert.Equal(expected, Parse(Set, active));
    }

    [Fact]
    public void ARealDefaultConfigSetsNothing() =>
        Assert.Equal(new GovernorUse(false, false, false), SystemReader.ParseGovernor(JsonSerializer.Serialize(new GovernorConfig(), GovernorJson.Default.GovernorConfig)));

    [Fact]
    public void ThePropertyNamesTheParserReadsStillExistOnTheGovernorsTypes()
    {
        // The names ParseGovernor looks up, checked against the types (a rename fails here even before a value is compared).
        var system = typeof(GamemodeSystemSettings);
        foreach (var name in new[] { "RtssKeepRunning", "RtssOsd", "RtssFrameLimit", "RtssGameLimits", "RtssLimiterMode", "ThreadDirector", "CleanMemory" })
            Assert.NotNull(system.GetProperty(name));
        Assert.NotNull(typeof(GovernorConfig).GetProperty("Profiles"));
        Assert.NotNull(typeof(GovernorConfig).GetProperty("ActiveProfile"));
        Assert.NotNull(typeof(Profile).GetProperty("System"));
    }
}
