using System.Net;
using System.Net.NetworkInformation;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Phone;

/// <summary>A pairing the toolbox shows: the link in the QR code and when its code stops working.</summary>
public sealed record PhonePairing(string Link, DateTime ExpiresUtc);

/// <summary>What the toolbox read back after a change: the engine listening on the port, the KOS Firewall rule saved and in its filters.</summary>
public sealed record PhoneCheck(bool Listening, bool RuleSaved, bool RuleInFilters, bool FirewallOn, bool EngineRunning);

/// <summary>
/// The toolbox's side of the phone API (administrator): turning it on (certificate, state, firewall rule, a first pairing code) and off,
/// new pairing codes and revoking phones. Every change wakes KOS Engine, which starts or stops its server from the saved state.
/// </summary>
public static class PhoneControl
{
    public static PhonePairing TurnOn(DateTime now)
    {
        var subnets = PhoneApi.LocalSubnets();
        if (subnets.Count == 0) throw new InvalidOperationException(Text.Txt.PhoneNoNetwork);
        var fingerprint = PhoneApi.EnsureCertificate();
        var (code, port) = PhoneApi.Change(s => { s.Enabled = true; return (PhoneApi.StartPairing(s, now), s.Port); });
        PhoneFirewall.Add(port, subnets);
        GovernorFanCurve.WakeEngine();
        Log.Info($"Phone API turned on (TCP {port}, {subnets.Count} local network(s)).");
        return Pairing(code, port, fingerprint, subnets, now);
    }

    public static void TurnOff()
    {
        PhoneApi.Change(s => { s.Enabled = false; PhoneApi.EndPairing(s); return 0; });
        PhoneFirewall.Remove();
        GovernorFanCurve.WakeEngine();
        Log.Info("Phone API turned off.");
    }

    /// <summary>A new one-time code (the old QR code stops working); the firewall rule follows this PC's networks of now.</summary>
    public static PhonePairing NewPairing(DateTime now)
    {
        var subnets = PhoneApi.LocalSubnets();
        if (subnets.Count == 0) throw new InvalidOperationException(Text.Txt.PhoneNoNetwork);
        var (code, port, on) = PhoneApi.Change(s => (PhoneApi.StartPairing(s, now), s.Port, s.Enabled));
        if (!on) throw new InvalidOperationException(Text.Txt.PhoneIsOff);
        if (PhoneFirewall.Saved()?.RemoteAddresses != PhoneFirewall.Rule(port, subnets, null).RemoteAddresses) PhoneFirewall.Add(port, subnets);
        return Pairing(code, port, PhoneApi.Fingerprint(), subnets, now);
    }

    public static bool Revoke(string id)
    {
        var removed = PhoneApi.Change(s => PhoneApi.Revoke(s, id));
        GovernorFanCurve.WakeEngine(); // the engine closes that phone's connection
        if (removed) Log.Info("Phone API: a paired phone was revoked.");
        return removed;
    }

    static PhonePairing Pairing(string code, int port, string fingerprint, List<(IPAddress Network, int Prefix, IPAddress Address)> subnets, DateTime now) =>
        new(PhoneApi.PairingUri(subnets.Select(s => s.Address).Distinct().Take(3), port, fingerprint, code), now + PhoneApi.PairCodeLifetime);

    /// <summary>Reads back what turning on or off left (the port is checked for up to <paramref name="wait"/>: the engine applies it at its wake).</summary>
    public static async Task<PhoneCheck> CheckAsync(int port, bool on, TimeSpan wait)
    {
        var until = DateTime.UtcNow + wait;
        bool listening;
        while ((listening = Listening(port)) != on && DateTime.UtcNow < until) await Task.Delay(200);
        var saved = PhoneFirewall.Saved() is not null;
        bool firewallOn = false, inFilters = false;
        try
        {
            firewallOn = Firewall.KosFirewall.Load().Enabled;
            inFilters = firewallOn && PhoneFirewall.InFilters();
        }
        catch (Exception ex) { Log.Warn($"Phone API: KOS Firewall's state can't be read ({ex.Message})."); }
        return new PhoneCheck(listening, saved, inFilters, firewallOn, GovernorFanCurve.EngineRunning);
    }

    public static bool Listening(int port) => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port);
}
