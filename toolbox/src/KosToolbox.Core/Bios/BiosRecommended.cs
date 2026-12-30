using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Bios;

/// <summary>
/// The value KOS recommends for one question of this BIOS. <see cref="Optional"/>: not marked by the Recommended button
/// (it has a drawback the note explains). <see cref="Why"/>: why this type of processor gets this value, for the settings where the type matters.
/// </summary>
public sealed record BiosRecommendation(string Value, string Label, string? Note, bool Optional, string? Why = null);

/// <summary>
/// KOS recommended BIOS settings. Boards name the same setting differently ("EIST", "CPU EIST Function", "Enhanced Intel SpeedStep") and
/// number the options differently (Disabled is 0 on one BIOS and 1 on another), so the table keeps names (several per setting) and what the
/// value means (disabled, enabled, auto, an option's text, a number); the value to write is found in each BIOS's own option list. A setting
/// whose recommended option the BIOS doesn't offer gets no recommendation. Table: <see cref="Table"/>.
/// </summary>
public static partial class BiosRecommended
{
    enum Kind { Off, On, Auto, Labels, Number, MaxGen }

    sealed record Target(Kind Kind, string[] Labels, string Number)
    {
        public static readonly Target Off = new(Kind.Off, ["Disabled", "Disable", "Off"], ""), On = new(Kind.On, ["Enabled", "Enable", "On"], ""),
            Auto = new(Kind.Auto, ["Auto"], ""), AutoOrOn = new(Kind.Labels, [.. Auto.Labels, .. On.Labels], "");
    }

    /// <summary>
    /// One line of the table: <paramref name="Vendor"/> is "A" (AMD), "I" (Intel) or "*" (both); <paramref name="Other"/> is the value where the processor
    /// isn't an Intel without E-cores; <paramref name="Why"/> the key of the explanation (<see cref="Txt.BiosWhy"/>).
    /// </summary>
    sealed record Row(char Vendor, Target Target, Target? Other, bool Optional, string[] Names, string? Note, string? Why);

    sealed record NameIndex(Dictionary<string, Row> ByName, List<(string Prefix, Row Row)> Prefixes);

    static readonly Lazy<(NameIndex Amd, NameIndex Intel)> Indexes = new(() => Build(Parse(Table)));
    static readonly Regex Watts = new(@"\[w\]|\(w\)|\bwatts?\b", RegexOptions.IgnoreCase);

    // ---------- names ----------

    /// <summary>
    /// Name without case, punctuation, "(R)"/"(TM)" and plurals ("Global C-States Control" = "Global C-state Control"),
    /// so a name differs only when the words do.
    /// </summary>
    internal static string Normalize(string name)
    {
        var s = Regex.Replace(name.Replace("®", "").Replace("™", ""), @"\((r|tm)\)", "", RegexOptions.IgnoreCase);
        var sb = new StringBuilder();
        foreach (var t in Regex.Split(s.ToLowerInvariant(), "[^a-z0-9]+"))
            sb.Append(t.Length > 3 && t.EndsWith('s') && !t.EndsWith("ss") ? t[..^1] : t);
        return sb.ToString();
    }

    // ---------- table ----------

    static List<Row> Parse(string table)
    {
        var rows = new List<Row>();
        foreach (var raw in table.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var f = line.Split('|', 4);
            if (f.Length < 3 || f[0] is not ("A" or "I" or "*")) throw new FormatException($"Invalid BIOS recommendation line: {line}");
            var spec = f[1].Trim();
            var optional = spec.Contains('?');
            var parts = spec.Replace("?", "").Split('>');
            var names = f[2].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (names.Length == 0 || parts.Length > 2) throw new FormatException($"Invalid BIOS recommendation line: {line}");
            var note = f.Length > 3 ? f[3].Trim() : null;
            var why = note?.StartsWith('@') == true ? note[1..] : null;
            rows.Add(new Row(f[0][0], ParseTarget(parts[0]), parts.Length == 2 ? ParseTarget(parts[1]) : null, optional, names, why is null ? note : null, why));
        }
        return rows;
    }

    static Target ParseTarget(string s)
    {
        s = s.Trim();
        return s switch
        {
            "off" => Target.Off,
            "on" => Target.On,
            "auto" => Target.Auto,
            "auto/on" => Target.AutoOrOn,
            "maxgen" => new Target(Kind.MaxGen, [], ""),
            _ when s.StartsWith('=') => new Target(Kind.Labels, s[1..].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), ""),
            _ when s.StartsWith('#') && long.TryParse(s[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) => new Target(Kind.Number, [], n.ToString(CultureInfo.InvariantCulture)),
            _ => throw new FormatException($"Invalid BIOS recommendation value: {s}"),
        };
    }

    static (NameIndex Amd, NameIndex Intel) Build(List<Row> rows)
    {
        var amd = new NameIndex(new(), new());
        var intel = new NameIndex(new(), new());
        foreach (var row in rows)
            foreach (var name in row.Names)
            {
                var prefix = name.EndsWith('*');
                var key = Normalize(prefix ? name[..^1] : name);
                foreach (var index in new NameIndex?[] { row.Vendor != 'I' ? amd : null, row.Vendor != 'A' ? intel : null })
                {
                    if (index is null) continue;
                    if (prefix) index.Prefixes.Add((key, row));
                    else index.ByName.TryAdd(key, row);
                }
            }
        return (amd, intel);
    }

    /// <summary>(vendor, normalized name) of every table name that appears twice for the same vendor, for the tests.</summary>
    internal static IEnumerable<string> DuplicateNames() =>
        Parse(Table).SelectMany(r => r.Names.Select(n => (Row: r, Key: Normalize(n.TrimEnd('*')))))
            .SelectMany(x => (x.Row.Vendor == '*' ? new[] { 'A', 'I' } : new[] { x.Row.Vendor }).Select(v => $"{v}:{x.Key}"))
            .GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key);

    // ---------- resolution ----------

    /// <summary>
    /// The recommendations that apply to <paramref name="script"/> on this processor, by question key. Intel and AMD have their own lists;
    /// another vendor (a virtual machine, say) has none. <paramref name="antiCheatOn"/>: anti-cheat compatibility mode (<see cref="AntiCheatCompat.IsOn()"/>),
    /// where the IOMMU stays on.
    /// </summary>
    public static Dictionary<string, BiosRecommendation> For(NvramScript script, CpuType cpu, bool antiCheatOn)
    {
        var result = new Dictionary<string, BiosRecommendation>();
        if (!cpu.IsAmd && !cpu.IsIntel) return result;
        var index = cpu.IsAmd ? Indexes.Value.Amd : Indexes.Value.Intel;
        foreach (var q in script.Questions.Where(q => q.Editable))
        {
            var key = Normalize(q.Name);
            if (!index.ByName.TryGetValue(key, out var row)) row = index.Prefixes.FirstOrDefault(p => key.StartsWith(p.Prefix, StringComparison.Ordinal)).Row;
            if (row is null) continue;
            var target = antiCheatOn && IsIommu(q.Name) ? Resolve(q, Target.On) is { } on && NvramScript.SameValue(q, q.Current, on) ? Target.On : Target.AutoOrOn // on already: Auto can mean off on some boards
                : cpu.Kind == CpuKind.IntelNoECores ? row.Target : row.Other ?? row.Target;
            if (Resolve(q, target) is { } value && NvramScript.Check(q, value) is null)
                result[q.Key] = new BiosRecommendation(value, NvramScript.Describe(q, value), row.Note, row.Optional,
                    row.Why is null ? null : Txt.BiosWhy(row.Why, cpu.Kind, antiCheatOn));
        }
        return result;
    }

    // ---------- the IOMMU ----------

    static readonly Regex IommuName = new(@"iommu|\bvt-?d\b|\bamd-vi\b|directed i/?o|\bdmar\b|\bdma (protection|remap|control)", RegexOptions.IgnoreCase);

    /// <summary>A setting of the IOMMU (VT-d on Intel), which some anti-cheats need, whatever the board calls it: a name like those, or one the table finds as such.</summary>
    internal static bool IsIommu(string name) => IommuName.IsMatch(name)
        || new[] { Indexes.Value.Amd, Indexes.Value.Intel }.Any(i => i.ByName.TryGetValue(Normalize(name), out var row) && row.Why == "iommu");

    /// <summary>Writing <paramref name="value"/> takes an IOMMU setting from on or Auto (or not known) to off: the user is asked first.</summary>
    public static bool TurnsIommuOff(BiosQuestion q, string value) => IsIommu(q.Name) && IsOff(q, value) && !IsOff(q, q.Current);

    /// <summary>Wider than what the table looks for, so the question isn't skipped: "Disable IOMMU" and a number set to 0 are off too.</summary>
    static bool IsOff(BiosQuestion q, string? value) => value is not null && (q.Kind == BiosKind.Options
        ? q.Options.Any(o => NvramScript.SameValue(q, value, o.Value) && Normalize(o.Label) is var label && (label is "off" or "no" || label.StartsWith("disable", StringComparison.Ordinal)))
        : NvramScript.SameValue(q, value, "0"));

    /// <summary>The value (in the script's format) that means <paramref name="t"/> in this question; null if the BIOS offers nothing like it.</summary>
    static string? Resolve(BiosQuestion q, Target t)
    {
        switch (q.Kind)
        {
            case BiosKind.Checkbox:
                return t.Kind switch
                {
                    Kind.Off => "0",
                    Kind.On => "1",
                    Kind.Labels => t.Labels.Select(l => BoolWord(l)).FirstOrDefault(v => v is not null),
                    _ => null,
                };
            case BiosKind.Numeric:
                // The table's numbers are watts; some AMD menus take milliwatts, so the BIOS has to say it's watts.
                return t.Kind == Kind.Number && Watts.IsMatch(q.Name + " " + q.Help) ? t.Number : null;
            case BiosKind.Options:
                if (t.Kind == Kind.MaxGen) return MaxGen(q);
                var labels = t.Kind == Kind.Number ? new[] { t.Number, t.Number + "W" } : t.Labels;
                foreach (var l in labels)
                {
                    var loose = l.StartsWith('~');
                    var want = Normalize(loose ? l[1..] : l);
                    var hit = q.Options.FirstOrDefault(o => Normalize(o.Label) is var have && (loose ? have.Contains(want, StringComparison.Ordinal) : have == want));
                    if (hit is not null) return hit.Value;
                }
                return null;
            default:
                return null;
        }
    }

    static string? BoolWord(string label) => Normalize(label) switch
    {
        "enabled" or "enable" or "on" or "yes" or "1" => "1",
        "disabled" or "disable" or "off" or "no" or "0" => "0",
        _ => null,
    };

    /// <summary>The fastest generation of a "Gen1 … GenN" list.</summary>
    static string? MaxGen(BiosQuestion q) => q.Options
        .Select(o => (o.Value, Gen: Regex.Match(o.Label, @"^\s*gen\s*(\d+)\s*$", RegexOptions.IgnoreCase)))
        .Where(x => x.Gen.Success).OrderByDescending(x => int.Parse(x.Gen.Groups[1].Value, CultureInfo.InvariantCulture))
        .Select(x => x.Value).FirstOrDefault();
}
