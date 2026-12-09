using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Engine's gamemode peripheral settings without a device or the admin folder: a fake driver and in-memory files. What the device
/// had is journaled before the first write and put back when gamemode ends (also after a crash), only where the device still has what
/// gamemode left; only what was read is written; a device that isn't there, or a write that fails, keeps its entry for the next try.
/// </summary>
[Collection("PeripheralDriver statics")] // the warnings are static, as are the X11 tests' driver hooks
public sealed class GamemodePeripheralHostTests
{
    /// <summary>A device; <paramref name="tag"/> prefixes its log lines when a test has two (the second has PID 0x5679).</summary>
    sealed class FakeDriver(List<string> log, string tag = "", ushort pid = 0x5678)
        : PeripheralDriver(new HidDevice("fake" + pid, [new HidCollection(@"\\?\hid#fake" + pid, 0x1234, pid, 1, 1, 2, 8, 8, 0, "Fake", null, false)]), "Fake", "Fake mouse", true)
    {
        public bool Gone;                       // unplugged
        public bool Silent;                     // plugged in, asleep: every read times out
        public int Dpi = 800;
        public int? Hz = 500;
        public bool? Lock = false;
        public uint Keys;                       // the keys the lock locks: none selected yet
        public Exception? WriteError;
        public override IReadOnlySet<PeripheralSetting> Writable => new HashSet<PeripheralSetting> { PeripheralSetting.Dpi, PeripheralSetting.PollingRate };
        public override bool HasLiveDpi => true;
        public override bool? WinLock => Lock;
        public override uint? WinLockKeySelection => Lock is null ? null : Keys;
        public override PeripheralState Read() => Silent ? throw new TimeoutException("asleep") : new()
        {
            Dpi = new PeripheralDpi(Dpi, Dpi, 100, 26000, 50),
            Polling = Hz is { } h ? new PeripheralPolling(h, [125, 500, 1000]) : null,
        };
        void Fail() { if (WriteError is not null) throw WriteError; }
        public override PeripheralState SetDpiLive(int x, int y) { Fail(); log.Add($"{tag}dpi {x}"); Dpi = x; return Read(); }
        public override PeripheralState SetPollingRate(int hz) { Fail(); log.Add($"{tag}hz {hz}"); Hz = hz; return Read(); }
        // As the Corsair keyboard: turning the lock on with no key selected selects the Windows key (bit 1)
        public override PeripheralState SetWinLock(bool on) { Fail(); log.Add($"{tag}winlock {on}"); Lock = on; if (on && Keys == 0) Keys = 1; return Read(); }
        public override PeripheralState SetWinLockKeySelection(uint keys) { Fail(); log.Add($"{tag}keys {keys}"); Keys = keys; return Read(); }
    }

    readonly List<string> _log = new();
    GamemodePeripheralState? _state;
    GamemodePeripheral _config = new() { Devices = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 1600, PollingHz = 1000, WinLock = true }] };
    bool _connected = true;
    int _configSaves;

    GamemodePeripheralHost Host(params FakeDriver[] ds) => new(
        drivers: () => _connected ? ds.Where(d => !d.Gone).ToList<PeripheralDriver>() : [],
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
    public void AWindowsKeyTheUserUnlockedDuringGamemodeStaysUnlocked()
    {
        var d = new FakeDriver(_log) { Lock = true, Keys = 1 };         // already locked; the profile says Locked, so gamemode writes nothing to it
        var host = Host(d);
        host.Switch(true);
        Assert.DoesNotContain(_log, l => l.StartsWith("winlock") || l.StartsWith("keys"));
        d.Lock = false;                                                   // the user unlocks it in the game
        _log.Clear();
        host.Switch(false);
        Assert.DoesNotContain(_log, l => l.StartsWith("winlock"));
        Assert.False(d.Lock);
    }

    [Fact]
    public void ADeviceRestoredWhileAnotherWasMissingGetsItsProfileAtTheNextGamemode()
    {
        var a = new FakeDriver(_log);
        var b = new FakeDriver(_log, "B ", 0x5679);
        _config.Devices.Add(new() { VendorId = 0x1234, ProductId = 0x5679, Name = "Fake B", Dpi = 1600 });
        var host = Host(a, b);
        host.Switch(true);
        b.Gone = true;                                                    // B unplugged during the game
        host.Switch(false);
        Assert.Equal((800, 1600), (a.Dpi, b.Dpi));                        // A back; B's entry kept
        Assert.Equal(new ushort[] { 0x5679 }, _state!.Before.Select(e => e.ProductId));
        _log.Clear();
        host.Switch(true);                                                // B still gone: A is read again and gets its profile
        Assert.Contains("dpi 1600", _log);
        Assert.Equal(800, _state!.Before.Single(e => e.ProductId == 0x5678).Dpi);
        b.Gone = false;
        host.Switch(false);
        Assert.Equal((800, 800), (a.Dpi, b.Dpi));
        Assert.Null(_state);
    }

    /// <summary>
    /// A device whose put-back throws something unexpected never stops the others from going back (the whole gamemode off used to stop at
    /// the first one), keeps its entry for the next try, and the user is told once, in the tray.
    /// </summary>
    [Fact]
    public void OneDeviceFailingToGoBackNeverStopsTheOthers_AndTheUserIsTold()
    {
        var a = new FakeDriver(_log);
        var b = new FakeDriver(_log, "B ", 0x5679);
        _config.Devices.Add(new() { VendorId = 0x1234, ProductId = 0x5679, Name = "Fake B", Dpi = 1600 });
        var host = Host(a, b);
        GamemodePeripheralHost.ResetWarnings();
        var warnings = new List<string>();
        GamemodePeripheralHost.ShowWarnings((title, text) => warnings.Add(title + ": " + text));
        try
        {
            host.Switch(true);
            a.WriteError = new InvalidOperationException("a driver bug"); // not one of the device errors Write expects
            host.Switch(false);
            Assert.Equal(800, b.Dpi);                                     // B back even though A threw first
            Assert.Equal(new ushort[] { 0x5678 }, _state!.Before.Select(e => e.ProductId)); // A kept for the next try
            Assert.Contains(warnings, w => w.StartsWith("Gamemode: Fake:") && w.Contains("couldn't be written back"));
            host.Switch(false);                                           // fails again: logged, not a second balloon
            Assert.Single(warnings);
            a.WriteError = null;
            host.Switch(false);
            Assert.Equal(800, a.Dpi);
            Assert.Null(_state);
        }
        finally { GamemodePeripheralHost.ResetWarnings(); }
    }

    [Fact]
    public void EachValueGoesBackOnlyWhereTheDeviceStillHasWhatGamemodeLeft()
    {
        var light = new KosToolbox.Core.Peripherals.Royuan.RoyuanLight(1, 0, 4, 0, 0xFF0000);
        var before = new GamemodePeripheralEntry { Dpi = 800, PollingHz = 500, WinLock = false, WinLockKeys = 0, Brightness = 60,
            Effect = LightingEffect.Static, Color = 0x00FF00, KeyboardLight = light, LightBar = 0x0000FF };
        var after = new GamemodePeripheralEntry { Dpi = 1600, PollingHz = 1000, WinLock = true, WinLockKeys = 1, Brightness = 0,
            Effect = LightingEffect.Off, Color = null, KeyboardLight = light with { Brightness = 0 } };
        var changed = new List<string>();
        var same = GamemodePeripheralHost.StillAsLeft(before, after, new GamemodePeripheralEntry { Dpi = 1600, PollingHz = 1000, WinLock = true,
            WinLockKeys = 1, Brightness = 0, Effect = LightingEffect.Off, KeyboardLight = light with { Brightness = 0 } }, changed);
        Assert.Equal((800, 500, false, 0u, 60, LightingEffect.Static, 0x00FF00, light, 0x0000FF),
            (same.Dpi, same.PollingHz, same.WinLock, same.WinLockKeys, same.Brightness, same.Effect, same.Color, same.KeyboardLight, same.LightBar));
        Assert.Empty(changed);
        // every value moved by the user (the color alone counts for the lighting); a light bar can't be read, so it always goes back
        var moved = GamemodePeripheralHost.StillAsLeft(before, after, new GamemodePeripheralEntry { Dpi = 3200, PollingHz = 2000, WinLock = false,
            WinLockKeys = 3, Brightness = 40, Effect = LightingEffect.Off, Color = 0x123456, KeyboardLight = light with { Brightness = 2 } }, changed);
        Assert.Equal(((int?)null, (int?)null, (bool?)null, (uint?)null, (int?)null, (LightingEffect?)null, (int?)null, (object?)null, 0x0000FF),
            (moved.Dpi, moved.PollingHz, moved.WinLock, moved.WinLockKeys, moved.Brightness, moved.Effect, moved.Color, (object?)moved.KeyboardLight, moved.LightBar));
        Assert.Equal(new[] { "DPI", "polling rate", "Windows key lock", "Windows key lock keys", "brightness", "lighting", "lighting" }, changed);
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

        // Key by key: of two keys, the one the user changed keeps its travel, the other goes back
        static KosToolbox.Core.Peripherals.Royuan.RoyuanColumns Two(ushort a, ushort b, byte dks = 0) =>
            new([a, b], [0, 0], [0, 0], [0, 0], [0, 0], [0, 0], [0, 0], [0, 0], [0, 0], [0, 0, dks, 0]); // two layers: key 0's second action at [2]
        changed.Clear();
        var partial = GamemodePeripheralHost.StillAsLeft(new() { KeyboardSwitches = Two(10, 20) }, new() { KeyboardSwitches = Two(11, 21) },
            new() { KeyboardSwitches = Two(11, 99) }, changed);
        Assert.Equal(new ushort[] { 10, 99 }, partial.KeyboardSwitches!.Actuation);
        Assert.Equal(new[] { "switches" }, changed);
        // a key whose only change is a DKS action counts as changed too
        var dks = GamemodePeripheralHost.StillAsLeft(new() { KeyboardSwitches = Two(10, 20) }, new() { KeyboardSwitches = Two(11, 21) },
            new() { KeyboardSwitches = Two(11, 21, dks: 7) }, changed);
        Assert.Equal(new ushort[] { 11, 20 }, dks.KeyboardSwitches!.Actuation);
        Assert.Equal(7, dks.KeyboardSwitches.DksActions[2]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]  // recovery never ran (it failed): gamemode on itself must drop the record
    public void AfterAStopMidWriteAnOldRecordIsNeverTrustedAgain(bool recover)
    {
        // Game 1 left DPI 1600 on the device (recorded); game 2 wrote the new profile's 2400 and the engine stopped mid-write; the device is asleep
        var d = new FakeDriver(_log) { Dpi = 2400, Gone = true };
        _config.Devices[0] = new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 2400 };
        _state = new GamemodePeripheralState
        {
            Applying = true,
            Before = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 800 }],
            Applied = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 1600 }],
            After = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 1600 }],
        };
        var host = Host(d);
        if (recover)
        {
            host.RecoverAtStart();                          // the device is asleep: nothing put back yet
            Assert.True(_config.Suspended);
            _config.Suspended = false;                      // the user chooses the settings again
        }
        host.Switch(true);                                  // still asleep at the next gamemode on
        d.Gone = false;
        host.Switch(false);
        Assert.Equal(800, d.Dpi);                           // 2400 was gamemode's own write, not the user's
        Assert.Null(_state);
    }

    [Fact]
    public void ADeviceMissingAtGamemodeOnKeepsWhatAnEarlierGamemodeLeft()
    {
        var a = new FakeDriver(_log);
        var b = new FakeDriver(_log, "B ", 0x5679);
        _config.Devices.Add(new() { VendorId = 0x1234, ProductId = 0x5679, Name = "Fake B", Dpi = 1600 });
        var host = Host(a, b);
        host.Switch(true);                                                // game 1: both get the profile
        b.Gone = true;                                                    // B asleep at gamemode off: its entry stays
        host.Switch(false);
        host.Switch(true);                                                // game 2 starts while B is still asleep
        b.Gone = false;
        b.Dpi = 3200;                                                     // B wakes up; the user sets its DPI during game 2
        host.Switch(false);
        Assert.Equal((800, 3200), (a.Dpi, b.Dpi));                        // B's change stays: the record from game 1 still says 1600
        Assert.Null(_state);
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
        var d = new FakeDriver(_log) { Dpi = 1200, Hz = 1000, Lock = true, Keys = 1 };   // left mid-write
        // It crashed while writing: a record of what an earlier gamemode left (DPI 1600) is stale, so it isn't compared; every value goes back
        _state = new GamemodePeripheralState
        {
            Applying = true,
            Before = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 800, PollingHz = 500, WinLock = false, WinLockKeys = 0 }],
            Applied = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 1600, PollingHz = 1000, WinLock = true }],
            After = [new() { VendorId = 0x1234, ProductId = 0x5678, Name = "Fake", Dpi = 1600, PollingHz = 1000, WinLock = true, WinLockKeys = 1 }],
        };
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

    [Fact]
    public void TheLogSaysWhetherTheDeviceWasMissingOrSilent_AndThatItsSettingsWaitForTheNextTry()
    {
        // The line seen at every engine start for a DualShock 4 that wasn't plugged in said "mouse" and "isn't connected or didn't answer".
        var name = "Pad " + Guid.NewGuid().ToString("N")[..8];
        _config.Devices[0].Name = name;
        var d = new FakeDriver(_log);
        var host = Host(d);
        host.Switch(true);
        _connected = false;                                                                // unplugged during gamemode
        host.Switch(false);
        _connected = true;
        d.Silent = true;                                                                   // plugged back in, asleep
        host.Switch(false);
        Assert.NotNull(_state);                                                            // kept for the next try both times
        var lines = LogLines(name);
        Assert.Single(lines, l => l.Contains($"not written, {name} isn't connected."));
        Assert.Single(lines, l => l.Contains($"not written, {name} didn't answer (asleep, or busy with another program)."));
        Assert.Equal(2, lines.Count(l => l.Contains($"{name}'s settings from before gamemode stay saved: they go back at the next gamemode off")));
        Assert.DoesNotContain(lines, l => l.Contains("mouse", StringComparison.OrdinalIgnoreCase) || l.Contains("isn't connected or didn't answer"));

        // Gamemode on with the device silent and nothing saved yet: why it isn't changed.
        _state = null;
        host.Switch(true);
        Assert.Single(LogLines(name), l => l.Contains($"{name} didn't answer (asleep, or busy with another program), so its settings couldn't be saved first: gamemode doesn't change it."));
    }

    static List<string> LogLines(string tag)
    {
        Assert.StartsWith(Path.GetTempPath(), Log.Directory, StringComparison.OrdinalIgnoreCase); // the sandbox's log, never the host's
        var lines = new List<string>();
        foreach (var file in Directory.GetFiles(Log.Directory, "governor-*.log"))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // other tests append meanwhile
            using var reader = new StreamReader(stream);
            lines.AddRange(reader.ReadToEnd().Split('\n').Where(l => l.Contains(tag)));
        }
        return lines;
    }
}
