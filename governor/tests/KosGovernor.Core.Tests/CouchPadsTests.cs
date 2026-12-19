using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Couch mode's PlayStation controllers (phase 26c): a DualShock 4's and a DualSense's input reports, by cable and by Bluetooth, read
/// from sample bytes into the couch's buttons, stick and battery; and every controller as one (<see cref="PadSet"/>): the icons follow
/// the controller used last, and a controller that appears twice counts once.
/// </summary>
public sealed class CouchPadsTests
{
    // ---- the reports ----

    public enum Wire { Ds4Cable, Ds4Bluetooth, Ds4BluetoothShort, DualSenseCable, DualSenseBluetooth, DualSenseBluetoothShort }

    static readonly Wire[] Wires = Enum.GetValues<Wire>();
    const ushort Ds4 = 0x09CC, DualSense = 0x0CE6, Edge = 0x0DF2;

    /// <summary>
    /// An input report as Windows hands it: in a buffer as long as that collection's longest report. The sticks, the three button bytes
    /// (D-pad and shapes; shoulders, Share, Options, sticks; PS) and the battery byte, each where that controller and that wire put it.
    /// </summary>
    static (ushort Product, bool Bluetooth, byte[] Report) Report(Wire wire, byte face = 8, byte shoulders = 0, byte system = 0, byte lx = 128, byte ly = 128, byte battery = 0)
    {
        byte[] r;
        switch (wire)
        {
            case Wire.Ds4Cable or Wire.Ds4BluetoothShort or Wire.DualSenseBluetoothShort:
                // id, LX, LY, RX, RY, the three button bytes, L2, R2; by cable the battery at 30. Over Bluetooth only those ten bytes
                // are the report's: the rest of the buffer is whatever it was (here not zeros, so nothing may be read from it).
                r = new byte[wire == Wire.Ds4Cable ? 64 : wire == Wire.Ds4BluetoothShort ? 547 : 78];
                if (wire != Wire.Ds4Cable) Array.Fill(r, (byte)0xEE);
                (r[0], r[1], r[2], r[3], r[4], r[5], r[6], r[7], r[8], r[9]) = (0x01, lx, ly, 128, 128, face, shoulders, system, 0, 0);
                if (wire == Wire.Ds4Cable) r[30] = battery;
                return (wire == Wire.DualSenseBluetoothShort ? DualSense : Ds4, wire != Wire.Ds4Cable, r);
            case Wire.Ds4Bluetooth:
                r = new byte[547]; // id 0x11, two bytes of flags, then the cable's layout; the battery at 32
                (r[0], r[1], r[3], r[4], r[5], r[6], r[7], r[8], r[9]) = (0x11, 0xC0, lx, ly, 128, 128, face, shoulders, system);
                r[32] = battery;
                return (Ds4, true, r);
            case Wire.DualSenseCable:
                r = new byte[64]; // id, LX, LY, RX, RY, L2, R2, a counter, the three button bytes; the battery at 53
                (r[0], r[1], r[2], r[3], r[4], r[8], r[9], r[10]) = (0x01, lx, ly, 128, 128, face, shoulders, system);
                r[53] = battery;
                return (DualSense, false, r);
            default:
                r = new byte[78]; // id 0x31, one byte, then the cable's layout; the battery at 54
                (r[0], r[2], r[3], r[4], r[5], r[9], r[10], r[11]) = (0x31, lx, ly, 128, 128, face, shoulders, system);
                r[54] = battery;
                return (DualSense, true, r);
        }
    }

    static (PadState State, int Percent) Read(Wire wire, byte face = 8, byte shoulders = 0, byte system = 0, byte lx = 128, byte ly = 128, byte battery = 0)
    {
        var (product, bluetooth, report) = Report(wire, face, shoulders, system, lx, ly, battery);
        var read = PlayStationPad.Read(product, bluetooth, report);
        Assert.True(read is not null, $"{wire}: not read");
        return read!.Value;
    }

    /// <summary>Every button the couch uses, in its Xbox place, on both controllers and every wire.</summary>
    [Theory]
    [InlineData(0x28, 0, 0, PadButtons.A)]          // Cross confirms
    [InlineData(0x48, 0, 0, PadButtons.B)]          // Circle goes back
    [InlineData(0x18, 0, 0, PadButtons.X)]          // Square
    [InlineData(0x88, 0, 0, PadButtons.Y)]          // Triangle
    [InlineData(8, 0x01, 0, PadButtons.LB)]         // L1
    [InlineData(8, 0x02, 0, PadButtons.RB)]         // R1
    [InlineData(8, 0x0C, 0, PadButtons.None)]       // L2 and R2 pressed: no button of the couch
    [InlineData(8, 0x10, 0, PadButtons.View)]       // Share / Create
    [InlineData(8, 0x20, 0, PadButtons.Menu)]       // Options
    [InlineData(8, 0x40, 0, PadButtons.LeftStick)]
    [InlineData(8, 0x80, 0, PadButtons.RightStick)]
    [InlineData(8, 0, 0x01, PadButtons.Guide)]      // the PS button is the logo button
    [InlineData(8, 0, 0x02, PadButtons.None)]       // the touchpad's click
    [InlineData(0, 0, 0, PadButtons.Up)]
    [InlineData(2, 0, 0, PadButtons.Right)]
    [InlineData(4, 0, 0, PadButtons.Down)]
    [InlineData(6, 0, 0, PadButtons.Left)]
    [InlineData(1, 0, 0, PadButtons.Up | PadButtons.Right)]
    [InlineData(5, 0, 0, PadButtons.Down | PadButtons.Left)]
    [InlineData(8, 0, 0, PadButtons.None)]          // the D-pad released
    [InlineData(0x64, 0x33, 0x01, PadButtons.Down | PadButtons.A | PadButtons.B | PadButtons.LB | PadButtons.RB | PadButtons.View | PadButtons.Menu | PadButtons.Guide)]
    public void EachButtonInItsPlace_OnEveryControllerAndWire(int face, int shoulders, int system, PadButtons expected)
    {
        foreach (var wire in Wires)
        {
            var read = Read(wire, (byte)face, (byte)shoulders, (byte)system).State.Buttons;
            Assert.True(expected == read, $"{wire}: {read}");
        }
    }

    [Fact]
    public void TheLeftStick_RightAndUpArePositive()
    {
        foreach (var wire in Wires)
        {
            Assert.Equal((short.MaxValue, short.MaxValue), (Read(wire, lx: 255, ly: 0).State.LX, Read(wire, lx: 255, ly: 0).State.LY));   // right, up
            Assert.Equal((-short.MaxValue, -short.MaxValue), (Read(wire, lx: 0, ly: 255).State.LX, Read(wire, lx: 0, ly: 255).State.LY)); // left, down
            var rest = Read(wire).State;
            Assert.True(Math.Abs((int)rest.LX) < 200 && Math.Abs((int)rest.LY) < 200, $"{wire}: at rest {rest.LX}, {rest.LY}");
            // past the navigation's threshold in the right direction only
            Assert.True(Read(wire, ly: 40).State.LY > PadNavigator.StickOn && Read(wire, ly: 215).State.LY < -PadNavigator.StickOn, wire.ToString());
        }
    }

    [Theory]
    [InlineData(Wire.Ds4Cable, 0x1B, 100)]              // on the cable, full (level 11)
    [InlineData(Wire.Ds4Cable, 0x15, 50)]               // on the cable, charging
    [InlineData(Wire.Ds4Cable, 0x04, 50)]               // the wireless adapter: on its battery, 4 of 8
    [InlineData(Wire.Ds4Bluetooth, 0x08, 100)]          // 8 of 8
    [InlineData(Wire.Ds4Bluetooth, 0x02, 25)]
    [InlineData(Wire.Ds4Bluetooth, 0x00, 0)]
    [InlineData(Wire.Ds4BluetoothShort, 0x08, -1)]      // the short report carries no battery
    [InlineData(Wire.DualSenseCable, 0x18, 85)]         // charging, level 8
    [InlineData(Wire.DualSenseCable, 0x2A, 100)]        // full
    [InlineData(Wire.DualSenseBluetooth, 0x03, 35)]
    [InlineData(Wire.DualSenseBluetooth, 0x00, 5)]
    [InlineData(Wire.DualSenseBluetoothShort, 0x08, -1)]
    public void TheBattery_WhereTheReportCarriesIt(Wire wire, int battery, int percent) => Assert.Equal(percent, Read(wire, battery: (byte)battery).Percent);

    /// <summary>The battery isn't read from where another wire's report has it.</summary>
    [Fact]
    public void TheBattery_IsReadAtThatWiresOwnPlace()
    {
        foreach (var (wire, at) in new[] { (Wire.Ds4Cable, 30), (Wire.Ds4Bluetooth, 32), (Wire.DualSenseCable, 53), (Wire.DualSenseBluetooth, 54) })
        {
            var (product, bluetooth, report) = Report(wire);
            Array.Fill(report, (byte)0x08, 20, 40); // level 8 everywhere around
            report[at] = 0x01;
            Assert.Equal(product == Ds4 ? 12 : 15, PlayStationPad.Read(product, bluetooth, report)!.Value.Percent);
        }
    }

    [Fact]
    public void TheEdgeReadsAsADualSense_AndTheOlderDualShock4AsADualShock4()
    {
        var (_, _, cable) = Report(Wire.DualSenseCable, face: 0x28, battery: 0x05);
        Assert.Equal((PadButtons.A, 55), (PlayStationPad.Read(Edge, false, cable)!.Value.State.Buttons, PlayStationPad.Read(Edge, false, cable)!.Value.Percent));
        var (_, _, ds4) = Report(Wire.Ds4Cable, face: 0x48);
        foreach (var product in new ushort[] { 0x05C4, 0x09CC, 0x0BA0 }) Assert.Equal(PadButtons.B, PlayStationPad.Read(product, false, ds4)!.Value.State.Buttons);
        Assert.True(PlayStationPad.Is(0x054C, Edge) && PlayStationPad.Is(0x054C, 0x05C4));
        Assert.False(PlayStationPad.Is(0x045E, Ds4) || PlayStationPad.Is(0x054C, 0x0268)); // another maker's; an older PlayStation controller
    }

    [Fact]
    public void WhatIsNotAnInputReportOfThatController_IsNotRead()
    {
        var (_, _, cable) = Report(Wire.Ds4Cable, face: 0x28);
        Assert.Null(PlayStationPad.Read(0x0268, false, cable));  // not one of these controllers
        Assert.Null(PlayStationPad.Read(Ds4, false, []));
        Assert.Null(PlayStationPad.Read(Ds4, false, [0x01, 1, 2])); // cut short
        cable[0] = 0x05;
        Assert.Null(PlayStationPad.Read(Ds4, false, cable));     // another report
        var (_, _, sense) = Report(Wire.DualSenseBluetooth);
        Assert.Null(PlayStationPad.Read(Ds4, true, sense));      // a DualSense's report isn't a DualShock 4's
    }

    // ---- every controller as one ----

    sealed class Pads : IPadSource
    {
        public readonly PadState?[] Slots = new PadState?[4];
        public readonly int[] Levels = [-1, -1, -1, -1], Percents = [-1, -1, -1, -1];
        public int Scans;
        public bool Read(int slot, out PadState state) { state = Slots[slot] ?? default; return Slots[slot] is not null; }
        public int Battery(int slot) => Levels[slot];
        public int Percent(int slot) => Percents[slot];
        public void Scan() => Scans++;
        public void Hold(int slot, PadButtons buttons) => Slots[slot] = new PadState(buttons, 0, 0);
    }

    readonly Pads _playStation = new(), _xbox = new();

    /// <summary>A set with one PlayStation controller and one Xbox one connected, nothing held, already seen once (at time 0).</summary>
    PadSet Both()
    {
        var set = new PadSet(_playStation, _xbox);
        set.Configure(500, CouchCombo.ViewMenu);
        _playStation.Hold(0, 0);
        _xbox.Hold(0, 0);
        Assert.Empty(Keys(set, 0, rescan: true));
        return set;
    }

    static List<PadKey> Keys(PadSet set, long at, bool rescan = false, bool forward = true)
    {
        var keys = new List<PadKey>();
        set.Poll(at, rescan, forward, keys);
        return keys;
    }

    static bool Tapped(PadSet set, long at) => set.Poll(at, false, true, []) == GuideEvent.Tap;

    [Fact]
    public void TheIconsAndTheBattery_AreThoseOfTheControllerUsedLast()
    {
        var set = Both();
        (_playStation.Percents[0], _xbox.Levels[0]) = (80, 2);
        Assert.True(set.PlayStation); // nothing pressed yet: a PlayStation controller comes first
        Assert.Equal((0, -1, 80), (set.InUse, set.Battery, set.Percent));
        Assert.Equal("controller\tps", CouchLines.Controller(set.PlayStation));

        _xbox.Hold(0, PadButtons.A);
        Assert.Equal([PadKey.A], Keys(set, 1000));
        Assert.False(set.PlayStation);
        Assert.Equal((PadSet.PlayStationSlots, 2, -1), (set.InUse, set.Battery, set.Percent));
        Assert.Equal("controller\txbox", CouchLines.Controller(set.PlayStation));
        _xbox.Hold(0, 0);
        Keys(set, 1100);
        Assert.False(set.PlayStation); // releasing isn't using

        _playStation.Hold(0, PadButtons.Down);
        Assert.Equal([PadKey.Down], Keys(set, 2000));
        Assert.True(set.PlayStation);
        Assert.Equal((-1, 80), (set.Battery, set.Percent));
        _playStation.Hold(0, 0);
        Keys(set, 2100);

        // the logo button counts as using it too
        _xbox.Hold(0, PadButtons.Guide);
        Assert.False(Tapped(set, 3000));
        Assert.True(set.PlayStation); // pressed, not yet released: no tap yet
        _xbox.Hold(0, 0);
        Assert.True(Tapped(set, 3100));
        Assert.False(set.PlayStation);
    }

    [Fact]
    public void AControllerThatGoesAway_LeavesTheOtherInUse_AndComingBackItIsInUseAgain()
    {
        var set = Both();
        _xbox.Hold(0, PadButtons.B);
        Keys(set, 1000);
        Assert.False(set.PlayStation);
        _xbox.Slots[0] = null;
        Keys(set, 1100);
        Assert.True(set.Any && set.PlayStation);
        _playStation.Slots[0] = null;
        Keys(set, 1200);
        Assert.False(set.Any);
        Assert.Equal((-1, false, -1, -1), (set.InUse, set.PlayStation, set.Battery, set.Percent));
        _xbox.Hold(0, 0);
        Keys(set, 1300); // not looked for between the slow looks
        Assert.False(set.Any);
        Keys(set, 1400, rescan: true);
        Assert.True(set.Any && !set.PlayStation);
    }

    [Fact]
    public void TheSlowLook_IsOnlyWhenAskedFor()
    {
        var set = Both();
        Assert.Equal((1, 1), (_playStation.Scans, _xbox.Scans));
        for (var t = 10; t < 500; t += 16) Keys(set, t);
        Assert.Equal((1, 1), (_playStation.Scans, _xbox.Scans));
        Keys(set, 2000, rescan: true);
        Assert.Equal((2, 2), (_playStation.Scans, _xbox.Scans));
    }

    /// <summary>A program that shows a PlayStation controller as an Xbox one too: the same press arrives from both, the copy a moment later.</summary>
    [Fact]
    public void TheSamePressFromTwoControllers_CountsOnce_AndTheRealOneStaysInUse()
    {
        var set = Both();
        _playStation.Hold(0, PadButtons.A);
        Assert.Equal([PadKey.A], Keys(set, 1000));
        _xbox.Hold(0, PadButtons.A); // the copy, a poll later
        Assert.Empty(Keys(set, 1016));
        Assert.True(set.PlayStation);
        (_playStation.Slots[0], _xbox.Slots[0]) = (default(PadState), default(PadState));
        Keys(set, 1100);

        // both in the same poll: once, and it is the PlayStation controller's
        _xbox.Hold(0, PadButtons.B);
        Keys(set, 2000);
        Assert.False(set.PlayStation);
        (_playStation.Slots[0], _xbox.Slots[0]) = (default(PadState), default(PadState));
        Keys(set, 2500);
        _playStation.Hold(0, PadButtons.Y | PadButtons.LB);
        _xbox.Hold(0, PadButtons.Y | PadButtons.LB);
        Assert.Equal([PadKey.Y, PadKey.LB], Keys(set, 3000));
        Assert.True(set.PlayStation);
    }

    [Fact]
    public void AHeldDirectionOnBoth_RepeatsAsOne()
    {
        var set = Both();
        var got = new List<long>();
        for (long t = 1000; t <= 1800; t++)
        {
            if (t >= 1000) _playStation.Hold(0, PadButtons.Down);
            if (t >= 1012) _xbox.Hold(0, PadButtons.Down); // the copy lags 12 ms
            var keys = Keys(set, t);
            Assert.True(keys.Count <= 1);
            if (keys is [PadKey.Down]) got.Add(t);
        }
        Assert.Equal([1000L, 1400, 1510, 1620, 1730], got); // as one controller alone
        Assert.True(set.PlayStation);
    }

    [Theory]
    [InlineData(PadSet.SameMs, 0)]     // within the time: the same press
    [InlineData(PadSet.SameMs + 1, 1)] // past it: another press
    public void TheSamePress_IsToldByTime(int later, int counted)
    {
        var set = Both();
        _playStation.Hold(0, PadButtons.X);
        Assert.Equal([PadKey.X], Keys(set, 1000));
        _xbox.Hold(0, PadButtons.X);
        Assert.Equal(counted, Keys(set, 1000 + later).Count);
        Assert.Equal(counted == 0, set.PlayStation);
    }

    [Fact]
    public void AnotherButton_OrTheSameControllerAgain_AlwaysCounts()
    {
        var set = Both();
        _playStation.Hold(0, PadButtons.A);
        Assert.Equal([PadKey.A], Keys(set, 1000));
        _xbox.Hold(0, PadButtons.B); // another key: someone else's press
        Assert.Equal([PadKey.B], Keys(set, 1010));
        _playStation.Hold(0, 0);
        Keys(set, 1020);
        _playStation.Hold(0, PadButtons.A); // the same controller, quickly again
        Assert.Equal([PadKey.A], Keys(set, 1040));
    }

    [Fact]
    public void TheLogoButtonsTapFromBoth_IsOneTap()
    {
        var set = Both();
        _playStation.Hold(0, PadButtons.Guide);
        Assert.False(Tapped(set, 1000));
        _xbox.Hold(0, PadButtons.Guide);
        Assert.False(Tapped(set, 1016));
        _playStation.Hold(0, 0);
        Assert.True(Tapped(set, 1100));  // the PS button released: the tap
        _xbox.Hold(0, 0);
        Assert.False(Tapped(set, 1116)); // its copy: not a second tap (which would close what the first opened)
        Assert.True(set.PlayStation);

        _xbox.Hold(0, PadButtons.Guide);
        Tapped(set, 2000);
        _xbox.Hold(0, 0);
        Assert.True(Tapped(set, 2100));  // the Xbox controller's own tap, later, counts
    }

    /// <summary>The logo button held for its time (500 ms here) is a hold: heard behind any window, given once and never followed by a
    /// tap. A controller seen twice gives it once, and the real one is the controller in use.</summary>
    [Fact]
    public void TheLogoButtonHeld_IsAHold_Once_AlsoFromAControllerSeenTwice()
    {
        var set = Both();
        GuideEvent At(long ms) => set.Poll(ms, false, false, []);
        _playStation.Hold(0, PadButtons.Guide);
        Assert.Equal(GuideEvent.None, At(1000));
        _xbox.Hold(0, PadButtons.Guide); // its copy, a poll later
        Assert.Equal(GuideEvent.None, At(1016));
        Assert.Equal(GuideEvent.None, At(1499));
        Assert.Equal(GuideEvent.Hold, At(1500)); // the PS button's time is up
        Assert.Equal(GuideEvent.None, At(1516)); // the copy's: the same hold (a second one would close the overlay the first opened)
        Assert.Equal(GuideEvent.None, At(1600)); // still held: nothing more
        _playStation.Hold(0, 0);
        _xbox.Hold(0, 0);
        Assert.Equal(GuideEvent.None, At(1700)); // released after a hold: no tap
        Assert.True(set.PlayStation);

        _xbox.Hold(0, PadButtons.Guide);
        Assert.Equal(GuideEvent.None, At(3000));
        Assert.Equal(GuideEvent.Hold, At(3500)); // the Xbox controller's own hold, later, counts
        Assert.False(set.PlayStation);
        // a tap and a hold are told apart: one controller's hold just after another's tap is not that tap seen again
        _xbox.Hold(0, 0);
        At(3600);
        _xbox.Hold(0, PadButtons.Guide);
        At(3650);
        _playStation.Hold(0, PadButtons.Guide);
        At(4000);
        _playStation.Hold(0, 0);
        Assert.Equal(GuideEvent.Tap, At(4100));
        Assert.Equal(GuideEvent.Hold, At(4150));
    }

    [Fact]
    public void BehindAnotherWindow_NoKeyIsHandedOver_ButTheLogoButtonIsHeard()
    {
        var set = Both();
        _playStation.Hold(0, PadButtons.A | PadButtons.Guide);
        Assert.Empty(Keys(set, 1000, forward: false));
        _playStation.Hold(0, PadButtons.A);
        var keys = new List<PadKey>();
        Assert.Equal(GuideEvent.Tap, set.Poll(1100, false, false, keys));
        Assert.Empty(keys);
        Assert.Empty(Keys(set, 1200)); // A was held when the app came to the front: not a press
        _playStation.Hold(0, 0);
        Keys(set, 1300);
        _playStation.Hold(0, PadButtons.A);
        Assert.Equal([PadKey.A], Keys(set, 1400));
        set.Release(); // the app was started again under a held button
        Assert.Empty(Keys(set, 1500));
    }

    /// <summary>The app that was told of a held direction is gone: the one that comes next isn't sent its repeats.</summary>
    [Fact]
    public void WhenTheAppIsGone_WhatIsHeldIsNotRepeatedToTheNext()
    {
        var set = Both();
        _xbox.Hold(0, PadButtons.Right);
        Assert.Equal([PadKey.Right], Keys(set, 1000));
        set.Release();
        Assert.Empty(Keys(set, 1000 + PadNavigator.FirstRepeatMs)); // still held from before: no press, and no repeat
        _xbox.Hold(0, 0);
        Assert.Empty(Keys(set, 1500));
        _xbox.Hold(0, PadButtons.Right);
        Assert.Equal([PadKey.Right], Keys(set, 1510));
    }

    [Fact]
    public void BeforeItIsConfigured_NoLogoButtonIsListenedTo()
    {
        var set = new PadSet(_playStation, _xbox);
        _playStation.Hold(0, 0);
        Tapped(set, 0);
        Assert.False(set.Any); // and no slot is read before the first slow look
        set.Poll(1, true, true, []);
        _playStation.Hold(0, PadButtons.Guide);
        Tapped(set, 100);
        _playStation.Hold(0, 0);
        Assert.False(Tapped(set, 200));
    }

    // ---- the lines ----

    [Fact]
    public void TheControllersLines()
    {
        Assert.Equal(("controller\tps", "controller\txbox"), (CouchLines.Controller(true), CouchLines.Controller(false)));
        Assert.Equal(new[] { "battery\t-1\t0", "battery\t-1\t80", "battery\t-1\t100", "battery\t-1\t100", "battery\t-1\t0" },
            new[] { 0, 80, 100, 250, -4 }.Select(CouchLines.BatteryPercent));
    }
}
