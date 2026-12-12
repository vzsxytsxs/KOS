using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.AttackShark;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Corsair;
using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Logitech;
using KosToolbox.Core.Peripherals.Odm;
using KosToolbox.Core.Peripherals.Razer;
using KosToolbox.Core.Peripherals.Royuan;
using Xunit;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class BatteryFamiliesRegistryTests
{
    /// <summary>Every VID and PID a driver of the time before phase 19 owns: the new families must leave them to it.</summary>
    static IEnumerable<(ushort Vid, ushort Pid)> Existing() =>
        RazerCatalog.Models.Select(m => (RazerCatalog.VendorId, m.ProductId))
            .Concat(LogitechCatalog.Models.Select(m => (LogitechCatalog.VendorId, m.ProductId)))
            .Concat(SabreDriver.Models.Select(m => ((ushort)0x1B1C, m.ProductId)))
            .Concat(BragiDriver.Models.Select(m => ((ushort)0x1B1C, m.ProductId)))
            .Concat(OdmBatteryDriver.Feature64Models.Concat(OdmBatteryDriver.Report8Models).Select(m => (m.VendorId, m.ProductId)))
            .Concat(RoyuanCatalog.Models.Select(m => (m.VendorId, m.ProductId)))
            .Concat(new[] { (AttackSharkDriver.VendorId, AttackSharkDriver.ReceiverPid) })
            .Concat(new ushort[] { 0x05C4, 0x09CC, 0x0BA0, 0x0CE6, 0x0DF2 }.Select(p => ((ushort)0x054C, p)))
            .Concat(VendorBatteryDriver.Models.SelectMany(m => m.ProductIds.Select(p => (m.VendorId, p))));

    [Fact]
    public void TheNewFamilies_TakeNoDeviceAnotherDriverOwns()
    {
        var existing = Existing().ToHashSet();
        var taken = BatteryFamilies.All.SelectMany(m => m.ProductIds.Select(p => (m.VendorId, p))).Where(existing.Contains).ToList();
        Assert.Empty(taken);
    }

    [Fact]
    public void EveryFamilyModel_IsMarkedUntested_AndHasAName()
    {
        Assert.NotEmpty(BatteryFamilies.All);
        Assert.All(BatteryFamilies.All, m =>
        {
            Assert.False(m.Tested); // no KOS hardware test or capture proves them yet: the page shows "Untested model"
            Assert.False(string.IsNullOrWhiteSpace(m.Name));
            Assert.NotEmpty(m.ProductIds);
        });
    }

    [Fact]
    public void AnIdTwoModelsShare_IsToldApartByTheCollectionTheyRead()
    {
        // Receivers several brands share: only the listed ones, and each family test shows its model refusing the other's collection.
        var shared = BatteryFamilies.All.SelectMany(m => m.ProductIds.Select(p => (m.VendorId, p, m.Name)))
            .GroupBy(x => (x.VendorId, x.p)).Where(g => g.Count() > 1).Select(g => $"{g.Key.VendorId:X4}:{g.Key.p:X4}").OrderBy(s => s).ToList();
        Assert.Empty(shared.Except(SharedIds)); // shared but not listed
        Assert.Empty(SharedIds.Except(shared)); // listed but no longer shared
    }

    /// <summary>The VID:PIDs that more than one family model lists, each disambiguated by collection or product string in its family test.</summary>
    static readonly string[] SharedIds =
    {
        "248A:5B2E", "248A:5B2F", // Ninjutso Sora and Delux M800 Pro, by product string
        "0B05:1A68", "0B05:1A72", "0B05:1A85", "0B05:1A94", // ROG: the receiver-channel row (col02 / col03) and the plain one
        "1532:0565", // BlackShark V2 HyperSpeed: FF14, else FF00
    };

    [Fact]
    public void PulsarDongles5402And5403_GetNoReport8Probe_The8kDongleKeepsIt()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        HidDevice Dongle(ushort pid) => BatteryHarness.Device(BatteryHarness.Col(0x3710, pid, "mi_01", 0xFF02, 0x0002, 17, 17, 0));
        Assert.Null(PeripheralRegistry.Claim(Dongle(0x5402)));
        Assert.Null(PeripheralRegistry.Claim(Dongle(0x5403)));
        Assert.IsType<OdmBatteryDriver>(PeripheralRegistry.Claim(Dongle(0x5406)));
    }

    [Fact]
    public void TodaysDevices_KeepTheirDrivers()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        // This PC's peripherals (phase 19 probe) and one per older battery family: the same driver type as before.
        Assert.IsType<RazerDriver>(PeripheralRegistry.Claim(BatteryHarness.Device(
            BatteryHarness.Col(0x1532, 0x007B, "mi_00", 1, 2, 8, 0, 91), BatteryHarness.Col(0x1532, 0x007B, "mi_01&col01", 1, 6, 9, 2, 0))));
        Assert.Null(PeripheralRegistry.Claim(BatteryHarness.Device(BatteryHarness.Col(0x0D8C, 0x0019, "mi_03", 0x000C, 0x0001, 5, 5, 0, "Pantera Pro V2"))));
        Assert.IsType<VendorBatteryDriver>(PeripheralRegistry.Claim(BatteryHarness.Device(BatteryHarness.Col(0x1038, 0x12E0, "mi_04", 0xFFC0, 1, 64, 64, 0))));
        Assert.IsType<OdmBatteryDriver>(PeripheralRegistry.Claim(BatteryHarness.Device(BatteryHarness.Col(0x258A, 0x2011, "mi_02", 0xFF00, 1, 0, 0, 65))));
    }
}
