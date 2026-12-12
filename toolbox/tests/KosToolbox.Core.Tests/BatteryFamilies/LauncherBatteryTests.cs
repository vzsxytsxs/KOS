using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class LauncherBatteryTests
{
    // Frames as Wireless Battery's tests/waizowl_ogm_driver_test.cpp and launcher_reader_test.cpp build them (64 bytes, [63] makes the
    // sum A1 when asked), with KOS's report id 0 in front.
    static byte[] Frame(bool seal, params (int At, byte Value)[] bytes)
    {
        var f = new byte[64];
        foreach (var (at, value) in bytes) f[at] = value;
        if (seal) f[63] = LauncherBattery.Checksum(f);
        return new byte[] { 0 }.Concat(f).ToArray();
    }

    static byte[] Darmoshark(byte level, bool validChecksum = true)
    {
        var r = Frame(true, (0, 0x41), (2, 0x8C), (3, 0x01), (6, level));
        if (!validChecksum) r[64] ^= 0xFF;
        return r;
    }

    static byte[] Probe(ushort tag) => Frame(false, (0, 0x01), (3, 0x01), (6, (byte)tag), (7, (byte)(tag >> 8)));
    static byte[] Keychron4k(byte level, bool charging) => Frame(false, (0, 0x41), (3, 0x01), (5, (byte)(charging ? 1 : 0)), (6, level));

    static readonly Peripherals.Hid.HidDevice M3sPro = Device(Col(0x1915, 0x0723, "mi_03", 0xFF0A, 0x0001, 65, 65, 0));
    static readonly Peripherals.Hid.HidDevice M3ProCable = Device(Col(0x1915, 0x072D, "mi_03", 0xFF0A, 0x0001, 65, 65, 0));

    [Fact]
    public void Codec_MatchesTheSourceFrames()
    {
        Assert.Equal(0xDE, LauncherBattery.Request(0x41)[63]);
        Assert.Equal(0x1E, LauncherBattery.Request(0x01)[63]);
        var r73 = Darmoshark(73);
        Assert.Equal(0x8A, r73[64]); // 0xA1 − 41 − 8C − 01 − 49
        Assert.Equal(new PeripheralBattery(73, null), LauncherBattery.Decode(r73, 0x41, false));
        Assert.Null(LauncherBattery.Decode(Darmoshark(73, false), 0x41, false)); // corrupt checksum
        Assert.Null(LauncherBattery.Decode(Darmoshark(101), 0x41, false));
        var cable = Frame(false, (0, 0x01), (2, 0x8C), (3, 0x01), (5, 1), (6, 88)); // the cable's reply carries no checksum
        Assert.Equal(new PeripheralBattery(88, true), LauncherBattery.Decode(cable, 0x01, true));
        Assert.Null(LauncherBattery.Decode(Frame(false, (0, 0x01), (2, 0x8C), (3, 0x01)), 0x01, true)); // level 0 on the cable
    }

    [Fact]
    public void Receiver_SendsTheSourceRequest()
    {
        var (battery, sent, _) = Read(M3sPro, "Darmoshark M3S Pro", Each(_ => Darmoshark(73)));
        Assert.Equal(new PeripheralBattery(73, null), battery);
        Assert.Equal(Hex("00 41 00 81 01", 64).Concat(new byte[] { 0xDE }).ToArray(), Assert.Single(sent));
    }

    [Fact]
    public void Cable_AsksOp01()
    {
        var (battery, sent, _) = Read(M3ProCable, "Darmoshark M3 PRO", Each(_ => Frame(false, (0, 0x01), (2, 0x8C), (3, 0x01), (5, 1), (6, 90))));
        Assert.Equal(new PeripheralBattery(90, true), battery);
        Assert.Equal((byte)0x01, Assert.Single(sent)[1]);
    }

    [Fact]
    public void M3sPro_NeedsInterface3()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.IsNotType<VendorBatteryDriver>(PeripheralRegistry.Claim(Device(Col(0x1915, 0x0723, "mi_02", 0xFF0A, 0x0001, 65, 65, 0))));
    }

    // ReadLauncher over a scripted collection, per tests/launcher_reader_test.cpp: replies by the op asked.
    static (PeripheralBattery? Battery, string Ops) Launcher(Func<byte, byte[]?> reply)
    {
        BatteryIo.Now = () => ScriptedHid.Clock;
        try
        {
            var hid = new ScriptedHid(Col(0x1915, 0x0723, "mi_03", 0xFF0A, 0x0001, 65, 65, 0), Each(r => reply(r[1])));
            return (LauncherBattery.ReadLauncher(hid), Convert.ToHexString(hid.Sent.Select(s => s[1]).ToArray()));
        }
        finally { BatteryIo.Now = () => Environment.TickCount64; }
    }

    [Fact]
    public void ReadLauncher_FollowsTheSourceCases()
    {
        Assert.Equal((new PeripheralBattery(67, null), "41"), Launcher(_ => Darmoshark(67)));
        Assert.Equal(((PeripheralBattery?)null, "4101"), Launcher(op => op == 0x41 ? Darmoshark(50, false) : Probe(0x3434)));
        Assert.Equal(((PeripheralBattery?)null, "4101"), Launcher(op => op == 0x41 ? Darmoshark(101) : Probe(0x3434)));
        Assert.Equal((new PeripheralBattery(77, true), "410141"), Launcher(op => op == 0x41 ? Keychron4k(77, true) : Probe(0x1234)));
        Assert.Equal(((PeripheralBattery?)null, "4101"), Launcher(op => op == 0x41 ? Keychron4k(77, true) : Probe(0x362D)));
        var (silent, ops) = Launcher(_ => null);
        Assert.Null(silent);
        Assert.Equal("4101", ops);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(M3sPro, "Darmoshark M3S Pro");
        Silent(M3ProCable, "Darmoshark M3 PRO");
    }
}
