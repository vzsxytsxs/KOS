using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using Microsoft.Win32;

namespace KosToolbox.Core.Privacy;

/// <summary>
/// Takes personal data out of a text before it is shared: e-mail addresses, the user names and profile folders it is given (and any
/// other <c>X:\Users\name</c>), the computer and domain names, serial numbers (the ones given and any written as "Serial: …"),
/// MAC, IPv6 and IPv4 addresses. Each is replaced by a fixed placeholder (<see cref="User"/>, <see cref="Pc"/>…), so the text still
/// reads. Known limit: a four-part version whose parts are all 0–255 (1.2.0.4) looks like an IPv4 address and is replaced too.
/// </summary>
public sealed class Redactor
{
    public const string User = "<user>", Pc = "<pc>", Domain = "<domain>", Serial = "<serial>", Ip = "<ip>", Mac = "<mac>", Email = "<email>";

    /// <summary>Under this many characters a name is only replaced inside a profile path: a bare "al" would eat parts of words.</summary>
    const int MinWord = 3;

    // Values firmware leaves in serial fields instead of a serial: replacing them would only damage the text.
    static readonly HashSet<string> JunkSerials = new(StringComparer.OrdinalIgnoreCase)
    {
        "Default string", "To Be Filled By O.E.M.", "To be filled by O.E.M.", "System Serial Number", "Chassis Serial Number", "Base Board Serial Number",
        "Not Specified", "None", "N/A", "Unknown", "Not Available", "0123456789", "123456789", "SerNum0", "SerNum1", "SerNum2", "SerNum3",
    };

    static readonly Regex EmailRule = new(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}", RegexOptions.Compiled);
    // Any profile folder, the current user's or another's; Public and Default hold nothing personal and stay. A name with spaces
    // ("John Smith") is taken whole when a path separator follows it; with none after it, the name ends at the first space.
    static readonly Regex ProfileRule = new(@"(?i)\b([a-z]:[\\/](?:Users|Documents and Settings)[\\/])(?!(?:Public|Default|Default User|All Users)(?:[\\/\s""']|$))([^\\/\s""'<>|:*?]+(?:[ ]+[^\\/\s""'<>|:*?]+)*(?=[\\/])|[^\\/\s""'<>|:*?]+)", RegexOptions.Compiled);
    static readonly Regex SerialRule = new(@"(?i)\b(serial[ _-]?(?:number|no\.?)?|s/n|sn)(\s*[:=#]\s*""?)([^\s,;""]+)", RegexOptions.Compiled);
    static readonly Regex MacRule = new(@"(?i)(?<![\w:-])[0-9a-f]{2}([:-])(?:[0-9a-f]{2}\1){4}[0-9a-f]{2}(?![\w:-])", RegexOptions.Compiled);
    static readonly Regex BareMacRule = new(@"(?i)(?<![\w-])[0-9a-f]{12}(?![\w-])", RegexOptions.Compiled);
    // Candidates only (two colons and a hex digit); IPAddress.TryParse decides, so times like 14:03:22 stay.
    static readonly Regex Ipv6Candidate = new(@"(?i)(?<![\w:.%])(?=[0-9a-f.]*:[0-9a-f.]*:)(?=[^%\s]*[0-9a-f])[0-9a-f:.]+(?:%\w+)?(?![\w:])", RegexOptions.Compiled);
    const string Octet = @"(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)";
    static readonly Regex Ipv4Rule = new($@"(?<![\w.]){Octet}(?:\.{Octet}){{3}}(?![\w]|\.\d)", RegexOptions.Compiled);

    readonly List<(Regex Rule, string Replacement)> _known = new();

    /// <param name="userNames">The user's name and other users' (bare words, replaced as whole words).</param>
    /// <param name="profilePaths">Profile folders, long and 8.3 forms (replaced as the folder above plus <see cref="User"/>).</param>
    /// <param name="computerNames">The NetBIOS and DNS host names.</param>
    /// <param name="serials">Serial numbers read from the hardware (firmware placeholders and short values are ignored).</param>
    public Redactor(IEnumerable<string> userNames, IEnumerable<string> profilePaths, IEnumerable<string> computerNames, string? domain, IEnumerable<string> serials)
    {
        var literals = new List<(string Value, bool Word, string Replacement)>();
        foreach (var p in profilePaths.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.TrimEnd('\\', '/')))
            if (Path.GetDirectoryName(p) is { Length: > 0 } parent) literals.Add((p, false, parent.TrimEnd('\\') + "\\" + User));
        foreach (var n in userNames.Where(n => n?.Trim().Length >= MinWord)) literals.Add((n.Trim(), true, User));
        foreach (var n in computerNames.Where(n => n?.Trim().Length >= MinWord)) literals.Add((n.Trim(), true, Pc));
        if (domain?.Trim() is { Length: >= MinWord } d && !computerNames.Contains(d, StringComparer.OrdinalIgnoreCase)) literals.Add((d, true, Domain));
        foreach (var s in serials.Select(s => s?.Trim()).Where(UsableSerial)) literals.Add((s!, true, Serial));
        // Longest first, so C:\Users\name goes before name and a serial containing a name is replaced whole.
        foreach (var (value, word, replacement) in literals.DistinctBy(l => l.Value.ToUpperInvariant()).OrderByDescending(l => l.Value.Length))
        {
            var core = Regex.Escape(value);
            _known.Add((new Regex(word ? $@"(?<![\w]){core}(?![\w])" : $@"{core}(?![^\\/\s""'<>|:*?])", RegexOptions.IgnoreCase), replacement));
        }
    }

    static bool UsableSerial(string? s) =>
        s is { Length: >= 4 } && !JunkSerials.Contains(s) && s.Distinct().Count() > 1 && !s.All(c => c is '0' or ' ' or '-' or '.');

    public string Redact(string text)
    {
        text = EmailRule.Replace(text, Email);
        foreach (var (rule, replacement) in _known) text = rule.Replace(text, replacement.Replace("$", "$$"));
        text = ProfileRule.Replace(text, "$1" + User);
        text = SerialRule.Replace(text, "$1$2" + Serial);
        text = MacRule.Replace(text, Mac);
        text = BareMacRule.Replace(text, Mac);
        text = Ipv6Candidate.Replace(text, m =>
        {
            var value = m.Value.TrimEnd('.');
            return IPAddress.TryParse(value, out var a) && a.AddressFamily == AddressFamily.InterNetworkV6 ? Ip + m.Value[value.Length..] : m.Value;
        });
        return Ipv4Rule.Replace(text, Ip);
    }

    /// <summary>This PC: the user, every profile Windows knows (long and 8.3 forms), the computer and domain names and the SMBIOS serials.</summary>
    public static Redactor ForThisPc()
    {
        var names = new List<string> { Environment.UserName };
        var profiles = new List<string> { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
        try
        {
            using var list = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList");
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            foreach (var sid in list?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                using var key = list!.OpenSubKey(sid);
                if (key?.GetValue("ProfileImagePath") is not string path) continue;
                path = Environment.ExpandEnvironmentVariables(path);
                if (path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) continue; // systemprofile, LocalService, NetworkService
                profiles.Add(path);
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"Redactor: the profile list wasn't read, other users' profile names are matched by path only ({ex.Message})");
        }
        foreach (var p in profiles.ToList())
            if (Short(p) is { } s && !s.Equals(p, StringComparison.OrdinalIgnoreCase)) profiles.Add(s);
        names.AddRange(profiles.Select(p => Path.GetFileName(p.TrimEnd('\\'))).Where(n => n.Length > 0));

        var computers = new List<string> { Environment.MachineName };
        try { computers.Add(Dns.GetHostName()); }
        catch (SocketException ex) { Log.Warn($"Redactor: the DNS host name wasn't read, only the NetBIOS name is replaced ({ex.Message})"); }

        // System, board, chassis (0x07), processor (0x20) and memory module (0x18) serials.
        var serials = new List<string>();
        foreach (var s in Smbios.Read())
            if ((s.Type is 1 or 2 or 3 ? s.Text(0x07) : s.Type == 4 ? s.Text(0x20) : s.Type == 17 ? s.Text(0x18) : null) is { } serial) serials.Add(serial);
        return new Redactor(names, profiles, computers, Environment.UserDomainName, serials);
    }

    static string? Short(string path)
    {
        var buffer = new StringBuilder(512);
        var n = GetShortPathName(path, buffer, buffer.Capacity);
        return n > 0 && n < buffer.Capacity ? buffer.ToString() : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetShortPathName(string longPath, StringBuilder shortPath, int size);
}
