using KosToolbox.Core.Latency;
using Xunit;

namespace KosToolbox.Core.Tests;

public class ControllerTestTests
{
    // Synthetic reports: sticks LX 255 (full right), LY 0 (full up), RX 128, RY 255 (full down); hat 2 (right) + cross; L1 + options;
    // PS button; L2 255, R2 0.
    static byte[] Ds4Usb()
    {
        var r = new byte[64];
        r[0] = 0x01;
        (r[1], r[2], r[3], r[4]) = (255, 0, 128, 255);
        r[5] = 0x02 | 0x20; r[6] = 0x01 | 0x20; r[7] = 0x01 | 0xFC; // the DualShock 4 counter sits in the upper six bits
        (r[8], r[9]) = (255, 0);
        return r;
    }

    static void AssertSample(PadSample? parsed, bool counterIsMute = false)
    {
        var s = Assert.NotNull(parsed);
        Assert.Equal(1, s.Lx, 6);
        Assert.Equal(1, s.Ly, 6);    // up is positive
        Assert.Equal(0, s.Rx, 2);
        Assert.Equal(-1, s.Ry, 6);
        Assert.Equal(1, s.L2, 6);
        Assert.Equal(0, s.R2, 6);
        var expected = PadButtons.Right | PadButtons.A | PadButtons.LeftShoulder | PadButtons.Menu | PadButtons.Home;
        Assert.Equal(counterIsMute ? expected | PadButtons.Touchpad | PadButtons.Mute : expected, s.Buttons);
    }

    [Fact]
    public void DualShock4ReportsOverUsbAndBluetooth()
    {
        // the counter bits of byte 7 overlap the DualSense's touchpad/mute bits: a DualShock 4 must not read them as buttons
        var usb = Ds4Usb();
        usb[7] = 0x01;
        AssertSample(ControllerTest.ParsePlayStation(PadKind.DualShock4, usb, 4));
        var bt = new byte[78];
        bt[0] = 0x11;
        usb.AsSpan(1, 63).CopyTo(bt.AsSpan(3));
        AssertSample(ControllerTest.ParsePlayStation(PadKind.DualShock4, bt, 4));
        Assert.Null(ControllerTest.ParsePlayStation(PadKind.DualShock4, new byte[] { 0x05, 1, 2, 3, 4, 5, 6, 7, 8, 9 }, 0)); // an output-style id
        Assert.Null(ControllerTest.ParsePlayStation(PadKind.DualShock4, new byte[] { 0x01, 1, 2 }, 0)); // too short
    }

    [Fact]
    public void DualSenseFullAndSimpleReports()
    {
        // full layout: sticks, L2, R2, counter, then the three button bytes
        var usb = new byte[64];
        usb[0] = 0x01;
        (usb[1], usb[2], usb[3], usb[4], usb[5], usb[6]) = (255, 0, 128, 255, 255, 0);
        usb[8] = 0x02 | 0x20; usb[9] = 0x01 | 0x20; usb[10] = 0x01;
        AssertSample(ControllerTest.ParsePlayStation(PadKind.DualSense, usb, 1));
        var bt = new byte[78];
        bt[0] = 0x31;
        usb.AsSpan(1, 63).CopyTo(bt.AsSpan(2));
        AssertSample(ControllerTest.ParsePlayStation(PadKind.DualSense, bt, 1));
        // Bluetooth simple mode: report 1, ten bytes, laid out like a DualShock 4 (here with touchpad and mute set in byte 7)
        var simple = Ds4Usb()[..10];
        simple[7] = 0x01 | 0x02 | 0x04;
        AssertSample(ControllerTest.ParsePlayStation(PadKind.DualSense, simple, 1), counterIsMute: true);
    }

    [Fact]
    public void XInputMapsButtonsAndRanges()
    {
        var s = ControllerTest.FromXInput(0x1000 | 0x0100 | 0x0010 | 0x0008, 255, 0, short.MaxValue, short.MinValue, 0, 16384, 2.5);
        Assert.Equal(PadButtons.A | PadButtons.LeftShoulder | PadButtons.Menu | PadButtons.Right, s.Buttons);
        Assert.Equal(1, s.Lx, 6);
        Assert.Equal(-1, s.Ly, 6);  // −32768 is clamped to −1
        Assert.Equal(0.5, s.Ry, 3);
        Assert.Equal(1, s.L2, 6);
        Assert.Equal(2.5, s.Ms);
        Assert.Equal(PadButtons.Home, ControllerTest.FromXInput(0x0400, 0, 0, 0, 0, 0, 0, 0).Buttons); // the logo button, in KOS Engine's reading
    }

    [Fact]
    public void GenericAxesAndKinds()
    {
        Assert.Equal(-1, ControllerTest.Normalize(0, 0, 255));
        Assert.Equal(1, ControllerTest.Normalize(255, 0, 255));
        Assert.Equal(-1, ControllerTest.Normalize(255, 0, 255, flip: true));
        Assert.Equal(0, ControllerTest.Normalize(0, -100, 100), 6);
        Assert.Equal(0, ControllerTest.Normalize(5, 10, 10)); // no range
        Assert.Equal(0.5, ControllerTest.NormalizeTrigger(512, 0, 1024), 6);
        Assert.Equal(PadKind.DualShock4, ControllerTest.KindOf(0x054C, 0x09CC));
        Assert.Equal(PadKind.DualSense, ControllerTest.KindOf(0x054C, 0x0CE6));
        Assert.Equal(PadKind.Generic, ControllerTest.KindOf(0x045E, 0x02FF));
        Assert.Equal(PadButtons.Down | PadButtons.Left, ControllerTest.Hat(5));
        Assert.Equal(PadButtons.None, ControllerTest.Hat(8)); // released
    }

    [Fact]
    public void RestShowsDriftAndTheDeadZoneThatHidesIt()
    {
        var quiet = ControllerTest.Rest(new[] { (0.01, 0.0), (0.0, -0.01), (0.005, 0.005) });
        Assert.False(quiet.Drifts);
        Assert.Equal(0.02, quiet.SuggestedDeadZone, 6); // 1 % furthest + one point
        var drifting = ControllerTest.Rest(new[] { (0.06, 0.08), (0.06, 0.07), (0.05, 0.08) }); // pulled up-right, 10 % out
        Assert.True(drifting.Drifts);
        Assert.Equal(0.1, drifting.MaxRadius, 6);
        Assert.Equal(0.11, drifting.SuggestedDeadZone, 6);
        Assert.Equal(0.0567, drifting.MeanX, 3);
        Assert.Equal(0.0767, drifting.MeanY, 3);
        Assert.Equal(0, ControllerTest.Rest(Array.Empty<(double, double)>()).MaxRadius);
    }

    static (double, double)[] Ring(Func<double, double> radius, int points = 3600, double turn = 1) =>
        Enumerable.Range(0, points).Select(i => 2 * Math.PI * turn * i / points).Select(a => (radius(a) * Math.Cos(a), radius(a) * Math.Sin(a))).ToArray();

    [Fact]
    public void CircularityOfARoundAndASquareGate()
    {
        var round = ControllerTest.Circle(Ring(_ => 1));
        Assert.Equal(ControllerTest.Sectors, round.SectorsReached);
        Assert.True(round.Complete);
        Assert.Equal(0, round.AverageErrorPercent, 6);
        // a square gate: the edge is 1 on the axes and √2 on the diagonals, about 16 % off a circle by its furthest point per direction
        var square = ControllerTest.Circle(Ring(a => 1 / Math.Max(Math.Abs(Math.Cos(a)), Math.Abs(Math.Sin(a)))));
        Assert.InRange(square.AverageErrorPercent, 15, 18);
        Assert.Equal(Math.Sqrt(2), square.MaxEdge, 3);
        // a stick that only fell short at the edge (reaches 90 %)
        Assert.Equal(10, ControllerTest.Circle(Ring(_ => 0.9)).AverageErrorPercent, 6);
        // half a turn isn't a circle: the error is shown as incomplete
        var half = ControllerTest.Circle(Ring(_ => 1, turn: 0.5));
        Assert.False(half.Complete);
        Assert.Equal(50, half.CoveragePercent, 1);
        // the way out from the centre isn't the edge
        Assert.Equal(0, ControllerTest.Circle(new[] { (0.2, 0.1), (0.0, 0.4) }).SectorsReached);
    }

    [Fact]
    public void TriggersButtonsAndRate()
    {
        Assert.True(ControllerTest.Trigger(new[] { 0.0, 0.5, 1.0 })!.FullTravel);
        Assert.False(ControllerTest.Trigger(new[] { 0.0, 0.9 })!.FullTravel); // never reached the end
        Assert.False(ControllerTest.Trigger(new[] { 0.1, 1.0 })!.FullTravel); // never came back
        Assert.Null(ControllerTest.Trigger(Array.Empty<double>()));
        var s = new[]
        {
            Pad(0, PadButtons.None), Pad(4, PadButtons.A), Pad(8, PadButtons.A), Pad(12, PadButtons.None),
            Pad(16, PadButtons.A | PadButtons.Extra), Pad(20, PadButtons.None), Pad(28, PadButtons.None),
        };
        Assert.Equal(new[] { (PadButtons.A, 2), (PadButtons.Extra, 1) }, ControllerTest.Buttons(s));
        var rate = ControllerTest.Rate(s)!;
        Assert.Equal(250, rate.RateHz);           // 4 ms median
        Assert.Equal(8, rate.MaxMs);              // one late report
        Assert.Equal(100 * 5 / 6.0, rate.StablePercent, 6);
    }

    static PadSample Pad(double ms, PadButtons b) => new(ms, 0, 0, 0, 0, 0, 0, b);
}
