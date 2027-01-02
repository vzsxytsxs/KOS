using System.Text.Json;
using System.Text.Json.Nodes;
using KosToolbox.Core.Audio;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Phone;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Profiles;

/// <summary>
/// KOS Start's part of a .kosprofile: the layout, quick buttons, pins and folders, checked with the rules KOS Start itself reads its
/// start.json with (shell\start\StartCore.cpp): a value it would drop is dropped here too and said. Nothing else of the file is taken.
/// </summary>
public static class StartProfile
{
    public static readonly string[] Layouts = ["B5c", "B1", "B3"], QuickIds = ["wifi", "bluetooth", "volume", "kos", "gamemode"],
        FolderNames = ["documents", "downloads", "pictures", "videos", "music", "desktop"];
    public const int MaxQuick = 4, MaxPins = 24, MaxFolders = 12, MaxPinLength = 1023;

    /// <summary>The section from KOS Start's file as it is now; null when there's no readable version-1 file (nothing chosen yet: its defaults).</summary>
    public static string? Export(string? startJson)
    {
        if (Parse(startJson) is not { } o) return null;
        var section = new JsonObject();
        foreach (var key in new[] { "layout", "quick", "pins", "folders" })
            if (o[key] is { } v) section[key] = v.DeepClone();
        return section.Count == 0 ? null : section.ToJsonString();
    }

    static JsonObject? Parse(string? json)
    {
        try
        {
            return json is not null && JsonNode.Parse(json) is JsonObject o && o["version"] is JsonValue v && v.TryGetValue<double>(out var version) && version == 1 ? o : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// What importing <paramref name="section"/> would make of KOS Start's file <paramref name="currentJson"/>: the new file (null = nothing
    /// changes), one row per part that changes, and what was left out. Parts the section doesn't have stay as they are.
    /// </summary>
    public static (string? NewJson, List<string> Rows, List<ProfileSkip> Skipped) Plan(string section, string? currentJson)
    {
        var rows = new List<string>();
        var skipped = new List<ProfileSkip>();
        JsonObject s;
        try { s = JsonNode.Parse(section) as JsonObject ?? throw new JsonException(); }
        catch (JsonException) { skipped.Add(new(Txt.ProfileStartHeader, Txt.ProfileItemBad("start"))); return (null, rows, skipped); }
        var current = Parse(currentJson);
        var result = current?.DeepClone().AsObject() ?? new JsonObject { ["version"] = 1 };

        if (s["layout"] is { } l)
        {
            if (l is JsonValue lv && lv.TryGetValue<string>(out var layout) && Layouts.Contains(layout))
            {
                var was = current?["layout"] is JsonValue c && c.TryGetValue<string>(out var cl) && Layouts.Contains(cl) ? cl : "B5c";
                if (was != layout) { result["layout"] = layout; rows.Add(Txt.ProfileStartLayout(was, layout)); }
            }
            else skipped.Add(new(Txt.ProfileStartLayoutName, Txt.ProfileStartUnknown));
        }
        var quick = Strings(s["quick"], "quick", skipped, MaxQuick, id => QuickIds.Contains(id), StringComparer.Ordinal);
        if (quick is not null && Changed(current?["quick"], quick)) { result["quick"] = Array(quick); rows.Add(Txt.ProfileStartQuick(quick)); }
        var pins = Strings(s["pins"], "pins", skipped, MaxPins, UsablePin, StringComparer.Ordinal);
        if (pins is not null && Changed(current?["pins"], pins)) { result["pins"] = Array(pins); rows.Add(Txt.ProfileStartPins(pins.Count)); }
        var folders = Strings(s["folders"], "folders", skipped, MaxFolders, UsableFolder, FolderComparer.Instance);
        if (folders is not null && Changed(current?["folders"], folders)) { result["folders"] = Array(folders); rows.Add(Txt.ProfileStartFolders(folders)); }
        return (rows.Count == 0 ? null : result.ToJsonString(), rows, skipped);
    }

    static JsonArray Array(List<string> items) => new(items.Select(i => (JsonNode)JsonValue.Create(i)!).ToArray());

    static bool Changed(JsonNode? current, List<string> wanted) =>
        current is not JsonArray a || !a.Select(n => n is JsonValue v && v.TryGetValue<string>(out var t) ? t : null).SequenceEqual(wanted);

    /// <summary>The strings of a list part, each kept only when <paramref name="ok"/>, once and up to <paramref name="max"/>; null when the part isn't there.</summary>
    static List<string>? Strings(JsonNode? node, string part, List<ProfileSkip> skipped, int max, Func<string, bool> ok, IEqualityComparer<string> same)
    {
        if (node is null) return null;
        if (node is not JsonArray a) { skipped.Add(new(part, Txt.ProfileStartUnknown)); return null; }
        var list = new List<string>();
        foreach (var n in a)
        {
            var text = n is JsonValue v && v.TryGetValue<string>(out var t) ? t : null;
            if (text is null || !ok(text)) { skipped.Add(new(part, Txt.ProfileStartDropped(text ?? "?"))); continue; }
            if (list.Contains(text, same)) continue;
            if (list.Count >= max) { skipped.Add(new(part, Txt.ProfileStartTooMany(max))); break; }
            list.Add(text);
        }
        return list;
    }

    static readonly string[] GameLaunchers = ["steam:", "epic:", "ea:", "ubisoft:", "riot:", "gog:", "xbox:", "battlenet:", "rockstar:", "minecraft:", "added:"];

    /// <summary>
    /// A pin KOS Start keeps: an app (its id or name), or a game as "game:" and its library id ("game:steam:730") of a launcher KOS
    /// knows (StartCore's GamePinOk). KOS Start shows a game pin only while KOS Engine's library has the game.
    /// </summary>
    public static bool UsablePin(string pin) =>
        pin.Length is > 0 and <= MaxPinLength && !pin.Any(char.IsControl)
        && (!pin.StartsWith("game:", StringComparison.Ordinal) || GameLaunchers.Any(l => pin.Length > 5 + l.Length && pin.AsSpan(5).StartsWith(l, StringComparison.Ordinal)));

    /// <summary>One of Windows' folders by name, or a full path on a drive letter: never relative, never a share or device path (as KOS Start).</summary>
    public static bool UsableFolder(string folder) =>
        FolderNames.Contains(folder) || folder.Length is >= 3 and < 1024 && char.IsAsciiLetter(folder[0]) && folder[1] == ':' && folder[2] is '\\' or '/'
        && !folder.Any(char.IsControl) && folder.IndexOf(':', 2) < 0 && !folder.Split('\\', '/').Contains("..");

    sealed class FolderComparer : IEqualityComparer<string>
    {
        public static readonly FolderComparer Instance = new();
        static string Key(string f) { var k = f.Replace('/', '\\').ToLowerInvariant(); while (k.Length > 3 && k.EndsWith('\\')) k = k[..^1]; return k; }
        public bool Equals(string? a, string? b) => a is not null && b is not null && Key(a) == Key(b);
        public int GetHashCode(string s) => Key(s).GetHashCode();
    }
}

/// <summary>
/// The Stream Deck's part: name, program, arguments and icon of each button, never its id. Each button is checked as the toolbox checks one
/// before saving and the engine before running (<see cref="PhoneDeck.Problem"/>), and comes in <see cref="DeckButton.Unconfirmed"/>: the
/// engine doesn't send it to the phone or run it until the user saves it on the Phone page.
/// </summary>
public static class DeckProfile
{
    public static List<string> Export(PhoneApiState state) =>
        state.Deck.Select(b => JsonSerializer.Serialize(new DeckButton { Name = b.Name, Path = b.Path, Arguments = b.Arguments, Icon = b.Icon }, KosJson.Default.DeckButton)).ToList();

    /// <summary>The buttons to add (unconfirmed, without an id yet) and what was left out.</summary>
    public static (List<DeckButton> Add, List<ProfileSkip> Skipped) Plan(IEnumerable<string> items, IReadOnlyList<DeckButton> current)
    {
        var add = new List<DeckButton>();
        var skipped = new List<ProfileSkip>();
        foreach (var json in items)
        {
            DeckButton? b;
            try { b = JsonSerializer.Deserialize(json, KosJson.Default.DeckButton); }
            catch (JsonException) { b = null; }
            if (b is null || b.Name is null || b.Path is null || b.Arguments is null) { skipped.Add(new(Txt.ProfileDeckHeader, Txt.ProfileItemBad("deck"))); continue; }
            var button = new DeckButton { Name = b.Name.Trim(), Path = b.Path.Trim(), Arguments = b.Arguments.Trim(), Icon = b.Icon, Unconfirmed = true };
            if (PhoneDeck.Problem(button) is { } problem) { skipped.Add(new(button.Name.Length > 0 ? button.Name : "?", problem)); continue; }
            if (current.Concat(add).Any(x => string.Equals(x.Path, button.Path, StringComparison.OrdinalIgnoreCase) && x.Arguments == button.Arguments))
            { skipped.Add(new(button.Name, Txt.ProfileDeckAlready)); continue; }
            if (current.Count + add.Count >= PhoneDeck.MaxButtons) { skipped.Add(new(button.Name, Txt.ProfileDeckFull(PhoneDeck.MaxButtons))); continue; }
            add.Add(button);
        }
        return (add, skipped);
    }
}

/// <summary>KOS Equalizer's part: its profiles, one per name. On import each is checked as KOS Equalizer checks a profile before playing it
/// (<see cref="EqSettingsFile.Problem"/>) and added to every device KOS Equalizer knows that has no profile by that name; nothing is played.</summary>
public static class EqualizerProfile
{
    public const int MaxName = 60;

    public static List<string> Export(EqConfig config) =>
        config.Devices.SelectMany(d => d.Profiles).GroupBy(p => p.Name, StringComparer.Ordinal).Select(g => JsonSerializer.Serialize(g.First(), KosJson.Default.EqProfile)).ToList();

    /// <summary>The profiles to add, the devices each goes to, and what was left out.</summary>
    public static (List<(EqProfile Profile, int Devices)> Add, List<ProfileSkip> Skipped) Plan(IEnumerable<string> items, EqConfig config)
    {
        var add = new List<(EqProfile, int)>();
        var skipped = new List<ProfileSkip>();
        foreach (var json in items)
        {
            EqProfile? p;
            try { p = JsonSerializer.Deserialize(json, KosJson.Default.EqProfile); }
            catch (JsonException) { p = null; }
            if (p?.Name is null || p.Bands is null || p.Bands.Any(b => b is null)) { skipped.Add(new(Txt.ProfileEqHeader, Txt.ProfileItemBad("equalizer"))); continue; }
            p.Name = p.Name.Trim();
            if (p.Name.Length is 0 or > MaxName || p.Name.Any(char.IsControl)) { skipped.Add(new("?", Txt.ProfileEqBadName(MaxName))); continue; }
            if (EqSettingsFile.Problem(p) is { } problem) { skipped.Add(new(p.Name, problem)); continue; }
            if (config.Devices.Count == 0) { skipped.Add(new(p.Name, Txt.ProfileEqNoDevice)); continue; }
            var devices = config.Devices.Count(d => d.Find(p.Name) is null);
            if (devices == 0 || add.Any(a => a.Item1.Name == p.Name)) { skipped.Add(new(p.Name, Txt.ProfileEqAlready)); continue; }
            add.Add((p, devices));
        }
        return (add, skipped);
    }

    /// <summary>Adds the planned profiles to <paramref name="config"/> (each to the devices without one by that name); returns how many were added.</summary>
    public static int Add(EqConfig config, IEnumerable<EqProfile> profiles)
    {
        var added = 0;
        foreach (var p in profiles)
            foreach (var d in config.Devices.Where(d => d.Find(p.Name) is null))
            {
                d.Profiles.Add(JsonSerializer.Deserialize(JsonSerializer.Serialize(p, KosJson.Default.EqProfile), KosJson.Default.EqProfile)!); // a copy each
                added++;
            }
        return added;
    }
}
