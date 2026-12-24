using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;

namespace KosToolbox.Core.Peripherals;

/// <summary>
/// Mouse settings KOS Engine writes while gamemode is on, chosen on the toolbox's Peripherals page. Volatile settings only
/// (live DPI, polling rate): nothing goes to onboard flash. gamemode-peripheral.json (toolbox → engine) sits next to gamemode-gpu.json in
/// the admin-only governor folder; gamemode-peripheral-state.json (engine only) keeps what each device had, to put it back.
/// It also carries <see cref="DockBattery"/>, the one peripheral setting the engine applies outside gamemode.
/// </summary>
public sealed class GamemodePeripheral
{
    public List<GamemodePeripheralEntry> Devices { get; set; } = new();
    /// <summary>Set by the engine: applying started and never finished (the PC may have crashed). Skipped until chosen again.</summary>
    public bool Suspended { get; set; }
    /// <summary>Not gamemode: the engine colors a Razer charging dock by the mouse battery (live only), all the time.</summary>
    public bool DockBattery { get; set; }
    /// <summary>Devices (VID &lt;&lt; 16 | PID) whose battery gets no tray icon from KOS Engine (the tray tooltip line still lists them).</summary>
    public List<uint> TrayHidden { get; set; } = new();
    /// <summary>Devices not shown on KOS Bar, apart from the tray. A device's battery notices stop only while neither shows it (KOS Bar
    /// counts while it is on with its batteries part).</summary>
    public List<uint> BarHidden { get; set; } = new();
    /// <summary>The low-battery warning level in percent for every device without its own: 0 = off, else 5 to 40.</summary>
    public int BatteryWarn { get; set; } = 15;
    /// <summary>A device's own warning level (VID &lt;&lt; 16 | PID, like <see cref="TrayHidden"/>) instead of <see cref="BatteryWarn"/>: 0 = off, else 5 to 40.</summary>
    public Dictionary<uint, int> BatteryWarnDevices { get; set; } = new();
    /// <summary>A notice when a device's battery reaches 100 %, once per charge.</summary>
    public bool BatteryFullNotice { get; set; }
    /// <summary>KOS Engine keeps the device battery history (<see cref="BatteryHistory"/>, on this PC only); off: nothing new is recorded.</summary>
    public bool KeepBatteryHistory { get; set; } = true;

    /// <summary>The warning level the engine uses for a device: its own or the general one; 0 = off, anything else held to 5 to 40.</summary>
    public int WarnLevel(uint id)
    {
        var level = BatteryWarnDevices?.TryGetValue(id, out var own) == true ? own : BatteryWarn;
        return level <= 0 ? 0 : Math.Clamp(level, 5, 40);
    }

    public static string FilePath => Path.Combine(GovernorFanCurve.Directory, "gamemode-peripheral.json");
    public static string StatePath => Path.Combine(GovernorFanCurve.Directory, "gamemode-peripheral-state.json");

    /// <summary>Whether the engine shows the mouse battery on this dock now: gamemode's choice for the dock while gamemode is on, else <see cref="DockBattery"/>.</summary>
    public bool DockBatteryShown(ushort vendorId, ushort productId, bool gamemode) =>
        gamemode && Devices.FirstOrDefault(e => e.VendorId == vendorId && e.ProductId == productId)?.DockBattery is { } g ? g : DockBattery;

    /// <summary>Gamemode is on and its profile for this dock decides the battery colors (not <see cref="DockBattery"/>).</summary>
    public bool DockBatteryFromGamemode(ushort vendorId, ushort productId, bool gamemode) =>
        gamemode && Devices.Any(e => e.VendorId == vendorId && e.ProductId == productId && e.DockBattery is not null);

    public static GamemodePeripheral? Load() =>
        File.Exists(FilePath) && GovernorFanCurve.Problem(FilePath) is null ? JsonFile.Load(FilePath, KosJson.Default.GamemodePeripheral) : null;

    /// <summary>Writes (as administrator) and wakes the engine.</summary>
    public void Save()
    {
        GpuTuner.PrepareDirectory(GovernorFanCurve.Directory);
        File.Delete(FilePath + ".tmp"); // an old .tmp could be a hard link to another file
        JsonFile.Save(FilePath, this, KosJson.Default.GamemodePeripheral);
        GovernorFanCurve.WakeEngine();
    }

    public static GamemodePeripheralState? LoadState() =>
        File.Exists(StatePath) && GovernorFanCurve.Problem(StatePath) is null ? JsonFile.Load(StatePath, KosJson.Default.GamemodePeripheralState) : null;

    /// <summary>Engine only (already elevated).</summary>
    public static void SaveState(GamemodePeripheralState? state)
    {
        if (state is null) { if (File.Exists(StatePath) && GovernorFanCurve.Problem(StatePath) is null) File.Delete(StatePath); return; }
        GpuTuner.PrepareDirectory(GovernorFanCurve.Directory);
        File.Delete(StatePath + ".tmp");
        JsonFile.Save(StatePath, state, KosJson.Default.GamemodePeripheralState);
    }
}

/// <summary>The dock color for a battery level: red at 0 % through yellow to green at 100 % (0xRRGGBB).</summary>
public static class DockBatteryColor
{
    public static int For(int percent)
    {
        var hue = Math.Clamp(percent, 0, 100) * 120 / 100; // 0 red, 60 yellow, 120 green
        var (r, g) = hue <= 60 ? (255, 255 * hue / 60) : (255 * (120 - hue) / 60, 255);
        return r << 16 | g << 8;
    }
}

/// <summary>One device by VID and PID, with the values to write; null = left as it is.</summary>
public sealed class GamemodePeripheralEntry
{
    public ushort VendorId { get; set; }
    public ushort ProductId { get; set; }
    public string Name { get; set; } = "";
    public int? Dpi { get; set; }
    public int? PollingHz { get; set; }
    /// <summary>The live brightness in percent: 0 turns the light off in gamemode; in the state, what the light had before.</summary>
    public int? Brightness { get; set; }
    /// <summary>A Razer charging dock only: the mouse battery on the ring during gamemode (true) or not (false), instead of
    /// <see cref="GamemodePeripheral.DockBattery"/>; null = as outside gamemode. Never in the state (nothing to put back).</summary>
    public bool? DockBattery { get; set; }
    /// <summary>The light in gamemode: an effect (<see cref="Color"/> for static and breathing); in the state, a device's live effect before.</summary>
    public LightingEffect? Effect { get; set; }
    public int? Color { get; set; }
    /// <summary>Keyboards with magnetic switches: rapid trigger on (both steps <see cref="RapidTriggerMm"/>) or off on every key, each key's actuation kept.</summary>
    public bool? RapidTrigger { get; set; }
    public double? RapidTriggerMm { get; set; }
    /// <summary>A DualShock 4's or DualSense's light bar in gamemode (0xRRGGBB, 0 = off); in the state, the color put back.</summary>
    public int? LightBar { get; set; }
    /// <summary>The light bar's brightness in gamemode in percent: <see cref="LightBar"/> stays the color chosen and is sent scaled; null = 100 %.
    /// Never in the state: <see cref="LightBarAfter"/> is already the color as it showed.</summary>
    public int? LightBarBrightness { get; set; }
    /// <summary>The light bar put back when gamemode turns off, as it showed (its brightness applied): the controller can't report it, so the toolbox keeps what it last set.</summary>
    public int? LightBarAfter { get; set; }
    /// <summary>State only, ROYUAN keyboards (every write stored): the lighting and the switch columns from before gamemode, written back as they were.</summary>
    public Royuan.RoyuanLight? KeyboardLight { get; set; }
    public Royuan.RoyuanColumns? KeyboardSwitches { get; set; }
    /// <summary>The Attack Shark X11 (every write stored): angle snap, ripple control and key response (ms) in gamemode.</summary>
    public bool? AngleSnap { get; set; }
    public bool? Ripple { get; set; }
    public int? DebounceMs { get; set; }
    /// <summary>State only, the Attack Shark X11: its DPI report (stages, angle snap, ripple) and light report (light, sleep, key
    /// response) from before gamemode, written back as they were.</summary>
    public byte[]? MouseDpiReport { get; set; }
    public byte[]? MouseLightReport { get; set; }
    /// <summary>A keyboard's Windows key lock in gamemode (a driver with <see cref="PeripheralDriver.WinLock"/>); in the state, what it had.</summary>
    public bool? WinLock { get; set; }
    /// <summary>State only: which keys the Windows key lock locks (turning the lock on can select the Windows key; this puts it back).</summary>
    public uint? WinLockKeys { get; set; }

    /// <summary>A shallow copy (the saved reports are never changed in place).</summary>
    public GamemodePeripheralEntry Copy() => (GamemodePeripheralEntry)MemberwiseClone();
}

/// <summary>What the devices had before gamemode (same shape: the values to write back), and what gamemode left them with.</summary>
public sealed class GamemodePeripheralState
{
    public List<GamemodePeripheralEntry> Before { get; set; } = new();
    /// <summary>The values gamemode wrote to each device (what it was asked to change), and what the device had right after, read back
    /// in the same shape as <see cref="Before"/>: gamemode off puts a value back only where the device still has what gamemode left.</summary>
    public List<GamemodePeripheralEntry> Applied { get; set; } = new();
    public List<GamemodePeripheralEntry> After { get; set; } = new();
    /// <summary>Applying the "on" values started; cleared when it returns.</summary>
    public bool Applying { get; set; }
}
