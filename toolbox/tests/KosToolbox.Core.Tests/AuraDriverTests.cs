using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Asus;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The Aura driver on the friend's controller as the read-only probe saw it (2026-12-12, TUF GAMING X570-PLUS_BR, BIOS 5031): 0B05:18F3
/// MI 2, page FF72 usage 00A1, 65/65 reports, firmware AULA3-6K75-0222, 1 ARGB header, 5 mainboard LEDs of which 2 are 12 V headers.
/// </summary>
[Collection("PeripheralDriver statics")]
public sealed class AuraDriverTests : IDisposable
{
    static byte[] Hex(string s) => Convert.FromHexString(s.Replace(" ", ""));

    // The probe's own replies (KOS-private\evidence\phase-22\aura-probe-20261212-222704.txt).
    const string FirmwareReply = "EC 02 41 55 4C 41 33 2D 36 4B 37 35 2D 30 32 32 32 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00";
    const string TableReply = "EC 30 00 00 1E 9F 01 01 00 00 78 3C 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 05 06 02 01 F4 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00";

    static HidCollection Col(ushort pid, ushort page = 0xFF72, string product = "AURA LED Controller") =>
        new($@"\\?\hid#vid_0b05&pid_{pid:x4}&mi_02#7&2&0&0000#{{4d1e55b2-f16f-11cf-88cb-001111000030}}", 0x0B05, pid, 0x0100, page, 0x00A1, 65, 65, 0, product, Guid.NewGuid(), false);

    static HidDevice Friend() => new("0B05:18F3#x", new[] { Col(0x18F3) });

    /// <summary>The controller: answers the two reads with the probe's bytes, records every report written.</summary>
    sealed class Controller(HidCollection c, List<byte[]> written) : IHidTransport
    {
        readonly Queue<byte[]> _in = new();
        public HidCollection Collection { get; } = c;
        public void Write(byte reportId, ReadOnlySpan<byte> payload, int timeoutMs = 500)
        {
            var b = HidBuffer.Build(reportId, payload, Collection.OutputLength);
            written.Add(b);
            if (b[1] == 0x82) _in.Enqueue(Hex(FirmwareReply));
            if (b[1] == 0xB0) _in.Enqueue(Hex(TableReply));
        }
        public byte[]? Read(int timeoutMs = 500) => _in.Count > 0 ? _in.Dequeue() : null;
        public void FlushQueue() => _in.Clear();
        public void SetFeature(byte reportId, ReadOnlySpan<byte> payload) => throw new NotSupportedException();
        public byte[] GetFeature(byte reportId) => throw new NotSupportedException();
        public byte[] GetInputReport(byte reportId) => throw new NotSupportedException();
    }

    readonly string _store = Path.Combine(Path.GetTempPath(), $"kos-aura-{Guid.NewGuid():N}.json");
    readonly string _oldStore = AuraDriver.LastSetPath;
    readonly Func<HidCollection, bool, IHidTransport> _oldOpener = PeripheralDriver.Opener;
    readonly List<byte[]> _written = new();
    int _opened;

    public AuraDriverTests()
    {
        AuraDriver.LastSetPath = _store;
        PeripheralDriver.Opener = (c, _) => { _opened++; return new Controller(c, _written); };
    }

    public void Dispose()
    {
        AuraDriver.LastSetPath = _oldStore;
        PeripheralDriver.Opener = _oldOpener;
        File.Delete(_store);
    }

    List<AuraDriver> FriendChannels()
    {
        var channels = AuraDriver.Channels(Friend()).Cast<AuraDriver>().ToList();
        _written.Clear();
        return channels;
    }

    /// <summary>A full 65-byte report from its first bytes, zeros after.</summary>
    static byte[] Report(params (int At, byte Value)[] bytes)
    {
        var r = new byte[65];
        r[0] = 0xEC;
        foreach (var (at, v) in bytes) r[at] = v;
        return r;
    }

    [Fact]
    public void TheFriendsTableGivesTheMotherboardAndOneArgbHeader()
    {
        var ch = FriendChannels();
        Assert.Equal(2, ch.Count);
        Assert.Equal(("ASUS Aura · Motherboard", true, 0, 0, 5), (ch[0].Model, ch[0].IsMainboard, (int)ch[0].EffectChannel, ch[0].FirstLed, ch[0].LedCount));
        Assert.Equal(("ASUS Aura · ARGB header 1", false, 1, 5, 1), (ch[1].Model, ch[1].IsMainboard, (int)ch[1].EffectChannel, ch[1].FirstLed, ch[1].LedCount));
        Assert.Equal("AULA3-6K75-0222", ch[0].Firmware);
        Assert.NotEqual(ch[0].Device.Key, ch[1].Device.Key); // two rows on the page
        Assert.Equal(new[] { PeripheralSetting.Lighting }, ch[0].Writable);
    }

    [Fact]
    public void Ar32FirmwareNumbersTheArgbHeadersFirst()
    {
        var table = AuraLink.Table(Hex(TableReply))!;
        var ch = AuraDriver.Layout(Friend(), Col(0x18F3), "AULA3-AR32-0207", table).Cast<AuraDriver>().ToList();
        Assert.Equal(1, ch[0].EffectChannel); // the mainboard after the one header
        Assert.Equal(0, ch[1].EffectChannel);
        Assert.Equal(5, ch[1].FirstLed);
    }

    [Fact]
    public void StaticOnTheMotherboardSendsEffectColorThePcOffPairAndSave()
    {
        var board = FriendChannels()[0];
        board.SetLighting(LightingEffect.Static, 0x123456);
        var color = Report((1, 0x36), (2, 0x00), (3, 0x1F));
        for (var led = 0; led < 5; led++) { color[5 + 3 * led] = 0x12; color[6 + 3 * led] = 0x34; color[7 + 3 * led] = 0x56; }
        var offColor = (byte[])color.Clone();
        offColor[4] = 1;
        Assert.Equal(new[]
        {
            Report((1, 0x35), (2, 0), (4, 0), (5, 1)), color,
            Report((1, 0x35), (2, 0), (4, 1), (5, 1)), offColor,
            Report((1, 0x3F), (2, 0x55)),
        }, _written);
    }

    [Fact]
    public void BreathingOnTheArgbHeaderColorsOnlyItsSlotAndSaves()
    {
        var header = FriendChannels()[1];
        header.SetLighting(LightingEffect.Breathing, 0xFF0080);
        var color = Report((1, 0x36), (2, 0x00), (3, 0x20), (5 + 15, 0xFF), (6 + 15, 0x00), (7 + 15, 0x80));
        Assert.Equal(new[] { Report((1, 0x35), (2, 1), (5, 2)), color, Report((1, 0x3F), (2, 0x55)) }, _written);
    }

    [Theory]
    [InlineData(LightingEffect.Off, 0)]
    [InlineData(LightingEffect.Spectrum, 4)]
    public void EffectsWithoutAColorSendBlack(LightingEffect effect, byte mode)
    {
        var header = FriendChannels()[1];
        header.SetLighting(effect, 0xFFFFFF);
        Assert.Equal(Report((1, 0x35), (2, 1), (5, mode)), _written[0]);
        Assert.Equal(Report((1, 0x36), (3, 0x20)), _written[1]);
    }

    [Fact]
    public void AnEffectTheToolboxDoesntOfferIsRefusedBeforeAnythingIsSent()
    {
        var board = FriendChannels()[0];
        Assert.Throws<NotSupportedException>(() => board.SetLighting(LightingEffect.Other, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => board.SetLighting(LightingEffect.Static, 0x1000000));
        Assert.Empty(_written);
    }

    [Fact]
    public void ReadShowsTheLastSetByKosNeverAsRead()
    {
        var ch = FriendChannels();
        Assert.Equal(new PeripheralLighting(LightingEffect.Other, null, LastSetByKos: true), ch[0].Read().Lighting);
        ch[0].SetLighting(LightingEffect.Static, 0x00FF00);
        ch[1].SetLighting(LightingEffect.Spectrum, 0x00FF00);
        _written.Clear();
        // A new page (new drivers) reads the same from the file; nothing is sent to read it.
        var again = AuraDriver.Layout(Friend(), Col(0x18F3), "AULA3-6K75-0222", AuraLink.Table(Hex(TableReply))!).Cast<AuraDriver>().ToList();
        Assert.Equal(new PeripheralLighting(LightingEffect.Static, 0x00FF00, LastSetByKos: true), again[0].Read().Lighting);
        Assert.Equal(new PeripheralLighting(LightingEffect.Spectrum, null, LastSetByKos: true), again[1].Read().Lighting);
        Assert.Empty(_written);
    }

    [Fact]
    public void OtherAsusDevicesAndOlderControllersAreRefusedUnopened()
    {
        Assert.Empty(AuraDriver.Channels(new HidDevice("kb", new[] { Col(0x1866, 0xFF31, "ROG keyboard") })));
        Assert.Empty(AuraDriver.Channels(new HidDevice("old", new[] { Col(0x1867) }))); // addressable-only controller
        Assert.Empty(AuraDriver.Channels(new HidDevice("odd", new[] { Col(0x18F3, 0x0001) })));
        Assert.Equal(0, _opened);
        Assert.Null(PeripheralRegistry.Claim(Friend())); // the registry (and so KOS Engine's gamemode) never claims it
    }

    [Fact]
    public void ArmouryCrateIsTheVendorApp() => Assert.True(PeripheralRegistry.IsVendorApp("LightingService.exe"));
    [Fact]
    public void AnUnknownFirmwareOrAnOddTableGivesNoChannelToWrite()
    {
        var table = AuraLink.Table(Hex(TableReply))!;
        Assert.Empty(AuraDriver.Layout(Friend(), Col(0x18F3), "", table));
        Assert.Empty(AuraDriver.Layout(Friend(), Col(0x18F3), "AUTA0-S072-0101", table));
        var odd = (byte[])table.Bytes.Clone();
        odd[0x02] = 200;                                                    // 200 ARGB headers: the mainboard's AR32 channel byte would be 200
        Assert.Empty(AuraDriver.Layout(Friend(), Col(0x18F3), "AULA3-AR32-0207", new AuraTable(odd)));
        odd[0x02] = 8;
        Assert.Equal(9, AuraDriver.Layout(Friend(), Col(0x18F3), "AULA3-AR32-0207", new AuraTable(odd)).Count);
        odd[0x1B] = 0;                                                      // no mainboard LEDs: the headers start at channel 0 and LED 0 (OpenRGB's layout)
        var headers = AuraDriver.Layout(Friend(), Col(0x18F3), "AULA3-6K75-0222", new AuraTable(odd)).Cast<AuraDriver>().ToList();
        Assert.Equal((8, 0, 0, false), (headers.Count, (int)headers[0].EffectChannel, headers[0].FirstLed, headers[0].IsMainboard));
    }

    [Fact]
    public void ASavedColorOutOfRangeIsDroppedButTheEffectStays()
    {
        File.WriteAllText(_store, """{ "AULA3-6K75-0222#0#0": { "Effect": 1, "Color": 16777216 } }""");
        Assert.Equal(new PeripheralLighting(LightingEffect.Static, null, LastSetByKos: true), FriendChannels()[0].Read().Lighting);
    }

    [Theory]
    [InlineData("""{ "AULA3-6K75-0222#0#0": null }""")]
    [InlineData("""{ "AULA3-6K75-0222#0#0": { "Effect": 99, "Color": 1 } }""")]
    [InlineData("""{ "AULA3-6K75-0222#0#0": { "Effect": 4 } }""")]                // Other: never written by KOS
    public void ALastSetFileKosDidntWriteReadsAsNotSet(string json)
    {
        File.WriteAllText(_store, json);
        Assert.Equal(new PeripheralLighting(LightingEffect.Other, null, LastSetByKos: true), FriendChannels()[0].Read().Lighting);
    }
}
