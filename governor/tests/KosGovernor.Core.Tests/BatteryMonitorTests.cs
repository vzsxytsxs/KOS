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
