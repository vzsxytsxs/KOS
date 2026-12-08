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
    public void TheDialogsFieldsAreRead()
    {
        var s = PerGameSettings.FromFields("cs2.exe", "Competitive", " 1600 ", 1000, " Footsteps ", "", null, out var problem)!;
        Assert.Null(problem);
        Assert.Equal(("cs2", "Competitive", 1600, 1000, "Footsteps", (int?)null), (s.Name, s.Profile, s.Dpi, s.PollingHz, s.Equalizer, s.FpsLimit));
        Assert.True(PerGameSettings.FromFields("cs2", null, "", null, "", "", null, out _)!.IsEmpty);
        Assert.Null(PerGameSettings.FromFields("cs2", null, "16oo", null, "", "", null, out problem));
        Assert.Equal("DPI", problem);
        Assert.Null(PerGameSettings.FromFields("cs2", null, "", null, "", "-5", null, out problem));
        Assert.Equal("FPS", problem);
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
    sealed class Mouse() : PeripheralDriver(new KosToolbox.Core.Peripherals.Hid.HidDevice("fake", [new KosToolbox.Core.Peripherals.Hid.HidCollection(@"\\?\hid#fake", 0x1234, 0x5678, 1, 1, 2, 8, 8, 0, "Fake", null, false)]), "Fake", "Fake mouse", true)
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
}
