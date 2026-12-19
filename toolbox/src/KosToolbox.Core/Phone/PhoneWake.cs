using KosToolbox.Core.Network;

namespace KosToolbox.Core.Phone;

/// <summary>A network adapter's Wake on Magic Packet (the phone's Wake PC): null = the adapter doesn't offer it; OffByKos = off on a KOS
/// image where the driver's default is on (KOS's first-start network setup turns it off, image\...\RunOnce\60-nic.cmd). Shutdown is the
/// driver's own wake-from-shut-down switch (Realtek's Shutdown Wake-On-Lan) the same way; null = the driver has none.</summary>
public sealed record WakeStatus(string InstanceId, string Name, bool? On, bool OffByKos, bool? Shutdown = null, bool ShutdownOffByKos = false)
{
    public bool CanTurnOn => On == false || Shutdown == false;
}

/// <summary>Whether the phone's Wake PC can work through each connected physical adapter, and turning it back on (through the Network
/// page's own write: the INF's values only, the value before saved, the adapter restarted).</summary>
public static class PhoneWake
{
    public const string Keyword = "*WakeOnMagicPacket";

    /// <summary>Vendor switches for waking from shut down (S5), each a 0/1 enum in the driver's INF: Realtek (seen on an RTL8168,
    /// "Shutdown Wake-On-Lan"), JMicron (netjme.inf, "Wakeup from Shutdown"). Windows' own Intel INF has none.</summary>
    public static readonly string[] ShutdownKeywords = ["S5WakeOnLan", "WakeFromS5"];

    /// <summary>The connected physical adapters.</summary>
    public static List<WakeStatus> Read(bool kosImage) =>
        NetAdapters.List(includeVirtual: false).Where(a => a.InterfaceId is not null)
            .Select(a => Status(a, NetAdapters.Properties(a), kosImage)).ToList();

    internal static WakeStatus Status(NetAdapter a, IReadOnlyList<NetProperty> properties, bool kosImage)
    {
        var (on, offByKos) = Switch(Find(properties, Keyword), kosImage);
        if (on is null) return new WakeStatus(a.InstanceId, a.Name, null, false);
        var (shutdown, shutdownOffByKos) = Switch(ShutdownKeywords.Select(k => Find(properties, k)).FirstOrDefault(p => p is not null), kosImage);
        return new WakeStatus(a.InstanceId, a.Name, on, offByKos, shutdown, shutdownOffByKos);
    }

    /// <summary>A stray registry value the driver doesn't list (KOS's tweaks write some to every adapter) is not the driver's switch.</summary>
    static NetProperty? Find(IReadOnlyList<NetProperty> properties, string keyword) =>
        properties.FirstOrDefault(x => !x.Unlisted && x.Keyword.Equals(keyword, StringComparison.OrdinalIgnoreCase));

    static (bool? On, bool OffByKos) Switch(NetProperty? p, bool kosImage)
    {
        if (p is null) return (null, false);
        var on = p.Effective != "0";
        return (on, !on && kosImage && p.Default is not "0");
    }

    /// <summary>Turns Wake on Magic Packet and the driver's shutdown wake on for that adapter, whichever is off, in one write
    /// (restarting it: the connection drops for a few seconds).</summary>
    public static async Task<bool> TurnOnAsync(string instanceId, CancellationToken ct = default)
    {
        var adapter = NetAdapters.List(includeVirtual: false).FirstOrDefault(a => a.InstanceId == instanceId)
            ?? throw new InvalidOperationException("That network adapter isn't connected any more.");
        var properties = NetAdapters.Properties(adapter);
        var writes = Writes(properties);
        if (writes.Count == 0) throw new InvalidOperationException("That network adapter doesn't offer Wake on Magic Packet, or it's already on.");
        foreach (var w in writes)
            if (NetAdapters.Problem(properties.First(p => p.Keyword == w.Keyword), w.Value) is { } problem) throw new InvalidOperationException(problem);
        return await NetAdapters.ApplyAsync(adapter, writes, restart: true, ct);
    }

    /// <summary>"1" for Wake on Magic Packet and the shutdown switch (the first the driver lists), each only where it's off; nothing
    /// without Wake on Magic Packet (the page shows no Turn on there either).</summary>
    internal static List<NetPropertyWrite> Writes(IReadOnlyList<NetProperty> properties) => Find(properties, Keyword) is null ? [] :
        new[] { Find(properties, Keyword), ShutdownKeywords.Select(k => Find(properties, k)).FirstOrDefault(p => p is not null) }
            .Where(p => p is not null && p.Effective == "0")
            .Select(p => new NetPropertyWrite { Keyword = p!.Keyword, Value = "1" }).ToList();
}
