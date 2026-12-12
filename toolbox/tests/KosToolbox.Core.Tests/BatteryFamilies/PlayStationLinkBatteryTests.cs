using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class PlayStationLinkBatteryTests
{
    static readonly HidDevice Adapter = Device(Col(0x054C, 0x0ECC, "mi_03", 0xFF01, 0x0020, 0, 0, 64));

    static byte[] Status(byte levels)
    {
        var b = Hex("B0", 64);
        b[55] = levels;
        return b;
    }

    static byte[] Name(string name) => Hex("A0 " + Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(name)), 64);

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        // playstation_link.cpp's capture notes: AE = L 93 %, R 67 %; FF = 100 / 100.
        Assert.Equal(93, PlayStationLinkBattery.NibblePercent(0xE));
        Assert.Equal(67, PlayStationLinkBattery.NibblePercent(0xA));
        Assert.Equal(new PeripheralBattery(67, null), PlayStationLinkBattery.Decode(Status(0xAE)));
        Assert.Equal(new PeripheralBattery(100, null), PlayStationLinkBattery.Decode(Status(0xFF)));
        Assert.Null(PlayStationLinkBattery.Decode(Status(0xAE)[..55])); // too short
        Assert.Null(PlayStationLinkBattery.Decode(Hex("B1", 64)));
        Assert.Equal("PULSE Explore", PlayStationLinkBattery.Name(Name("PULSE Explore")));
        Assert.False(PlayStationLinkBattery.Connected(Hex("82 00", 64)));
    }

    /// <summary>Reads the adapter with these feature reports answering by id (nothing may be set or written).</summary>
    static PeripheralBattery? ReadWith(Dictionary<byte, byte[]> reports)
    {
        PeripheralDriver.Opener = (c, _) => new Features(c, reports);
        return Assert.IsType<VendorBatteryDriver>(PeripheralRegistry.Claim(Adapter)).ReadBattery();
    }

    [Fact]
    public void Read_GetsTheThreeReports_AndSetsNothing()
    {
        Assert.Equal(new PeripheralBattery(67, null),
            ReadWith(new() { [0x82] = Hex("82 01", 64), [0xA0] = Name("PULSE Explore"), [0xB0] = Status(0xAE) }));
        Assert.Null(ReadWith(new() { [0x82] = Hex("82 01", 64), [0xA0] = Name("PULSE Elite"), [0xB0] = Status(0xAE) })); // another device
        Assert.Null(ReadWith(new() { [0x82] = Hex("82 00", 64) })); // nothing connected: A0 and B0 aren't asked
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Adapter, "PlayStation PULSE Explore");

    sealed class Features(HidCollection collection, Dictionary<byte, byte[]> reports) : IHidTransport
    {
        public HidCollection Collection => collection;
        public void SetFeature(byte reportId, ReadOnlySpan<byte> payload) => throw new InvalidOperationException("nothing is set");
        public byte[] GetFeature(byte reportId) => reports.TryGetValue(reportId, out var r) ? r : throw new IOException($"no report {reportId:X2}");
        public void Write(byte reportId, ReadOnlySpan<byte> payload, int timeoutMs = HidHandle.DefaultTimeout) => throw new InvalidOperationException("nothing is written");
        public byte[]? Read(int timeoutMs = HidHandle.DefaultTimeout) => null;
        public byte[] GetInputReport(byte reportId) => throw new InvalidOperationException();
        public void FlushQueue() { }
    }
}
