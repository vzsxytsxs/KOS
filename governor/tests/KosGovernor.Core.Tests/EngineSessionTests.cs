using System.Diagnostics;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// A game's own settings driven through the Engine: automatic gamemode turns on for a listed game and off when none is open. The engine
/// is built with <c>SystemEffects = false</c>, so only its own state moves (nothing in Windows, no named event, no RTSS, no programs).
/// </summary>
[Collection("ConfigStore.Root")] // the engine logs, and the log folder follows ConfigStore.Root
public sealed class EngineSessionTests
{
    static readonly int Session = Process.GetCurrentProcess().SessionId;
    static ProcessEntry P(int pid, string name, long create) => new(pid, 1, name, create, 8, 0, Session, 0, Array.Empty<ThreadEntry>());
    const string GameA = "kostestgamea.exe", GameB = "kostestgameb.exe", Tool = "kostesttool.exe";
    static readonly ProcessEntry A = P(10, GameA, 100), B = P(20, GameB, 200), ToolProcess = P(30, Tool, 50);

    static GovernorConfig Config(DisplayModeSetting? ruleMode = null) => new()
    {
        Profiles =
        [
            new Profile { Name = "Everyday", Rules = [new ProcessRule { Exe = Tool, Priority = CpuPriority.Normal }] },
            new Profile
            {
                Name = "Competitive", System = new() { KeepAwake = true },
                Rules = [new ProcessRule { Exe = Tool, Priority = CpuPriority.BelowNormal }, new ProcessRule { Exe = GameA, Priority = CpuPriority.High, DisplayMode = ruleMode }],
            },
        ],
        AutoGamemode = new AutoGamemodeSettings
        {
            OffDelaySeconds = 0,
            Games = [new GameEntry("kostestgamea", "Game A", false), new GameEntry("kostestgameb", "Game B", false)],
            PerGame =
            [
                new() { Name = "kostestgamea", Profile = "Competitive", DisplayMode = new() { Width = 1280, Height = 960 } },
                new() { Name = "kostestgameb", DisplayMode = new() { Width = 1024, Height = 768 } },
            ],
        },
    };

    static Engine New(GovernorConfig config)
    {
        var engine = new Engine { SystemEffects = false };
        engine.Use(config);
        return engine;
    }

    [Fact]
    public void AGamesOwnProfileLastsAsLongAsTheGamemodeItTurnedOn()
    {
        var engine = New(Config());
        Assert.Equal(("Everyday", CpuPriority.Normal, false), (engine.Current.Name, engine.ExtrasRule(ToolProcess)!.Priority, engine.Sys.KeepAwake));

        engine.Automatic([A, ToolProcess]);
        Assert.True(engine.Gamemode);
        Assert.Equal(("Competitive", "Competitive", "kostestgamea"), (engine.Current.Name, engine.GameProfile, engine.GameSettings!.Name));
        Assert.Equal(CpuPriority.BelowNormal, engine.ExtrasRule(ToolProcess)!.Priority); // the game's profile's rules
        Assert.True(engine.Sys.KeepAwake);                                                // and its gamemode settings

        engine.Automatic([ToolProcess]); // the game closed, no delay: gamemode off
        Assert.False(engine.Gamemode);
        Assert.Equal(("Everyday", null, null), (engine.Current.Name, engine.GameProfile, engine.GameSettings?.Name));
        Assert.Equal(CpuPriority.Normal, engine.ExtrasRule(ToolProcess)!.Priority); // back to the active profile's rules
        Assert.False(engine.Sys.KeepAwake);
        Assert.Null(engine.ExtrasRule(A));                                         // and no screen mode for the game
    }

    [Fact]
    public void WithTwoGamesOpenTheFirstOpenedDecides()
    {
        var engine = New(Config());
        engine.Automatic([B, A]); // B comes first in the list, A started earlier
        Assert.Equal(("kostestgamea", "Competitive"), (engine.GameSettings!.Name, engine.Current.Name));
    }

    [Fact]
    public void TheGamesScreenModeAppliesOnlyWhenItsOwnRuleHasNone()
    {
        var engine = New(Config());
        engine.Automatic([A, B, ToolProcess]);
        Assert.Equal(1280, engine.ExtrasRule(A)!.DisplayMode!.Width);             // its rule has no screen mode: the game's
        Assert.Null(engine.ExtrasRule(B));                                         // only the game whose settings apply
        Assert.Null(engine.ExtrasRule(ToolProcess)!.DisplayMode);

        engine = New(Config(ruleMode: new() { Width = 1920, Height = 1080 }));
        engine.Automatic([A]);
        Assert.Equal(1920, engine.ExtrasRule(A)!.DisplayMode!.Width);             // its rule's own screen mode wins
    }
}
