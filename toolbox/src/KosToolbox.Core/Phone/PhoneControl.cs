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
        var engine = PhoneFirewall.EnginePath;
        var subnets = Subnets();
        if (Problem(engine, PhoneApi.LocalSubnets().Count, subnets.Count) is { } problem) throw new InvalidOperationException(problem);
        var fingerprint = PhoneApi.EnsureCertificate();
        var (code, port) = PhoneApi.Change(s => { s.Enabled = true; return (PhoneApi.StartPairing(s, now), s.Port); });
        PhoneFirewall.Add(port, subnets, engine!);
        GovernorFanCurve.WakeEngine();
        Log.Info($"Phone API turned on (TCP {port}, {subnets.Count} local network(s)).");
        return Pairing(code, port, fingerprint, subnets, now);
    }

    public static void TurnOff()
    {
        Off(() => PhoneApi.Change(s => { s.Enabled = false; PhoneApi.EndPairing(s); return 0; }), () => PhoneFirewall.Remove(), GovernorFanCurve.WakeEngine);
        Log.Info("Phone API turned off.");
    }

    /// <summary>Turning off fails closed: the firewall rules go and the engine is woken even when the state can't be saved (that error still shows).</summary>
    internal static void Off(Action saveOff, Action removeRules, Action wake)
    {
        try { saveOff(); }
        finally
        {
            try { removeRules(); }
            finally { wake(); }
        }
    }

    /// <summary>Saves a Stream Deck button (checked by <see cref="PhoneDeck.Problem"/>) and wakes the engine, which sends the deck to the phones; why not, or null.</summary>
    public static string? SaveDeck(DeckButton button)
    {
        var problem = PhoneApi.Change(s => PhoneDeck.Save(s, button));
        if (problem is null) GovernorFanCurve.WakeEngine();
        return problem;
    }

    /// <summary>Adds buttons (a .kosprofile's), each checked again by <see cref="PhoneDeck.Save"/>, and wakes the engine; the first problem, or null.</summary>
    public static string? AddDeck(IReadOnlyList<DeckButton> buttons)
    {
        var problem = PhoneApi.Change(s => buttons.Select(b => PhoneDeck.Save(s, b)).ToList().OfType<string>().FirstOrDefault());
        GovernorFanCurve.WakeEngine();
        return problem;
    }

    public static void RemoveDeck(string id)
    {
        if (PhoneApi.Change(s => PhoneDeck.Remove(s, id))) GovernorFanCurve.WakeEngine();
    }

    public static void MoveDeck(string id, int by)
    {
        PhoneApi.Change(s => { PhoneDeck.Move(s, id, by); return 0; });
        GovernorFanCurve.WakeEngine();
    }

    /// <summary>Turns the phone's terminal on or off (its own switch, off by default); off ends every open session at the engine's wake.</summary>
    public static void SetTerminal(bool on)
    {
        PhoneApi.Change(s => { s.TerminalEnabled = on; return 0; });
        GovernorFanCurve.WakeEngine();
        Log.Info($"Phone API: terminal turned {(on ? "on" : "off")}.");
    }

    /// <summary>Power from the phone (shut down, restart, sleep, lock): KOS Engine reads it at once.</summary>
    public static void SetPower(bool on)
    {
        PhoneApi.Change(s => { s.PowerEnabled = on; return 0; });
        GovernorFanCurve.WakeEngine();
        Log.Info($"Phone API: power from the phone turned {(on ? "on" : "off")}.");
    }

    /// <summary>Screenshots from the phone: KOS Engine reads it at once.</summary>
    public static void SetShot(bool on)
    {
        PhoneApi.Change(s => { s.ShotEnabled = on; return 0; });
        GovernorFanCurve.WakeEngine();
        Log.Info($"Phone API: screenshots from the phone turned {(on ? "on" : "off")}.");
    }

    /// <summary>Save clip from the phone: KOS Engine reads it at once.</summary>
    public static void SetClip(bool on)
    {
        PhoneApi.Change(s => { s.ClipEnabled = on; return 0; });
        GovernorFanCurve.WakeEngine();
        Log.Info($"Phone API: saving clips from the phone turned {(on ? "on" : "off")}.");
    }

    /// <summary>The phone's panel beside the quick panel; off closes the phones' background connections at the engine's wake.</summary>
    public static void SetPanel(bool on)
    {
        PhoneApi.Change(s => { s.PanelEnabled = on; return 0; });
        GovernorFanCurve.WakeEngine();
        Log.Info($"Phone API: the phone's panel turned {(on ? "on" : "off")}.");
    }

    /// <summary>Sets the terminal's PIN (only a salted hash is saved; every phone's wrong attempts are cleared); why not, or null.</summary>
    public static string? SetTerminalPin(string pin)
    {
        var problem = PhoneApi.Change(s => PhoneTerminal.SetPin(s, pin));
        if (problem is null)
        {
            Log.Info("Phone API: terminal PIN changed.");
            GovernorFanCurve.WakeEngine(); // terminals opened with the old PIN close
        }
        return problem;
    }

    /// <summary>Allows a paired phone to open the terminal, or not (not ends its open session at the engine's wake).</summary>
    public static void AllowTerminal(string id, bool allow)
    {
        PhoneApi.Change(s => { foreach (var d in s.Devices.Where(d => d.Id == id)) d.Terminal = allow; return 0; });
        GovernorFanCurve.WakeEngine();
    }

    /// <summary>A new one-time code (the old QR code stops working); the firewall rule follows this PC's networks of now.</summary>
    public static PhonePairing NewPairing(DateTime now)
    {
        var engine = PhoneFirewall.EnginePath;
        var subnets = Subnets();
        if (Problem(engine, PhoneApi.LocalSubnets().Count, subnets.Count) is { } problem) throw new InvalidOperationException(problem);
        var (code, port, on) = PhoneApi.Change(s => (PhoneApi.StartPairing(s, now), s.Port, s.Enabled));
        if (!on) throw new InvalidOperationException(Text.Txt.PhoneIsOff);
        if (PhoneFirewall.Saved() is not { } saved || saved.RemoteAddresses != PhoneFirewall.Rule(port, subnets, engine!).RemoteAddresses || saved.Path != engine)
            PhoneFirewall.Add(port, subnets, engine!);
        return Pairing(code, port, PhoneApi.Fingerprint(), subnets, now);
    }

    /// <summary>
    /// Why the API can't be turned on (null: it can): KOS Engine isn't installed where the rule can name it (a rule for any program is never
    /// made), no local network, or only networks Windows calls Public (a café's or hotel's Wi-Fi).
    /// </summary>
    public static string? Problem(string? engine, int localNetworks, int privateNetworks) =>
        engine is null ? Text.Txt.PhoneNoEngine
        : localNetworks == 0 ? Text.Txt.PhoneNoNetwork
        : privateNetworks == 0 ? Text.Txt.PhonePublicNetwork
        : null;

    /// <summary>This PC's local networks, without those Windows calls Public; unreadable categories count as Public (the rule stays closed).</summary>
    internal static List<(IPAddress Network, int Prefix, IPAddress Address)> Subnets()
    {
        var notPublic = NotPublicInterfaces();
        return PhoneApi.LocalSubnets(index => notPublic is null || !notPublic.Contains(index));
    }

    /// <summary>The interface indexes of networks Windows calls Private or Domain (Get-NetConnectionProfile); null when they can't be read.</summary>
    static HashSet<int>? NotPublicInterfaces()
    {
        var powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var r = Execution.ProcessRunner.Run(powershell,
            "-NoProfile -NonInteractive -Command \"Get-NetConnectionProfile | Where-Object { $_.NetworkCategory -ne 'Public' } | ForEach-Object { $_.InterfaceIndex }\"",
            TimeSpan.FromSeconds(30));
        if (r.ExitCode != 0) { Log.Warn($"Phone API: the networks' categories can't be read ({r.ExitCode})."); return null; }
        return ParseIndexes(r.Output);
    }

    internal static HashSet<int> ParseIndexes(string output) =>
        output.Split('\n').Select(l => int.TryParse(l.Trim(), out var i) ? i : -1).Where(i => i > 0).ToHashSet();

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
