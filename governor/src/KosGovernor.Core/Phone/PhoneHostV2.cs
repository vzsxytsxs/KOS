using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace KosGovernor.Core;

/// <summary>The engine side of the phone API's version 2 (docs/phone-api.md): games, power, media keys, the adapter's MAC.</summary>
internal sealed partial class EnginePhoneHost
{
    /// <summary>A game's id for the phone: an added game's id holds its program's path, so the phone gets a hash of it instead.</summary>
    internal static string PhoneId(string id) =>
        id.StartsWith("added:", StringComparison.Ordinal) ? "added:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..12].ToLowerInvariant() : id;

    /// <summary>The library for the phone: newest played first, at most <see cref="PhoneServer.MaxGames"/>, with each game's own profile.</summary>
    internal static PhoneGame[] Games(IReadOnlyList<LibraryGame> library, GovernorConfig config) =>
        library.OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).Take(PhoneServer.MaxGames)
            .Select(g => new PhoneGame
            {
                Id = PhoneId(g.Id), Name = g.Name, Launcher = g.Launcher,
                LastPlayed = g.LastPlayed is { } t ? new DateTimeOffset(DateTime.SpecifyKind(t, DateTimeKind.Utc)).ToUnixTimeSeconds() : 0,
                Profile = g.Programs.Select(p => config.AutoGamemode.SettingsFor(p)?.Profile).FirstOrDefault(p => p is not null) ?? "",
            }).ToArray();

    public PhoneGame[] Games() => Games(engine.Library?.Games ?? [], engine.Config);

    LibraryGame? Find(string phoneId) => (engine.Library?.Games ?? []).FirstOrDefault(g => PhoneId(g.Id) == phoneId);

    public string? Play(string id)
    {
        if (Find(id) is not { } game) return "game-unknown";
        if (GameLaunch.For(game, out var why) is not { } command) { Log.Warn($"Phone API: {game.Name} can't be started: {why}"); return "game-failed"; }
        try { UserLaunch.Launch(command); }
        catch (InvalidOperationException ex) { Log.Warn($"Phone API: {game.Name} wasn't started: {ex.Message}"); return "game-failed"; }
        Log.Info($"Phone API: {game.Name} started through {game.Launcher}.");
        return null;
    }

    public string? Power(string action, string deviceName) => Power(action, deviceName, "Phone API");

    /// <summary>The same for another part of the engine (couch mode), which the log names (<paramref name="who"/>).</summary>
    internal string? Power(string action, string deviceName, string who)
    {
        bool ok;
        switch (action)
        {
            case "lock":
                ok = LockWorkStation();
                break;
            case "sleep":
                Native.EnablePrivileges("SeShutdownPrivilege");
                ok = SetSuspendState(false, false, false);
                break;
            case "shutdown" or "restart":
                Native.EnablePrivileges("SeShutdownPrivilege");
                // Windows' own shutdown: programs with unsaved work can still hold it (nothing is forced)
                var code = InitiateShutdown(null, null, 0, action == "restart" ? ShutdownRestart : ShutdownPowerOff, ReasonPlannedOther);
                ok = code == 0;
                if (!ok) Log.Warn($"{who}: {action} failed: {Native.Win32Message((int)code)}");
                break;
            default:
                return "power-failed";
        }
        if (!ok) { Log.Warn($"{who}: {action} from \"{deviceName}\" failed: {Native.Win32Message(Marshal.GetLastWin32Error())}"); return "power-failed"; }
        Log.Info($"{who}: {action} done for \"{deviceName}\".");
        return null;
    }

    const uint ShutdownPowerOff = 0x8, ShutdownRestart = 0x4, ReasonPlannedOther = 0x80000000; // SHTDN_REASON_FLAG_PLANNED | MAJOR_OTHER | MINOR_OTHER

    public string? Media(string key)
    {
        byte vk = key switch { "playpause" => 0xB3, "next" => 0xB0, "previous" => 0xB1, _ => 0 };
        if (vk == 0) return "bad-request";
        keybd_event(vk, 0, 1, UIntPtr.Zero);     // KEYEVENTF_EXTENDEDKEY
        keybd_event(vk, 0, 1 | 2, UIntPtr.Zero); // and up
        return null;
    }

    public string Mac(IPAddress local) => Mac(local, NetworkInterface.GetAllNetworkInterfaces());

    internal static string Mac(IPAddress local, IEnumerable<NetworkInterface> adapters)
    {
        if (local.IsIPv4MappedToIPv6) local = local.MapToIPv4();
        var adapter = adapters.FirstOrDefault(n => n.GetIPProperties().UnicastAddresses.Any(a => a.Address.Equals(local)));
        return adapter?.GetPhysicalAddress().GetAddressBytes() is { Length: 6 } b ? string.Join(':', b.Select(x => x.ToString("X2"))) : "";
    }

    [DllImport("user32.dll", SetLastError = true)] static extern bool LockWorkStation();
    [DllImport("powrprof.dll", SetLastError = true)] static extern bool SetSuspendState(bool hibernate, bool force, bool wakeupEventsDisabled);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint InitiateShutdown(string? machine, string? message, uint gracePeriod, uint flags, uint reason);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
}
