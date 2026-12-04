using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Engine's gamemode peripheral settings without a device or the admin folder: a fake driver and in-memory files. What the device
/// had is journaled before the first write, put back when gamemode ends (also after a crash), only what was read is written, and a
/// device that isn't there keeps the journal for the next try.
/// </summary>
public sealed class GamemodePeripheralHostTests
{
    sealed class FakeDriver(List<string> log) : PeripheralDriver(new HidDevice("fake", [new HidCollection(@"\\?\hid#fake", 0x1234, 0x5678, 1, 1, 2, 8, 8, 0, "Fake", null, false)]), "Fake", "Fake mouse", true)
    {
        public int Dpi = 800;
        public int? Hz = 500;
        public bool? Lock = false;
        public override IReadOnlySet<PeripheralSetting> Writable => new HashSet<PeripheralSetting> { PeripheralSetting.Dpi, PeripheralSetting.PollingRate };
        public override bool HasLiveDpi => true;
        public override bool? WinLock => Lock;
        public override PeripheralState Read() => new()
        {
            Dpi = new PeripheralDpi(Dpi, Dpi, 100, 26000, 50),
            Polling = Hz is { } h ? new PeripheralPolling(h, [125, 500, 1000]) : null,
        };
        public override PeripheralState SetDpiLive(int x, int y) { log.Add($"dpi {x}"); Dpi = x; return Read(); }
        public override PeripheralState SetPollingRate(int hz) { log.Add($"hz {hz}"); Hz = hz; return Read(); }
        public override PeripheralState SetWinLock(bool on) { log.Add($"winlock {on}"); Lock = on; return Read(); }
    }

    readonly List<string> _log = new();
    GamemodePeripheralState? _state;
    GamemodePeripheral _config = new() { Devices = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 1600, PollingHz = 1000, WinLock = true }] };
    bool _connected = true;
    int _configSaves;

    GamemodePeripheralHost Host(FakeDriver d) => new(
        drivers: () => _connected ? [d] : [],
        load: () => _config,
        loadState: () => _state,
        saveState: s =>
        {
            _log.Add(s is null ? "state deleted" : $"state applying={s.Applying} before={string.Join(",", s.Before.Select(b => $"{b.Dpi}/{b.PollingHz}/{b.WinLock}"))}");
            _state = s;
        },
        saveConfig: c => { _configSaves++; _config = c; });

    [Fact]
    public void WhatTheDeviceHadIsJournaledBeforeTheFirstWrite_AndPutBackWhenGamemodeEnds()
    {
        var d = new FakeDriver(_log);
        var host = Host(d);
        host.Switch(true);
        Assert.Equal(new[] { "state applying=True before=800/500/False", "dpi 1600", "hz 1000", "winlock True", "state applying=False before=800/500/False" }, _log);
        _log.Clear();
        host.Switch(false);
        Assert.Equal(new[] { "dpi 800", "hz 500", "winlock False", "state deleted" }, _log);
        Assert.Equal((800, 500, false), (d.Dpi, d.Hz, d.Lock));
    }

    [Fact]
    public void AValueThatCouldNotBeReadIsNeverWritten()
    {
        var d = new FakeDriver(_log) { Hz = null, Lock = null }; // no polling rate read, no Windows key lock on this device
        Host(d).Switch(true);
        Assert.DoesNotContain(_log, l => l.StartsWith("hz") || l.StartsWith("winlock"));
        Assert.Contains("dpi 1600", _log);
        Assert.Equal("800//", $"{_state!.Before[0].Dpi}/{_state.Before[0].PollingHz}/{_state.Before[0].WinLock}");
    }

    [Fact]
    public void ADeviceThatIsntThereWhenGamemodeEndsKeepsTheJournalForTheNextTry()
    {
        var d = new FakeDriver(_log);
        var host = Host(d);
        host.Switch(true);
        _connected = false;
        _log.Clear();
        host.Switch(false);
        Assert.DoesNotContain("state deleted", _log);
        Assert.NotNull(_state);
        _connected = true;
        host.Switch(false);
        Assert.Equal(new[] { "dpi 800", "hz 500", "winlock False", "state deleted" }, _log);
    }

    [Fact]
    public void ACrashWhileWritingSuspendsTheProfile_AndTheNextStartPutsTheDeviceBack()
    {
        var d = new FakeDriver(_log) { Dpi = 1600, Hz = 1000, Lock = true };              // left with the gamemode values
        _state = new GamemodePeripheralState { Applying = true, Before = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 800, PollingHz = 500, WinLock = false }] };
        var host = Host(d);
        host.RecoverAtStart();
        Assert.True(_config.Suspended);
        Assert.Equal(1, _configSaves);
        Assert.Equal((800, 500, false), (d.Dpi, d.Hz, d.Lock));
        Assert.Null(_state);
        _log.Clear();
        host.Switch(true);                                                                 // suspended: nothing is written until chosen again
        Assert.Empty(_log);
    }

    [Fact]
    public void AGamemodeThatDidntEndKeepsWhatTheDeviceHadBeforeIt()
    {
        var d = new FakeDriver(_log) { Dpi = 1600, Hz = 1000, Lock = true };
        _state = new GamemodePeripheralState { Before = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 400, PollingHz = 125, WinLock = false }] };
        var host = Host(d);
        host.Switch(true);                                                                 // not read again: the device has gamemode values now
        Assert.DoesNotContain(_log, l => l.StartsWith("dpi") || l.StartsWith("hz") || l.StartsWith("winlock")); // it has them already: nothing written
        Assert.Equal("400/125/False", $"{_state!.Before[0].Dpi}/{_state.Before[0].PollingHz}/{_state.Before[0].WinLock}");
        host.Switch(false);
        Assert.Equal((400, 125, false), (d.Dpi, d.Hz, d.Lock));
    }

    [Fact]
    public void OnlyTheUsersOwnDevicesAreTestedOnHardware()
    {
        Assert.True(GamemodeHardware.IsTested(0x1532, 0x007B));  // Viper Ultimate, wireless
        Assert.True(GamemodeHardware.IsTested(0x3151, 0x502D));  // R82HE
        Assert.False(GamemodeHardware.IsTested(0x1B1C, 0x1B8C)); // a Corsair keyboard: Experimental
    }
}
