using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Engine's gamemode peripheral settings without a device or the admin folder: a fake driver and in-memory files. What the device
/// had is journaled before the first write and put back when gamemode ends (also after a crash), only where the device still has what
/// gamemode left; only what was read is written; a device that isn't there, or a write that fails, keeps its entry for the next try.
/// </summary>
public sealed class GamemodePeripheralHostTests
{
    sealed class FakeDriver(List<string> log) : PeripheralDriver(new HidDevice("fake", [new HidCollection(@"\\?\hid#fake", 0x1234, 0x5678, 1, 1, 2, 8, 8, 0, "Fake", null, false)]), "Fake", "Fake mouse", true)
    {
        public int Dpi = 800;
        public int? Hz = 500;
        public bool? Lock = false;
        public uint Keys;                       // the keys the lock locks: none selected yet
        public Exception? WriteError;
        public override IReadOnlySet<PeripheralSetting> Writable => new HashSet<PeripheralSetting> { PeripheralSetting.Dpi, PeripheralSetting.PollingRate };
        public override bool HasLiveDpi => true;
        public override bool? WinLock => Lock;
        public override uint? WinLockKeySelection => Lock is null ? null : Keys;
        public override PeripheralState Read() => new()
        {
            Dpi = new PeripheralDpi(Dpi, Dpi, 100, 26000, 50),
            Polling = Hz is { } h ? new PeripheralPolling(h, [125, 500, 1000]) : null,
        };
        void Fail() { if (WriteError is not null) throw WriteError; }
        public override PeripheralState SetDpiLive(int x, int y) { Fail(); log.Add($"dpi {x}"); Dpi = x; return Read(); }
        public override PeripheralState SetPollingRate(int hz) { Fail(); log.Add($"hz {hz}"); Hz = hz; return Read(); }
        // As the Corsair keyboard: turning the lock on with no key selected selects the Windows key (bit 1)
        public override PeripheralState SetWinLock(bool on) { Fail(); log.Add($"winlock {on}"); Lock = on; if (on && Keys == 0) Keys = 1; return Read(); }
        public override PeripheralState SetWinLockKeySelection(uint keys) { Fail(); log.Add($"keys {keys}"); Keys = keys; return Read(); }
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
        Assert.Equal("1600/1000/True/1", $"{_state!.After[0].Dpi}/{_state.After[0].PollingHz}/{_state.After[0].WinLock}/{_state.After[0].WinLockKeys}"); // what gamemode left, read back
        _log.Clear();
        host.Switch(false);
        Assert.Equal(new[] { "dpi 800", "hz 500", "winlock False", "keys 0", "state deleted" }, _log);
        Assert.Equal((800, 500, false, 0u), (d.Dpi, d.Hz, d.Lock, d.Keys)); // the key selection the lock made is undone too
    }

    [Fact]
    public void AValueTheUserChangedDuringGamemodeIsLeftAsTheyChoseIt()
    {
        var d = new FakeDriver(_log);
        var host = Host(d);
        host.Switch(true);
        d.Dpi = 3200;                                     // the user changed the DPI in the game
        d.Lock = false;                                   // and unlocked the Windows key (the selection stays)
        _log.Clear();
        host.Switch(false);
        Assert.Equal(new[] { "hz 500", "keys 0", "state deleted" }, _log);
        Assert.Equal((3200, 500, false), (d.Dpi, d.Hz, d.Lock));
    }

    [Fact]
    public void StoredReportsAndKeyboardColumnsAreComparedByContent()
    {
        static KosToolbox.Core.Peripherals.Royuan.RoyuanColumns Cols(ushort a) =>
            new([a], [0], [0], [0], [0], [0], [0], [0], [0], [0]);
        var before = new GamemodePeripheralEntry { KeyboardSwitches = Cols(1), MouseDpiReport = [1, 2], MouseLightReport = [3] };
        var after = new GamemodePeripheralEntry { KeyboardSwitches = Cols(2), MouseDpiReport = [9, 9], MouseLightReport = [4] };
        var changed = new List<string>();
        // the same content in new arrays (each read makes new ones): still as gamemode left it
        var same = GamemodePeripheralHost.StillAsLeft(before, after, new() { KeyboardSwitches = Cols(2), MouseDpiReport = [9, 9], MouseLightReport = [4] }, changed);
        Assert.Equal((1, (byte)1, (byte)3), (same.KeyboardSwitches!.Actuation[0], same.MouseDpiReport![0], same.MouseLightReport![0]));
        Assert.Empty(changed);
        var moved = GamemodePeripheralHost.StillAsLeft(before, after, new() { KeyboardSwitches = Cols(5), MouseDpiReport = [9, 8], MouseLightReport = [5] }, changed);
        Assert.Equal((null, null, null), ((object?)moved.KeyboardSwitches, (object?)moved.MouseDpiReport, (object?)moved.MouseLightReport));
        Assert.Equal(new[] { "switches", "DPI settings", "light settings" }, changed);
    }

    [Fact]
    public void AValueThatCouldNotBeReadIsNeverWritten()
    {
        var d = new FakeDriver(_log) { Hz = null, Lock = null }; // no polling rate read, no Windows key lock on this device
        Host(d).Switch(true);
        Assert.DoesNotContain(_log, l => l.StartsWith("hz") || l.StartsWith("winlock") || l.StartsWith("keys"));
        Assert.Contains("dpi 1600", _log);
        Assert.Equal("800///", $"{_state!.Before[0].Dpi}/{_state.Before[0].PollingHz}/{_state.Before[0].WinLock}/{_state.Before[0].WinLockKeys}");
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
        Assert.Equal(new[] { "dpi 800", "hz 500", "winlock False", "keys 0", "state deleted" }, _log);
    }

    [Fact]
    public void AWriteThatFailsWhenGamemodeEndsKeepsTheJournalForTheNextTry()
    {
        var d = new FakeDriver(_log);
        var host = Host(d);
        host.Switch(true);
        d.WriteError = new PeripheralException("refused");
        _log.Clear();
        host.Switch(false);
        Assert.Empty(_log);                               // nothing written, the journal not deleted
        Assert.Equal(800, _state!.Before[0].Dpi);
        Assert.False(_config.Suspended);                  // a failed restore doesn't suspend the profile: the next gamemode off tries again
        d.WriteError = null;
        host.Switch(false);
        Assert.Equal(new[] { "dpi 800", "hz 500", "winlock False", "keys 0", "state deleted" }, _log);
    }

    [Fact]
    public void ACrashWhileWritingSuspendsTheProfile_AndTheNextStartPutsEverythingBack()
    {
        var d = new FakeDriver(_log) { Dpi = 1600, Hz = 1000, Lock = true, Keys = 1 };   // left with the gamemode values
        // What gamemode left was never recorded (it crashed while writing): every value goes back
        _state = new GamemodePeripheralState { Applying = true, Before = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 800, PollingHz = 500, WinLock = false, WinLockKeys = 0 }] };
        var host = Host(d);
        host.RecoverAtStart();
        Assert.True(_config.Suspended);
        Assert.Equal(1, _configSaves);
        Assert.Equal((800, 500, false, 0u), (d.Dpi, d.Hz, d.Lock, d.Keys));
        Assert.Null(_state);
        _log.Clear();
        host.Switch(true);                                                                 // suspended: nothing is written until chosen again
        Assert.Empty(_log);
    }

    [Fact]
    public void AGamemodeThatDidntEndKeepsWhatTheDeviceHadBeforeIt()
    {
        var d = new FakeDriver(_log) { Dpi = 1600, Hz = 1000, Lock = true, Keys = 1 };
        _state = new GamemodePeripheralState { Before = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 400, PollingHz = 125, WinLock = false, WinLockKeys = 0 }] };
        var host = Host(d);
        host.Switch(true);                                                                 // not read again: the device has gamemode values now
        Assert.DoesNotContain(_log, l => l.StartsWith("dpi") || l.StartsWith("hz") || l.StartsWith("winlock")); // it has them already: nothing written
        Assert.Equal("400/125/False", $"{_state!.Before[0].Dpi}/{_state.Before[0].PollingHz}/{_state.Before[0].WinLock}");
        host.Switch(false);
        Assert.Equal((400, 125, false, 0u), (d.Dpi, d.Hz, d.Lock, d.Keys));
    }
}
