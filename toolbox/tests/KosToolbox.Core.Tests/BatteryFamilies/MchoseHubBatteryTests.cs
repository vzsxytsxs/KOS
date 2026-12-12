using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class MchoseHubBatteryTests
{
    // tests/mchose_driver_test.cpp: the L7 Ultra+ on 5253:1020 (paired 3837:4016, receiver, level 81), padded to 65 bytes with FF.
    const string L7UltraPlus = "12 F9 C8 C7 E9 BF DD FA FA FF F6 AE FF A9";
    const string Paired41E4 = "12 F9 1B BE E9 BF DD FA FA FF F6 AE FF A9"; // the test's 41E4 variant
    // Derived (no source sample): A5 Ultra on report 11, paired 0BDA:4762, level 80, then level 0.
    const string A5Ultra80 = "11 F9 25 F4 9D B8 FF FF FF FF F6 AF FF";
    const string A5UltraOff = "11 F9 25 F4 9D B8 FF FF FF FF F6 FF FF";

    static readonly PeripheralBattery Off = new(null, null, Asleep: true);

    static byte[] Pad(string hex)
    {
        var r = Enumerable.Repeat((byte)0xFF, 65).ToArray();
        Hex(hex).CopyTo(r, 0);
        return r;
    }

    static HidDevice Dongle(ushort vid, ushort pid, string? product = "Sample") => Device(Col(vid, pid, "mi_01", 0xFF01, 0x0001, 0, 0, 65, product));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(81, false), MchoseHubBattery.Decode(Pad(L7UltraPlus), 0x12, 0x5253, 0x1020));
        var model = Pad(L7UltraPlus);
        model[4] ^= 1;
        Assert.Null(MchoseHubBattery.Decode(model, 0x12, 0x5253, 0x1020));
        Assert.Equal(new PeripheralBattery(81, false), MchoseHubBattery.Decode(Pad(L7UltraPlus), 0x12, 0x3837, 0x1001)); // paired 3837
        Assert.Equal(new PeripheralBattery(81, false), MchoseHubBattery.Decode(Pad(Paired41E4), 0x12, 0x3837, 0x100C));
        Assert.Null(MchoseHubBattery.Decode(Pad(Paired41E4), 0x12, 0x5253, 0x1020)); // derived: 41E4 only on a 3837 dongle
        Assert.Equal(Off, MchoseHubBattery.Decode(Pad("12 F9"), 0x12, 0x5253, 0x1020)); // empty payload: mouse asleep
        Assert.Null(MchoseHubBattery.Decode(Pad(L7UltraPlus), 0x11, 0x5253, 0x1020)); // another report's
        Assert.Equal(new PeripheralBattery(80, false), MchoseHubBattery.Decode(Pad(A5Ultra80), 0x11, 0x0BDA, 0x4762));
        Assert.Equal(Off, MchoseHubBattery.Decode(Pad(A5UltraOff), 0x11, 0x0BDA, 0x4762));
        var request = MchoseHubBattery.Request(65);
        Assert.Equal(64, request.Length);
        Assert.Equal(0xF9, request[0]);
        Assert.All(request[1..], b => Assert.Equal(0xFF, b));
    }

    [Fact]
    public void Read_SendsTheInvertedStatus_OnReport12()
    {
        var (battery, sent, _) = Read(Dongle(0x5253, 0x1020), "MCHOSE wireless mouse", Each(r => r[0] == 0x12 ? Pad(L7UltraPlus) : null));
        Assert.Equal(new PeripheralBattery(81, false), battery);
        Assert.Equal(Pad("12 F9"), Assert.Single(sent));
    }

    [Fact]
    public void Read_FallsBackToReport11_WithinTheBudget()
    {
        var (battery, sent, ms) = Read(Dongle(0x5253, 0x1020), "MCHOSE wireless mouse",
            Each(r => r[0] == 0x11 ? Pad("11 F9 C8 C7 E9 BF DD FA FA FF F6 AE FF A9") : null));
        Assert.Equal(new PeripheralBattery(81, false), battery);
        Assert.Equal(5, sent.Count(s => s[0] == 0x12));
        Assert.Equal(Pad("11 F9"), sent[^1]);
        Assert.InRange(ms, 0, BatteryIo.MaxSilentMs);
    }

    [Fact]
    public void Read_ReceiverRefusingReport12_GoesToReport11()
    {
        var (battery, sent, _) = Read(Dongle(0x3837, 0x100C), "MCHOSE A5 V2 Ultra",
            Each(r => r[0] == 0x12 ? throw new System.ComponentModel.Win32Exception(1) : Pad("11 F9 1B BE E9 BF DD FA FA FF F6 AE FF A9")));
        Assert.Equal(new PeripheralBattery(81, false), battery);
        Assert.Equal(Pad("11 F9"), Assert.Single(sent)); // the refused set isn't recorded
    }

    [Fact]
    public void A5Ultra_NeedsItsProductString_AndAsksReport11Only()
    {
        Assert.Null(VendorBatteryDriver.ClaimFamily(Dongle(0x0BDA, 0x4762, "Realtek receiver")));
        var (battery, sent, _) = Read(Dongle(0x0BDA, 0x4762, " MCHOSE A5 Ultra "), "MCHOSE A5 Ultra", Each(r => r[0] == 0x11 ? Pad(A5Ultra80) : null));
        Assert.Equal(new PeripheralBattery(80, false), battery);
        Assert.Equal(Pad("11 F9"), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Dongle(0x5253, 0x1020), "MCHOSE wireless mouse");
        Silent(Dongle(0x0BDA, 0x4762, "A5 Ultra"), "MCHOSE A5 Ultra");
    }
}
