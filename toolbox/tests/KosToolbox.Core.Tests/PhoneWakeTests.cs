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

    static NetProperty S5(string? current, string? @default = "1", bool unlisted = false, string keyword = "S5WakeOnLan") =>
        new(keyword, "Shutdown Wake-On-Lan", "enum", @default, current, OnOff, null, null, null, 10, 0) { Unlisted = unlisted };

    [Fact]
    public void RealteksShutdownWakeOnLanIsReadNextToWakeOnMagicPacket()
    {
        // The user's RTL8168 after KOS's setup: magic packet on, the driver's shutdown switch off, so it can't wake the PC from shut down.
        var off = PhoneWake.Status(Nic, [Wake("1"), S5("0")], kosImage: true);
        Assert.Equal(new WakeStatus(Nic.InstanceId, "Ethernet", true, false, false, true), off);
        Assert.True(off.CanTurnOn);
        Assert.False(PhoneWake.Status(Nic, [Wake("1"), S5("0")], kosImage: false).ShutdownOffByKos);
        Assert.False(PhoneWake.Status(Nic, [Wake("1"), S5("0", @default: "0")], kosImage: true).ShutdownOffByKos); // HP's INF defaults it off

        var on = PhoneWake.Status(Nic, [Wake("1"), S5(null)], kosImage: true);
        Assert.True(on.Shutdown);
        Assert.False(on.CanTurnOn);
        Assert.False(PhoneWake.Status(Nic, [Wake("1"), S5("0", keyword: "WAKEFROMS5")], kosImage: true).Shutdown); // JMicron's, any case
    }

    [Fact]
    public void StrayShutdownValuesTheDriverDoesntListAreNotItsSwitch()
    {
        // This PC: the listed S5WakeOnLan on, and KOS's tweaks' unlisted WakeFromS5=0 beside it.
        var s = PhoneWake.Status(Nic, [Wake("1"), S5("0", keyword: "WakeFromS5", unlisted: true), S5("1")], kosImage: true);
        Assert.True(s.Shutdown);
        Assert.Null(PhoneWake.Status(Nic, [Wake("1"), S5("0", unlisted: true)], kosImage: true).Shutdown); // no switch: nothing said about shut down
        Assert.False(PhoneWake.Status(Nic, [Wake("1")], kosImage: true).CanTurnOn);
    }

    [Fact]
    public void TurnOnWritesOnlyWhatIsOffInOneGo()
    {
        Assert.Equal(["*WakeOnMagicPacket=1", "S5WakeOnLan=1"], PhoneWake.Writes([Wake("0"), S5("0")]).Select(w => $"{w.Keyword}={w.Value}"));
        Assert.Equal(["S5WakeOnLan=1"], PhoneWake.Writes([Wake("1"), S5("0")]).Select(w => $"{w.Keyword}={w.Value}"));
        Assert.Equal(["*WakeOnMagicPacket=1"], PhoneWake.Writes([Wake("0"), S5("0", unlisted: true)]).Select(w => $"{w.Keyword}={w.Value}"));
        Assert.Empty(PhoneWake.Writes([Wake(null), S5("1")]));
        Assert.Empty(PhoneWake.Writes([S5("0")]));                                     // no Wake on Magic Packet: nothing written
        Assert.Empty(PhoneWake.Writes([Wake("0", unlisted: true), S5("0")]));
    }

    [Fact]
    public void AnAdapterWithoutTheSettingCantWakeThePc()
    {
        Assert.Null(PhoneWake.Status(Nic, [], kosImage: true).On);
        Assert.Null(PhoneWake.Status(Nic, [Wake("0", unlisted: true)], kosImage: true).On); // only a stray value, not in the driver's list
    }
}
