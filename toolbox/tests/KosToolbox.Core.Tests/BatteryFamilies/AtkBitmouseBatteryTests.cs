using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class AtkBitmouseBatteryTests
{
    // Replies as Wireless Battery's tests/atk_zero_driver_test.cpp builds them: 08 72 status 3A 00 cmd 01 value, padded to 64.
    static byte[] Reply(byte command, byte value, byte status = 0, byte six = 1) => Hex($"08 72 {status:X2} 3A 00 {command:X2} {six:X2} {value:X2}", 64);

    static readonly Peripherals.Hid.HidDevice NkDongle = Device(Col(0x373B, 0x1216, "mi_01", 0xFF05, 0x0001, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice ZeroCable = Device(Col(0x373B, 0x1154, "mi_01", 0xFF05, 0x0001, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice ZeroReceiver = Device(Col(0x373B, 0x124F, "mi_01", 0xFF05, 0x0001, 64, 64, 0));

    // The source test's device: a one-byte report, a reply with the wrong command echo, then the reply (cmd 07 = 46 %).
    static IEnumerable<byte[]> Answer(byte[] request, byte level = 0x2E, byte status = 0, bool nk = false)
    {
        var command = request[6];
        var r = Reply(command, command == 0x07 ? level : nk ? (byte)1 : (byte)2, status);
        var wrong = (byte[])r.Clone();
        wrong[5] = 0xFF;
        return new[] { Hex("08", 64), wrong, r };
    }

    [Fact]
    public void Requests_CarryTheSourceChecksums()
    {
        Assert.Equal(Hex("7D 72 02 00 00 07 01"), AtkBitmouseBattery.Request(0x07, 0x00, true));
        Assert.Equal(Hex("7D 72 02 00 01 07 01"), AtkBitmouseBattery.Request(0x07, 0x01, true));
        Assert.Equal(Hex("7D 72 02 00 00 08 01"), AtkBitmouseBattery.Request(0x08, 0x00, true));
        Assert.Equal(Hex("7D 72 02 00 01 07 01"), AtkBitmouseBattery.Request(0x07, 0x01, false)); // 72+02+01+07+01 = 7D
        Assert.Equal(Hex("85 72 02 00 01 0F 01"), AtkBitmouseBattery.Request(0x0F, 0x01, false));
    }

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal((byte)0x2E, AtkBitmouseBattery.Value(Reply(0x07, 0x2E), 0x07, true));
        Assert.Equal((byte)0x02, AtkBitmouseBattery.Value(Reply(0x08, 0x02), 0x08, true));
        Assert.Equal((byte)0x2E, AtkBitmouseBattery.Value(Reply(0x07, 0x2E), 0x07, false));
        Assert.Null(AtkBitmouseBattery.Value(Reply(0x07, 0x2E, status: 1), 0x07, true)); // Zero: a non-00 status is not a new value
        Assert.Null(AtkBitmouseBattery.Value(Reply(0x07, 0x2E, six: 0), 0x07, true));
        Assert.Null(AtkBitmouseBattery.Value(Reply(0x07, 0x2E, status: 0xFF), 0x07, false)); // NearLink error
        Assert.Null(AtkBitmouseBattery.Value(Reply(0xFF, 0x2E), 0x07, false)); // another command's echo
    }

    [Fact]
    public void ZeroCable_ReadsLevelAndCharging()
    {
        var (battery, sent, _) = Read(ZeroCable, "ATK Zero", r => Answer(r));
        Assert.Equal(new PeripheralBattery(46, true), battery);
        Assert.Equal(new[] { Hex("08 7D 72 02 00 00 07 01", 64), Hex("08 7D 72 02 00 00 08 01", 64) }, sent);
    }

    [Fact]
    public void ZeroReceiver_LevelOnly_ZeroAndHundredAccepted()
    {
        var (battery, sent, _) = Read(ZeroReceiver, "ATK Zero", r => Answer(r));
        Assert.Equal(new PeripheralBattery(46, false), battery);
        Assert.Equal(Hex("08 7D 72 02 00 01 07 01", 64), Assert.Single(sent));
        Assert.Equal(new PeripheralBattery(0, false), Read(ZeroReceiver, "ATK Zero", r => Answer(r, 0)).Battery);
        Assert.Equal(new PeripheralBattery(100, false), Read(ZeroReceiver, "ATK Zero", r => Answer(r, 100)).Battery);
        Assert.Null(Read(ZeroReceiver, "ATK Zero", r => Answer(r, 101)).Battery);
        Assert.Null(Read(ZeroReceiver, "ATK Zero", r => Answer(r, status: 1)).Battery);
    }

    [Fact]
    public void NkDongle_ReadsLevelThenCharging()
    {
        var (battery, sent, _) = Read(NkDongle, "ATK / VXE NK mouse", r => Answer(r, nk: true));
        Assert.Equal(new PeripheralBattery(46, true), battery);
        Assert.Equal(new[] { Hex("08 7D 72 02 00 01 07 01", 64), Hex("08 85 72 02 00 01 0F 01", 64) }, sent);
    }

    [Fact]
    public void ZeroCollection_MustBe64By64()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.IsNotType<VendorBatteryDriver>(PeripheralRegistry.Claim(Device(Col(0x373B, 0x124F, "mi_01", 0xFF05, 0x0001, 63, 64, 0))));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(NkDongle, "ATK / VXE NK mouse");
        Silent(ZeroCable, "ATK Zero");
        Silent(ZeroReceiver, "ATK Zero");
    }
}
