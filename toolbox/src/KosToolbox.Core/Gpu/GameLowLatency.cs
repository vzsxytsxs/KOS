using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Gpu;

/// <summary>The NVIDIA Control Panel's Low Latency Mode for one program. Default = KOS (or the user) set nothing: the global setting holds.</summary>
public enum LowLatency { Default, On, Ultra }

/// <summary>What the driver had before KOS changed a program's low latency mode, so Default puts it back (nvidia-low-latency.json).</summary>
public sealed class LowLatencyFile
{
    /// <summary>By driver profile, which can hold several programs.</summary>
    public Dictionary<string, LowLatencyEntry> Profiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class LowLatencyEntry
{
    /// <summary>KOS made the driver profile: it goes with the setting when nothing else is in it.</summary>
    public bool ProfileCreated { get; set; }
    /// <summary>The profile's own values before (setting id → value); one that isn't here had none of its own.</summary>
    public Dictionary<uint, uint> Before { get; set; } = new();
}

/// <summary>
/// The driver's low latency mode in a program's driver profile, written with the same calls as the Driver settings page (<see cref="DriverSettings"/>) and read
/// back. Ultra needs two settings that not every driver takes from another program (the one this was tried on answers "setting not found" for both): it is offered
/// only where it does (<see cref="Offers"/>). The driver applies the mode to DirectX 9 and 11 games; in DirectX 12 and Vulkan the game decides its own queue. The driver finds the profile by the
/// program's file name, so every program with that name gets it.
/// </summary>
public static class GameLowLatency
{
    // The ids and values of NVIDIA Profile Inspector's list (CustomSettingNames.xml): Maximum Pre-Rendered Frames, Ultra Low Latency - Enabled, Ultra Low Latency - CPL State.
    internal const uint PreRendered = 0x007BA09E, UltraEnabled = 0x10835000, PanelState = 0x0005F543;
    static readonly uint[] Ids = [PreRendered, UltraEnabled, PanelState];

    static Dictionary<uint, uint> Values(LowLatency mode) => mode == LowLatency.Ultra
        ? new() { [PreRendered] = 1, [UltraEnabled] = 1, [PanelState] = 2 } : new() { [PreRendered] = 1, [UltraEnabled] = 0, [PanelState] = 1 };
    /// <summary>A value one of the two modes sets; any other is the user's own.</summary>
    static bool OfAMode(uint id, uint value) => Values(LowLatency.On)[id] == value || Values(LowLatency.Ultra)[id] == value;

    /// <summary>The driver profile that names a program, and the settings asked for that it holds itself (one NVIDIA ships in it isn't among them).</summary>
    internal sealed record Held(string Profile, Dictionary<uint, uint> Own);

    /// <summary>The driver, as this needs it; the tests hand in another.</summary>
    internal interface IDriver
    {
        /// <summary>null = no profile names the program.</summary>
        Held? Read(string program, uint[] ids);
        /// <summary>Writes (null = back to the driver's default) and saves; makes the profile when there is none. Whether it made it.</summary>
        bool Write(string program, IReadOnlyDictionary<uint, uint?> values);
        /// <summary>The settings among <paramref name="ids"/> this driver doesn't take; nothing is saved to find out.</summary>
        IReadOnlySet<uint> Refused(uint[] ids);
        /// <summary>Deletes the program's profile when it is a user's and nothing is set in it.</summary>
        void DeleteIfEmpty(string program);
    }

    public static string FilePath => Path.Combine(GovernorFanCurve.Directory, "nvidia-low-latency.json");

    static LowLatencyFile Load() => File.Exists(FilePath) && GovernorFanCurve.Problem(FilePath) is { } problem ? throw new InvalidOperationException(problem) : Load(FilePath);

    /// <summary>A file that can't be read is an error, not an empty one: the next save would lose what the driver had before.</summary>
    internal static LowLatencyFile Load(string path)
    {
        if (!File.Exists(path)) return new();
        try
        {
            var file = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllText(path), KosJson.Default.LowLatencyFile);
            return new() { Profiles = new((file ?? throw new System.Text.Json.JsonException("null")).Profiles, StringComparer.OrdinalIgnoreCase) };
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(Text.Txt.GameLowLatencyJournal(path), ex);
        }
    }
    static void Save(LowLatencyFile file)
    {
        GpuTuner.PrepareDirectory(GovernorFanCurve.Directory);
        File.Delete(FilePath + ".tmp"); // an old .tmp could be a hard link to another file
        JsonFile.Save(FilePath, file, KosJson.Default.LowLatencyFile);
    }

    /// <summary>The modes this driver takes, Default first; empty when it takes none.</summary>
    public static IReadOnlyList<LowLatency> Offers() => Offers(Nvidia.Instance);
    internal static IReadOnlyList<LowLatency> Offers(IDriver driver)
    {
        var refused = driver.Refused(Ids);
        return refused.Contains(PreRendered) ? [] : refused.Contains(UltraEnabled) ? [LowLatency.Default, LowLatency.On] : [LowLatency.Default, LowLatency.On, LowLatency.Ultra];
    }

    /// <summary>What the driver has for the program now, whoever set it.</summary>
    public static LowLatency Read(string program) => Read(program, Nvidia.Instance);
    internal static LowLatency Read(string program, IDriver driver) =>
        driver.Read(program, Ids)?.Own is not { } own || own.GetValueOrDefault(PreRendered) != 1 ? LowLatency.Default
        : own.GetValueOrDefault(UltraEnabled) == 1 ? LowLatency.Ultra : LowLatency.On;

    /// <summary>Sets the mode, or with Default puts back what was there. Throws with the reason when the driver refuses or reads something else back.</summary>
    public static void Set(string program, LowLatency mode) { lock (Changing) Set(program, mode, Nvidia.Instance, Load, Save); }
    static readonly object Changing = new(); // two games' pages: each reads the journal, then saves it

    internal static void Set(string program, LowLatency mode, IDriver driver, Func<LowLatencyFile> load, Action<LowLatencyFile> save)
    {
        var file = load();
        var held = driver.Read(program, Ids);
        // A profile made for a program is named after its file (DriverSettings.ProfileForProgram).
        var key = held?.Profile ?? (program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? program : program + ".exe");
        var entry = file.Profiles.GetValueOrDefault(key);
        if (mode == LowLatency.Default)
        {
            if (held is not null)
            {
                // Only what is still a mode's; without a record (set in NVIDIA's own panel) the mode is simply taken off.
                var back = held.Own.Where(v => OfAMode(v.Key, v.Value)).ToDictionary(v => v.Key, v => entry?.Before.TryGetValue(v.Key, out var was) == true ? was : (uint?)null);
                var write = back.Where(b => b.Value != held.Own[b.Key]).ToDictionary(); // one already so isn't written: the driver may refuse even that
                if (write.Count > 0) driver.Write(program, write);
                var now = driver.Read(program, Ids)?.Own ?? new();
                if (back.Any(b => (now.TryGetValue(b.Key, out var v) ? v : (uint?)null) != b.Value)) throw new InvalidOperationException(Text.Txt.GameLowLatencyNotKept);
                if (entry?.ProfileCreated == true) driver.DeleteIfEmpty(program);
            }
            if (file.Profiles.Remove(key)) save(file);
            return;
        }
        var refused = driver.Refused(Ids);
        if (!Offers(driver).Contains(mode)) throw new InvalidOperationException(Text.Txt.GameLowLatencyRefused);
        // Ultra from NVIDIA's own panel, on a driver that doesn't let KOS change its settings: it would stay, and couldn't be put back once taken off.
        if (mode == LowLatency.On && refused.Contains(UltraEnabled) && Read(program, driver) == LowLatency.Ultra) throw new InvalidOperationException(Text.Txt.GameLowLatencyPanel);
        var want = Values(mode).Where(v => !refused.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);
        var next = new LowLatencyEntry { ProfileCreated = held is null || entry?.ProfileCreated == true };
        // What KOS set keeps what was recorded for it; what the user set since then (or before the first change) is what goes back.
        foreach (var id in held is null ? [] : Ids)
            if ((entry is not null && held.Own.TryGetValue(id, out var v) && OfAMode(id, v) ? entry.Before : held.Own).TryGetValue(id, out var was)) next.Before[id] = was;
        file.Profiles[key] = next;
        save(file); // before the driver: what was there is never lost
        try { driver.Write(program, want.ToDictionary(v => v.Key, v => (uint?)v.Value)); }
        catch (InvalidOperationException) when (entry is null)
        {
            // Nothing was set: no profile and no record are left behind.
            if (held is null && driver.Read(program, Ids) is not null) driver.DeleteIfEmpty(program);
            file.Profiles.Remove(key);
            save(file);
            throw;
        }
        var read = driver.Read(program, Ids)?.Own;
        if (read is null || want.Any(w => !read.TryGetValue(w.Key, out var v) || v != w.Value) || Read(program, driver) != mode) throw new InvalidOperationException(Text.Txt.GameLowLatencyNotKept);
    }

    sealed class Nvidia : IDriver
    {
        public static readonly Nvidia Instance = new();

        static DrsProfile? Find(DrsSession s, string program) =>
            Nvapi.DrsFindApplication(s.Handle, FileName(program)) is { } f ? new DrsProfile(f.Profile, f.ProfileName, f.Predefined, false) : null;
        static string FileName(string program) => program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? program : program + ".exe";

        public Held? Read(string program, uint[] ids)
        {
            using var s = DriverSettings.Open();
            return Find(s, program) is not { } p ? null
                : new(p.Name, DriverSettings.Stored(s, p).Values.Where(v => ids.Contains(v.Id) && v.Type == DrsType.Dword && v.Location == 0 && !v.IsCurrentPredefined).ToDictionary(v => v.Id, v => v.Dword));
        }

        public bool Write(string program, IReadOnlyDictionary<uint, uint?> values)
        {
            using var s = DriverSettings.Open();
            var created = DriverSettings.ProfileForProgram(s, FileName(program)).Created;
            var p = Find(s, program) ?? throw new InvalidOperationException(Text.Txt.GameLowLatencyNotKept);
            foreach (var (id, value) in values)
                if (value is not { } v) DriverSettings.RestoreDefault(s, p, id);
                else if (DriverSettings.Set(s, p, id, false, v, null) != DrsWrite.Ok) throw new InvalidOperationException(Text.Txt.GameLowLatencyRefused); // nothing saved
            DriverSettings.Save(s);
            return created;
        }

        public IReadOnlySet<uint> Refused(uint[] ids) => DriverSettings.Unsupported(ids.Select(id => new DrsMeta(id, "", "", "", [], 0, false, false, false))).NotInDriver;

        public void DeleteIfEmpty(string program)
        {
            using var s = DriverSettings.Open();
            if (Find(s, program) is { Predefined: false } p && DriverSettings.Stored(s, p).Values.All(v => v.Location != 0)) DriverSettings.DeleteProfile(s, p);
        }
    }
}
