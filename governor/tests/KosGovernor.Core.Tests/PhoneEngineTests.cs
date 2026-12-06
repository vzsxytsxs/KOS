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
