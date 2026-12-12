using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class KeychronBatteryTests
{
    // Frames from Wireless Battery's tests/keychron_driver_test.cpp, written out with KOS offsets (report id at [0]).
    // 1K receiver status, feature 51: 51 06 ok 00 vid LE pid LE .. .. .. percent charging.
    static readonly byte[] M3At87 = Hex("51 06 01 00 34 34 33 D0 00 00 00 57 00"), Unknown100Charging = Hex("51 06 01 00 34 34 FF D0 00 00 00 64 01");
    static readonly byte[] WiredM3At64 = Hex("51 06 01 00 34 34 33 D0 00 00 00 40 01");

    // Launcher "8k" input reports, 64 bytes: slots at [3], [8], [13] (vid LE, pid LE, status); base info power at [20].
    static byte[] F(string hex) => Hex(hex, 64);
    const string Upto20 = " 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00"; // [2..19]
    static byte[] Power(string id, string power) => F($"{id} 06{Upto20} {power}");

    static readonly byte[] Slot1Connected = F("B5 03 00 00 00 00 00 00 34 34 49 D0 01");
    static readonly byte[] Slot0Connected = F("B5 03 00 34 34 49 D0 01"), Slot0Off = F("B5 03 00 34 34 49 D0 00");
    static readonly byte[] M6OnLinkKm = F("B5 03 00 34 34 64 D0 01");
    static readonly byte[] Bm25Slot = F("B6 03 00 34 34 62 D0 01"), M6sSlot = F("B6 03 00 34 34 64 D0 01");

    static readonly byte[] AskSlots = F("B5 03"), AskBase = F("B3 06");

    static Func<byte[], IEnumerable<byte[]>> Answer(byte[]? slots, byte[]? power) =>
        Each(r => r.SequenceEqual(AskSlots) ? slots : r.SequenceEqual(AskBase) ? power : null);

    static Peripherals.Hid.HidDevice Legacy(ushort pid) => Device(Col(0x3434, pid, "mi_01", 0x008C, 0x0001, 0, 0, 1001));
    static Peripherals.Hid.HidDevice Ffc1(ushort pid) => Device(Col(0x3434, pid, "mi_02", 0xFFC1, 0x0001, 64, 64, 0));

    [Fact]
    public void Legacy_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(87, false), KeychronBattery.DecodeLegacy(M3At87));
        Assert.Equal(new PeripheralBattery(100, true), KeychronBattery.DecodeLegacy(Unknown100Charging));
        Assert.Equal(new PeripheralBattery(64, true), KeychronBattery.DecodeLegacy(WiredM3At64));
        Assert.Null(KeychronBattery.DecodeLegacy(Hex("51 06 00 00 34 34 33 D0 00 00 00 40 01"))); // not ok
        Assert.Null(KeychronBattery.DecodeLegacy(Hex("51 06 01 00 34 12 33 D0 00 00 00 40 00"))); // vendor 1234
        Assert.Null(KeychronBattery.DecodeLegacy(Hex("51 06 01 00 34 34 33 D0 00 00 00 65 00"))); // 101 %
        Assert.False(KeychronBattery.IsLegacyStatus(Array.Empty<byte>()));
    }

    [Fact]
    public void Legacy_Read_SendsTheStatusCommand()
    {
        var (battery, sent, ms) = Read(Legacy(0xD030), "Keychron mouse", r => r[0] == 0x51 && r[1] == 0x06 ? new[] { M3At87 } : Array.Empty<byte[]>());
        Assert.Equal(new PeripheralBattery(87, false), battery);
        Assert.Equal(Hex("51 06", 1001), Assert.Single(sent));
        Assert.Equal(40, ms);
        Assert.Equal(new PeripheralBattery(64, true), Read(Legacy(0xD033), "Keychron M3", _ => new[] { WiredM3At64 }).Battery);
    }

    [Fact]
    public void Launcher_DecodesTheSourceSamples()
    {
        Assert.True(KeychronBattery.MouseInSlot(Slot1Connected, strict: false));
        Assert.False(KeychronBattery.MouseInSlot(Slot0Off, strict: false));
        Assert.Equal(new PeripheralBattery(100, true), KeychronBattery.DecodePower(0xE4, strict: false));
        Assert.Equal(new PeripheralBattery(55, false), KeychronBattery.DecodePower(0x37, strict: false));
        foreach (var bad in new byte[] { 0x00, 0x80, 101, 0xFF }) Assert.Null(KeychronBattery.DecodePower(bad, strict: false));
        Assert.Equal(new PeripheralBattery(7, false), KeychronBattery.DecodePower(7, strict: true));
        Assert.Equal(new PeripheralBattery(13, true), KeychronBattery.DecodePower(0x8D, strict: true));
        Assert.Equal(new PeripheralBattery(85, true), KeychronBattery.DecodePower(0xD5, strict: true));
        Assert.Null(KeychronBattery.DecodePower(0, strict: true));
        Assert.True(KeychronBattery.MouseInSlot(Bm25Slot, strict: true));
        Assert.True(KeychronBattery.MouseInSlot(M6sSlot, strict: true));
        Assert.False(KeychronBattery.MouseInSlot(F("B6 03 00 34 34 99 D0 01"), strict: true)); // slot pid is not a BM25 / M6 one
        Assert.False(KeychronBattery.MouseInSlot(F("B6 03 00 34 34 62 D0 00"), strict: true)); // offline
        Assert.False(KeychronBattery.MouseInSlot(F("B5 03 00 34 34 60 12 01"), strict: false)); // a Q6 Ultra 8K keyboard
    }

    [Fact]
    public void Launcher_Receiver_AsksSlotsThenBaseInfo()
    {
        var (battery, sent, _) = Read(Ffc1(0xD028), "Keychron mouse", Answer(Slot1Connected, Power("B3", "E4")));
        Assert.Equal(new PeripheralBattery(100, true), battery);
        Assert.Equal(new[] { AskSlots, AskBase }, sent);
        Assert.Equal(new PeripheralBattery(66, false), Read(Ffc1(0xD029), "Keychron mouse", Answer(M6OnLinkKm, Power("B3", "42"))).Battery);
        Assert.Equal(new PeripheralBattery(72, true), Read(Ffc1(0xD05A), "Keychron mouse", Answer(Slot0Connected, Power("B3", "C8"))).Battery);
        (battery, sent, _) = Read(Ffc1(0xD05A), "Keychron mouse", Answer(Slot0Off, Power("B3", "32")));
        Assert.Null(battery); // no mouse: B3 06 is not sent
        Assert.Equal(AskSlots, Assert.Single(sent));
    }

    [Fact]
    public void Launcher_Cable_AsksBaseInfoOnly()
    {
        var (battery, sent, _) = Read(Ffc1(0xD09D), "Keychron G6 HE 8K", Answer(null, Power("B3", "C0")));
        Assert.Equal(new PeripheralBattery(64, true), battery);
        Assert.Equal(AskBase, Assert.Single(sent));
        Assert.Null(Read(Ffc1(0xD09D), "Keychron G6 HE 8K", Answer(null, Power("B3", "00"))).Battery);
    }

    [Fact]
    public void Bm25_NeedsItsReplyIds()
    {
        var (battery, sent, _) = Read(Ffc1(0xD026), "Keychron BM25 / M6", Answer(Bm25Slot, Power("B4", "07")));
        Assert.Equal(new PeripheralBattery(7, false), battery);
        Assert.Equal(new[] { AskSlots, AskBase }, sent);
        Assert.Equal(new PeripheralBattery(85, true), Read(Ffc1(0xD026), "Keychron BM25 / M6", Answer(M6sSlot, Power("B4", "D5"))).Battery);
        Assert.Equal(new PeripheralBattery(13, true), Read(Ffc1(0xD062), "Keychron BM25", Answer(null, Power("B4", "8D"))).Battery);
        Assert.Null(Read(Ffc1(0xD062), "Keychron BM25", Answer(null, Power("B6", "8D"))).Battery);
        Assert.Null(Read(Ffc1(0xD026), "Keychron BM25 / M6", Answer(Slot0Connected, Power("B4", "07"))).Battery); // slot reply id B5, not B6
    }

    [Fact]
    public void Nape_Cable_ReadsA731()
    {
        // DERIVED from the reply layout keychron.cpp describes (A7 31 percent charging), with the unnumbered report's id 0 in front; 33 bytes.
        var nape = Device(Col(0x3434, 0x0440, "mi_01", 0xFF60, 0x0061, 33, 33, 0));
        var (battery, sent, _) = Read(nape, "Keychron Nape Pro", Each(r => r[1] == 0xA7 ? Hex("00 A7 31 4D 01", 33) : null));
        Assert.Equal(new PeripheralBattery(77, true), battery);
        Assert.Equal(Hex("00 A7 31", 33), Assert.Single(sent));
        Assert.Null(KeychronBattery.DecodeNape(Hex("00 A7 31 65 00", 33)));
    }

    [Fact]
    public void OtherCollections_AreNotClaimed()
    {
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x3434, 0xD028, "mi_02", 0xFF0B, 0x0104, 64, 64, 0))) is VendorBatteryDriver);
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x3434, 0xD026, "mi_02", 0xFFC1, 0x0001, 32, 32, 0))) is VendorBatteryDriver);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Legacy(0xD030), "Keychron mouse");
        Silent(Ffc1(0xD028), "Keychron mouse");
        Silent(Ffc1(0xD048), "Keychron M5");
        Silent(Ffc1(0xD026), "Keychron BM25 / M6");
        Silent(Device(Col(0x3434, 0x0440, "mi_01", 0xFF60, 0x0061, 33, 33, 0)), "Keychron Nape Pro");
    }
}
