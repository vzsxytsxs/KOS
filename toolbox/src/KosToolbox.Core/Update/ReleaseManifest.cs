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
public sealed record ReleaseManifest(string Version, IReadOnlyList<string> Notes, ReleaseFile Installer, RuntimeFile? Runtime, IReadOnlyDictionary<string, ReleaseFile> Parts)
{
    public const int MaxBytes = 65536;
    public const string InstallerName = "KOS-Setup.exe";
    const int MaxNotes = 60, MaxNoteLength = 300;
    static readonly string[] PartKeys = ["toolbox", "scripts", "tools", "governor", "engine", "firewall", "equalizer"];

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
        if (!Regex.IsMatch(version, @"^\d{1,4}(\.\d{1,4}){1,3}$")) throw new FormatException("The release version is not numbers separated by dots.");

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
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || url.Contains("aka.ms", StringComparison.OrdinalIgnoreCase)) throw new FormatException("[runtime] url must be a versioned https link (not a redirector).");
            runtime = new RuntimeFile(url, Sha(Get("runtime", "sha256"), "runtime"), Get("runtime", "signer"));
        }

        var parts = new Dictionary<string, ReleaseFile>(StringComparer.Ordinal);
        foreach (var key in PartKeys)
            if (sections.ContainsKey(key)) parts[key] = File(key, Get(key, "file"));
        return new ReleaseManifest(version, notes, installer, runtime, parts);
    }

    static string Sha(string value, string section) =>
        value.Length == 64 && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')) ? value : throw new FormatException($"[{section}] sha256 is not 64 lowercase hex digits.");

    static long Size(string value, string section) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n is > 0 and <= 2_000_000_000 ? n : throw new FormatException($"[{section}] size is not a plausible number of bytes.");
}
