using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class MoondropBatteryTests
{
    // No test file in the source; frames from the protocol notes in src/drivers/moondrop.cpp (4B 80 27 .. 01 <level>, 4B 80 31 01 <link>).
    const string Battery50 = "4B 80 27 06 00 00 00 00 01 32";
    const string Linked = "4B 80 31 01 01", Unlinked = "4B 80 31 01 00";

    static readonly HidDevice Dongle = Device(Col(0x35D8, 0x0133, "mi_04&col03", 0x000C, 0x0001, 64, 64, 0));

    static Func<byte[], IEnumerable<byte[]>> Script(string link) =>
        Each(r => r[2] == MoondropBattery.Link ? Hex(link, 64) : r[2] == MoondropBattery.Battery ? Hex(Battery50, 64) : null);

    [Fact]
    public void Codec_DecodesTheDocumentedFrames()
    {
        Assert.Equal(50, MoondropBattery.Percent(Hex(Battery50, 64)));
        Assert.Null(MoondropBattery.Percent(Hex("4B 80 27 06 00 00 00 00 00 32", 64))); // link 0
        Assert.Null(MoondropBattery.Percent(Hex("4B 80 27 06 00 00 00 00 01 65", 64))); // 101
        Assert.True(MoondropBattery.Answers(Hex(Linked, 64), MoondropBattery.Link, 1));
        Assert.False(MoondropBattery.Answers(Hex(Battery50, 64), MoondropBattery.Link, 1));
        Assert.False(MoondropBattery.Answers(Hex(Battery50)[..9], MoondropBattery.Battery, 6)); // shorter than its length says
        Assert.False(MoondropBattery.Answers(Hex("4B 01 27 06 00 00 00 00 01 32", 64), MoondropBattery.Battery, 6)); // 01 = write
    }

    [Fact]
    public void Read_AsksTheLink_ThenTheBattery()
    {
        var (battery, sent, _) = Read(Dongle, "MOONDROP GM01 Pro", Script(Linked));
        Assert.Equal(new PeripheralBattery(50, null), battery);
        Assert.Equal(new[] { Hex("4B 80 31 00", 64), Hex("4B 80 27 00", 64) }, sent);
    }

    [Fact]
    public void Read_HeadsetLeftTheDongle_IsAsleep()
    {
        var (battery, sent, _) = Read(Dongle, "MOONDROP GM01 Pro", Script(Unlinked));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), battery);
        Assert.Single(sent);
    }

    [Fact]
    public void TheCableInterface_IsRefused() =>
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x35D8, 0x0133, "mi_03", 0x000C, 0x0001, 3, 0, 0))));

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Dongle, "MOONDROP GM01 Pro");
}
