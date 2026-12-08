using KosToolbox.Core.Network;
using KosToolbox.Core.Phone;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The Phone page's Wake PC line for an adapter: whether it offers Wake on Magic Packet, whether it's on, and whether KOS turned it off.</summary>
public sealed class PhoneWakeTests
{
    static readonly NetAdapter Nic = new("PCI\\VEN_10EC&DEV_8125\\1", "Ethernet", "0001", true, "Up");
    static readonly KeyValuePair<string, string>[] OnOff = [new("0", "Disabled"), new("1", "Enabled")];

    static NetProperty Wake(string? current, string? @default = "1", bool unlisted = false) =>
        new(PhoneWake.Keyword, "Wake on Magic Packet", "enum", @default, current, OnOff, null, null, null, 10, 0) { Unlisted = unlisted };

    [Fact]
    public void OffOnAKosImageWhereTheDriverDefaultsToOnIsKossOwnSetting()
    {
        Assert.Equal(new WakeStatus(Nic.InstanceId, "Ethernet", false, true), PhoneWake.Status(Nic, [Wake("0")], kosImage: true));
        Assert.Equal(new WakeStatus(Nic.InstanceId, "Ethernet", false, false), PhoneWake.Status(Nic, [Wake("0")], kosImage: false)); // another Windows: not said to be KOS
        Assert.False(PhoneWake.Status(Nic, [Wake("0", @default: "0")], kosImage: true).OffByKos);                                     // the driver's own default
        Assert.True(PhoneWake.Status(Nic, [Wake(null)], kosImage: true).On);                                                           // never written: the default (on)
        Assert.True(PhoneWake.Status(Nic, [Wake("1")], kosImage: true).On);
    }

    [Fact]
    public void AnAdapterWithoutTheSettingCantWakeThePc()
    {
        Assert.Null(PhoneWake.Status(Nic, [], kosImage: true).On);
        Assert.Null(PhoneWake.Status(Nic, [Wake("0", unlisted: true)], kosImage: true).On); // only a stray value, not in the driver's list
    }
}
