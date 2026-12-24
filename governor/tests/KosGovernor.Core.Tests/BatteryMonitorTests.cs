using KosGovernor.Core;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Which devices the tray and KosBar show: a fake HID list and fake drivers, nothing on this PC is read or written.</summary>
public sealed class BatteryMonitorTests
{
    sealed class Fake : PeripheralDriver
    {
        readonly Func<PeripheralBattery?> _read;
        readonly PeripheralKind _kind;
        public Fake(HidDevice d, PeripheralKind kind, Func<PeripheralBattery?> read) : base(d, "Fake", null, true) => (_kind, _read) = (kind, read);
        public override PeripheralKind Kind => _kind;
        public override PeripheralState Read() => new() { Battery = _read() };
    }

    static HidDevice Device(string key) =>
        new(key, new[] { new HidCollection(key, 0x054C, 0x09CC, 0x0100, 0x01, 0x05, 64, 32, 0, "Wireless Controller", null, false) });

    static PeripheralBatteryMonitor Monitor(List<HidDevice> present, PeripheralKind kind, Func<PeripheralBattery?> read, Action? changed = null) =>
        new((_, _, _, _) => { }, changed ?? (() => { }))
        {
            Present = () => present.ToList(),
            Claim = d => new Fake(d, kind, read),
            Options = () => new GamemodePeripheral { KeepBatteryHistory = false },
            BarShows = () => false,
        };

    static string[] Shown() => PeripheralBatteryMonitor.Devices.Select(d => d.Key).ToArray();

    [Fact]
    public void ADeviceTakenOut_LeavesAtTheNextRead_AndSoDoesAControllerThatStopsAnswering()
    {
        var present = new List<HidDevice> { Device("pad") };
        PeripheralBattery? reading = new PeripheralBattery(75, false);
        var told = 0; // the tray redraws its icons when told
        var monitor = Monitor(present, PeripheralKind.Controller, () => reading, () => told++);
        monitor.Scan();
        Assert.Equal(new[] { "pad" }, Shown());

        present.Clear(); // unplugged
        told = 0;
        monitor.Scan();
        Assert.Empty(Shown());
        Assert.Equal(1, told);

        present.Add(Device("pad"));
        monitor.Scan();
        Assert.Equal(new[] { "pad" }, Shown());
        reading = null; // still listed, no answer: turned off
        Assert.True(monitor.Scan()); // it was shown: asked again soon
        Assert.Empty(Shown());
        Assert.False(monitor.Scan()); // still nothing: the usual interval
        reading = new PeripheralBattery(60, false);
        monitor.Scan();
        Assert.Equal(60, Assert.Single(PeripheralBatteryMonitor.Devices).Percent);

        // a read that throws is no answer either
        var failing = Monitor(present, PeripheralKind.Controller, () => reading ?? throw new PeripheralException("gone"));
        failing.Scan();
        Assert.Equal(new[] { "pad" }, Shown());
        reading = null;
        failing.Scan();
        Assert.Empty(Shown());

        // a mouse that misses one read keeps the last one, as before
        reading = new PeripheralBattery(40, false);
        var mouse = Monitor(present, PeripheralKind.Mouse, () => reading);
        mouse.Scan();
        reading = null;
        mouse.Scan();
        Assert.Equal(40, Assert.Single(PeripheralBatteryMonitor.Devices).Percent);
    }

    [Fact]
    public void TheTrayAndKosBar_AreChosenApart_AndNoticesStopOnlyWhileNeitherShowsTheDevice()
    {
        const uint pad = 0x054C09CC;
        var options = new GamemodePeripheral { KeepBatteryHistory = false };
        var (notices, barShows) = (0, true);
        PeripheralBattery? reading = new PeripheralBattery(10, false); // under the warning level from the start
        PeripheralBatteryMonitor New() => new((_, _, _, _) => notices++, () => { })
        {
            Present = () => new List<HidDevice> { Device("pad") },
            Claim = d => new Fake(d, PeripheralKind.Controller, () => reading),
            Options = () => options,
            BarShows = () => barShows,
        };
        (bool, bool)? Where(PeripheralBatteryMonitor monitor)
        {
            monitor.Scan();
            return PeripheralBatteryMonitor.Devices.SingleOrDefault() is { } d ? (d.InTray, d.OnBar) : null;
        }

        options.TrayHidden.Add(pad);
        Assert.Equal((false, true), Where(New()));
        Assert.Equal(1, notices); // on KOS Bar: still warned

        barShows = false;         // KOS Bar is off: nothing shows it
        Where(New());
        Assert.Equal(1, notices);

        options.TrayHidden.Clear();
        options.BarHidden.Add(pad);
        barShows = true;
        Assert.Equal((true, false), Where(New()));
        Assert.Equal(2, notices); // in the tray: warned

        var monitor = New();
        Where(monitor);
        options.TrayHidden.Add(pad);
        Assert.Null(Where(monitor)); // hidden from both
        options.BarHidden.Clear();
        Assert.Equal((false, true), Where(monitor));

        // asleep, it keeps its last reading and takes the new choice at once
        reading = new PeripheralBattery(null, false, Asleep: true);
        options.TrayHidden.Clear();
        Assert.Equal((true, true), Where(monitor));
    }

    [Fact]
    public void TheTrayTakesItsOwnDevices_AndKosBarItsOwn()
    {
        var devices = new[]
        {
            new PeripheralBatteryMonitor.TrayDevice("t", 1, "Tray only", default, 50, false, InTray: true, OnBar: false),
            new PeripheralBatteryMonitor.TrayDevice("b", 2, "Bar only", default, 60, false, InTray: false, OnBar: true),
        };
        Assert.Equal(new[] { "t" }, PeripheralBatteryMonitor.InTray(devices).Select(d => d.Key));
        Assert.Equal(new uint[] { 2 }, BarHost.Batteries(devices).Select(b => b.Id));

        Assert.True(BarHost.ShowsBatteries(true, 32));
        Assert.False(BarHost.ShowsBatteries(false, 63)); // KOS Bar off
        Assert.False(BarHost.ShowsBatteries(true, 31));  // its batteries part off
    }

    [Theory]
    [InlineData(0x219u, 0x8000, true)]  // a device arrived
    [InlineData(0x219u, 0x8004, true)]  // a device was removed
    [InlineData(0x218u, 0x12, true)]    // the PC woke
    [InlineData(0x219u, 0x8001, false)] // someone asks whether it may be removed
    [InlineData(0x218u, 0x4, false)]    // the PC is going to sleep
    [InlineData(0x001u, 0x8004, false)]
    public void TheWindowMessagesThatReadTheDevicesAgain(uint message, int w, bool expected) =>
        Assert.Equal(expected, Tray.DevicesMayHaveChanged(message, w));
}
