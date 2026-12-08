using System.Text;
using System.Text.Json;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;

namespace KosToolbox.Core.Profiles;

/// <summary>
/// A .kosprofile: one versioned JSON with the choices of a KOS setup, to carry to another PC or keep. It only holds data: tweak
/// choices as catalog ids and option keys (never registry values or scripts), the toolbox preferences on an allowlist, KOS Governor
/// profiles with their masks (programs they would start are left out on import) and GPU overclock profiles (added to the list, never
/// applied). Reading it checks the size, the format, the version and every section's shape; what this PC doesn't have is skipped and
/// said, never guessed.
/// </summary>
public sealed class ProfileFile
{
    public const string FormatName = "kosprofile", Extension = ".kosprofile";
    public const int CurrentVersion = 1, MaxDepth = 32, MaxTweaks = 2000, MaxIdLength = 100, MaxListItems = 64;
    public const long MaxBytes = 1 << 20;

    /// <summary>The toolbox preferences a profile may carry: appearance and behaviour only. The update-check consent, the last check
    /// and the KOS state build stay per PC.</summary>
    public static readonly IReadOnlyList<string> SettingKeys = new[] { "EnableAnimations", "ReadMemoryOnStart", "NavCollapsed", "SaveFramesAutomatically" };

    public DateTime Created { get; set; }
    public string? App { get; set; }
    /// <summary>Catalog id → option key.</summary>
    public Dictionary<string, string> Tweaks { get; } = new(StringComparer.Ordinal);
    /// <summary>Preference name (one of <see cref="SettingKeys"/>) → value.</summary>
    public Dictionary<string, bool> Toolbox { get; } = new(StringComparer.Ordinal);
    /// <summary>KOS Governor profiles, each as the Governor exports one ({ "Profile": …, "Masks": [...] }); read by the Governor's own code.</summary>
    public List<string> Governor { get; } = new();
    /// <summary>GPU overclock profiles as the GPU page saves them; read by the toolbox's GPU page code.</summary>
    public List<string> Gpu { get; } = new();
    /// <summary>KOS Governor's per-game gamemode settings, each as the Governor writes one; read by the Governor's own code.</summary>
    public List<string> Games { get; } = new();
    /// <summary>KOS Start's layout, quick buttons, pins and folders (one object); null = not in the file.</summary>
    public string? Start { get; set; }
    /// <summary>Stream Deck buttons (name, program, arguments, icon); imported ones wait for the user's confirmation before they run.</summary>
    public List<string> Deck { get; } = new();
    /// <summary>KOS Equalizer profiles (one per name).</summary>
    public List<string> Equalizer { get; } = new();
    /// <summary>Top-level sections this version doesn't know: listed, never used.</summary>
    public List<string> Unknown { get; } = new();

    /// <summary>Reads a file: refused (exception with the reason) when it is too big, isn't JSON, isn't a .kosprofile, comes from a newer
    /// KOS or has a section of the wrong shape.</summary>
    public static ProfileFile Read(byte[] bytes)
    {
        if (bytes.LongLength > MaxBytes) throw new InvalidDataException(Txt.ProfileTooBig);
        JsonDocument doc;
        try { doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = MaxDepth }); }
        catch (JsonException ex) { throw new InvalidDataException(Txt.ProfileNotJson(ex.Message)); }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var f) || f.ValueKind != JsonValueKind.String || f.GetString() != FormatName)
                throw new InvalidDataException(Txt.ProfileNotAProfile);
            if (!root.TryGetProperty("version", out var v) || !v.TryGetInt32(out var version) || version < 1) throw new InvalidDataException(Txt.ProfileNotAProfile);
            if (version > CurrentVersion) throw new InvalidDataException(Txt.ProfileNewer(version));
            var file = new ProfileFile();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in root.EnumerateObject())
            {
                // JSON allows a name twice; a second "gpu" or "governor" would get its own 64-item cap, so a repeated name refuses the file
                if (!seen.Add(p.Name)) throw new InvalidDataException(Txt.ProfileRepeated(Trim(p.Name, 40)!));
                switch (p.Name)
                {
                    case "format" or "version": break;
                    case "created": file.Created = p.Value.ValueKind == JsonValueKind.String && p.Value.TryGetDateTime(out var c) ? c : default; break;
                    case "app": file.App = p.Value.ValueKind == JsonValueKind.String ? Trim(p.Value.GetString(), 80) : null; break;
                    case "tweaks": ReadTweaks(p.Value, file.Tweaks); break;
                    case "toolbox": ReadSettings(p.Value, file.Toolbox); break;
                    case "governor": ReadObjects(p.Value, "governor", file.Governor); break;
                    case "gpu": ReadObjects(p.Value, "gpu", file.Gpu); break;
                    case "games": ReadObjects(p.Value, "games", file.Games); break;
                    case "deck": ReadObjects(p.Value, "deck", file.Deck); break;
                    case "equalizer": ReadObjects(p.Value, "equalizer", file.Equalizer); break;
                    case "start":
                        if (p.Value.ValueKind != JsonValueKind.Object) throw new InvalidDataException(Txt.ProfileBadSection("start"));
                        file.Start = p.Value.GetRawText();
                        break;
                    default: if (file.Unknown.Count < MaxListItems) file.Unknown.Add(Trim(p.Name, 40)!); break;
                }
            }
            return file;
        }
    }

    static void ReadTweaks(JsonElement e, Dictionary<string, string> into)
    {
        if (e.ValueKind != JsonValueKind.Object) throw new InvalidDataException(Txt.ProfileBadSection("tweaks"));
        foreach (var t in e.EnumerateObject())
        {
            if (into.Count >= MaxTweaks || t.Value.ValueKind != JsonValueKind.String || t.Name.Length is 0 or > MaxIdLength || t.Value.GetString()!.Length is 0 or > MaxIdLength)
                throw new InvalidDataException(Txt.ProfileBadSection("tweaks"));
            into[t.Name] = t.Value.GetString()!;
        }
    }

    static void ReadSettings(JsonElement e, Dictionary<string, bool> into)
    {
        if (e.ValueKind != JsonValueKind.Object) throw new InvalidDataException(Txt.ProfileBadSection("toolbox"));
        foreach (var s in e.EnumerateObject())
            if (SettingKeys.Contains(s.Name) && s.Value.ValueKind is JsonValueKind.True or JsonValueKind.False) into[s.Name] = s.Value.GetBoolean();
            // anything else (the update consent, an unknown name, a non-boolean) is ignored: preferences outside the allowlist never come in
    }

    static void ReadObjects(JsonElement e, string section, List<string> into)
    {
        if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() > MaxListItems) throw new InvalidDataException(Txt.ProfileBadSection(section));
        foreach (var o in e.EnumerateArray())
        {
            if (o.ValueKind != JsonValueKind.Object) throw new InvalidDataException(Txt.ProfileBadSection(section));
            into.Add(o.GetRawText());
        }
    }

    static string? Trim(string? s, int max) => s is null ? null : s.Length > max ? s[..max] : s;

    /// <summary>The file's bytes (UTF-8 JSON, indented).</summary>
    public byte[] Write()
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteString("format", FormatName);
            w.WriteNumber("version", CurrentVersion);
            w.WriteString("created", Created);
            if (App is not null) w.WriteString("app", App);
            w.WriteStartObject("tweaks");
            foreach (var (id, option) in Tweaks.OrderBy(t => t.Key, StringComparer.Ordinal)) w.WriteString(id, option);
            w.WriteEndObject();
            w.WriteStartObject("toolbox");
            foreach (var (k, v) in Toolbox.Where(s => SettingKeys.Contains(s.Key))) w.WriteBoolean(k, v);
            w.WriteEndObject();
            WriteObjects(w, "governor", Governor);
            WriteObjects(w, "gpu", Gpu);
            WriteObjects(w, "games", Games);
            WriteObjects(w, "deck", Deck);
            WriteObjects(w, "equalizer", Equalizer);
            if (Start is not null) { w.WritePropertyName("start"); using var d = JsonDocument.Parse(Start); d.RootElement.WriteTo(w); }
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    static void WriteObjects(Utf8JsonWriter w, string name, List<string> items)
    {
        w.WriteStartArray(name);
        foreach (var json in items) { using var d = JsonDocument.Parse(json); d.RootElement.WriteTo(w); }
        w.WriteEndArray();
    }
}

/// <summary>One tweak the profile would change: from what it reads now to the profile's option; High-risk ones ask when applied.</summary>
public sealed record ProfileTweakChange(Tweak Tweak, string Option, string OptionLabel, string Current, bool HighRisk);

/// <summary>Something in the file that won't be used here, and why.</summary>
public sealed record ProfileSkip(string What, string Why);

/// <summary>What importing the tweak choices would change: the changes, what is already set, what is skipped.</summary>
public sealed record ProfileTweakPlan(IReadOnlyList<ProfileTweakChange> Changes, int AlreadySet, IReadOnlyList<ProfileSkip> Skipped);

public static class ProfilePlans
{
    /// <summary>The dry run of the tweak section: each id must be in this PC's catalog and its option one of the entry's own; it must read
    /// (Unavailable and read errors are skipped, as the card would refuse them). Nothing is applied here.</summary>
    public static ProfileTweakPlan Tweaks(IReadOnlyDictionary<string, string> wanted, Func<string, Tweak?> find, Func<Tweak, TweakState> query)
    {
        var changes = new List<ProfileTweakChange>();
        var skipped = new List<ProfileSkip>();
        var same = 0;
        foreach (var (id, option) in wanted.OrderBy(w => w.Key, StringComparer.Ordinal))
        {
            if (find(id) is not { } t) { skipped.Add(new(id, Txt.ProfileSkipNotHere)); continue; }
            if (t.Options.FirstOrDefault(o => o.Key == option) is not { } o) { skipped.Add(new(t.Name, Txt.ProfileSkipOption(option))); continue; }
            TweakState state;
            try { state = query(t); }
            catch (Exception ex) { skipped.Add(new(t.Name, ex.Message)); continue; }
            if (state.Status is TweakStatus.Unavailable or TweakStatus.ReadError) { skipped.Add(new(t.Name, state.Detail ?? Txt.StatusName(state.Status, null))); continue; }
            if (state is { Status: TweakStatus.Matched } && state.Option == option) { same++; continue; }
            var current = state is { Status: TweakStatus.Matched } ? t.Options.First(x => x.Key == state.Option).Label : Txt.StatusName(state.Status, null);
            changes.Add(new(t, option, o.Label, current, t.ConfirmationFor(option) is not null));
        }
        return new(changes, same, skipped);
    }

    /// <summary>The tweak section of an export: every entry that reads as one of its options now.</summary>
    public static Dictionary<string, string> CurrentTweaks(IEnumerable<Tweak> catalog, Func<Tweak, TweakState> query)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var t in catalog)
        {
            try { if (query(t) is { Status: TweakStatus.Matched, Option: { } o }) result[t.Id] = o; }
            catch (Exception ex) { Persistence.Log.Warn($"Profile export: {t.Id} couldn't be read: {ex.Message}"); }
        }
        return result;
    }
}
