using KosGovernor.Core;
using KosToolbox.Core.Phone;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The engine's side of the phone API, in the test sandbox (TestSandbox: its own TheKOS root): the API follows its state file, the profile
/// index from the phone is checked against the real configuration, gamemode requests never cancel out, and the status window's line.
/// </summary>
[Collection("ConfigStore.Root")]
public sealed class PhoneEngineTests : IDisposable
{
    public PhoneEngineTests()
    {
        ConfigStore.Root = TestSandbox.TheKosRoot;
        Clean();
    }

    public void Dispose() => Clean();

    static void Clean()
    {
        if (Directory.Exists(PhoneApi.Directory)) Directory.Delete(PhoneApi.Directory, recursive: true);
        if (File.Exists(ConfigStore.FilePath)) File.Delete(ConfigStore.FilePath);
    }

    [Fact]
    public void An_unconfirmed_deck_button_is_refused_before_anything_runs_or_ends()
    {
        // Otherwise valid; its program doesn't exist, so even without the gate nothing could start or be ended here
        var button = new DeckButton { Id = "imported", Name = "From a file", Path = @"C:\kos-test-missing-" + Guid.NewGuid().ToString("N") + @"\tool.exe", Unconfirmed = true };
        Assert.Null(PhoneDeck.Problem(button));
        Assert.Equal("deck-unknown", PhoneDeckHost.Press(button, hold: false));
        Assert.Equal("deck-unknown", PhoneDeckHost.Press(button, hold: true));
    }

    [Fact]
    public void The_API_follows_its_state_file_and_stays_off_when_it_is_missing_off_or_unreadable()
    {
        using var runner = new PhoneApiRunner(null!); // the engine is only read once a phone is connected
        runner.Sync();
        Assert.False(runner.On); // no file: off, nothing started

        PhoneApi.EnsureCertificate();
        PhoneApi.Change(s => { s.Enabled = true; s.Port = 0; s.Devices.Add(new PhoneDevice { Id = "a", Name = "A" }); return 0; });
        runner.Sync();
        Assert.True(runner.On);
        Assert.Equal(0, runner.Clients);

        PhoneApi.Change(s => PhoneApi.Revoke(s, "a")); // revoked while on: the same server goes on
        runner.Sync();
        Assert.True(runner.On);

        PhoneApi.Change(s => { s.Enabled = false; return 0; });
        runner.Sync();
        Assert.False(runner.On);

        PhoneApi.Change(s => { s.Enabled = true; return 0; });
        File.WriteAllText(PhoneApi.StatePath, "{ not json");
        runner.Sync();
        Assert.False(runner.On); // refused state: it stays off, and the engine goes on
    }

    [Fact]
    public void A_call_on_the_phone_brings_the_engine_s_notice_and_its_end_takes_it_away()
    {
        var free = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        free.Start();
        var port = ((System.Net.IPEndPoint)free.LocalEndpoint).Port;
        free.Stop();
        var shown = new System.Collections.Concurrent.ConcurrentQueue<Notice>();
        var ended = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var runner = new PhoneApiRunner(null!, shown.Enqueue, ended.Enqueue);
        var pin = PhoneApi.EnsureCertificate();
        var code = PhoneApi.Change(s => { s.Enabled = s.PanelEnabled = true; s.Port = port; return PhoneApi.StartPairing(s, DateTime.UtcNow); });
        runner.Sync();
        string id, token;
        using (var c = new PhoneServerTests.Client(port, pin))
        {
            c.Send($$"""{"t":"pair","n":1,"code":"{{code}}","name":"Pixel"}""");
            var paired = c.Expect("paired");
            (id, token) = (paired.GetProperty("id").GetString()!, paired.GetProperty("token").GetString()!);
        }
        runner.Sync();
        using var link = new PhoneServerTests.Client(port, pin);
        link.Send($$"""{"t":"auth","n":1,"id":"{{id}}","token":"{{token}}","link":true}""");
        link.Expect("hello");
        link.Send("""{"t":"l-status","battery":64,"charging":false,"fullMin":-1,"dnd":0,"ring":false,"notes":true,"can":["calls"]}""");
        link.Send("""{"t":"l-call","id":"00112233445566aa","title":"Marina","decline":true,"silence":true,"silenced":false}""");
        for (var i = 0; i < 300 && shown.IsEmpty; i++) Thread.Sleep(10);
        Assert.Contains("Marina", Assert.Single(shown).Title);
        Assert.Empty(ended);
        link.Send("""{"t":"l-call","id":"","title":""}""");
        for (var i = 0; i < 300 && ended.IsEmpty; i++) Thread.Sleep(10);
        Assert.Equal(shown.Single().Title, Assert.Single(ended));
        // a phone that leaves is written to phone.json, on its connection's thread: over before Clean deletes the folder
        link.Dispose();
        for (var i = 0; i < 300 && PhoneApi.Load().PanelDevice is not null; i++) Thread.Sleep(10);
        Assert.Null(PhoneApi.Load().PanelDevice);
    }

    /// <summary>The toolbox, the quick panel and the server read phone.json while phones and the toolbox change it: a read in the middle of a
    /// save fails, or makes the save fail.</summary>
    [Fact]
    public void The_phone_s_state_isn_t_read_while_it_is_changed()
    {
        PhoneApi.Change(s => { s.Port = 1; return 0; });
        var read = PhoneApi.Change(s =>
        {
            s.Port = 2;
            var load = Task.Run(() => PhoneApi.Load().Port);
            Assert.NotSame(load, Task.WhenAny(load, Task.Delay(300)).Result); // it waits for this change to be saved
            return load;
        });
        Assert.Equal(2, read.Result);
    }

    [Fact]
    public void The_profile_from_the_phone_is_checked_against_the_profiles_there_are()
    {
        var config = new GovernorConfig();
        config.Profiles.Add(new Profile { Name = "Second" });
        ConfigStore.Save(config);
        Assert.Equal("there is no profile 2.", ConfigStore.SetActiveProfile(2));
        Assert.Equal("there is no profile -1.", ConfigStore.SetActiveProfile(-1));
        Assert.Equal(0, ConfigStore.Load().ActiveProfile);
        Assert.Null(ConfigStore.SetActiveProfile(1));
        Assert.Equal(1, ConfigStore.Load().ActiveProfile);
        var stamp = ConfigStore.Stamp;
        Assert.Null(ConfigStore.SetActiveProfile(1)); // already active: nothing written
        Assert.Equal(stamp, ConfigStore.Stamp);
    }

    [Fact]
    public void A_gamemode_request_switches_only_when_it_differs_from_now()
    {
        Assert.True(Engine.Switches(1, gamemode: false));
        Assert.False(Engine.Switches(1, gamemode: true)); // "on" twice: still on, not a toggle back off
        Assert.True(Engine.Switches(0, gamemode: true));
        Assert.False(Engine.Switches(0, gamemode: false));
        Assert.False(Engine.Switches(-1, gamemode: false)); // no request
        Assert.False(Engine.Switches(-1, gamemode: true));
    }

    static KeyValuePair<string, double> E(string name, double value) => new(name, value);

    [Fact]
    public void The_GPU_load_is_the_busiest_engine_summed_over_processes_as_in_Task_Manager()
    {
        const string Nv = "luid_0x00000000_0x0000C3A1_phys_0";
        Assert.Equal(55, GpuEngineLoad.Busiest([
            E($"pid_100_{Nv}_eng_0_engtype_3D", 30.2), E($"pid_200_{Nv}_eng_0_engtype_3D", 25.1), // one engine, two processes: 55.3
            E($"pid_100_{Nv}_eng_3_engtype_VideoDecode", 40), // another engine, less busy
            E($"pid_300_{Nv}_eng_1_engtype_Copy", 2),
        ]));
        // Two GPUs (an Intel or AMD iGPU and a card): the busiest; the same engine index on another adapter is another engine.
        Assert.Equal(70, GpuEngineLoad.Busiest([
            E("pid_10_luid_0x00000000_0x00001111_phys_0_eng_0_engtype_3D", 40), E("pid_11_luid_0x00000000_0x00001111_phys_0_eng_0_engtype_3D", 30),
            E("pid_12_luid_0x00000000_0x00002222_phys_0_eng_0_engtype_3D", 60),
        ]));
        Assert.Equal(100, GpuEngineLoad.Busiest([E($"pid_1_{Nv}_eng_0_engtype_3D", 80), E($"pid_2_{Nv}_eng_0_engtype_3D", 45)])); // never over 100
        Assert.Equal(0, GpuEngineLoad.Busiest([E($"pid_1_{Nv}_eng_0_engtype_3D", 0)]));
        Assert.Null(GpuEngineLoad.Busiest([]));
        Assert.Null(GpuEngineLoad.Busiest([E("_Total", 50)])); // not an engine instance
    }

    [Fact]
    public void A_program_never_shows_more_video_memory_than_it_holds()
    {
        const string Card = "luid_0x00000000_0x0000C3A1_phys_0", Other = "luid_0x00000000_0x00002222_phys_0";
        var vram = ProcessGpu.Vram(
            [E($"pid_10_{Card}", 84_600), E($"pid_20_{Card}", 9_000), E($"pid_20_{Other}", 1_000), E($"pid_30_{Card}", 500_000), E($"pid_40_{Card}", 70),
             E($"pid_60_{Card}", 100), E($"pid_60_{Other}", 800_000), E("_Total", 5)],
            [E($"pid_10_{Card}", 4_428_848), E($"pid_20_{Card}", 15_000), E($"pid_30_{Card}", 0), E($"pid_50_{Card}", 900),
             E($"pid_60_{Card}", 5_000_000), E($"pid_60_{Other}", 0)]);
        // 10: dwm.exe, whose dedicated counter is over the card's size; 20: two GPUs; 30: a GPU without memory of its own; 40: no limit known;
        // 60: a card, and a GPU without memory of its own: each one's limit is its own.
        Assert.Equal(new Dictionary<int, long> { [10] = 84_600, [20] = 10_000, [30] = 0, [40] = 70, [60] = 100 }, vram);
        var source = File.ReadAllText(Path.Combine(PhoneWebGateTests.Root(), "governor", "src", "KosGovernor.Core", "Gpu", "ProcessGpu.cs"));
        Assert.Contains(@"_local = _pdh.Add(@""\GPU Process Memory(*)\Local Usage"");", source); // the one Task Manager shows
        Assert.Contains(@"_dedicated = _pdh.Add(@""\GPU Process Memory(*)\Dedicated Usage"");", source);
        Assert.Contains("Vram(_local == IntPtr.Zero ? [] : _pdh.Values(_local), _dedicated == IntPtr.Zero ? [] : _pdh.Values(_dedicated))", source);
    }

    [Fact]
    public void The_GPU_load_comes_from_Windows_counter_else_NVIDIA_else_unknown()
    {
        Assert.Equal(42, EnginePhoneHost.GpuPercent(42, 90));
        Assert.Equal(90, EnginePhoneHost.GpuPercent(null, 90));
        Assert.Equal(-1, EnginePhoneHost.GpuPercent(null, null));
        Assert.Equal(0, EnginePhoneHost.GpuPercent(0, 90)); // an idle GPU is 0, not "unknown"
    }

    [Fact]
    public void The_NVIDIA_card_is_looked_for_at_once_then_once_a_minute()
    {
        Assert.True(EnginePhoneHost.LookAgain(null, 5_000)); // the first time, whatever the clock (long.MinValue overflowed here)
        Assert.True(EnginePhoneHost.LookAgain(null, long.MaxValue));
        Assert.False(EnginePhoneHost.LookAgain(1_000, 30_000));
        Assert.True(EnginePhoneHost.LookAgain(1_000, 61_000));
    }

    [Fact]
    public void Save_clip_without_an_instant_replay_in_the_engine_says_replay_off()
    {
        Assert.Null(ReplayHost.Current); // tests never start one
        Assert.Equal("replay-off", new EnginePhoneHost(null!, () => { }, () => new()).SaveClip()); // never "saved"
    }

    [Fact]
    public void Windows_GPU_counter_reads_a_percentage_on_this_PC()
    {
        using var load = new GpuEngineLoad();
        Thread.Sleep(300);
        var value = load.Read();
        Assert.True(value is null or (>= 0 and <= 100), $"{value}"); // null only where Windows has no GPU engine counter (some CI machines)
    }

    [Fact]
    public void The_status_window_shows_the_phone_API()
    {
        string State(EngineFacts f) => EngineStatus.Build(f, new TaskMeter.Sample(0, 0, new TaskMeter.Usage[Enum.GetValues<EngineTask>().Length]))
            .Lines.Single(l => l.Name == "Phone API").State;
        Assert.Equal("Off", State(new EngineFacts()));
        Assert.Equal("On · no phone connected", State(new EngineFacts { PhoneApi = true }));
        Assert.Equal("On · 1 phone connected", State(new EngineFacts { PhoneApi = true, PhoneClients = 1 }));
        Assert.Equal("On · 2 phones connected", State(new EngineFacts { PhoneApi = true, PhoneClients = 2 }));
    }
}
