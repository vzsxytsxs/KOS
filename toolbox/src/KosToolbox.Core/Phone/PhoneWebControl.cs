using System.Net;
using System.Runtime.InteropServices;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Phone;

/// <summary>The profile on offer: its link (the first QR code) and when the offer ends.</summary>
public sealed record WebOffer(string Link, int Port, DateTime UntilUtc);

/// <summary>The web page's pairing, given only after the read-back: the code to type on the iPhone and the page's link (the second QR code).</summary>
public sealed record WebPairing(string Code, string Link, DateTime ExpiresUtc);

/// <summary>
/// The toolbox's side of the iPhone web page (administrator; docs/phone-api.md, Web page): turning it on (a new authority and page certificate
/// for this PC's addresses, the firewall rule) and off (the certificate and its key deleted), offering the profile for a few minutes, and the
/// read-back that must match before any pairing code is shown. Only in a build with <see cref="PhoneWeb.Built"/>.
/// </summary>
public static class PhoneWebControl
{
    /// <summary>A new authority and page certificate for this PC's addresses now, the switch saved on and the rule added; every iPhone needs the new profile.</summary>
    public static void TurnOn(DateTime now)
    {
        if (!PhoneWeb.Built) throw new InvalidOperationException("This build has no web page.");
        var engine = PhoneFirewall.EnginePath;
        var subnets = PhoneControl.Subnets();
        if (PhoneControl.Problem(engine, PhoneApi.LocalSubnets().Count, subnets.Count) is { } problem) throw new InvalidOperationException(problem);
        var hosts = subnets.Select(s => s.Address).Distinct().Take(3).ToList();
        PhoneFirewall.Remove(PhoneFirewall.Profile); // an offer running: its name is forgotten below, so its rule goes first
        PhoneWeb.Save(PhoneWeb.MakeCertificates(hosts, Environment.MachineName, now));
        var port = PhoneApi.Change(s => { s.WebEnabled = true; PhoneWeb.EndPairing(s); EndOffer(s); return s.WebPort; });
        PhoneFirewall.Add(port, subnets, engine!, PhoneFirewall.Web);
        GovernorFanCurve.WakeEngine();
        Log.Info($"Phone web page turned on (TCP {port}, {hosts.Count} address(es)).");
    }

    /// <summary>
    /// Off fails closed (as the app's): the rules go and the engine is woken even when the state can't be saved; then the page's certificate and
    /// its key are deleted, so turning it on again makes a new authority.
    /// </summary>
    public static void TurnOff()
    {
        try
        {
            PhoneControl.Off(() => PhoneApi.Change(s => { s.WebEnabled = false; PhoneWeb.EndPairing(s); EndOffer(s); return 0; }),
                () => { try { PhoneFirewall.Remove(PhoneFirewall.Web); } finally { PhoneFirewall.Remove(PhoneFirewall.Profile); } }, GovernorFanCurve.WakeEngine);
        }
        finally { PhoneWeb.Delete(); }
        Log.Info("Phone web page turned off; its certificate and key deleted.");
    }

    /// <summary>The addresses the page's certificate names, and whether this PC's addresses now are still those (else a new certificate is needed).</summary>
    public static (List<IPAddress> Hosts, bool Current) Hosts()
    {
        List<IPAddress> hosts;
        try { hosts = PhoneWeb.SavedHosts(); }
        catch (InvalidOperationException ex) { Log.Warn($"Phone web page: its certificate isn't trustworthy ({ex.Message})."); return ([], false); }
        if (hosts.Count == 0) return ([], false);
        var now = PhoneControl.Subnets().Select(s => s.Address).Distinct().Take(3).ToList();
        return (hosts, now.Count > 0 && now.All(hosts.Contains));
    }

    /// <summary>Opens the profile's port for <see cref="PhoneWeb.ProfileWindow"/> under a new random name (the old link stops working) and adds its rule.</summary>
    public static WebOffer Offer(DateTime now)
    {
        var engine = PhoneFirewall.EnginePath;
        var subnets = PhoneControl.Subnets();
        if (PhoneControl.Problem(engine, PhoneApi.LocalSubnets().Count, subnets.Count) is { } problem) throw new InvalidOperationException(problem);
        var (hosts, _) = Hosts();
        if (hosts.Count == 0) throw new InvalidOperationException(Text.Txt.PhoneIsOff);
        var path = PhoneWeb.NewProfilePath();
        var (port, on) = PhoneApi.Change(s =>
        {
            (s.ProfilePath, s.ProfileUntilUtc) = (path, now + PhoneWeb.ProfileWindow);
            s.ProfileDownloads.Clear();
            return (s.ProfilePort, s.WebEnabled);
        });
        if (!on) throw new InvalidOperationException(Text.Txt.PhoneIsOff);
        PhoneFirewall.Add(port, subnets, engine!, PhoneFirewall.Profile);
        GovernorFanCurve.WakeEngine();
        return new WebOffer(PhoneWeb.ProfileUri(hosts[0], port, path), port, now + PhoneWeb.ProfileWindow);
    }

    /// <summary>
    /// Closes the offer: the rule goes, then the name is forgotten (the engine closes the port at its wake). In that order, so a saved name is
    /// left whenever the rule may be: the Phone page ends a left-over offer when it opens (a toolbox closed or crashed during one).
    /// </summary>
    public static void EndOffer()
    {
        try
        {
            PhoneFirewall.Remove(PhoneFirewall.Profile); // when this fails the name stays, and the next opening of the page tries again
            PhoneApi.Change(s => { EndOffer(s); return 0; });
        }
        finally { GovernorFanCurve.WakeEngine(); }
    }

    static void EndOffer(PhoneApiState s) => (s.ProfilePath, s.ProfileUntilUtc) = (null, default);

    /// <summary>The addresses that downloaded the profile in this offer (written by the engine).</summary>
    public static List<string> Downloads() => PhoneApi.Load().ProfileDownloads.ToList();

    /// <summary>
    /// The read-back: the first 20 hex characters of the authority's SHA-256 as the iPhone shows it, and how many certificates the profile listed
    /// there (it must be 1: a swapped profile could carry the real certificate and a second authority). Only when both match: the offer ends and
    /// a pairing code is made (the old one stops working). Null when they don't: nothing is made.
    /// </summary>
    public static WebPairing? ReadBack(string? typed, int certificates, DateTime now)
    {
        var authority = PhoneWeb.LoadAuthority();
        if (authority is null || !PhoneWeb.ReadBackPasses(typed, certificates, PhoneWeb.Fingerprint(authority))) return null;
        var (hosts, _) = Hosts();
        var (code, port) = PhoneApi.Change(s => (PhoneWeb.StartPairing(s, now), s.WebPort));
        EndOffer();
        return new WebPairing(code, PhoneWeb.PageUri(hosts[0], port), now + PhoneApi.PairCodeLifetime);
    }

    /// <summary>Whether the program listening on <paramref name="port"/> (IPv4) is the installed KOS Engine: a program of the user that took the port first serves nothing the QR code points at.</summary>
    public static bool ListenerIsEngine(int port) =>
        PhoneFirewall.EnginePath is { } engine && ListenerPids(port) is { Count: > 0 } pids
        && pids.All(pid => string.Equals(Execution.KosApps.ImagePath(pid), engine, StringComparison.OrdinalIgnoreCase));

    /// <summary>The processes listening on <paramref name="port"/> over IPv4 (GetExtendedTcpTable, TCP_TABLE_OWNER_PID_LISTENER).</summary>
    internal static List<int> ListenerPids(int port)
    {
        var size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 3, 0);
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(buffer, ref size, false, 2, 3, 0) != 0) return [];
            var count = Marshal.ReadInt32(buffer);
            var pids = new List<int>();
            for (var i = 0; i < count; i++)
            {
                var row = buffer + 4 + i * 24; // MIB_TCPROW_OWNER_PID: state, local address, local port, remote address, remote port, pid
                var local = (ushort)IPAddress.NetworkToHostOrder((short)(Marshal.ReadInt32(row + 8) & 0xFFFF));
                if (local == port) pids.Add(Marshal.ReadInt32(row + 20));
            }
            return pids;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, uint reserved);
}
