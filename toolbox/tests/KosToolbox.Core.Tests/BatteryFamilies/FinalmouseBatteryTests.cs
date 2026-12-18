using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class FinalmouseBatteryTests
{
    // Starlight X frames from Wireless Battery's tests/finalmouse_driver_test.cpp (64-byte input report 02: 02 <2+n> <cmd> <n> payload).
    static readonly byte[] Soc76 = Hex("02 05 26 03 4C 44 0F", 64), NotCharging = Hex("02 03 25 01 00", 64), Charging = Hex("02 03 25 01 01", 64);
    static readonly byte[] Soc40NoMv = Hex("02 05 26 03 28 00 00", 64), Volt4276 = Hex("02 04 05 02 B4 10", 64);
    static readonly byte[] LinkDown = Hex("02 03 24 01 00", 64), Volt0 = Hex("02 04 05 02 00 00", 64);
    static readonly byte[] Roster = Hex("01 02 B9 00", 64), WakeAll = Hex("01 02 E0 00", 64);

    static readonly Peripherals.Hid.HidDevice Dongle = Device(Col(0x361D, 0x0300, "mi_01", 0xFF00, 0x0001, 64, 64, 0));

    static (PeripheralBattery? Battery, List<byte[]> Sent, long Ms) Burst(ushort pid, params byte[][] frames) =>
        Read(pid == 0x0300 ? Dongle : Device(Col(0x361D, pid, "mi_01", 0xFF00, 0x0001, 64, 64, 0)), "Finalmouse Starlight X", FinalmouseBattery.Models,
            r => r.SequenceEqual(WakeAll) ? frames : Array.Empty<byte[]>());

    [Fact]
    public void Frame_ReadsTheSourceSamples_AndRejectsItsBadOnes()
    {
        var soc = FinalmouseBattery.Frame(Soc76)!.Value;
        Assert.Equal((byte)38, soc.Command);
        Assert.Equal(new byte[] { 0x4C, 0x44, 0x0F }, soc.Payload); // 76 %, 3908 mV
        Assert.Null(FinalmouseBattery.Frame(Hex("05 05 26 03 40 2C 0F", 64))); // the UltralightX's report id
        Assert.Equal(2, FinalmouseBattery.Frame(Hex("02 04 26 03 40 2C", 64))!.Value.Payload.Length); // r[1] cuts the payload short
        Assert.Empty(FinalmouseBattery.Frame(Hex("02 02 26 00", 64))!.Value.Payload);
        Assert.Null(FinalmouseBattery.Frame(Hex("02 01 26")));
        Assert.Equal(new byte[] { 0x02, 0xB9, 0x00 }, FinalmouseBattery.Get(FinalmouseBattery.Roster));
    }

    [Fact]
    public void Read_SendsTheTwoGets_AndTakesTheStateOfCharge()
    {
        var (battery, sent, _) = Burst(0x0300, Soc76, NotCharging);
        Assert.Equal(new PeripheralBattery(76, false), battery);
        Assert.Equal(new[] { Roster, WakeAll }, sent);
        Assert.Equal(new PeripheralBattery(40, true), Burst(0x0301, Charging, Soc40NoMv).Battery);
    }

    [Fact]
    public void Read_WaitsBrieflyForCharging_OnceTheLevelIsIn()
    {
        var (battery, _, ms) = Burst(0x0300, Soc76);
        Assert.Equal(new PeripheralBattery(76, null), battery);
        Assert.InRange(ms, FinalmouseBattery.ChargingWaitMs, FinalmouseBattery.ChargingWaitMs + 10);
    }

    [Fact]
    public void Read_IgnoresTheVoltageEstimate_AndRejectedFrames()
    {
        Assert.Null(Burst(0x0301, Volt4276, Charging).Battery); // the source maps 4276 mV to 88 % through xpanel's curve: an estimate, left out
        Assert.Null(Burst(0x0300, Hex("02 05 26 03 65 00 00", 64)).Battery); // 101 %
    }

    [Fact]
    public void Read_LinkDown_IsAsleep() =>
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), Burst(0x0300, LinkDown, Volt0).Battery);

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Dongle, "Finalmouse Starlight X", FinalmouseBattery.Models);

    [Fact]
    public void TheDonglesAreNotClaimed_Gets96WouldWakeTheMouse()
    {
        Assert.DoesNotContain(BatteryFamilies.All, m => m.VendorId == 0x361D);
        Assert.IsNotType<VendorBatteryDriver>(PeripheralRegistry.Claim(Dongle));
    }
}
