using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

/// <summary>A collection that only answers feature gets, from a fixed table; anything sent fails the test.</summary>
sealed class GetOnlyHid(HidCollection collection, Dictionary<byte, byte[]> features) : IHidTransport
{
    public HidCollection Collection { get; } = collection;
    public void SetFeature(byte reportId, ReadOnlySpan<byte> payload) => throw new InvalidOperationException("this family sends nothing");
    public byte[] GetFeature(byte reportId) => features.TryGetValue(reportId, out var r) ? r : HidBuffer.Build(reportId, default, Collection.FeatureLength);
    public void Write(byte reportId, ReadOnlySpan<byte> payload, int timeoutMs = 500) => throw new InvalidOperationException("this family sends nothing");
    public byte[]? Read(int timeoutMs = 500) => null;
    public byte[] GetInputReport(byte reportId) => throw new InvalidOperationException("not used");
    public void FlushQueue() { }

    /// <summary>Claims <paramref name="device"/> through the registry and reads it with these feature reports.</summary>
    public static PeripheralBattery? Read(HidDevice device, string model, Dictionary<byte, byte[]> features)
    {
        PeripheralDriver.Opener = (c, _) => new GetOnlyHid(c, features);
        var driver = Assert.IsType<VendorBatteryDriver>(PeripheralRegistry.Claim(device));
        Assert.Equal(model, driver.Model);
        return driver.ReadBattery();
    }
}

[Collection("PeripheralDriver statics")]
public class ZebronicsBatteryTests
{
    static readonly HidDevice Receiver = Device(Col(0x3554, 0xFC0A, "mi_01", 0xFF02, 0x0002, 0, 0, 8));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        // The captures in the header of Wireless Battery's src/drivers/zebronics.cpp.
        Assert.Equal(new PeripheralBattery(100, null), ZebronicsBattery.Decode(Hex("06 00 02 00 DB 64 14 80")));
        Assert.Equal(new PeripheralBattery(100, null), ZebronicsBattery.Decode(Hex("06 00 02 00 DC 64 14 80")));
        Assert.Null(ZebronicsBattery.Decode(Hex("06 00 03 00 DC 64 14 80")));
        Assert.Null(ZebronicsBattery.Decode(Hex("06 00 02 00 DC 65 14 80")));
        Assert.Null(ZebronicsBattery.Decode(Hex("06 00 02 00 DC 64")));
    }

    [Fact]
    public void Read_OnlyGetsFeature06()
    {
        Assert.Equal(new PeripheralBattery(73, null), GetOnlyHid.Read(Receiver, "Zebronics wireless mouse", new() { [0x06] = Hex("06 00 02 00 DD 49 14 80") }));
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x3554, 0xFC0A, "mi_01", 0xFF02, 0x0001, 0, 0, 8))) is VendorBatteryDriver);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "Zebronics wireless mouse");
}
