using System.Diagnostics;
using KosToolbox.Core.Execution;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>No updates while a game is open or gamemode is on: a made-up service list; the journal in a temp ProgramData.</summary>
[Collection("ConfigStore.Root")]
public sealed class UpdateHoldTests : IDisposable
{
    readonly HashSet<string> _running = ["wuauserv", "DoSvc", "Spooler"];
    readonly HashSet<string> _broken = [];
    readonly List<string> _calls = [];
    readonly string _saved = ConfigStore.Root, _root = Path.Combine(Path.GetTempPath(), "kos-updatehold-" + Guid.NewGuid().ToString("N"), "TheKOS");
    string Journal => Path.Combine(ConfigStore.Directory, "updates-state.json");

    public UpdateHoldTests() => ConfigStore.Root = _root;
    public void Dispose()
    {
        ConfigStore.Root = _saved;
        try { Directory.Delete(Path.GetDirectoryName(_root)!, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* temp cleanup: left to the OS */ }
    }

    UpdateHold New() => new()
    {
        Running = _running.Contains,
        Stop = n => { _calls.Add("stop " + n); Fail(n); Assert.True(File.Exists(Journal)); _running.Remove(n); },
        Start = n => { _calls.Add("start " + n); Fail(n); _running.Add(n); },
    };
    void Fail(string n) { if (_broken.Contains(n)) throw new InvalidOperationException("refused"); }

    [Fact]
    public void WhatRanStopsAndStartsAgainAndNothingElse()
    {
        if (!Elevation.IsAdmin) return; // the journal's folder is the administrators'
        var hold = New();
        hold.Sync(false);
        Assert.Empty(_calls);
        hold.Sync(true);
        Assert.Equal(["stop wuauserv", "stop DoSvc"], _calls);
        _running.UnionWith(["wuauserv", "InstallService"]); // Windows starts one again, and one that wasn't running
        hold.Sync(true);
        Assert.Equal(["Spooler"], _running);
        _calls.Clear();
        hold.Sync(false);
        Assert.Equal(["start wuauserv", "start DoSvc"], _calls); // not the Store's: it wasn't running
        Assert.False(File.Exists(Journal));
        hold.Sync(false);
        Assert.Equal(2, _calls.Count);
    }

    [Fact]
    public void ACrashInTheMiddleIsUndoneByTheNextEngine()
    {
        if (!Elevation.IsAdmin) return;
        New().Sync(true);
        Assert.Equal(["Spooler"], _running);
        var next = New();
        next.RecoverAtStart();
        Assert.Equal(["DoSvc", "Spooler", "wuauserv"], _running.Order(StringComparer.OrdinalIgnoreCase));
        Assert.False(File.Exists(Journal));
        next.Sync(true); // the game is still open
        Assert.Equal(["Spooler"], _running);
        next.Sync(false);
        Assert.Contains("wuauserv", _running);
    }

    [Fact]
    public void AJournalNeverStartsAServiceThatIsntAnUpdateOne()
    {
        if (!Elevation.IsAdmin) return;
        New().Sync(true);
        File.WriteAllText(Journal, """{"WereRunning":["wuauserv","RemoteRegistry"]}""");
        New().RecoverAtStart();
        Assert.Contains("wuauserv", _running);
        Assert.DoesNotContain("start RemoteRegistry", _calls);
    }

    [Fact]
    public void AServiceThatRefusesHoldsUpNoOtherAndIsTriedAgain()
    {
        if (!Elevation.IsAdmin) return;
        var hold = New();
        _broken.Add("wuauserv");
        hold.Sync(true);
        Assert.Equal(["Spooler", "wuauserv"], _running.Order());
        _broken.Clear();
        hold.Sync(true);
        Assert.Equal(["Spooler"], _running);
        _broken.Add("wuauserv"); // disabled meanwhile
        hold.Sync(false);
        Assert.Contains("DoSvc", _running);
        Assert.True(File.Exists(Journal)); // still owed
        hold.Sync(true); // another game before it started: still owed after it
        _broken.Clear();
        hold.Sync(false);
        Assert.Contains("wuauserv", _running);
        _broken.Add("wuauserv");
        hold.Sync(true);
        _running.Remove("wuauserv");
        for (var i = 0; i < UpdateHold.MaxTries; i++) { Assert.True(File.Exists(Journal)); hold.Sync(false); }
        Assert.False(File.Exists(Journal)); // let go after a few tries
    }

    [Fact]
    public void AServiceStillStoppingWhenTheGameClosesIsStartedOnceItStopped()
    {
        if (!Elevation.IsAdmin) return;
        var stopping = true;
        var hold = new UpdateHold { Running = _running.Contains, Stop = n => _running.Remove(n), Start = n => { _calls.Add("start " + n); if (!stopping) _running.Add(n); } };
        hold.Sync(true);
        hold.Sync(false); // Windows takes the start as "already running", then the service stops
        Assert.True(File.Exists(Journal));
        stopping = false;
        hold.Sync(false);
        Assert.Equal(["DoSvc", "Spooler", "wuauserv"], _running.Order(StringComparer.OrdinalIgnoreCase));
        Assert.False(File.Exists(Journal));
    }

    [Fact]
    public void AServiceWhoseStateCouldntBeReadIsNotStoppedUntilItIsOwed()
    {
        if (!Elevation.IsAdmin) return;
        var reads = 0; // the first two fail, a third in the same check would work
        var hold = new UpdateHold { Running = n => n == "DoSvc" && reads++ < 2 ? throw new InvalidOperationException("busy") : _running.Contains(n), Stop = n => _running.Remove(n), Start = n => _running.Add(n) };
        hold.Sync(true);
        Assert.Contains("DoSvc", _running);
        hold.Sync(true);
        Assert.DoesNotContain("DoSvc", _running);
        Assert.Contains("DoSvc", File.ReadAllText(Journal));
        hold.Sync(false);
        Assert.Contains("DoSvc", _running);
    }

    /// <summary>The engine's loop, start and exit can't run in a test (they change Windows), so their four lines are checked in the source; the VM round ran them.</summary>
    [Fact]
    public void TheEngineUsesIt()
    {
        var core = Path.Combine(Source(), "..", "..", "src", "KosGovernor.Core", "Engine");
        string host = File.ReadAllText(Path.Combine(core, "EngineHost.cs")), engine = File.ReadAllText(Path.Combine(core, "Engine.cs"));
        Assert.Contains("updates.RecoverAtStart();", host);
        Assert.Contains("new Engine { Updates = updates }", host);
        Assert.Contains("        HoldUpdates(snapshot);", engine[engine.IndexOf("public void Tick()", StringComparison.Ordinal)..engine.IndexOf("internal void Behind(", StringComparison.Ordinal)]);
        Assert.Contains("Updates?.Sync(false);", engine[engine.IndexOf("public void Shutdown()", StringComparison.Ordinal)..]);

        static string Source([System.Runtime.CompilerServices.CallerFilePath] string self = "") => Path.GetDirectoryName(self)!;
    }

    [Fact]
    public void ThePhonesOptionIsTheRuleNotTheProfiles()
    {
        var config = new GovernorConfig();
        Assert.Equal(1, PhoneOptions.Read(config)["stopWindowsUpdate"]);
        Assert.Null(PhoneOptions.Apply(config, "stopWindowsUpdate", 0));
        Assert.False(config.HoldUpdates);
        Assert.Null(PhoneOptions.Apply(config, "stopWindowsUpdate", 1));
        Assert.True(config.HoldUpdates);
        Assert.False(config.Active.System.StopWindowsUpdate);
    }

    [Fact]
    public void TheEngineHoldsForAnyListedGameEvenWithAutomaticGamemodeOffAndGivesBackAfterTheLast()
    {
        if (!Elevation.IsAdmin) return;
        var session = Process.GetCurrentProcess().SessionId;
        ProcessEntry S(int pid, string name, int? s = null) => new(pid, 1, name, 10, 8, 0, s ?? session, 0, Array.Empty<ThreadEntry>());
        var engine = new Engine { SystemEffects = false, Updates = New() };
        var config = new GovernorConfig { AutoGamemode = new() { Enabled = false, Games = [new GameEntry("kostesta", "A", false), new GameEntry("kostestb", "B", false)] } };
        Assert.True(config.HoldUpdates); // on in a new configuration
        engine.Use(config);
        engine.HoldUpdates([S(1, "plain.exe"), S(2, "kostesta.exe", session + 1)]);
        Assert.Contains("wuauserv", _running);
        engine.HoldUpdates([S(1, "kostesta.exe"), S(2, "kostestb.exe")]);
        Assert.DoesNotContain("wuauserv", _running);
        engine.HoldUpdates([S(2, "kostestb.exe")]); // two games: the first one closes
        Assert.DoesNotContain("wuauserv", _running);
        engine.HoldUpdates([]);
        Assert.Contains("wuauserv", _running);
        engine.Gamemode = true; // by hand, no game
        engine.HoldUpdates([]);
        Assert.DoesNotContain("wuauserv", _running);
        config.HoldUpdates = false; // the switch, in the middle
        engine.HoldUpdates([S(2, "kostestb.exe")]);
        Assert.Contains("wuauserv", _running);
        engine.Gamemode = false;
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)] // the active profile's choice counts, not another's
    public void TheOldProfileOptionBecomesTheRuleAndOffStaysOff(bool active, bool other, bool expected)
    {
        var json = $$$"""{"Version":4,"ActiveProfile":1,"Profiles":[{"Name":"b","System":{"StopWindowsUpdate":{{{(other ? "true" : "false")}}}}},{"Name":"a","System":{"StopWindowsUpdate":{{{(active ? "true" : "false")}}}}}]}""";
        var config = ConfigStore.Migrate(System.Text.Json.JsonSerializer.Deserialize(json, GovernorJson.Default.GovernorConfig)!);
        Assert.Equal(expected, config.HoldUpdates);
        Assert.Equal(5, config.Version);
        Assert.All(config.Profiles, p => Assert.False(p.System.StopWindowsUpdate));
        config.HoldUpdates = !expected; // chosen later: migrating again keeps it
        var again = System.Text.Json.JsonSerializer.Deserialize(System.Text.Json.JsonSerializer.Serialize(config, GovernorJson.Default.GovernorConfig), GovernorJson.Default.GovernorConfig)!;
        Assert.Equal(!expected, ConfigStore.Migrate(again).HoldUpdates);
    }
}
