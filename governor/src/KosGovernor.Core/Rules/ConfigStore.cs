using KosToolbox.Core.Persistence;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KosGovernor.Core;

/// <summary>
/// config.json in %ProgramData%\TheKOS\Governor. The engine applies the rules as administrator (including "Terminate" and
/// gamemode programs), so the folder only accepts writes from administrators: it is created protected, and an existing folder
/// that is a link or is not owned by SYSTEM/Administrators is refused, without rewriting the ACL.
/// </summary>
public static class ConfigStore
{
    public static JsonSerializerOptions Json => GovernorJson.Default.Options;

    public static string Root { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TheKOS");
    public static string Directory => Path.Combine(Root, "Governor");
    public static string FilePath => Path.Combine(Directory, "config.json");

    /// <summary>No file: default configuration. Unreadable file or suspicious folder: throws with the reason.</summary>
    public static GovernorConfig Load()
    {
        if (FolderProblem() is { } problem) throw new InvalidOperationException(problem);
        if (!File.Exists(FilePath)) return new GovernorConfig();
        if (OwnerProblem(FilePath) is { } owner) throw new InvalidOperationException(owner);
        var config = JsonSerializer.Deserialize(File.ReadAllText(FilePath), GovernorJson.Default.GovernorConfig) ?? new GovernorConfig();
        if (config.Profiles.Count == 0) config.Profiles.Add(new Profile());
        DropBrokenHolds(config);
        return Migrate(config);
    }

    /// <summary>A program held back during games that may not be anymore (KOS learned what it is, or the file was edited) leaves with the load:
    /// every save checks the whole file, so two of them would lock it, each deletion refused because of the other.</summary>
    internal static void DropBrokenHolds(GovernorConfig config)
    {
        foreach (var p in config.Profiles)
            foreach (var list in new[] { p.Rules, p.OnEnable.Rules, p.OnDisable.Rules })
                if (list.RemoveAll(r => r.UndoAtEnd && (list != p.OnEnable.Rules || Validation.HeldProblem(r) is not null)) is > 0 and var n)
                    Log.Warn($"{p.Name}: {n} rule(s) that hold a program back during games were left out: they can't be used anymore.");
    }

    /// <summary>
    /// Files from earlier versions: v2 changed the engine's default interval from 2 s to 3 s (a chosen value stays); v3 adds
    /// the KOS default rules for programs that have no rule yet; v4 moves the old default hotkeys Ctrl+Alt+G and Ctrl+Alt+K to
    /// Ctrl+Shift+G and Ctrl+Shift+K (a key the user chose stays).
    /// </summary>
    internal static GovernorConfig Migrate(GovernorConfig config)
    {
        if (config.Version < 2)
        {
            if (config.General.EngineIntervalMs == 2000) config.General.EngineIntervalMs = 3000;
            config.Version = 2;
        }
        if (config.Version < 3)
        {
            foreach (var p in config.Profiles) DefaultRules.AddMissing(p);
            config.Version = 3;
        }
        if (config.Version < 4)
        {
            // Ctrl+Alt is AltGr on many layouts, so the old defaults ate a character. Only the exact old default moves, and only to a key
            // no other KOS feature has (one the user gave the new key to stays theirs: then this one keeps the old key).
            MoveOldDefault(config, config.Hotkey, 0x47, "gamemode");
            MoveOldDefault(config, config.KillswitchHotkey, 0x4B, "killswitch");
            config.Version = 4;
        }
        // The killswitch came later than the gamemode hotkey: a gamemode hotkey that was already the killswitch's keeps it, the killswitch moves
        // (never to Ctrl+Alt, AltGr).
        if (config.KillswitchHotkey.Modifiers == config.Hotkey.Modifiers && config.KillswitchHotkey.Key == config.Hotkey.Key)
            config.KillswitchHotkey = Hotkeys.FirstFree(config, [new Hotkey { Key = 0x4B }, new Hotkey { Modifiers = Hotkey.Alt | Hotkey.Shift, Key = 0x4B }], "killswitch")
                ?? new Hotkey { Modifiers = Hotkey.Alt | Hotkey.Shift, Key = 0x4B };
        ScreenshotSettings.Migrate(config); // the screenshots came later still: their keys move aside, never the user's
        ReplaySettings.Migrate(config); // and the instant replay after them
        QuickPanelSettings.Migrate(config); // then the quick panel
        return config;
    }

    static void MoveOldDefault(GovernorConfig config, Hotkey key, uint vk, string id)
    {
        var moved = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = vk };
        if (key.Modifiers == (Hotkey.Ctrl | Hotkey.Alt) && key.Key == vk && !Hotkeys.TakenElsewhere(config, moved, id)) key.Modifiers = moved.Modifiers;
    }

    public static DateTime Stamp => File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;

    /// <summary>Validates everything, writes atomically and notifies the engine.</summary>
    public static void Save(GovernorConfig config)
    {
        if (Validation.Problems(config, CpuTopology.Current).FirstOrDefault() is { } problem) throw new InvalidOperationException(problem);
        PrepareDirectory();
        var tmp = FilePath + ".tmp";
        File.Delete(tmp); // an old .tmp could be a hard link to another file
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, GovernorJson.Default.GovernorConfig));
        File.Move(tmp, FilePath, overwrite: true);
        Names.Signal(Names.Reload);
    }

    /// <summary>Makes profile <paramref name="index"/> the active one (tray menu, phone API); null when done, otherwise why not.</summary>
    public static string? SetActiveProfile(int index)
    {
        try
        {
            var config = Load();
            if (index < 0 || index >= config.Profiles.Count) return $"there is no profile {index}.";
            if (config.ActiveProfile == index) return null;
            config.ActiveProfile = index;
            Save(config);
            return null;
        }
        catch (Exception ex) // the tray and the phone API go on whatever failed
        {
            Log.Error("Switching the profile failed", ex);
            return ex.Message;
        }
    }

    internal static void PrepareDirectory() => AdminFolder.Prepare(Root, Directory);

    /// <summary>Null if the root and the folder are not links and the folder (when it exists) belongs to SYSTEM, Administrators or TrustedInstaller.</summary>
    public static string? FolderProblem() => AdminFolder.Problem(Root, Directory);

    internal static string? OwnerProblem(string path) => AdminFolder.OwnerProblem(path);

    // ---------- exported profile ----------

    public sealed class ProfileFile
    {
        public Profile Profile { get; set; } = new();
        /// <summary>The masks the profile's rules use.</summary>
        public List<CpuMask> Masks { get; set; } = new();
    }

    public static string Export(GovernorConfig config, Profile profile)
    {
        var used = Validation.AllRules(profile).SelectMany(r => new[] { r.Affinity, r.CpuSets })
            .Where(s => s?.StartsWith(CpuSpec.MaskPrefix, StringComparison.Ordinal) == true).Select(s => s![CpuSpec.MaskPrefix.Length..]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return JsonSerializer.Serialize(new ProfileFile { Profile = profile, Masks = config.Masks.Where(m => used.Contains(m.Name)).ToList() }, GovernorJson.Default.ProfileFile);
    }

    /// <summary>Reads an exported profile and merges it into the configuration (name made unique; missing masks are created). Validates before touching anything.</summary>
    public static Profile Import(GovernorConfig config, string json)
    {
        var file = JsonSerializer.Deserialize(json, GovernorJson.Default.ProfileFile) ?? throw new InvalidOperationException(KosToolbox.Core.Text.Txt.EngFileEmpty);
        var copy = JsonSerializer.Deserialize(JsonSerializer.Serialize(config, GovernorJson.Default.GovernorConfig), GovernorJson.Default.GovernorConfig)!;
        foreach (var m in file.Masks)
        {
            var existing = copy.Masks.FirstOrDefault(x => x.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase));
            if (existing is null) copy.Masks.Add(m);
            else if (existing.Cpus != m.Cpus) throw new InvalidOperationException(KosToolbox.Core.Text.Txt.EngFileMaskDiffers(m.Name, m.Cpus, existing.Cpus));
        }
        var profile = file.Profile;
        var baseName = string.IsNullOrWhiteSpace(profile.Name) ? "Imported" : profile.Name.Trim();
        profile.Name = baseName;
        for (var i = 2; copy.Profiles.Any(p => p.Name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase)); i++) profile.Name = $"{baseName} ({i})";
        copy.Profiles.Add(profile);
        if (Validation.Problems(copy, CpuTopology.Current).FirstOrDefault() is { } problem) throw new InvalidOperationException(problem);
        config.Masks = copy.Masks;
        config.Profiles.Add(profile);
        return profile;
    }

    // ---------- old toolbox rules ----------

    sealed class ToolboxRule
    {
        public string Exe { get; set; } = "";
        public string? Priority { get; set; }
        public string? Cpus { get; set; }
    }

    /// <summary>Rules from the toolbox's Processes page (%LocalAppData%\KOS\Toolbox\process-rules.json), for the first launch.</summary>
    public static List<ProcessRule> FromToolbox(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            return (JsonSerializer.Deserialize<List<ToolboxRule>>(File.ReadAllText(path)) ?? new())
                .Where(r => r.Exe.Length > 0)
                .Select(r => new ProcessRule
                {
                    Exe = r.Exe,
                    Priority = Enum.TryParse<CpuPriority>(r.Priority, out var p) ? p : null,
                    Affinity = string.IsNullOrWhiteSpace(r.Cpus) ? null : r.Cpus,
                })
                .Where(r => !r.IsEmpty).ToList();
        }
        catch (Exception ex) { Log.Warn($"Toolbox rules in {path} weren't imported: {ex.Message}"); return new(); }
    }
}
