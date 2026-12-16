using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class TelinkBatteryTests
{
    // tests/machenike_driver_test.cpp and docs/machenike.md: feature report 51, 21 bytes.
    const string Receiver64 = "51 06 01 00 8A 24 4E FF 05 01 09 40 00 00 00 00 00 00 00 00 00";
    const string Cable74 = "51 06 01 00 8A 24 4E FF 05 01 00 4A 01 00 00 00 00 00 00 00 00";
    const string NotLinked = "51 06 01 00 8A 24 4E FF 05 01 01 40 01 00 00 00 00 00 00 00 00"; // receiver, mouse on its cable

    static byte[] With(string frame, int at, byte value)
    {
        var r = Hex(frame);
        r[at] = value;
        return r;
    }

    static HidDevice L7(ushort pid, string hw, string? product = "L7 Mix") => Device(Col(0x248A, pid, hw, 0x008C, 0x0001, 33, 33, 1001, product));

    static PeripheralBattery? Machenike(byte[] r, bool cable) => TelinkBattery.MachenikeAnswers(r, cable) ? TelinkBattery.Decode(r) : null;

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(64, false), Machenike(Hex(Receiver64), false));
        Assert.Equal(new PeripheralBattery(74, true), Machenike(Hex(Cable74), true));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), Machenike(Hex(NotLinked), false));
        Assert.Equal(new PeripheralBattery(0, false), Machenike(With(Receiver64, 11, 0), false)); // 0 % is valid
        Assert.Equal(new PeripheralBattery(100, false), Machenike(With(Receiver64, 11, 100), false));
    }

    [Fact]
    public void Codec_RefusesTheSourceRejects()
    {
        Assert.False(TelinkBattery.MachenikeAnswers(With(Receiver64, 0, 0x52), false));
        Assert.False(TelinkBattery.MachenikeAnswers(With(Receiver64, 1, 0x04), false));
        Assert.False(TelinkBattery.MachenikeAnswers(With(Receiver64, 6, 0x4D), false));
        Assert.False(TelinkBattery.MachenikeAnswers(With(Receiver64, 10, 0x0F), false)); // mode 7
        Assert.False(TelinkBattery.MachenikeAnswers(With(Receiver64, 11, 101), false));
        Assert.False(TelinkBattery.MachenikeAnswers(With(Receiver64, 12, 0xFF), false));
        Assert.False(TelinkBattery.MachenikeAnswers(Hex(Receiver64)[..12], false));
        Assert.False(TelinkBattery.MachenikeAnswers(Hex(Receiver64), true)); // a receiver's mode on the cable
        // The shared reader's check (Keychron 1K, Darmoshark): the reply must carry the caller's vendor id.
        Assert.True(TelinkBattery.Answers(Hex(Receiver64), 0x248A));
        Assert.False(TelinkBattery.Answers(Hex(Receiver64), 0x3434));
    }

    [Theory]
    [InlineData(0xFF4C, "mi_01", Receiver64, 64, false)]
    [InlineData(0xFF4E, "mi_02", Cable74, 74, true)]
    public void Read_SetsTheStatusRequestAt21Bytes(int pid, string hw, string reply, int percent, bool charging)
    {
        var (battery, sent, _) = Read(L7((ushort)pid, hw), "Machenike L7", Each(r => r[0] == 0x51 && r[1] == 0x06 ? Hex(reply) : null));
        Assert.Equal(new PeripheralBattery(percent, charging), battery);
        Assert.Equal(Hex("51 06", 21), Assert.Single(sent));
    }

    [Fact]
    public void OtherProductOrInterface_IsRefused()
    {
        Assert.Null(VendorBatteryDriver.ClaimFamily(L7(0xFF4C, "mi_01", "L7 Pro")));
        Assert.Null(VendorBatteryDriver.ClaimFamily(L7(0xFF4C, "mi_02")));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(L7(0xFF4C, "mi_01"), "Machenike L7");
}
