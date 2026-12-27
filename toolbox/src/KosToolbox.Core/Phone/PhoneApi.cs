using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Tools;

namespace KosToolbox.Core.Phone;

/// <summary>A paired phone. Only the hash of its token is kept; the token itself lives on the phone.</summary>
public sealed class PhoneDevice
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public DateTime PairedUtc { get; set; }
    public DateTime LastSeenUtc { get; set; }
    /// <summary>The token stops working after this; each connection moves it <see cref="PhoneApi.TokenLifetime"/> ahead.</summary>
    public DateTime ExpiresUtc { get; set; }
    /// <summary>Allowed to open the terminal (set in the toolbox; a new phone never is).</summary>
    public bool Terminal { get; set; }
    /// <summary>Wrong terminal PINs in a row, and until when the phone is locked out of the terminal (<see cref="PhoneTerminal"/>).</summary>
    public int PinFailures { get; set; }
    public DateTime PinLockedUntilUtc { get; set; }
    /// <summary>Paired through the web page (an iPhone): its token works only there, never on the app's port, and never opens the terminal.</summary>
    public bool Web { get; set; }
}

/// <summary>KOS Engine's phone API, in %ProgramData%\TheKOS\Phone\phone.json (only administrators write that folder; the file itself is SYSTEM and Administrators only, as is the certificate): the toolbox and the engine both write it.</summary>
public sealed class PhoneApiState
{
    public bool Enabled { get; set; }
    public int Port { get; set; } = PhoneApi.DefaultPort;
    /// <summary>SHA-256 of the pairing code the toolbox's QR code shows; null = no pairing open.</summary>
    public string? PairCodeHash { get; set; }
    public DateTime PairCodeExpiresUtc { get; set; }
    public int PairCodeFailures { get; set; }
    public List<PhoneDevice> Devices { get; set; } = new();
    /// <summary>The Stream Deck's buttons, in order (<see cref="PhoneDeck"/>).</summary>
    public List<DeckButton> Deck { get; set; } = new();
    /// <summary>The terminal's own switch (off by default; the API being on isn't enough).</summary>
    public bool TerminalEnabled { get; set; }
    /// <summary>The terminal PIN as PBKDF2-SHA256 with its salt (<see cref="PhoneTerminal.SetPin"/>); null = none set, the terminal can't open.</summary>
    public string? TerminalPin { get; set; }
    /// <summary>Power from the phone (shut down, restart, sleep, lock): its own switch, off by default (protocol version 2).</summary>
    public bool PowerEnabled { get; set; }
    /// <summary>Screenshots from the phone (the PC's screen sent to it): their own switch, off by default (protocol version 2).</summary>
    public bool ShotEnabled { get; set; }
    /// <summary>Save clip from the phone (the instant replay's last seconds written to the PC; older clips may go over the folder's limit): its own switch, off by default.</summary>
    public bool ClipEnabled { get; set; }
    /// <summary>The phone's panel beside the quick panel (its battery, notifications and controls): its own switch, off by default (protocol version 4).</summary>
    public bool PanelEnabled { get; set; }
    /// <summary>The id of the phone the panel shows now (written by the engine; null = none connected).</summary>
    public string? PanelDevice { get; set; }

    // ---------- the web page (an iPhone; PhoneWeb) ----------
    /// <summary>The web page's own switch, apart from <see cref="Enabled"/> (the app's); Beta, off by default.</summary>
    public bool WebEnabled { get; set; }
    public int WebPort { get; set; } = PhoneWeb.DefaultPort;
    public int ProfilePort { get; set; } = PhoneWeb.DefaultProfilePort;
    /// <summary>The web page's pairing code (typed on the iPhone): its own slot, so a code for one side never pairs the other.</summary>
    public string? WebPairCodeHash { get; set; }
    public DateTime WebPairCodeExpiresUtc { get; set; }
    public int WebPairCodeFailures { get; set; }
    /// <summary>The profile's random file name while the toolbox's iPhone screen offers it; null = the profile port is closed.</summary>
    public string? ProfilePath { get; set; }
    public DateTime ProfileUntilUtc { get; set; }
    /// <summary>Who downloaded the profile in this window (address, written by the engine): the toolbox shows them.</summary>
    public List<string> ProfileDownloads { get; set; } = new();
}

public enum PairResult { Paired, NoCode, Expired, Wrong, Full }

public enum AuthResult { Ok, Unknown, Wrong, Expired }

/// <summary>
/// The phone API's saved state and its rules (docs/phone-api.md): pairing by a one-time code shown as a QR code, a token per phone
/// that expires, the TLS certificate the phone pins, and "local network only". The pure parts take the state and the clock: tested as is.
/// </summary>
public static class PhoneApi
{
    public const int DefaultPort = 47913, MaxDevices = 8, MaxPairFailures = 5;
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromDays(30), PairCodeLifetime = TimeSpan.FromMinutes(5);

    public static string Directory => Path.Combine(AppPaths.TheKosRoot, "Phone");
    public static string StatePath => Path.Combine(Directory, "phone.json");
    /// <summary>The engine's TLS certificate with its private key: readable by SYSTEM and Administrators only.</summary>
    public static string CertPath => Path.Combine(Directory, "engine-cert.pfx");

    /// <summary>Null if the folder and files are trustworthy (not links, owned by SYSTEM/Administrators).</summary>
    public static string? Problem() =>
        AdminFolder.Problem(AppPaths.TheKosRoot, Directory)
        ?? (File.Exists(StatePath) ? ToolDiscovery.OwnerProblem(StatePath) : null)
        ?? (File.Exists(CertPath) ? ToolDiscovery.OwnerProblem(CertPath) : null);

    /// <summary>
    /// The saved state; off with no file. Throws when the folder or file is refused or unreadable. Under the same lock as <see cref="Change"/>
    /// (never call it from there): a read during a save would fail, and could make the save fail too.
    /// </summary>
    public static PhoneApiState Load()
    {
        if (!File.Exists(StatePath)) return new PhoneApiState();
        if ((AdminFolder.Problem(AppPaths.TheKosRoot, Directory) ?? AdminFolder.OwnerProblem(AppPaths.TheKosRoot)) is { } problem) throw new InvalidOperationException(problem); // before the lock's file is opened there
        FileStream gate;
        try { gate = Lock(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException)
        {
            throw new InvalidOperationException($"The phone API's state ({StatePath}) can't be read: {ex.Message}", ex);
        }
        using (gate) return Read();
    }

    static PhoneApiState Read()
    {
        if (!File.Exists(StatePath)) return new PhoneApiState();
        if (Problem() is { } problem) throw new InvalidOperationException(problem);
        try { return JsonSerializer.Deserialize(File.ReadAllText(StatePath), KosJson.Default.PhoneApiState) ?? throw new InvalidDataException("The file holds no state."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            throw new InvalidOperationException($"The phone API's state ({StatePath}) can't be read: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Reads, changes and saves the state under one lock (the toolbox and the engine both write it); returns what <paramref name="change"/>
    /// returns. The file is written only when the state changed (a refused sign-in leaves it as it was).
    /// </summary>
    public static T Change<T>(Func<PhoneApiState, T> change)
    {
        AdminFolder.Prepare(AppPaths.TheKosRoot, Directory);
        using var gate = Lock();
        var state = Read();
        var before = JsonSerializer.Serialize(state, KosJson.Default.PhoneApiState);
        var result = change(state);
        if (JsonSerializer.Serialize(state, KosJson.Default.PhoneApiState) == before) return result;
        Save(state);
        return result;
    }

    /// <summary>
    /// Written whole to a .tmp that only SYSTEM and Administrators can open, then moved over the file: no program of the user can open the
    /// state (holding it open would make every write fail: turning off, sign-ins).
    /// </summary>
    static void Save(PhoneApiState state)
    {
        var tmp = StatePath + ".tmp";
        File.Delete(tmp); // an old .tmp could be a hard link to another file
        using (var file = new FileInfo(tmp).Create(FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.WriteThrough, PrivateFileSecurity()))
            JsonSerializer.Serialize(file, state, KosJson.Default.PhoneApiState);
        File.Move(tmp, StatePath, overwrite: true);
    }

    /// <summary>
    /// The lock between the toolbox and the engine: a file in the admin-only folder, open with no sharing, that only SYSTEM and Administrators
    /// can open (a named mutex in the session could be held by any program of the user and stall pairing).
    /// </summary>
    static FileStream Lock()
    {
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            try { return new FileInfo(LockPath).Create(FileMode.OpenOrCreate, FileSystemRights.ReadData | FileSystemRights.WriteData, FileShare.None, 1, FileOptions.None, PrivateFileSecurity()); }
            catch (IOException) when (DateTime.UtcNow < until) { Thread.Sleep(25); } // the other side holds it
            catch (IOException ex) { throw new TimeoutException("Another change of the phone API is still running.", ex); }
        }
    }

    static string LockPath => Path.Combine(Directory, "phone.lock");

    // ---------- pairing and tokens (pure) ----------

    public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    /// <summary>Random bytes as base64url (no padding): safe in a URI and in JSON.</summary>
    public static string NewSecret(int bytes) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static bool SameHash(string secret, string? hash) =>
        hash is { Length: 64 } && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(secret)), Encoding.ASCII.GetBytes(hash));

    /// <summary>Opens a pairing: a new one-time code (128 bits) valid for <see cref="PairCodeLifetime"/>; the old one stops working.</summary>
    public static string StartPairing(PhoneApiState state, DateTime now)
    {
        var code = NewSecret(16);
        (state.PairCodeHash, state.PairCodeExpiresUtc, state.PairCodeFailures) = (Hash(code), now + PairCodeLifetime, 0);
        return code;
    }

    public static void EndPairing(PhoneApiState state) => (state.PairCodeHash, state.PairCodeFailures) = (null, 0);

    /// <summary>
    /// A phone answers the pairing code. Right: a new device with its own token (returned once, only its hash is kept) and the code is
    /// used up. Wrong: counted, and the code is dropped after <see cref="MaxPairFailures"/> (a new QR code is needed).
    /// </summary>
    /// <param name="web">Through the web page: only the web page's code (<see cref="PhoneWeb.StartPairing"/>) is checked, and the device is a web one.</param>
    public static PairResult TryPair(PhoneApiState state, string? code, string? name, DateTime now, out PhoneDevice? device, out string? token, bool web = false)
    {
        (device, token) = (null, null);
        // each side has its own slot: an app code never pairs on the web port, a web code never on the app's
        var (hash, expires) = web ? (state.WebPairCodeHash, state.WebPairCodeExpiresUtc) : (state.PairCodeHash, state.PairCodeExpiresUtc);
        if (hash is null) return PairResult.NoCode;
        if (now > expires) { End(); return PairResult.Expired; }
        if (web) code = PhoneWeb.NormalizeCode(code);
        if (code is not { Length: > 0 and <= 64 } || !SameHash(code, hash))
        {
            if ((web ? ++state.WebPairCodeFailures : ++state.PairCodeFailures) >= MaxPairFailures) End();
            return PairResult.Wrong;
        }
        End();
        if (state.Devices.Count >= MaxDevices) return PairResult.Full;
        token = NewSecret(32);
        device = new PhoneDevice { Id = NewSecret(9), Name = CleanName(name), TokenHash = Hash(token), PairedUtc = now, LastSeenUtc = now, ExpiresUtc = now + TokenLifetime, Web = web };
        state.Devices.Add(device);
        return PairResult.Paired;

        void End() { if (web) PhoneWeb.EndPairing(state); else EndPairing(state); }
    }

    /// <summary>A paired phone connects: its token must match and not be expired; then its expiry moves ahead.</summary>
    /// <param name="web">Through the web page: only web devices sign in there, and they sign in nowhere else.</param>
    public static AuthResult Authenticate(PhoneApiState state, string? id, string? token, DateTime now, out PhoneDevice? device, bool web = false)
    {
        device = state.Devices.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.Ordinal) && d.Web == web);
        if (device is null) return AuthResult.Unknown;
        if (token is not { Length: > 0 and <= 128 } || !SameHash(token, device.TokenHash)) { device = null; return AuthResult.Wrong; }
        if (now > device.ExpiresUtc) return AuthResult.Expired;
        (device.LastSeenUtc, device.ExpiresUtc) = (now, now + TokenLifetime);
        return AuthResult.Ok;
    }

    public static bool Revoke(PhoneApiState state, string id) => state.Devices.RemoveAll(d => d.Id == id) > 0;

    /// <summary>The name a phone gives itself, kept to letters, digits and a few signs (it is shown in the toolbox).</summary>
    public static string CleanName(string? name)
    {
        var kept = new string((name ?? "").Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' or '(' or ')' or '\'').Take(40).ToArray()).Trim();
        return kept.Length == 0 ? "Phone" : kept;
    }

    // ---------- the local network ----------

    /// <summary>A private, link-local or loopback address (RFC 1918, 169.254/16, fc00::/7, fe80::/10): never one on the internet.</summary>
    public static bool IsLocal(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        var b = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
            return b[0] == 10 || (b[0] == 172 && (b[1] & 0xF0) == 16) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
        return address.AddressFamily == AddressFamily.InterNetworkV6 && ((b[0] & 0xFE) == 0xFC || (b[0] == 0xFE && (b[1] & 0xC0) == 0x80));
    }

    /// <summary>The networks of this PC's connected adapters that are local (<see cref="IsLocal"/>): the only places a phone may connect from.</summary>
    /// <param name="skip">Interfaces (IPv4 index) to leave out: the toolbox's firewall rule leaves out networks Windows calls Public.</param>
    public static List<(IPAddress Network, int Prefix, IPAddress Address)> LocalSubnets(Func<int, bool>? skip = null)
    {
        var list = new List<(IPAddress, int, IPAddress)>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            if (skip is not null && (!nic.Supports(NetworkInterfaceComponent.IPv4) || skip(nic.GetIPProperties().GetIPv4Properties().Index))) continue;
            foreach (var u in nic.GetIPProperties().UnicastAddresses)
                if (u.Address.AddressFamily == AddressFamily.InterNetwork && IsLocal(u.Address) && !IPAddress.IsLoopback(u.Address) && u.PrefixLength is >= 8 and <= 32)
                    list.Add((Network(u.Address, u.PrefixLength), u.PrefixLength, u.Address));
        }
        return list;
    }

    public static IPAddress Network(IPAddress address, int prefix)
    {
        var b = address.GetAddressBytes();
        for (var i = 0; i < b.Length; i++)
        {
            var bits = Math.Clamp(prefix - i * 8, 0, 8);
            b[i] &= (byte)(0xFF << (8 - bits));
        }
        return new IPAddress(b);
    }

    /// <summary>The remote end may connect: loopback (this PC) or an address inside one of <paramref name="subnets"/>.</summary>
    public static bool Allowed(IPAddress remote, IEnumerable<(IPAddress Network, int Prefix, IPAddress Address)> subnets)
    {
        if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
        if (IPAddress.IsLoopback(remote)) return true;
        return IsLocal(remote) && subnets.Any(s => s.Network.AddressFamily == remote.AddressFamily && Network(remote, s.Prefix).Equals(s.Network));
    }

    /// <summary>What the QR code holds: the PC's addresses, the port, the certificate's SHA-256 (pinned by the phone) and the one-time code.</summary>
    public static string PairingUri(IEnumerable<IPAddress> hosts, int port, string fingerprint, string code) =>
        $"kos://pair?h={string.Join(',', hosts)}&p={port}&f={fingerprint}&c={code}";

    // ---------- the engine's certificate ----------

    /// <summary>
    /// The engine's TLS certificate (ECDSA P-256, self-signed, 10 years); made once. The file holds the private key: it is created
    /// readable by SYSTEM and Administrators only (the folder lets users read). Returns its SHA-256 fingerprint.
    /// </summary>
    public static string EnsureCertificate()
    {
        if (File.Exists(CertPath)) return Fingerprint();
        AdminFolder.Prepare(AppPaths.TheKosRoot, Directory);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=KOS Engine", key, HashAlgorithmName.SHA256);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        var pfx = cert.Export(X509ContentType.Pfx);
        try
        {
            using var file = new FileInfo(CertPath).Create(FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.None, PrivateFileSecurity());
            file.Write(pfx);
        }
        finally { CryptographicOperations.ZeroMemory(pfx); }
        return Fingerprint();
    }

    internal static FileSecurity PrivateFileSecurity()
    {
        var security = new FileSecurity();
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        security.SetOwner(admins);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl, AccessControlType.Allow));
        return security;
    }

    /// <summary>The engine's certificate with its private key, for the TLS server; its key lives in the machine store until disposed.</summary>
    public static X509Certificate2 LoadCertificate()
    {
        if (Problem() is { } problem) throw new InvalidOperationException(problem);
        return new X509Certificate2(File.ReadAllBytes(CertPath), (string?)null, X509KeyStorageFlags.MachineKeySet);
    }

    /// <summary>SHA-256 of the certificate as the phone sees it in the TLS handshake (hex, upper case).</summary>
    public static string Fingerprint()
    {
        if (Problem() is { } problem) throw new InvalidOperationException(problem);
        using var cert = new X509Certificate2(File.ReadAllBytes(CertPath), (string?)null, X509KeyStorageFlags.EphemeralKeySet); // the key stays in memory
        return Fingerprint(cert);
    }

    public static string Fingerprint(X509Certificate2 cert) => Convert.ToHexString(SHA256.HashData(cert.RawData));
}
