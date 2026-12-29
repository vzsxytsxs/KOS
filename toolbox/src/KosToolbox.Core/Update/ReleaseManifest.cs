using System.Text;
using System.Text.RegularExpressions;

namespace KosToolbox.Core.Update;

/// <summary>A file the release manifest pins: its name, SHA-256 and size.</summary>
public sealed record ReleaseFile(string File, string Sha256, long Size);

/// <summary>The .NET Desktop Runtime the installer may download: a versioned https link, its SHA-256 and the exact signer.</summary>
public sealed record RuntimeFile(string Url, string Sha256, string Signer);

/// <summary>
/// kos-release.ini: the version, what's new, the installer that applies the release and the parts. It is only parsed after its signature was
/// verified (<see cref="IssigSignature"/>), but it is also parsed strictly: a field that is not what it should be rejects the whole manifest.
/// </summary>
public sealed record ReleaseManifest(string Version, DateOnly Expires, IReadOnlyList<string> Notes, ReleaseFile Installer, RuntimeFile? Runtime, IReadOnlyDictionary<string, ReleaseFile> Parts)
{
    public const int MaxBytes = 65536;
    public const string InstallerName = "KOS-Setup.exe";
    const int MaxNotes = 60, MaxNoteLength = 300;
    static readonly string[] PartKeys = ["toolbox", "scripts", "tools", "governor", "engine", "firewall", "builder", "photos", "video", "tasks"]; // "equalizer" until Phase 17: in KOS Toolbox since

    /// <summary>Parses the manifest; throws <see cref="FormatException"/> naming what is wrong.</summary>
    public static ReleaseManifest Parse(byte[] bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw new FormatException("The release manifest has an invalid size.");
        var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        Dictionary<string, string>? current = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                var name = line[1..^1];
                if (!sections.TryAdd(name, current = new(StringComparer.Ordinal))) throw new FormatException($"[{name}] appears twice.");
                continue;
            }
            var eq = line.IndexOf('=');
            if (current is null || eq <= 0) throw new FormatException("A line outside a section, or without a name.");
            if (!current.TryAdd(line[..eq].Trim(), line[(eq + 1)..].Trim())) throw new FormatException("A key appears twice in a section.");
        }
        string Get(string section, string key) => sections.TryGetValue(section, out var s) && s.TryGetValue(key, out var v) && v.Length > 0 ? v : throw new FormatException($"[{section}] {key} is missing.");

        var version = Get("release", "version");
        if (!IsVersion(version)) throw new FormatException("The release version is not numbers separated by dots.");
        // Signed with the rest: a replayed old manifest stops being believed after this day (it could otherwise hide a newer release forever).
        if (!Regex.IsMatch(Get("release", "expires"), @"^[0-9]{4}-[0-9]{2}-[0-9]{2}\z")
            || !DateOnly.TryParseExact(Get("release", "expires"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var expires))
            throw new FormatException("[release] expires is not a yyyy-mm-dd date.");

        var notes = new List<string>();
        if (sections.TryGetValue("notes", out var n))
            foreach (var kv in n.OrderBy(k => int.TryParse(k.Key, out var i) ? i : int.MaxValue))
            {
                if (!int.TryParse(kv.Key, out _) || notes.Count >= MaxNotes || kv.Value.Length > MaxNoteLength) throw new FormatException("The notes are malformed or too long.");
                notes.Add(new string(kv.Value.Where(c => !char.IsControl(c)).ToArray()));
            }

        ReleaseFile File(string section, string file) => new(file, Sha(Get(section, "sha256"), section), Size(Get(section, "size"), section));
        var installerFile = Get("installer", "file");
        if (installerFile != InstallerName) throw new FormatException($"[installer] file must be {InstallerName}.");
        var installer = File("installer", installerFile);

        RuntimeFile? runtime = null;
        if (sections.ContainsKey("runtime"))
        {
            var url = Get("runtime", "url");
            if (!Regex.IsMatch(url, "^https://[!-~]+$") || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || url.Contains("aka.ms", StringComparison.OrdinalIgnoreCase)) throw new FormatException("[runtime] url must be a versioned https link (not a redirector).");
            var signer = Get("runtime", "signer");
            if (!Regex.IsMatch(signer, @"^[A-Za-z0-9 .,&()\-]{1,100}$")) throw new FormatException("[runtime] signer is not a plain certificate name.");
            runtime = new RuntimeFile(url, Sha(Get("runtime", "sha256"), "runtime"), signer);
        }

        var parts = new Dictionary<string, ReleaseFile>(StringComparer.Ordinal);
        foreach (var key in PartKeys)
            if (sections.ContainsKey(key)) parts[key] = File(key, Get(key, "file"));
        return new ReleaseManifest(version, expires, notes, installer, runtime, parts);
    }

    /// <summary>Numbers separated by dots (two to four parts, ASCII digits only), as KOS Setup's release versions are.</summary>
    public static bool IsVersion(string v) => Regex.IsMatch(v, @"^[0-9]{1,4}(\.[0-9]{1,4}){1,3}$");

    /// <summary>True when <paramref name="available"/> is a newer release than <paramref name="installed"/>, comparing every part (missing parts count as 0: 2026.12.1.1 is newer than 2026.12.1).</summary>
    public static bool IsNewer(string available, string installed)
    {
        int[] Parts(string v) => v.Split('.').Select(p => int.TryParse(p, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0).ToArray();
        var (a, b) = (Parts(available), Parts(installed));
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var (x, y) = (i < a.Length ? a[i] : 0, i < b.Length ? b[i] : 0);
            if (x != y) return x > y;
        }
        return false;
    }

    static string Sha(string value, string section) =>
        value.Length == 64 && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')) ? value : throw new FormatException($"[{section}] sha256 is not 64 lowercase hex digits.");

    static long Size(string value, string section) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n is > 0 and <= 2_000_000_000 ? n : throw new FormatException($"[{section}] size is not a plausible number of bytes.");
}
