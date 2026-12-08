using System.Diagnostics;
using System.Text.Json;
using KosToolbox.Core.Audio;
using KosToolbox.Core.Peripherals;
using Xunit;
using Xunit.Abstractions;

namespace KosGovernor.Core.Tests;

/// <summary>Per-game gamemode settings: the game that opened first decides, its profile and settings go through the existing journals, and a
/// game list without them costs nothing.</summary>
public sealed class PerGameTests(ITestOutputHelper output)
{
    static ProcessEntry P(int pid, string name, long create, int session = 1) => new(pid, 1, name, create, 8, 0, session, 0, Array.Empty<ThreadEntry>());
    static bool IsGame(string n) => n is "a.exe" or "b.exe";

    [Fact]
    public void TheGameThatOpenedFirstDecides()
    {
        var snapshot = new[] { P(30, "b.exe", 500), P(10, "notepad.exe", 1), P(20, "a.exe", 300), P(40, "a.exe", 100, session: 2) };
        Assert.Equal("a.exe", Engine.FirstOpened(snapshot, 1, IsGame)); // b.exe is first in the list, a.exe started earlier; session 2 doesn't count
        Assert.Equal("b.exe", Engine.FirstOpened(snapshot.Where(p => p.Pid != 20).ToList(), 1, IsGame));
        Assert.Null(Engine.FirstOpened(new[] { P(10, "notepad.exe", 1) }, 1, IsGame));
    }

    [Fact]
    public void SettingsAreFoundByProgramName()
    {
        var auto = new AutoGamemodeSettings();
        Assert.Null(auto.SettingsFor("cs2.exe"));
        auto.PerGame = [new() { Name = "cs2", Profile = "Competitive" }];
        Assert.Equal("Competitive", auto.SettingsFor("CS2.EXE")!.Profile);
        Assert.Null(auto.SettingsFor("dota2.exe"));
    }

    [Fact]
    public void TheGamesFrameLimitIsAnRtssGameLimitOnACopy()
    {
        var profile = new GamemodeSystemSettings { RtssGameLimits = [new() { Exe = "cs2.exe", Fps = 60 }, new() { Exe = "other.exe", Fps = 90 }] };
        var game = new PerGameSettings { Name = "cs2", FpsLimit = 240 };
        var s = Engine.WithGame(profile, game);
        Assert.Equal(new[] { "other.exe 90", "cs2.exe 240" }, s.RtssGameLimits.Select(l => $"{l.Exe} {l.Fps}"));
        Assert.Equal(new[] { "cs2.exe 60", "other.exe 90" }, profile.RtssGameLimits.Select(l => $"{l.Exe} {l.Fps}")); // the profile isn't changed
        Assert.Same(profile, Engine.WithGame(profile, new PerGameSettings { Name = "cs2", Profile = "X" })); // no limit: nothing copied
        // Anti-cheat compatibility still holds it off: the game's limit is added before the policy
        Assert.Empty(AntiCheatPolicy.Effective(s, compat: true).RtssGameLimits);
    }

    [Fact]
    public void AConfigWithoutPerGameSettingsIsWrittenAsBefore()
    {
        var config = new GovernorConfig();
        var json = JsonSerializer.Serialize(config, GovernorJson.Default.GovernorConfig);
        Assert.DoesNotContain("PerGame", json);
        config.AutoGamemode.PerGame = [new() { Name = "cs2", FpsLimit = 144, DisplayMode = new() { Width = 1280, Height = 960, RefreshHz = 144 } }];
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(config, GovernorJson.Default.GovernorConfig), GovernorJson.Default.GovernorConfig)!;
        var g = back.AutoGamemode.PerGame!.Single();
        Assert.Equal((144, 1280, 960, 144), (g.FpsLimit, g.DisplayMode!.Width, g.DisplayMode.Height, g.DisplayMode.RefreshHz));
        Assert.Null(g.Profile);
    }

    [Fact]
    public void PerGameSettingsAreValidated()
    {
        var c = new GovernorConfig();
        c.Profiles[0].Name = "Default";
        string[] Problems(params PerGameSettings[] g) { c.AutoGamemode.PerGame = [.. g]; return Validation.GameSettingsProblems(c).ToArray(); }
        Assert.Empty(Problems(new PerGameSettings { Name = "cs2", Profile = "default", Dpi = 1600, PollingHz = 1000, FpsLimit = 240, Equalizer = "Footsteps" }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", Profile = "Nope" }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", Dpi = 10 }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", PollingHz = 300 }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", FpsLimit = 5 }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2", DisplayMode = new() { Width = 10, Height = 10 } }));
        Assert.Single(Problems(new PerGameSettings { Name = "C:\\x\\cs2.exe" }));
        Assert.Single(Problems(new PerGameSettings { Name = "cs2" }, new PerGameSettings { Name = "CS2.exe" }));
        Assert.Single(Problems(new PerGameSettings { Name = null! }));
        Assert.Contains(Validation.Problems(c, CpuTopology.Current), p => p.StartsWith("Game settings")); // reached by the config's own check
    }


    [Fact]
    public void TheGovernorsListSetsAGamesProfileAndKeepsItsOtherSettings()
    {
        var auto = new AutoGamemodeSettings();
        auto.SetProfile("cs2.exe", null);                                  // nothing to keep: no entry made
        Assert.Null(auto.PerGame);
        auto.SetProfile("cs2.exe", "Competitive");
        Assert.Equal(("cs2", "Competitive"), (auto.PerGame!.Single().Name, auto.PerGame!.Single().Profile));
        auto.PerGame![0].FpsLimit = 144;                                   // set in KOS Toolbox › Games
        auto.SetProfile("CS2", "Quiet");
        Assert.Equal(("Quiet", (int?)144), (auto.SettingsFor("cs2")!.Profile, auto.SettingsFor("cs2")!.FpsLimit));
        auto.SetProfile("cs2", null);                                      // back to the active profile: the FPS limit stays
        Assert.Equal(((string?)null, (int?)144), (auto.SettingsFor("cs2")!.Profile, auto.SettingsFor("cs2")!.FpsLimit));
        auto.PerGame![0].FpsLimit = null;
        auto.SetProfile("cs2", null);                                      // nothing left: removed
        Assert.Null(auto.PerGame);
    }

    [Fact]
    public void TheStatusWindowAndThePhoneSayWhichProfile()
    {
        var tasks = new TaskMeter.Usage[Enum.GetValues<EngineTask>().Length];
        var line = EngineStatus.Build(new EngineFacts { Gamemode = true, GamemodeGame = "Counter Strike 2", GameProfile = "Competitive" }, new TaskMeter.Sample(0, 0, tasks))
            .Lines.Single(l => l.Name == "Gamemode");
        Assert.Equal("On · Counter Strike 2 · its profile Competitive", line.State);
        var before = PhoneSnapshot.Empty with { Gamemode = true, Game = "Counter Strike 2" };
        var after = before with { GameProfile = "Competitive" };
        Assert.Equal("Competitive", after.Delta(before)!.GameProfile);
        Assert.Null(after.Delta(after)); // unchanged: nothing sent
        Assert.Null((after with { Cpu = 5 }).Delta(after)!.GameProfile);
        Assert.Contains("\"gameProfile\":\"\"", PhoneJson.Write(PhoneSnapshot.Empty.Delta(null)!)); // the first line says it, "" = the active profile
    }

    [Fact]
    public void TheEqualizerPlaysTheGamesProfileOnlyDuringGamemode()
    {
        var d = new EqDevice { Active = "Music", Gamemode = "Shooter", Profiles = [new() { Name = "Music" }, new() { Name = "Shooter" }, new() { Name = "Racing" }] };
        Assert.Equal("Racing", d.Playing(true, "Racing")!.Name);                      // the device's own profile by that name
        Assert.Equal(EqPresets.Footsteps().Name, d.Playing(true, EqPresets.Footsteps().Name)!.Name); // else a built-in preset
        Assert.Equal("Shooter", d.Playing(true, "Unknown")!.Name);                   // else its gamemode profile
        Assert.Equal("Music", d.Playing(false, "Racing")!.Name);                     // never outside gamemode
        Assert.Equal("Shooter", d.Playing(true)!.Name);
    }

    /// <summary>
    /// The engine-side cost with and without per-game settings. Always: the per-tick pieces without per-game settings allocate nothing
    /// more than the code before them. With KOS_MEASURE=1 set it also prints timings for the owner (the CPU isn't measured otherwise):
    /// <c>$env:KOS_MEASURE=1; dotnet test governor\tests\KosGovernor.Core.Tests --filter PerGameTests.Cost --logger "console;verbosity=detailed"</c>
    /// </summary>
    [Fact]
    public void Cost()
    {
        var snapshot = Enumerable.Range(0, 300).Select(i => P(1000 + i, i == 250 ? "a.exe" : $"p{i}.exe", 1000 - i)).ToList();
        var without = new AutoGamemodeSettings();
        var with = new AutoGamemodeSettings { PerGame = Enumerable.Range(0, 50).Select(i => new PerGameSettings { Name = $"g{i}", FpsLimit = 144 }).Append(new() { Name = "a", Profile = "X" }).ToList() };
        string? Old() => snapshot.FirstOrDefault(p => p.SessionId == 1 && IsGame(p.Name))?.Name;
        string? Decide(AutoGamemodeSettings s) => s.PerGame is { Count: > 0 } ? Engine.FirstOpened(snapshot, 1, IsGame) : snapshot.FirstOrDefault(p => p.SessionId == 1 && IsGame(p.Name))?.Name;

        Old(); Decide(without); without.SettingsFor("a.exe"); // warm up
        var before = GC.GetAllocatedBytesForCurrentThread();
        Old();
        var oldBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        Decide(without);
        Assert.Null(without.SettingsFor("a.exe"));
        Assert.Equal(oldBytes, GC.GetAllocatedBytesForCurrentThread() - before); // no per-game settings: the same work as before
        Assert.Equal("a", with.SettingsFor(Decide(with)!)!.Name);

        if (Environment.GetEnvironmentVariable("KOS_MEASURE") != "1") return;
        const int N = 100_000;
        double Time(Action a) { var sw = Stopwatch.StartNew(); for (var i = 0; i < N; i++) a(); return sw.Elapsed.TotalMilliseconds * 1000 / N; }
        output.WriteLine($"automatic gamemode decision, 300 processes: before {Time(() => Old()):0.00} µs, without per-game {Time(() => Decide(without)):0.00} µs, with 51 per-game {Time(() => { var g = Decide(with); with.SettingsFor(g!); }):0.00} µs per tick");
        var tasks = new TaskMeter.Usage[Enum.GetValues<EngineTask>().Length];
        output.WriteLine($"status window build: without {Time(() => EngineStatus.Build(new EngineFacts { Gamemode = true, GamemodeGame = "A" }, new TaskMeter.Sample(0, 0, tasks))):0.00} µs, with {Time(() => EngineStatus.Build(new EngineFacts { Gamemode = true, GamemodeGame = "A", GameProfile = "X" }, new TaskMeter.Sample(0, 0, tasks))):0.00} µs");
        var s0 = PhoneSnapshot.Empty with { Cpu = 1 };
        output.WriteLine($"phone state delta: without {Time(() => (s0 with { Cpu = 2 }).Delta(s0)):0.00} µs, with {Time(() => (s0 with { Cpu = 2, GameProfile = "X" }).Delta(s0)):0.00} µs");
    }
}

/// <summary>A game's DPI and polling rate on top of the gamemode mouse profile, journaled and put back the same way; the file isn't changed.</summary>
[Collection("PeripheralDriver statics")]
public sealed class PerGamePeripheralTests
{
    sealed class Mouse(ushort pid = 0x5678) : PeripheralDriver(new KosToolbox.Core.Peripherals.Hid.HidDevice("fake" + pid, [new KosToolbox.Core.Peripherals.Hid.HidCollection(@"\\?\hid#fake" + pid, 0x1234, pid, 1, 1, 2, 8, 8, 0, "Fake", null, false)]), "Fake", "Fake mouse", true)
    {
        public int Dpi = 800, Hz = 500;
        public override IReadOnlySet<PeripheralSetting> Writable => new HashSet<PeripheralSetting> { PeripheralSetting.Dpi, PeripheralSetting.PollingRate };
        public override bool HasLiveDpi => true;
        public override PeripheralState Read() => new() { Dpi = new PeripheralDpi(Dpi, Dpi, 100, 26000, 50), Polling = new PeripheralPolling(Hz, [125, 500, 1000, 2000]) };
        public override PeripheralState SetDpiLive(int x, int y) { Dpi = x; return Read(); }
        public override PeripheralState SetPollingRate(int hz) { Hz = hz; return Read(); }
    }

    [Fact]
    public void TheGamesValuesAreWrittenAndTheOnesFromBeforeComeBack()
    {
        GamemodePeripheralHost.ResetWarnings();
        var mouse = new Mouse();
        GamemodePeripheralState? state = null;
        var config = new GamemodePeripheral { Devices = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 1600, PollingHz = 1000 }] };
        var saves = 0;
        var host = new GamemodePeripheralHost(() => [mouse], () => config, () => state, s => state = s, _ => saves++);
        host.Switch(true, new PerGameSettings { Name = "cs2", Dpi = 400, PollingHz = 2000 });
        Assert.Equal((400, 2000), (mouse.Dpi, mouse.Hz));
        Assert.Equal((800, 500), (state!.Before[0].Dpi, state.Before[0].PollingHz)); // journaled first, as always
        Assert.Equal(1600, config.Devices[0].Dpi);                                     // the profile itself isn't changed
        host.Switch(false);
        Assert.Equal((800, 500), (mouse.Dpi, mouse.Hz));
        Assert.Null(state);
        Assert.Equal(0, saves);
        host.Switch(true, new PerGameSettings { Name = "other", Equalizer = "x" });     // a game without its own DPI: the profile's
        Assert.Equal((1600, 1000), (mouse.Dpi, mouse.Hz));
    }

    [Fact]
    public void EachDeviceGetsTheGamesOwnValueEvenWithoutAnEveryGameEntryAndAllComeBack()
    {
        GamemodePeripheralHost.ResetWarnings();
        var (a, b) = (new Mouse(0x0001), new Mouse(0x0002));                          // b has no Every-game entry
        GamemodePeripheralState? state = null;
        var config = new GamemodePeripheral { Devices = [new() { VendorId = 0x1234, ProductId = 0x0001, Name = "A", Dpi = 1600 }] };
        var host = new GamemodePeripheralHost(() => [a, b], () => config, () => state, s => state = s, _ => { });
        var game = new PerGameSettings { Name = "cs2", Devices = [new() { VendorId = 0x1234, ProductId = 0x0002, Name = "B", Dpi = 400, PollingHz = 2000 }] };
        host.Switch(true, game);
        Assert.Equal((1600, 500), (a.Dpi, a.Hz));                                     // Every game's value on a: the game names nothing for a
        Assert.Equal((400, 2000), (b.Dpi, b.Hz));                                     // the game's own on b
        Assert.Equal(2, state!.Before.Count);
        host.Switch(false);
        Assert.Equal((800, 500, 800, 500), (a.Dpi, a.Hz, b.Dpi, b.Hz));
        Assert.Null(state);

        host.Switch(true, game);
        b.Dpi = 1200;                                                                 // a value changed during gamemode stays
        host.Switch(false);
        Assert.Equal((1200, 500), (b.Dpi, b.Hz));
        b.Dpi = 800;

        game.Devices = [new() { VendorId = 0x1234, ProductId = 0x0001, Name = "A", Dpi = 3200 }];
        host.Switch(true, game);                                                      // the game's own wins over Every game's
        Assert.Equal((3200, 800), (a.Dpi, b.Dpi));
        host.Switch(false);
        Assert.Equal(800, a.Dpi);

        config = null!;                                                               // no Every-game file at all: the game's own still applies
        game.Devices = [new() { VendorId = 0x1234, ProductId = 0x0002, Name = "B", Dpi = 400 }];
        host = new GamemodePeripheralHost(() => [a, b], () => null, () => state, s => state = s, _ => { });
        host.Switch(true, game);
        Assert.Equal((800, 400), (a.Dpi, b.Dpi));
        host.Switch(false);
        Assert.Equal(800, b.Dpi);
    }

    [Fact]
    public void AnOldGameReachesTheSameDevicesAsBeforeUntilItIsConverted()
    {
        GamemodePeripheralHost.ResetWarnings();
        var (a, b) = (new Mouse(0x0001), new Mouse(0x0002));
        GamemodePeripheralState? state = null;
        var config = new GamemodePeripheral { Devices = [new() { VendorId = 0x1234, ProductId = 0x0001, Name = "A", Dpi = 1600 }, new() { VendorId = 0x1234, ProductId = 0x0002, Name = "B", PollingHz = 1000 }] };
        var host = new GamemodePeripheralHost(() => [a, b], () => config, () => state, s => state = s, _ => { });
        var old = JsonSerializer.Deserialize("""{"Name":"cs2","Dpi":400,"PollingHz":2000}""", GovernorJson.Default.PerGameSettings)!;
        host.Switch(true, old);
        Assert.Equal((400, 500), (a.Dpi, a.Hz));                                      // a's entry sets DPI only: the old DPI reaches it, the polling rate doesn't
        Assert.Equal((800, 2000), (b.Dpi, b.Hz));
        host.Switch(false);

        Assert.True(old.Migrate(config.Devices));                                    // converted: the same values on the same devices
        Assert.False(old.HasOldDeviceValues);
        Assert.Equal([(1, (int?)400, (int?)null), (2, null, 2000)], old.Devices!.Select(d => ((int)d.ProductId, d.Dpi, d.PollingHz)));
        host.Switch(true, old);
        Assert.Equal((400, 500, 800, 2000), (a.Dpi, a.Hz, b.Dpi, b.Hz));
        host.Switch(false);
        Assert.Equal((800, 500, 800, 500), (a.Dpi, a.Hz, b.Dpi, b.Hz));
    }
}

/// <summary>Phase 17: a game's DPI, polling rate and lighting per device. An old config (one value for every device) loads, converts
/// without losing anything, validates; an old profile file still imports.</summary>
public sealed class PerGameDeviceFormatTests
{
    static GamemodePeripheralEntry Entry(ushort pid, int? dpi = null, int? hz = null, LightingEffect? fx = null, int? brightness = null) =>
        new() { VendorId = 0x1532, ProductId = pid, Name = $"D{pid}", Dpi = dpi, PollingHz = hz, Effect = fx, Brightness = brightness };

    [Fact]
    public void AnOldConfigLoadsAndEachValueGoesToTheDevicesItReached()
    {
        var json = """{"AutoGamemode":{"PerGame":[{"Name":"cs2","Dpi":800,"PollingHz":2000,"Lighting":1,"Color":16711680,"FpsLimit":237}]}}""";
        var c = JsonSerializer.Deserialize(json, GovernorJson.Default.GovernorConfig)!;
        var g = c.AutoGamemode.PerGame![0];
        Assert.True(g.HasOldDeviceValues);
        Assert.Equal(800, g.DeviceFor(0x1532, 1)!.Dpi);                              // read as before: the old value for any device

        Assert.False(g.Migrate(null));                                                // the device list couldn't be read: kept as it is
        Assert.False(g.Migrate([]));
        Assert.Equal((800, 2000), (g.Dpi, g.PollingHz));

        Assert.True(g.Migrate([Entry(1, dpi: 1600), Entry(2, hz: 1000, fx: LightingEffect.Spectrum), Entry(3, brightness: 0), Entry(4)]));
        Assert.Equal((null, null, null, null), (g.Dpi, g.PollingHz, g.Lighting, g.Color));
        Assert.Equal(237, g.FpsLimit);                                                // the rest stays
        var d = g.Devices!.ToDictionary(x => (int)x.ProductId);
        Assert.Equal(((int?)800, (int?)null, (LightingEffect?)null), (d[1].Dpi, d[1].PollingHz, d[1].Lighting));
        Assert.Equal(((int?)null, (int?)2000, (LightingEffect?)LightingEffect.Static, (int?)0xFF0000), (d[2].Dpi, d[2].PollingHz, d[2].Lighting, d[2].Color));
        Assert.Equal(LightingEffect.Static, d[3].Lighting);                           // a light turned off in gamemode is a light the old value reached
        Assert.False(d.ContainsKey(4));                                               // an entry that sets nothing got nothing
        Assert.Empty(Validation.GameSettingsProblems(c));

        var again = JsonSerializer.Deserialize(JsonSerializer.Serialize(c, GovernorJson.Default.GovernorConfig), GovernorJson.Default.GovernorConfig)!;
        Assert.Equal(3, again.AutoGamemode.PerGame![0].Devices!.Count);              // saved and read back in the new format
        Assert.False(again.AutoGamemode.PerGame[0].HasOldDeviceValues);
    }

    [Fact]
    public void ADeviceThatAlreadyHasItsOwnEntryKeepsIt()
    {
        var g = new PerGameSettings { Name = "cs2", Dpi = 800, Devices = [new() { VendorId = 0x1532, ProductId = 1, Name = "D1", Dpi = 3200 }] };
        Assert.True(g.Migrate([Entry(1, dpi: 1600), Entry(2, dpi: 1600)]));
        Assert.Equal([3200, 800], g.Devices!.Select(x => x.Dpi!.Value));
    }

    [Fact]
    public void PerDeviceValuesAreValidated()
    {
        var c = new GovernorConfig();
        string[] Problems(params PerGameDevice[] devices) { c.AutoGamemode.PerGame = [new PerGameSettings { Name = "cs2", Devices = [.. devices] }]; return Validation.GameSettingsProblems(c).ToArray(); }
        PerGameDevice D(ushort pid = 1) => new() { VendorId = 0x1532, ProductId = pid, Name = "Viper" };
        Assert.Empty(Problems(new PerGameDevice { VendorId = 0x1532, ProductId = 1, Name = "Viper", Dpi = 800, PollingHz = 1000, Lighting = LightingEffect.Static, Color = 0xFFFFFF }));
        Assert.Single(Problems(new PerGameDevice { VendorId = 0x1532, ProductId = 1, Name = "Viper", Dpi = 10 }));
        Assert.Single(Problems(new PerGameDevice { VendorId = 0x1532, ProductId = 1, Name = "Viper", PollingHz = 300 }));
        Assert.Single(Problems(new PerGameDevice { VendorId = 0x1532, ProductId = 1, Name = "Viper", Lighting = LightingEffect.Other }));
        Assert.Single(Problems(new PerGameDevice { VendorId = 0x1532, ProductId = 1, Name = "Viper", Color = -1 }));
        Assert.Single(Problems(new PerGameDevice { Name = "no ids", Dpi = 800 }));
        Assert.Single(Problems(new PerGameDevice { VendorId = 1, ProductId = 1, Name = new string('x', 121) }));
        Assert.Single(Problems(new PerGameDevice { VendorId = 1, ProductId = 1, Name = "Viper\nGamemode on (fake log line)" }));
        Assert.Single(Problems(new PerGameDevice { VendorId = 1, ProductId = 1, Name = "Viper\u2028second line" }));
        Assert.Single(Problems(new PerGameDevice { VendorId = 1, ProductId = 1, Name = "Viper \u202Ereversed" }));
        // the same device twice, one with a refused name: only "bad device", the refused name never reaches a message
        var twice = Problems(new PerGameDevice { VendorId = 1, ProductId = 1, Name = "ok" }, new PerGameDevice { VendorId = 1, ProductId = 1, Name = "a\r\nb" });
        Assert.Single(twice);
        Assert.DoesNotContain(twice, p => p.Contains('\n')); // a name shown in the import preview and the log: one line
        Assert.Single(Problems(D(), D()));                                            // the same device twice
        Assert.Single(Problems([.. Enumerable.Range(1, Validation.MaxGameDevices + 1).Select(i => D((ushort)i))]));
    }

    [Fact]
    public void AnOldProfileFileStillImportsAndANewOneKeepsItsDevices()
    {
        var current = new GovernorConfig();
        var (result, items) = ProfileTransfer.PlanGames(current, ["""{"Name":"cs2","Dpi":400,"Lighting":2}"""], []);
        var item = Assert.Single(items);
        Assert.Null(item.Problem);
        var g = result.AutoGamemode.SettingsFor("cs2")!;
        Assert.Equal((400, LightingEffect.Breathing), (g.DeviceFor(1, 2)!.Dpi!.Value, g.DeviceFor(1, 2)!.Lighting!.Value)); // read as it always was

        var mine = new GovernorConfig { AutoGamemode = { PerGame = [new() { Name = "cs2", Devices = [new() { VendorId = 0x1532, ProductId = 1, Name = "Viper", Dpi = 1600 }] }] } };
        (result, items) = ProfileTransfer.PlanGames(current, ProfileTransfer.ExportGames(mine), []);
        Assert.Null(Assert.Single(items).Problem);
        Assert.Contains("Viper: 1600 DPI", items[0].What);
        Assert.Equal(1600, result.AutoGamemode.SettingsFor("cs2")!.OwnDevice(0x1532, 1)!.Dpi);
    }
}
