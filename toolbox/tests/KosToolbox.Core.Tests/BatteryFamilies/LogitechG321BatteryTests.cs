using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class LogitechG321BatteryTests
{
    // No sample in the source's tests: derived from the documented layout 27 2B 00 0B, address ×6, version ×4, percent (61-byte input).
    const string Reply85 = "27 2B 00 0B 00 00 00 00 00 00 01 02 03 04 55";

    static readonly HidDevice Receiver = Device(Col(0x046D, 0x0B39, "mi_03", 0xFF00, 0x0212, 61, 0, 67));

    [Fact]
    public void Codec_ReadsThePercent_AndRefusesOthers()
    {
        Assert.Equal(85, LogitechG321Battery.Percent(Hex(Reply85, 61)));
        Assert.Null(LogitechG321Battery.Percent(Hex("27 2B 00 0C 00 00 00 00 00 00 01 02 03 04 55", 61)));
        Assert.Null(LogitechG321Battery.Percent(Hex("27 2B 00 0B 00 00 00 00 00 00 01 02 03 04 65", 61))); // 101
        Assert.Null(LogitechG321Battery.Percent(Hex(Reply85)[..14]));
        Assert.Equal(Hex("2B 00"), LogitechG321Battery.Request());
    }

    [Fact]
    public void Read_SetsTheRelayQuery_ThenReadsTheInputReport()
    {
        // ScriptedHid queues a set-feature's replies as feature reports; this reply is an input report, so it comes as a pushed one.
        var (battery, sent, _) = Read(Receiver, "Logitech G321 LIGHTSPEED", _ => Array.Empty<byte[]>(), Hex(Reply85, 61));
        Assert.Equal(new PeripheralBattery(85, null), battery);
        Assert.Equal(Hex("24 2B 00", 67), Assert.Single(sent));
    }

    [Fact]
    public void OtherInterface_IsRefused() =>
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x046D, 0x0B39, "mi_02", 0xFF00, 0x0212, 61, 0, 67))));

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "Logitech G321 LIGHTSPEED");
}
