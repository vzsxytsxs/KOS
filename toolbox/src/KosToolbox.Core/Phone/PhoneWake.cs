using KosToolbox.Core.Network;

namespace KosToolbox.Core.Phone;

/// <summary>A network adapter's Wake on Magic Packet (the phone's Wake PC): null = the adapter doesn't offer it; OffByKos = off on a KOS
/// image where the driver's default is on (KOS's first-start network setup turns it off, image\...\RunOnce\60-nic.cmd).</summary>
public sealed record WakeStatus(string InstanceId, string Name, bool? On, bool OffByKos);

/// <summary>Whether the phone's Wake PC can work through each connected physical adapter, and turning it back on (through the Network
/// page's own write: the INF's values only, the value before saved, the adapter restarted).</summary>
public static class PhoneWake
{
    public const string Keyword = "*WakeOnMagicPacket";

    /// <summary>The connected physical adapters.</summary>
    public static List<WakeStatus> Read(bool kosImage) =>
        NetAdapters.List(includeVirtual: false).Where(a => a.InterfaceId is not null)
            .Select(a => Status(a, NetAdapters.Properties(a), kosImage)).ToList();

    internal static WakeStatus Status(NetAdapter a, IReadOnlyList<NetProperty> properties, bool kosImage)
    {
        var p = properties.FirstOrDefault(x => x.Keyword.Equals(Keyword, StringComparison.OrdinalIgnoreCase));
        if (p is null || p.Unlisted) return new WakeStatus(a.InstanceId, a.Name, null, false);
        var on = p.Effective != "0";
        return new WakeStatus(a.InstanceId, a.Name, on, !on && kosImage && p.Default is not "0");
    }

    /// <summary>Turns Wake on Magic Packet on for that adapter (restarting it: the connection drops for a few seconds).</summary>
    public static async Task<bool> TurnOnAsync(string instanceId, CancellationToken ct = default)
    {
        var adapter = NetAdapters.List(includeVirtual: false).FirstOrDefault(a => a.InstanceId == instanceId)
            ?? throw new InvalidOperationException("That network adapter isn't connected any more.");
        var p = NetAdapters.Properties(adapter).FirstOrDefault(x => x.Keyword.Equals(Keyword, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("That network adapter doesn't offer Wake on Magic Packet.");
        if (NetAdapters.Problem(p, "1") is { } problem) throw new InvalidOperationException(problem);
        return await NetAdapters.ApplyAsync(adapter, [new NetPropertyWrite { Keyword = p.Keyword, Value = "1" }], restart: true, ct);
    }
}
