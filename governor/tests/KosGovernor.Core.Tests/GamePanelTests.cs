using KosToolbox.Core.Peripherals;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// What the toolbox's Games panel adds to a game's settings (GPU profile, vibrance, HDR, lighting): validated, kept when KOS Governor's
/// dialog saves the same game, the lighting written on top of the gamemode profile, and the screen journaled and put back only where unchanged.
/// </summary>
public sealed class GamePanelTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("kos-display-").FullName;
    string StatePath => Path.Combine(_dir, "gamemode-display.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void ThePanelsFieldsAreValidated()
    {
        var c = new GovernorConfig();
        string[] Problems(PerGameSettings g) { c.AutoGamemode.PerGame = [g]; return Validation.GameSettingsProblems(c).ToArray(); }
        Assert.Empty(Problems(new PerGameSettings { Name = "cs2", GpuProfile = "Quiet", Vibrance = 80, Hdr = true, Lighting = LightingEffect.Static, Color = 0xFF0000 }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", Vibrance = 101 }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", Vibrance = -1 }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", GpuProfile = " " }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", GpuProfile = new string('x', 61) }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", Lighting = LightingEffect.Other }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", Lighting = (LightingEffect)42 }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", Color = 0x1000000 }));
        Assert.False(new PerGameSettings { Name = "cs2", Hdr = false }.IsEmpty); // an HDR-only entry is kept
    }

    [Fact]
    public void TheGamesLightingGoesOnTopOfTheProfileOnlyWhereTheDeviceHasLighting()
    {
        var profile = new GamemodePeripheralEntry { VendorId = 1, ProductId = 2, Name = "Mouse", Effect = LightingEffect.Static, Color = 0x0000FF, Dpi = 1600 };
        var lit = new GamemodePeripheralEntry { Effect = LightingEffect.Spectrum, Color = null, Dpi = 800 };       // lighting read before
        var game = new PerGameSettings { Name = "cs2", Lighting = LightingEffect.Breathing, Color = 0xFF0000 };
        var a = GamemodePeripheralHost.Applied(profile, lit, game.DeviceFor(1, 2));
        Assert.Equal((LightingEffect.Breathing, 0xFF0000, 1600), (a.Effect, a.Color, a.Dpi));
        a = GamemodePeripheralHost.Applied(profile, lit, new PerGameSettings { Name = "cs2", Lighting = LightingEffect.Static }.DeviceFor(1, 2));
        Assert.Equal((LightingEffect.Static, 0x0000FF), (a.Effect, a.Color));                                      // no color of its own: the profile's
        a = GamemodePeripheralHost.Applied(profile, lit, new PerGameSettings { Name = "cs2", Color = 0xFF0000 }.DeviceFor(1, 2));
        Assert.Equal((LightingEffect.Static, 0x0000FF), (a.Effect, a.Color));                                      // a color without an effect: the profile's light
        a = GamemodePeripheralHost.Applied(profile, new GamemodePeripheralEntry { Dpi = 800 }, game.DeviceFor(1, 2));
        Assert.Null(a.Effect);                                                                                       // lighting not read before: never written
        a = GamemodePeripheralHost.Applied(profile, lit, null);
        Assert.Equal((LightingEffect.Static, 0x0000FF), (a.Effect, a.Color));
    }

    sealed class Screen(int vibrance = 50, bool? hdr = false) : IDisplayControl
    {
        public int Vibrance = vibrance;
        public bool? HdrNow = hdr;
        public bool HasVibrance = true;
        public List<string> Writes = [];
        public string? Primary() => @"\\.\DISPLAY1";
        (int Current, int Min, int Max)? IDisplayControl.Vibrance(string gdi) => HasVibrance ? (Vibrance, 0, 63) : null;
        public void SetVibrance(string gdi, int level) { Writes.Add($"vibrance {level}"); Vibrance = level; }
        public bool? Hdr(string gdi) => HdrNow;
        public void SetHdr(string gdi, bool on) { Writes.Add($"hdr {on}"); HdrNow = on; }
        public DisplayModeSetting Saved = new() { Width = 2560, Height = 1440, RefreshHz = 165 };
        public DisplayModeSetting? Now;
        public bool RefuseMode;
        /// <summary>The rate the driver really sets when asked for another (60 → 59, a 59.94 Hz mode).</summary>
        public Func<int?, int?> Lands = hz => hz;
        public DisplayModeSetting? Mode(string gdi) => Now ?? Saved;
        public void SetMode(string gdi, DisplayModeSetting mode) { if (RefuseMode) throw new InvalidOperationException("refused"); Writes.Add($"mode {mode}"); Now = new() { Width = mode.Width, Height = mode.Height, RefreshHz = Lands(mode.RefreshHz) }; }
        public void ResetMode(string gdi) { Writes.Add("mode reset"); Now = null; }
    }

    [Fact]
    public void AModeTheDriverSetsAtASlightlyDifferentRateStillGoesBack()
    {
        // Asked for 60 Hz, the driver reports 59 (a 59.94 Hz mode): gamemode set it, so gamemode off still puts the screen back
        var screen = new Screen { Lands = hz => hz == 60 ? 59 : hz };
        var host = new GamemodeDisplayHost(screen, StatePath);
        host.Switch(true, null, new EveryGameSettings { DisplayMode = new() { Width = 1920, Height = 1080, RefreshHz = 60 } });
        Assert.Equal(59, screen.Now?.RefreshHz);
        host.Switch(false, null);
        Assert.Equal(["mode 1920×1080 @ 60 Hz", "mode reset"], screen.Writes);
        Assert.Null(screen.Now);
    }

    [Fact]
    public void EveryGameAppliesOnAnyGamemodeAndTheGamesOwnWins()
    {
        var screen = new Screen();
        var host = new GamemodeDisplayHost(screen, StatePath);
        var every = new EveryGameSettings { Vibrance = 100, Hdr = true, DisplayMode = new() { Width = 1920, Height = 1080, RefreshHz = 240 } };
        host.Switch(true, null, every);                                               // gamemode by hand: Every game's
        Assert.Equal(["vibrance 63", "hdr True", "mode 1920×1080 @ 240 Hz"], screen.Writes);
        host.Switch(false, null, every);
        Assert.Equal((50, (bool?)false, (DisplayModeSetting?)null), (screen.Vibrance, screen.HdrNow, screen.Now)); // all back
        Assert.False(File.Exists(StatePath));

        screen.Writes.Clear();
        host.Switch(true, new PerGameSettings { Name = "cs2", Vibrance = 0, DisplayMode = new() { Width = 1280, Height = 960 } }, every);
        Assert.Equal(["vibrance 0", "hdr True"], screen.Writes);                      // the game's 0 % wins over Every game's 100 %; no mode: the game's is its program's rule
        host.Switch(false, null, every);
        Assert.Equal((50, (bool?)false), (screen.Vibrance, screen.HdrNow));
    }

    [Fact]
    public void EveryGamesModeComesBackOnlyWhereTheScreenStillHasIt()
    {
        var screen = new Screen();
        var host = new GamemodeDisplayHost(screen, StatePath);
        var every = new EveryGameSettings { DisplayMode = new() { Width = 1920, Height = 1080, RefreshHz = 240 } };
        host.Switch(true, null, every);
        screen.Now = new() { Width = 1280, Height = 720, RefreshHz = 60 };              // changed during gamemode
        host.Switch(false, null, every);
        Assert.DoesNotContain("mode reset", screen.Writes);

        screen.Writes.Clear();
        screen.Now = null;
        host.Switch(true, null, new EveryGameSettings { DisplayMode = new() { Width = 2560, Height = 1440 } }); // already the mode: nothing written or journaled
        Assert.Empty(screen.Writes);
        Assert.False(File.Exists(StatePath));

        screen.RefuseMode = true;                                                     // Windows refuses the mode: not journaled as set
        host.Switch(true, null, new EveryGameSettings { Vibrance = 100, DisplayMode = every.DisplayMode });
        var journal = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllText(StatePath), GovernorJson.Default.GamemodeDisplayState)!;
        Assert.Null(journal.ModeAfter);                                               // a mode set by hand later would otherwise be undone at gamemode off
        host.Switch(false, null, every);
        Assert.DoesNotContain("mode reset", screen.Writes);
    }

    [Fact]
    public void EveryGamesScreenValuesAreValidated()
    {
        var c = new GovernorConfig { EveryGame = new() { Vibrance = 101 } };
        Assert.Single(Validation.GameSettingsProblems(c));
        c.EveryGame = new() { DisplayMode = new() { Width = 100, Height = 100 } };
        Assert.Single(Validation.GameSettingsProblems(c));
        c.EveryGame = new() { Vibrance = 0, Hdr = false, DisplayMode = new() { Width = 1920, Height = 1080, RefreshHz = 240 } };
        Assert.Empty(Validation.GameSettingsProblems(c));
        var back = System.Text.Json.JsonSerializer.Deserialize(System.Text.Json.JsonSerializer.Serialize(c, GovernorJson.Default.GovernorConfig), GovernorJson.Default.GovernorConfig)!;
        Assert.Equal((0, (bool?)false, 240), (back.EveryGame!.Vibrance, back.EveryGame.Hdr, back.EveryGame.DisplayMode!.RefreshHz));
        Assert.DoesNotContain("EveryGame", System.Text.Json.JsonSerializer.Serialize(new GovernorConfig(), GovernorJson.Default.GovernorConfig)); // not written when none
    }

    [Fact]
    public void VibranceAndHdrAreJournaledWrittenAndPutBack()
    {
        var screen = new Screen();
        var host = new GamemodeDisplayHost(screen, StatePath);
        host.Switch(true, new PerGameSettings { Name = "cs2", Vibrance = 100, Hdr = true });
        var journal = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllText(StatePath), GovernorJson.Default.GamemodeDisplayState)!;
        Assert.Equal((50, 63, (bool?)false, (bool?)true), (journal.VibranceBefore, journal.VibranceAfter, journal.HdrBefore, journal.HdrAfter));
        Assert.Equal(["vibrance 63", "hdr True"], screen.Writes);
        host.Switch(false, null);
        Assert.Equal((50, (bool?)false), (screen.Vibrance, screen.HdrNow));
        Assert.False(File.Exists(StatePath));
    }

    [Fact]
    public void AValueChangedDuringGamemodeStays()
    {
        var screen = new Screen();
        var host = new GamemodeDisplayHost(screen, StatePath);
        host.Switch(true, new PerGameSettings { Name = "cs2", Vibrance = 0, Hdr = true });
        screen.Vibrance = 40;                // the user moved it meanwhile
        host.Switch(false, null);
        Assert.Equal((40, (bool?)false), (screen.Vibrance, screen.HdrNow)); // HDR was still as left: back; vibrance wasn't: stays
    }

    [Fact]
    public void WhatTheScreenCantDoIsSkippedAndNothingIsJournaled()
    {
        var screen = new Screen(hdr: null) { HasVibrance = false };
        var host = new GamemodeDisplayHost(screen, StatePath);
        host.Switch(true, new PerGameSettings { Name = "cs2", Vibrance = 80, Hdr = true });
        Assert.Empty(screen.Writes);
        Assert.False(File.Exists(StatePath));
        host.Switch(true, new PerGameSettings { Name = "cs2", Dpi = 800 }); // no screen settings: nothing read or written
        Assert.Empty(screen.Writes);
    }

    [Fact]
    public void AGamemodeTheEngineDidntEndIsPutBackAtStart()
    {
        var screen = new Screen();
        new GamemodeDisplayHost(screen, StatePath).Switch(true, new PerGameSettings { Name = "cs2", Vibrance = 100 });
        Assert.Equal(63, screen.Vibrance);
        new GamemodeDisplayHost(screen, StatePath).RecoverAtStart(); // the next engine
        Assert.Equal(50, screen.Vibrance);
        Assert.False(File.Exists(StatePath));
    }

    [Fact]
    public void ASecondGameDoesntJournalTheFirstGamesValue()
    {
        var screen = new Screen();
        var host = new GamemodeDisplayHost(screen, StatePath);
        host.Switch(true, new PerGameSettings { Name = "a", Vibrance = 100 });
        host.Switch(true, new PerGameSettings { Name = "b", Vibrance = 0 }); // on again without an off (engine restart, game switch)
        host.Switch(false, null);
        Assert.Equal(50, screen.Vibrance);
    }

    [Theory]
    [InlineData(0, 0, 63, 0)]
    [InlineData(100, 0, 63, 63)]
    [InlineData(50, 0, 63, 32)]
    [InlineData(150, 0, 63, 63)]
    [InlineData(50, -50, 50, 0)]
    public void PercentIsMappedOnTheDriversRange(int percent, int min, int max, int level) =>
        Assert.Equal(level, GamemodeDisplayHost.Level(percent, min, max));
}
