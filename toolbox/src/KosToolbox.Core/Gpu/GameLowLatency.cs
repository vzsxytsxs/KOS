using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Gpu;

/// <summary>The NVIDIA Control Panel's Low Latency Mode for one program. Default = KOS (or the user) set nothing: the global setting holds.</summary>
public enum LowLatency { Default, On, Ultra }

/// <summary>What the driver had before KOS changed a program's low latency mode, so Default puts it back (nvidia-low-latency.json).</summary>
public sealed class LowLatencyFile
{
    public Dictionary<string, LowLatencyEntry> Programs { get; set; } = new();
}

public sealed class LowLatencyEntry
{
    public LowLatency Set { get; set; }
    /// <summary>KOS made the program's driver profile: it goes with the setting when nothing else is in it.</summary>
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

    /// <summary>The driver, as this needs it; the tests hand in another.</summary>
    internal interface IDriver
    {
        /// <summary>The settings among <paramref name="ids"/> the program's profile holds itself; null = no profile names the program.</summary>
        Dictionary<uint, uint>? Read(string program, uint[] ids);
        /// <summary>Writes (null = back to the driver's default) and saves; makes the profile when there is none. Whether it made it.</summary>
        bool Write(string program, IReadOnlyDictionary<uint, uint?> values);
        /// <summary>The settings among <paramref name="ids"/> this driver doesn't take; nothing is saved to find out.</summary>
        IReadOnlySet<uint> Refused(uint[] ids);
        /// <summary>Deletes the program's profile when it is a user's and nothing is set in it.</summary>
        void DeleteIfEmpty(string program);
    }

    public static string FilePath => Path.Combine(GovernorFanCurve.Directory, "nvidia-low-latency.json");

    /// <summary>A file that can't be trusted is an error, not an empty one: what the driver had before would be lost.</summary>
    static LowLatencyFile Load() => !File.Exists(FilePath) ? new() : GovernorFanCurve.Problem(FilePath) is { } problem ? throw new InvalidOperationException(problem) : JsonFile.Load(FilePath, KosJson.Default.LowLatencyFile) ?? new();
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
        driver.Read(program, Ids) is not { } own || own.GetValueOrDefault(PreRendered) != 1 ? LowLatency.Default
        : own.GetValueOrDefault(UltraEnabled) == 1 ? LowLatency.Ultra : LowLatency.On;

    /// <summary>Sets the mode, or with Default puts back what was there. Throws with the reason when the driver refuses or reads something else back.</summary>
    public static void Set(string program, LowLatency mode) => Set(program, mode, Nvidia.Instance, Load, Save);

    internal static void Set(string program, LowLatency mode, IDriver driver, Func<LowLatencyFile> load, Action<LowLatencyFile> save)
    {
        var key = GamemodeGpu.GameKey(program);
        var file = load();
        var entry = file.Programs.GetValueOrDefault(key);
        var own = driver.Read(program, Ids);
        if (mode == LowLatency.Default)
        {
            if (own is not null)
            {
                // Only what is still as KOS left it; without a record (set in NVIDIA's own panel) the mode is simply taken off.
                var left = Values(entry?.Set ?? Read(program, driver));
                var back = Ids.Where(id => own.TryGetValue(id, out var v) && v == left[id])
                    .ToDictionary(id => id, id => entry?.Before.TryGetValue(id, out var was) == true ? was : (uint?)null);
                if (back.Count > 0) driver.Write(program, back);
                var now = driver.Read(program, Ids) ?? new();
                if (back.Any(b => (now.TryGetValue(b.Key, out var v) ? v : (uint?)null) != b.Value)) throw new InvalidOperationException(Text.Txt.GameLowLatencyNotKept);
                if (entry?.ProfileCreated == true) driver.DeleteIfEmpty(program);
            }
            if (file.Programs.Remove(key)) save(file);
            return;
        }
        if (!Offers(driver).Contains(mode)) throw new InvalidOperationException(Text.Txt.GameLowLatencyRefused);
        var refused = driver.Refused(Ids);
        var want = Values(mode).Where(v => !refused.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);
        var first = entry is null;
        entry ??= new LowLatencyEntry { Before = own ?? new(), ProfileCreated = own is null };
        entry.Set = mode;
        file.Programs[key] = entry;
        save(file); // before the driver: what was there is never lost
        try { driver.Write(program, want.ToDictionary(v => v.Key, v => (uint?)v.Value)); }
        catch (InvalidOperationException) when (first)
        {
            // Nothing was set: no profile and no record are left behind.
            if (entry.ProfileCreated && driver.Read(program, Ids) is not null) driver.DeleteIfEmpty(program);
            file.Programs.Remove(key);
            save(file);
            throw;
        }
        var read = driver.Read(program, Ids);
        if (read is null || want.Any(w => !read.TryGetValue(w.Key, out var v) || v != w.Value)) throw new InvalidOperationException(Text.Txt.GameLowLatencyNotKept);
    }

    sealed class Nvidia : IDriver
    {
        public static readonly Nvidia Instance = new();

        static DrsProfile? Find(DrsSession s, string program) =>
            Nvapi.DrsFindApplication(s.Handle, FileName(program)) is { } f ? new DrsProfile(f.Profile, f.ProfileName, f.Predefined, false) : null;
        static string FileName(string program) => program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? program : program + ".exe";

        public Dictionary<uint, uint>? Read(string program, uint[] ids)
        {
            using var s = DriverSettings.Open();
            return Find(s, program) is not { } p ? null : DriverSettings.Stored(s, p).Values.Where(v => ids.Contains(v.Id) && v.Type == DrsType.Dword && v.Location == 0).ToDictionary(v => v.Id, v => v.Dword);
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
