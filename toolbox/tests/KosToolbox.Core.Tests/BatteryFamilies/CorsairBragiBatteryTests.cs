using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Corsair;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class CorsairBragiBatteryTests
{
    static string Le(uint v) => $"{(byte)v:X2} {(byte)(v >> 8):X2} {(byte)(v >> 16):X2} {(byte)(v >> 24):X2}";

    // Replies as Wireless Battery's tests/corsair_bragi_driver_test.cpp gives them: numbered 01 [source] 02 [status] [value LE32];
    // plain [source] 02 [status] [value], which KOS reads behind report id 0.
    static byte[] Numbered(byte source, uint value, byte status = 0) => Hex($"01 {source:X2} 02 {status:X2} {Le(value)}", 64);
    static byte[] Plain(byte source, uint value, byte status = 0) => Hex($"00 {source:X2} 02 {status:X2} {Le(value)}", 64);

    static readonly Peripherals.Hid.HidDevice Slipstream = Device(Col(0x1B1C, 0x1BDC, "mi_04", 0xFF42, 0x0001, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice NewSlipstream = Device(Col(0x1B1C, 0x2B00, "mi_04", 0xFF42, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new BragiReply(0, 420), CorsairBragiBattery.Decode(Hex("01 01 02 00 A4 01 00 00", 64), 0x09, false));
        Assert.Equal(new BragiReply(0, 420), CorsairBragiBattery.Decode(Hex("00 01 02 00 A4 01 00 00", 64), 0x09, true));
        Assert.Equal(42, VendorBatteryCodec.BragiPercent(420));
        Assert.Equal(52, VendorBatteryCodec.BragiPercent(520));
        Assert.Equal(62, VendorBatteryCodec.BragiPercent(620));
        Assert.Null(CorsairBragiBattery.Decode(Hex("01 02 02 00 A4 01 00 00", 64), 0x09, false)); // another source's late reply
        Assert.Equal(Hex("02 09 02 0F 00 00 00 00 00"), CorsairBragiBattery.Request(0x09, 0x0F, false));
        Assert.Equal(Hex("09 02 0F 00 00 00 00 00"), CorsairBragiBattery.Request(0x09, 0x0F, true));
    }

    [Fact]
    public void Read_AsksTheChildrenTheMaskNames_GetOnly()
    {
        // Mask (1 << 1) | (1 << 5): child 1 is silent, child 5 (target 0D) answers 820, charge state 2 = not charging.
        var (battery, sent, _) = Read(Slipstream, "Corsair wireless device", Each(r => (r[1], r[3]) switch
        {
            (0x08, 0x36) => Numbered(0, (1 << 1) | (1 << 5)),
            (0x0D, 0x0F) => Numbered(5, 820),
            (0x0D, 0x10) => Numbered(5, 2),
            _ => null,
        }));
        Assert.Equal(new PeripheralBattery(82, false), battery);
        Assert.All(sent, s => Assert.Equal(new byte[] { 0x02, 0x02 }, new[] { s[0], s[2] })); // numbered report 02, opcode GET
        Assert.Equal(new byte[] { 0x08, 0x09, 0x0D, 0x0D }, sent.Select(s => s[1]));
        Assert.Equal(new byte[] { 0x36, 0x0F, 0x0F, 0x10 }, sent.Select(s => s[3]));
    }

    [Fact]
    public void Read_FallsBackToThePlainFraming()
    {
        var (battery, sent, _) = Read(NewSlipstream, "Corsair wireless device", Each(r => r[0] != 0 ? null : (r[1], r[3]) switch
        {
            (0x08, 0x36) => Plain(0, 1 << 2),
            (0x0A, 0x0F) => Plain(2, 520),
            (0x0A, 0x10) => Plain(2, 1),
            _ => null,
        }));
        Assert.Equal(new PeripheralBattery(52, true), battery);
        Assert.Equal(Hex("02 08 02 36", 64), sent[0]); // prefixed first
        Assert.Equal(Hex("00 08 02 36", 64), sent[1]); // then plain
        Assert.Equal(Hex("00 0A 02 0F", 64), sent[2]);
    }

    [Fact]
    public void Read_WithoutAMask_AsksChildren1To3_ThenTheReceiver()
    {
        var (battery, sent, _) = Read(Slipstream, "Corsair wireless device", Each(r => (r[1], r[3]) switch
        {
            (0x08, 0x36) => Numbered(0, 0, status: 5),
            (0x08, 0x0F) => Numbered(0, 650),
            (0x08, 0x10) => Numbered(0, 3),
            _ => null,
        }));
        Assert.Equal(new PeripheralBattery(65, true), battery);
        Assert.Equal(new byte[] { 0x08, 0x09, 0x0A, 0x0B, 0x08, 0x08 }, sent.Select(s => s[1]));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Slipstream, "Corsair wireless device");
        Silent(NewSlipstream, "Corsair wireless device");
    }
}
