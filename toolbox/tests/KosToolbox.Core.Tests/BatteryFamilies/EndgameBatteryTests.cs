using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class EndgameBatteryTests
{
    // Replies as Wireless Battery's tests/endgame_driver_test.cpp builds them: A1 status .. [16] level [17] 09 [18] 0F, 64 bytes.
    static byte[] Reply(byte status, byte level = 0x3C)
    {
        var r = Hex($"A1 {status:X2}", 64);
        if (status == 0x01) (r[16], r[17], r[18]) = (level, 0x09, 0x0F);
        return r;
    }

    /// <summary>
    /// The source test's dongle: once a command fails with 08 / 11 it repeats that status to everything except the 0F 0F probe, which
    /// clears it. Records "cmd:target" of each feature set.
    /// </summary>
    sealed class Dongle4K(bool awake, byte stuck = 0)
    {
        public bool Awake = awake;
        public byte Stuck = stuck;
        public string Sent = "";

        public IEnumerable<byte[]> Answer(byte[] r)
        {
            var (cmd, target) = (r[1], r[2]);
            Sent += $"{cmd:X2}:{target:X2} ";
            if (Stuck != 0 && !(cmd == 0x0F && target == 0x0F)) return new[] { Reply(Stuck) };
            if (cmd == 0x0F && target == 0x0F) { Stuck = 0; return new[] { Reply(0x01) }; }
            if (cmd == 0x0F) return new[] { Reply(Awake ? (byte)0x01 : (byte)0x03) };
            if (Awake) return new[] { Reply(0x01, 55) };
            Stuck = 0x08;
            return new[] { Reply(0x08) };
        }
    }

    static readonly Peripherals.Hid.HidDevice Dongle = Device(Col(0x3367, 0x1970, "mi_01", 0xFF01, 0x0002, 0, 0, 64));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(60, null), EndgameBattery.Decode(Reply(0x01)));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), EndgameBattery.Decode(Reply(0x08)));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), EndgameBattery.Decode(Reply(0x11)));
        Assert.Null(EndgameBattery.Decode(Reply(0x01, 101)));
        Assert.Null(EndgameBattery.Decode(new byte[64])); // no A1 at [0]
    }

    [Fact]
    public void Read_AwakeMouse_TakesOneB4_AndRereadsWhileBusy()
    {
        var (battery, sent, ms) = Read(Dongle, "Endgame Gear 4k wireless mouse", _ => new[] { Reply(0x03), Reply(0x01) });
        Assert.Equal(new PeripheralBattery(60, null), battery);
        Assert.Equal(Hex("A1 B4 00", 64), Assert.Single(sent));
        Assert.Equal(150 + 250, ms);
    }

    [Fact]
    public void Read_StuckDongle_IsProbedOnce_ThenAnswers()
    {
        var dongle = new Dongle4K(awake: true, stuck: 0x08); // the mouse slept, then woke: the dongle still repeats 08
        var (battery, _, _) = Read(Dongle, "Endgame Gear 4k wireless mouse", dongle.Answer);
        Assert.Equal(new PeripheralBattery(55, null), battery);
        Assert.Equal("B4:00 0F:0F B4:00 ", dongle.Sent);
    }

    [Fact]
    public void Read_SleepingMouse_IsAsleep()
    {
        var dongle = new Dongle4K(awake: false);
        var (battery, _, ms) = Read(Dongle, "Endgame Gear 4k wireless mouse", dongle.Answer);
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), battery);
        Assert.Equal("B4:00 0F:0F B4:00 ", dongle.Sent);
        Assert.InRange(ms, 0, BatteryIo.MaxSilentMs);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Dongle, "Endgame Gear 4k wireless mouse");
}
