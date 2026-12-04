using System.Text.Json;

namespace KosGovernor.Core;

/// <summary>
/// The Governor section of a .kosprofile: every profile as the Governor's own export writes one (with the masks its rules use), and
/// on import each added the way the Governor's own import adds one (<see cref="ConfigStore.Import"/>: masks merged, the name made
/// unique, the whole configuration validated against this PC's processors). Programs a profile would open (On enable / On disable,
/// and opening them on automatic gamemode) are left out: a profile from a file never starts programs. Rules that end or pause
/// programs are kept and listed in the preview. Hotkeys, the game list and the other settings stay this PC's.
/// </summary>
public static class ProfileTransfer
{
    /// <summary>One profile of the file: the name it gets here, what it holds, what was left out, or why it can't be added.</summary>
    public sealed record Item(string Name, int Rules, int Masks, IReadOnlyList<string> EndsOrPauses, IReadOnlyList<string> DroppedPrograms, string? Problem);

    public static List<string> ExportAll(GovernorConfig config) => config.Profiles.Select(p => ConfigStore.Export(config, p)).ToList();

    /// <summary>The configuration with the file's profiles added (a copy: <paramref name="current"/> isn't changed) and one item per profile.</summary>
    public static (GovernorConfig Result, List<Item> Items) Plan(GovernorConfig current, IEnumerable<string> profiles)
    {
        var result = Clone(current);
        var items = new List<Item>();
        foreach (var json in profiles)
        {
            ConfigStore.ProfileFile? file;
            try { file = JsonSerializer.Deserialize(json, GovernorJson.Default.ProfileFile); }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException) { items.Add(new("?", 0, 0, [], [], ex.Message)); continue; }
            if (file?.Profile is not { } p) { items.Add(new("?", 0, 0, [], [], "The profile is empty.")); continue; }
            var name = string.IsNullOrWhiteSpace(p.Name) ? "?" : p.Name.Trim();
            var dropped = p.OnEnable.Start.Concat(p.OnDisable.Start).Select(s => Path.GetFileName(s.Path ?? "")).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            p.OnEnable.Start.Clear();
            p.OnDisable.Start.Clear();
            p.AutoOpensPrograms = false;
            var ends = Validation.AllRules(p).OfType<ProcessRule>().Where(r => r.Action is RuleAction.Terminate or RuleAction.Suspend)
                .Select(r => r.Exe).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            try
            {
                // Import validates a copy of its own before changing result; a profile that fails leaves result as it was
                var added = ConfigStore.Import(result, JsonSerializer.Serialize(file, GovernorJson.Default.ProfileFile));
                items.Add(new(added.Name, p.Rules.Count + p.OnEnable.Rules.Count + p.OnDisable.Rules.Count, file.Masks.Count, ends, dropped, null));
            }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException or ArgumentException) { items.Add(new(name, 0, 0, ends, dropped, ex.Message)); }
        }
        return (result, items);
    }

    static GovernorConfig Clone(GovernorConfig c) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(c, GovernorJson.Default.GovernorConfig), GovernorJson.Default.GovernorConfig)!;
}
