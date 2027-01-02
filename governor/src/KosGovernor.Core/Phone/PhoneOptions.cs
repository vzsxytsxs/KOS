namespace KosGovernor.Core;

/// <summary>
/// The gamemode and thread director options the phone may change (docs/phone-api.md): a closed list of names, each with its own getter
/// and setter on the active profile (no reflection: the Native AOT engine runs it). A change goes the way KOS Governor's own does: the
/// config is read, changed and saved through <see cref="ConfigStore.Save"/>, which validates it (Validation) and wakes the engine.
/// What gamemode then changes on the system is journaled and undone as always (GamemodeSystemState).
/// </summary>
public static class PhoneOptions
{
    sealed record Option(string Key, Func<GovernorConfig, int> Get, Action<GovernorConfig, int> Set, int Min = 0, int Max = 1, Func<GamemodeSystemSettings, int>? Effective = null);

    static int B(bool v) => v ? 1 : 0;

    static Option Sys(string key, Func<GamemodeSystemSettings, bool> get, Action<GamemodeSystemSettings, bool> set) =>
        new(key, c => B(get(c.Active.System)), (c, v) => set(c.Active.System, v == 1), Effective: s => B(get(s)));

    static readonly Option[] All =
    [
        new("autoGamemode", c => B(c.AutoGamemode.Enabled), (c, v) => c.AutoGamemode.Enabled = v == 1),
        new("stopWindowsUpdate", c => B(c.HoldUpdates), (c, v) => c.HoldUpdates = v == 1), // the key from when it was the profile's
        Sys("stopSearch", s => s.StopSearch, (s, v) => s.StopSearch = v),
        Sys("transparencyOff", s => s.TransparencyOff, (s, v) => s.TransparencyOff = v),
        Sys("cStatesOff", s => s.CStatesOff, (s, v) => s.CStatesOff = v),
        Sys("cleanMemory", s => s.CleanMemory, (s, v) => s.CleanMemory = v),
        Sys("keepAwake", s => s.KeepAwake, (s, v) => s.KeepAwake = v),
        Sys("wifiLowLatency", s => s.WifiLowLatency, (s, v) => s.WifiLowLatency = v),
        Sys("restrainBackground", s => s.RestrainBackground, (s, v) => s.RestrainBackground = v),
        Sys("lowLatencyAudio", s => s.LowLatencyAudio, (s, v) => s.LowLatencyAudio = v),
        Sys("dwmMmcss", s => s.DwmMmcss, (s, v) => s.DwmMmcss = v),
        Sys("backgroundEfficiency", s => s.BackgroundEfficiency, (s, v) => s.BackgroundEfficiency = v),
        Sys("threadDirector", s => s.ThreadDirector, (s, v) => s.ThreadDirector = v),
        new("heavyThreads", c => c.Active.System.HeavyThreads, (c, v) => c.Active.System.HeavyThreads = v, 0, 4, s => s.HeavyThreads),
        Sys("moveBackground", s => s.MoveBackground, (s, v) => s.MoveBackground = v),
        Sys("normalizePriorities", s => s.NormalizePriorities, (s, v) => s.NormalizePriorities = v),
        Sys("avoidInterrupts", s => s.AvoidInterrupts, (s, v) => s.AvoidInterrupts = v),
    ];

    public static IEnumerable<string> Keys => All.Select(o => o.Key);

    /// <summary>Each option's group, name and explanation from Txt, as KOS Governor's Gamemode page shows them (sent in "hello"), in the language of the moment.</summary>
    public static PhoneOptionText[] Texts => KosToolbox.Core.Text.Txt.GamemodeOptions
        .Select(t => new PhoneOptionText { Key = t.Key, Group = t.Group, Name = t.Name, Help = t.Help }).ToArray();

    /// <summary>The options as saved in the active profile (key → 0/1, or the number).</summary>
    public static Dictionary<string, int> Read(GovernorConfig config) => All.ToDictionary(o => o.Key, o => o.Get(config));

    /// <summary>The options turned on in the profile that the engine holds off right now (anti-cheat compatibility: docs/anticheat.md).</summary>
    public static string[] Held(GovernorConfig config, GamemodeSystemSettings effective) =>
        All.Where(o => o.Effective is { } e && o.Get(config) != e(effective)).Select(o => o.Key).ToArray();

    /// <summary>
    /// Changes <paramref name="key"/> to <paramref name="value"/> in <paramref name="config"/>; null when done, otherwise why not. Only a key
    /// of the list and a value in its range are taken; the caller saves through <see cref="ConfigStore.Save"/> (which validates the whole config).
    /// </summary>
    public static string? Apply(GovernorConfig config, string? key, int? value)
    {
        var option = All.FirstOrDefault(o => string.Equals(o.Key, key, StringComparison.Ordinal));
        if (option is null) return "not an option the phone may change";
        if (value is not { } v || v < option.Min || v > option.Max) return $"{option.Key} takes {option.Min} to {option.Max}";
        option.Set(config, v);
        return null;
    }

    /// <summary>Reads the config, changes one option and saves it (validated; the engine reloads it). Null when done, otherwise why not.</summary>
    public static string? Set(string? key, int? value)
    {
        try
        {
            var config = ConfigStore.Load();
            if (Apply(config, key, value) is { } problem) return problem;
            ConfigStore.Save(config);
            return null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return ex.Message;
        }
    }
}
