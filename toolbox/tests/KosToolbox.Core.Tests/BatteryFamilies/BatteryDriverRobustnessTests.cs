using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

/// <summary>A battery read that goes wrong gives no reading for that device and never throws into the engine's scan.</summary>
[Collection("PeripheralDriver statics")]
public class BatteryDriverRobustnessTests
{
    static readonly HidDevice Sample = Device(Col(0x1234, 0x5678, "mi_01", 0xFF00, 0x0001, 9, 9, 0));

    /// <summary>A model that asks with output report 01 and decodes byte 20 of the reply, as a family whose decoder trusts the length.</summary>
    static VendorBatteryModel Model(int payload) => new(0x1234, new ushort[] { 0x5678 }, "Sample mouse", PeripheralKind.Mouse,
        c => c.UsagePage == 0xFF00, t => BatteryIo.Ask(t, 0x01, new byte[payload], 500) is { } r ? new PeripheralBattery(r[20], null) : null);

    static PeripheralBattery? ReadWith(VendorBatteryModel model, Func<byte[], IEnumerable<byte[]>> script)
    {
        PeripheralDriver.Delay = ms => ScriptedHid.Clock += ms;
        BatteryIo.Now = () => ScriptedHid.Clock;
        PeripheralDriver.Opener = (c, _) => new ScriptedHid(c, script);
        try { return VendorBatteryDriver.Claim(Sample, new[] { model })!.ReadBattery(); }
        finally { BatteryIo.Now = () => Environment.TickCount64; }
    }

    [Fact]
    public void AShortReply_GivesNoReading()
    {
        Assert.Null(ReadWith(Model(2), _ => new[] { Hex("01 02 03", 9) })); // 9 bytes, the decoder reads [20]
        Assert.Equal(new PeripheralBattery(55, null), ReadWith(Model(2), _ => new[] { Hex("01", 21).Select((b, i) => i == 20 ? (byte)55 : b).ToArray() }));
    }

    [Fact]
    public void ARequestTooLongForTheCollection_GivesNoReading() => Assert.Null(ReadWith(Model(20), _ => Array.Empty<byte[]>()));

    [Fact]
    public void AReadWriteOpenRefused_IsRetriedFeatureOnly()
    {
        var device = Device(Col(0x3057, 0x1002, "mi_01", 0xFF05, 0x0001, 0, 0, 64));
        var modes = new List<bool>();
        PeripheralDriver.Delay = ms => ScriptedHid.Clock += ms;
        BatteryIo.Now = () => ScriptedHid.Clock;
        PeripheralDriver.Opener = (c, readWrite) =>
        {
            modes.Add(readWrite);
            if (readWrite) throw new System.ComponentModel.Win32Exception(5); // access denied, as on a collection Windows holds
            return new ScriptedHid(c, Each(r => Hex($"0E A5 {r[2]:X2} 01 01 {(r[2] == 0x0B ? 14 : 0):X2}", 64)));
        };
        try { Assert.Equal(new PeripheralBattery(70, false), PeripheralRegistry.Claim(device)!.ReadBattery()); } // VAXEE: feature reports only
        finally { BatteryIo.Now = () => Environment.TickCount64; }
        Assert.Equal(new[] { true, false }, modes);
    }
}
