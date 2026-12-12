using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class BlkBatteryTests
{
    // tests/mchose_v9pro_driver_test.cpp (strict) and mchose_v9turbo_driver_test.cpp (lenient): report 55, 64 bytes.
    static readonly PeripheralBattery Off = new(null, null, Asleep: true);

    static PeripheralBattery? Decode(string hex, bool strict) => BlkBattery.Decode(Hex(hex, 64), strict);

    static readonly HidDevice V9Pro = Device(Col(0x291D, 0x385D, "mi_03", 0xFF90, 0x0001, 65, 65, 0));
    static readonly HidDevice TurboPlus = Device(Col(0x3837, 0x600A, "mi_03", 0xFF82, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(40, false), Decode("55 65 28 02", true));
        Assert.Equal(new PeripheralBattery(55, true), Decode("55 65 37 03", true));
        Assert.Equal(new PeripheralBattery(100, true), Decode("55 65 64 04", true)); // full on power
        Assert.Equal(new PeripheralBattery(100, true), Decode("55 65 5F 04", true)); // derived: full is 100 % whatever the level byte says
        Assert.Equal(Off, Decode("55 65 00 1A", true));
        Assert.Equal(Off, Decode("55 0A", true));
        Assert.Null(Decode("55 65 1E 07", true)); // the source shows it as not a level
        Assert.Null(Decode("55 65 78 02", true)); // 120

        Assert.Equal(new PeripheralBattery(64, false), Decode("55 65 40 02", false));
        Assert.Equal(new PeripheralBattery(88, true), Decode("55 65 58 03", false));
        Assert.Equal(new PeripheralBattery(100, true), Decode("55 65 64 04", false));
        Assert.Equal(Off, Decode("55 65 00 1A", false));
        Assert.Equal(new PeripheralBattery(37, false), Decode("55 65 25 02", false));
        Assert.Equal(new PeripheralBattery(51, true), Decode("55 65 33 03", false));
        Assert.Equal(new PeripheralBattery(70, false), Decode("55 65 46 02", false));
        Assert.Equal(new PeripheralBattery(30, false), Decode("55 65 1E 02", false));
        Assert.Equal(new PeripheralBattery(30, false), Decode("55 65 1E 07", false)); // lenient: any state gives the level
        Assert.Null(Decode("55 0A", false)); // not special on the Turbo
        Assert.Null(Decode("55 65 78 02", false));
    }

    [Fact]
    public void V9Pro_SkipsNonReadings_AndSendsTheRead()
    {
        var (battery, sent, _) = Read(V9Pro, "MCHOSE V9 PRO", _ => new[] { Hex("55 65 1E 07", 65), Hex("55 65 28 02", 65) });
        Assert.Equal(new PeripheralBattery(40, false), battery);
        Assert.Equal(Hex("55 65 01", 65), Assert.Single(sent));
    }

    [Fact]
    public void V9Pro_AsksAgainOnce()
    {
        var asks = 0;
        var (battery, sent, ms) = Read(V9Pro, "MCHOSE V9 PRO", Each(_ => ++asks == 2 ? Hex("55 65 37 03", 65) : null));
        Assert.Equal(new PeripheralBattery(55, true), battery);
        Assert.Equal(2, sent.Count);
        Assert.InRange(ms, 1000, BatteryIo.MaxSilentMs);
    }

    [Fact]
    public void Turbo_ReadsOnItsSecondCollection()
    {
        var (battery, sent, _) = Read(TurboPlus, "MCHOSE V9 Turbo+", Each(_ => Hex("55 65 40 02", 64)));
        Assert.Equal(new PeripheralBattery(64, false), battery);
        Assert.Equal(Hex("55 65 01", 64), Assert.Single(sent));
    }

    [Fact]
    public void OtherCollections_AreRefused()
    {
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x3837, 0x600A, "mi_03", 0xFF21, 0x0001, 2, 2, 0))));
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x291D, 0x385D, "mi_03", 0xFF82, 0x0001, 64, 64, 0)))); // FF82 is the Turbo's only
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(V9Pro, "MCHOSE V9 PRO");
        Silent(TurboPlus, "MCHOSE V9 Turbo+");
    }
}
