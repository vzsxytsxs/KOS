using System.Text.Json.Serialization;

namespace KosGovernor.Core;

public enum RuleAction { Apply, Suspend, Terminate }
public enum CpuPriority { Idle, BelowNormal, Normal, AboveNormal, High, Realtime }
public enum ThreadPriority { Idle, Lowest, BelowNormal, Normal, AboveNormal, Highest, TimeCritical }
public enum IoPriority { VeryLow, Low, Normal, High }
public enum MemoryPriority { VeryLow, Low, Medium, BelowNormal, Normal }
public enum Efficiency { Off, On, Auto }
/// <summary>GPU scheduling priority class of a process (D3DKMT_SCHEDULINGPRIORITYCLASS: the numbers are the kernel's).</summary>
public enum GpuPriority { Idle = 0, BelowNormal = 1, Normal = 2, AboveNormal = 3, High = 4, Realtime = 5 }

/// <summary>What every rule can change. Null = leave unchanged.</summary>
public abstract class RuleBase
{
    public RuleAction Action { get; set; }
    public IoPriority? Io { get; set; }
    public MemoryPriority? Memory { get; set; }
    /// <summary>Windows priority boost on (true) or off (false).</summary>
    public bool? Boost { get; set; }
    /// <summary>See <see cref="CpuSpec"/>.</summary>
    public string? Affinity { get; set; }
    public string? CpuSets { get; set; }

    [JsonIgnore] public virtual bool IsEmpty => Action == RuleAction.Apply && Io is null && Memory is null && Boost is null && Affinity is null && CpuSets is null;
}

public abstract class ProcessLevelRule : RuleBase
{
    public CpuPriority? Priority { get; set; }
    public Efficiency? Efficiency { get; set; }
    public GpuPriority? GpuPriority { get; set; }
    [JsonIgnore] public override bool IsEmpty => base.IsEmpty && Priority is null && Efficiency is null && GpuPriority is null;
}

/// <summary>Per-executable rule, with per-service rules (+S, svchost processes) and per-thread rules (+T).</summary>
public sealed class ProcessRule : ProcessLevelRule
{
    public string Exe { get; set; } = "";
    /// <summary>Programs this one opens (a launcher's game, for example) get the same settings. "Apply" rules only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IncludeChildren { get; set; }
    /// <summary>Waits this long after the program starts before applying (games and anti-cheats that check while loading). 0 = right away.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int DelaySeconds { get; set; }
    /// <summary>Power plan while the program runs (back to the previous one when its last instance closes). Gamemode's plan wins.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? PowerPlan { get; set; }
    /// <summary>Takes cores away from the program while it uses too much CPU.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CpuLimit? CpuLimit { get; set; }
    /// <summary>Screen mode while the program runs (a game's stretched resolution); the previous mode comes back when it closes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DisplayModeSetting? DisplayMode { get; set; }
    /// <summary>Something the engine does besides the process settings (an otherwise empty rule still counts).</summary>
    [JsonIgnore] public bool HasExtras => PowerPlan is not null || CpuLimit is not null || DisplayMode is not null;
    public List<ServiceRule> Services { get; set; } = new();
    public List<ThreadRule> Threads { get; set; } = new();
}

/// <summary>Applies to the process that hosts the service (each svchost usually hosts only one). "Apply" only.</summary>
public sealed class ServiceRule : ProcessLevelRule
{
    public string Service { get; set; } = "";
}

/// <summary>Threads by description (thread name) and/or by the module where they start.</summary>
public sealed class ThreadRule : RuleBase
{
    public string? Description { get; set; }
    public string? Module { get; set; }
    public ThreadPriority? Priority { get; set; }
    public int? IdealCpu { get; set; }
    [JsonIgnore] public override bool IsEmpty => base.IsEmpty && Priority is null && IdealCpu is null;
}

/// <summary>CPU limiter: above <see cref="Percent"/> % of the whole CPU for <see cref="OverSeconds"/> s, the program loses <see cref="Cores"/>
/// logical processors for <see cref="ForSeconds"/> s.</summary>
public sealed class CpuLimit
{
    public int Percent { get; set; } = 50;
    public int OverSeconds { get; set; } = 10;
    public int Cores { get; set; } = 2;
    public int ForSeconds { get; set; } = 30;
}

/// <summary>Resolution of the main screen; a null refresh rate keeps the current one (or the highest the mode has).</summary>
public sealed class DisplayModeSetting
{
    public int Width { get; set; }
    public int Height { get; set; }
    public int? RefreshHz { get; set; }
    public override string ToString() => $"{Width}×{Height}{(RefreshHz is { } hz ? $" @ {hz} Hz" : "")}";
}

public sealed class StartEntry
{
    public string Path { get; set; } = "";
    public string? Arguments { get; set; }
}

public sealed class GamemodePhase
{
    public List<ProcessRule> Rules { get; set; } = new();
    /// <summary>Programs opened (as a standard user, not elevated) on the switch.</summary>
    public List<StartEntry> Start { get; set; } = new();
}

public sealed class Profile
{
    public string Name { get; set; } = "Profile 1";
    /// <summary>When gamemode turns on or off by itself (game detected), also opens the On Enable/On Disable programs.</summary>
    public bool AutoOpensPrograms { get; set; }
    /// <summary>Windows changes while gamemode is on (power plan, services, transparency...).</summary>
    public GamemodeSystemSettings System { get; set; } = new();
    public List<ProcessRule> Rules { get; set; } = new();
    /// <summary>Rules active while gamemode is on (on top of the profile's) and programs opened on enable.</summary>
    public GamemodePhase OnEnable { get; set; } = new();
    /// <summary>Applied once to the open programs when gamemode turns off, and programs opened on disable.</summary>
    public GamemodePhase OnDisable { get; set; } = new();
}

public sealed class Hotkey
{
    public const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8;
    public uint Modifiers { get; set; } = Ctrl | Shift; // no Ctrl+Alt: that is AltGr, a character on many layouts (US-International: AltGr+G)
    /// <summary>Virtual-key code (VK_*).</summary>
    public uint Key { get; set; } = 0x47; // G
}

/// <summary>Automatic gamemode: turns on when a game from the list opens and off after the last one closes.</summary>
public sealed class AutoGamemodeSettings
{
    public bool Enabled { get; set; } = true;
    /// <summary>Wait after the last game closes (launchers that reopen the game, crash and relaunch).</summary>
    public int OffDelaySeconds { get; set; } = 15;
    /// <summary>User changes to the base list: games added (IsBlacklisted = false) and "never a game" (true).</summary>
    public List<GameEntry> Games { get; set; } = new();
    /// <summary>Per-game settings for when that game turns gamemode on; null (not written) when there are none, so a list without them costs nothing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PerGameSettings>? PerGame { get; set; }
    /// <summary>Programs the user added to the game library (the toolbox's Games page); null (not written) when none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<AddedGame>? AddedGames { get; set; }
    /// <summary>Covers the launchers don't keep are downloaded from the Steam store (<see cref="CoverDownload"/>); off by default.</summary>
    public bool DownloadCovers { get; set; }
    /// <summary>Library games (by id) that never turn gamemode on by themselves; null (not written) when none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? LibraryOff { get; set; }
    /// <summary>Library games (by id) the user says have no anti-cheat. With anti-cheat compatibility on Automatic it is needed, but not enough, for the game to run
    /// without safe mode (<see cref="AntiCheatGuard"/>). By id, never by program name: many games share one (hl2.exe). Null (not written) when none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string>? NoAntiCheat { get; set; }

    /// <summary>The game's own settings (by program name, with or without ".exe"); null = none.</summary>
    public PerGameSettings? SettingsFor(string processName)
    {
        if (PerGame is not { Count: > 0 } list) return null;
        var key = GameList.Key(processName);
        foreach (var g in list) if (GameList.Key(g.Name).Equals(key, StringComparison.OrdinalIgnoreCase)) return g;
        return null;
    }

    /// <summary>The Governor profile the game uses (null = the active one); its other settings stay. An entry left empty is removed.</summary>
    public void SetProfile(string processName, string? profile)
    {
        var own = SettingsFor(processName);
        if (own is null && profile is null) return;
        if (own is null) (PerGame ??= new()).Add(own = new PerGameSettings { Name = GameList.Key(processName) });
        own.Profile = profile;
        if (own.IsEmpty) PerGame!.Remove(own);
        if (PerGame is { Count: 0 }) PerGame = null;
    }

    /// <summary>The user says the library game has no anti-cheat, or takes it back.</summary>
    public void SetNoAntiCheat(string id, bool none)
    {
        var list = NoAntiCheat ??= new();
        list.RemoveAll(x => x == id);
        if (none) list.Add(id);
        if (list.Count == 0) NoAntiCheat = null;
    }
}

/// <summary>
/// What a game changes when it turns gamemode on by itself (automatic gamemode): a Governor profile instead of the active one, and
/// optional settings on top. Each goes through a journal that already exists (RTSS game limits, the rules' screen mode, the gamemode
/// mouse state, KOS Equalizer's gamemode marker), so it is undone only where still as gamemode left it.
/// </summary>
public sealed class PerGameSettings
{
    /// <summary>Program name without ".exe", as in the game list.</summary>
    public string Name { get; set; } = "";
    /// <summary>The Governor profile while this game has gamemode on; null = the active one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Profile { get; set; }
    /// <summary>The game's own DPI, polling rate and lighting, per device (instead of what Every game sets for it).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PerGameDevice>? Devices { get; set; }
    /// <summary>Before Phase 17: one DPI, polling rate and lighting (<see cref="Lighting"/>, <see cref="Color"/>) for every device whose
    /// gamemode entry sets that value. Still read that way until <see cref="Migrate"/> turns them into <see cref="Devices"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Dpi { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PollingHz { get; set; }
    /// <summary>KOS Equalizer profile (a device's own by that name, else a built-in preset) for every device it's on for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Equalizer { get; set; }
    /// <summary>RTSS frame limit of this game (its own RTSS profile), 10–1000 FPS.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? FpsLimit { get; set; }
    /// <summary>The main screen's mode while the game runs.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DisplayModeSetting? DisplayMode { get; set; }

    /// <summary>A GPU profile of the toolbox's GPU page by name; what the engine writes is the copy the toolbox saved in gamemode-gpu.json (Games).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? GpuProfile { get; set; }
    /// <summary>Digital vibrance of the main screen, 0–100 % of the driver's range (NVIDIA only).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Vibrance { get; set; }
    /// <summary>HDR on or off on the main screen (Windows' advanced color), where the screen supports it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Hdr { get; set; }
    /// <summary>Before Phase 17 (see <see cref="Dpi"/>): the lighting of every device whose gamemode entry sets its light, with <see cref="Color"/> for static and breathing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public KosToolbox.Core.Peripherals.LightingEffect? Lighting { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Color { get; set; }
    /// <summary>The colour (0xRRGGBB) a DualSense's or DualShock 4's light bar shows while this game runs, when couch mode's light bar option is "by game" (the game's page in couch mode sets it).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? LightBar { get; set; }
    /// <summary>Instant replay while this game has gamemode on: true = always for this game (also with the replay off), false = never; null = as the replay settings say.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Replay { get; set; }

    /// <summary>Anything on top of the profile.</summary>
    [JsonIgnore] public bool HasExtras => HasOldDeviceValues || Devices is { Count: > 0 } || Equalizer is not null || FpsLimit is not null || DisplayMode is not null
        || GpuProfile is not null || Vibrance is not null || Hdr is not null || Replay is not null || LightBar is not null;

    /// <summary>Values in the format from before Phase 17 (one for every device).</summary>
    [JsonIgnore] public bool HasOldDeviceValues => Dpi is not null || PollingHz is not null || Lighting is not null;

    /// <summary>The game's own entry for this device (new format only); null = none.</summary>
    public PerGameDevice? OwnDevice(ushort vendorId, ushort productId) => Devices?.Find(d => d.VendorId == vendorId && d.ProductId == productId);

    /// <summary>What the game sets on this device: its own entry, else the old one-for-every-device values; null = nothing.</summary>
    public PerGameDevice? DeviceFor(ushort vendorId, ushort productId) => OwnDevice(vendorId, productId)
        ?? (HasOldDeviceValues ? new PerGameDevice { VendorId = vendorId, ProductId = productId, Dpi = Dpi, PollingHz = PollingHz, Lighting = Lighting, Color = Lighting is null ? null : Color } : null);

    /// <summary>
    /// Turns the old one-for-every-device values into per-device ones: each value goes to every device it reached, a device whose gamemode
    /// entry (<paramref name="gamemode"/>, gamemode-peripheral.json) sets that value, as the engine read it. A device that already has its own
    /// entry keeps it. With no device to give them to (the file couldn't be read, or lists none), nothing changes, so nothing is lost.
    /// True when it changed something.
    /// </summary>
    public bool Migrate(IReadOnlyCollection<KosToolbox.Core.Peripherals.GamemodePeripheralEntry>? gamemode)
    {
        if (!HasOldDeviceValues || gamemode is not { Count: > 0 }) return false;
        foreach (var e in gamemode)
        {
            if (OwnDevice(e.VendorId, e.ProductId) is not null) continue;
            var d = new PerGameDevice
            {
                VendorId = e.VendorId, ProductId = e.ProductId, Name = e.Name,
                Dpi = e.Dpi is null ? null : Dpi, PollingHz = e.PollingHz is null ? null : PollingHz,
                Lighting = e.Effect is null && e.Brightness is null ? null : Lighting,
            };
            d.Color = d.Lighting is null ? null : Color;
            if (!d.IsEmpty) (Devices ??= new()).Add(d);
        }
        (Dpi, PollingHz, Lighting, Color) = (null, null, null, null);
        return true;
    }

    [JsonIgnore] public bool IsEmpty => Profile is null && !HasExtras;
}

/// <summary>What gamemode does to the main screen for any game (null = don't change): written when gamemode turns on, by hand too, and put
/// back when it turns off where the screen still has it (KOS Engine's display journal). The game that turned gamemode on wins with its own.</summary>
public sealed class EveryGameSettings
{
    /// <summary>Digital vibrance, 0–100 % of the driver's range (NVIDIA only).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Vibrance { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Hdr { get; set; }
    /// <summary>The main screen's resolution and refresh rate while gamemode is on (a temporary mode: Windows' saved one stays).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DisplayModeSetting? DisplayMode { get; set; }
    [JsonIgnore] public bool IsEmpty => Vibrance is null && Hdr is null && DisplayMode is null;
}

/// <summary>A game's own DPI, polling rate and lighting for one device (by VID and PID); null = what Every game sets.</summary>
public sealed class PerGameDevice
{
    public ushort VendorId { get; set; }
    public ushort ProductId { get; set; }
    /// <summary>The device's name when it was chosen, for a device that isn't connected now.</summary>
    public string Name { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Dpi { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PollingHz { get; set; }
    /// <summary>The light (<see cref="Color"/> for static and breathing); Off turns it off.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public KosToolbox.Core.Peripherals.LightingEffect? Lighting { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Color { get; set; }
    [JsonIgnore] public bool IsEmpty => Dpi is null && PollingHz is null && Lighting is null;
}

public enum TimerMode { Off, Gamemode, Always }

/// <summary>System timer resolution the engine asks for (NtSetTimerResolution), in 100 ns units: 5000 = 0.5 ms.</summary>
public sealed class TimerSettings
{
    public TimerMode Mode { get; set; }
    public int Resolution { get; set; } = 5000;
}

public sealed class GeneralSettings
{
    public List<string> HiddenProcessColumns { get; set; } = new();
    public List<string> HiddenThreadColumns { get; set; } = new();
    public int GuiIntervalMs { get; set; } = 500;
    /// <summary>Engine interval (tray): how often new programs are checked.</summary>
    public int EngineIntervalMs { get; set; } = 3000;
    /// <summary>Records the gamemode session report (CPU, memory, GPU and what interfered) while gamemode is on.</summary>
    public bool SessionReport { get; set; } = true;
    /// <summary>During a listed game with the session report on, pings the router and <see cref="StutterPingHost"/> four times a second, to
    /// tell whether the network dropped at a stutter. Off by default: it is traffic (docs/network.md).</summary>
    public bool StutterPing { get; set; }
    public string StutterPingHost { get; set; } = "1.1.1.1";
}

public sealed class GovernorConfig
{
    /// <summary>2: the engine's default interval went from 2 s to 3 s. 3: KOS default rules (<see cref="DefaultRules"/>). 4: the gamemode and
    /// killswitch default hotkeys went from Ctrl+Alt to Ctrl+Shift.</summary>
    public int Version { get; set; } = 4;
    public List<Profile> Profiles { get; set; } = new() { new Profile { Rules = DefaultRules.Create() } };
    public int ActiveProfile { get; set; }
    public List<CpuMask> Masks { get; set; } = new();
    public Hotkey Hotkey { get; set; } = new();
    /// <summary>KOS Engine's network killswitch (KosToolbox.Core.Firewall.Killswitch); Ctrl+Shift+K by default.</summary>
    public Hotkey KillswitchHotkey { get; set; } = new() { Key = 0x4B };
    public AutoGamemodeSettings AutoGamemode { get; set; } = new();
    public TimerSettings Timer { get; set; } = new();
    public GeneralSettings General { get; set; } = new();
    public ScreenshotSettings Screenshots { get; set; } = new();
    /// <summary>KOS Engine's instant replay (KosReplay.exe); off by default.</summary>
    public ReplaySettings Replay { get; set; } = new();
    /// <summary>KOS Engine's quick panel over the game; on by default (Ctrl+Shift+F12).</summary>
    public QuickPanelSettings Panel { get; set; } = new();
    /// <summary>The screen while gamemode is on, for any game (the toolbox's Games › Every game › Display); a game's own value wins. Null = none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public EveryGameSettings? EveryGame { get; set; }

    [JsonIgnore] public Profile Active => Profiles[Math.Clamp(ActiveProfile, 0, Profiles.Count - 1)];
}

/// <summary>Names of the objects shared between the interface and the engine (same session).</summary>
public static class Names
{
    public const string EngineMutex = @"Local\KosGovernor.Engine", UiMutex = @"Local\KosGovernor.Ui";
    public const string Stop = @"Local\KosGovernor.Stop", Reload = @"Local\KosGovernor.Reload", ShowUi = @"Local\KosGovernor.ShowUi";
    public const string ToggleGamemode = @"Local\KosGovernor.ToggleGamemode";
    /// <summary>Opens the engine's status window (a second start of the engine sets it).</summary>
    public const string ShowStatus = @"Local\KosGovernor.ShowStatus";
    /// <summary>Exists while gamemode is on (the engine keeps the event open).</summary>
    public const string GamemodeOn = @"Local\KosGovernor.GamemodeOn";

    public static bool Exists(string name)
    {
        if (!EventWaitHandle.TryOpenExisting(name, out var e)) return false;
        e.Dispose();
        return true;
    }

    public static bool EngineRunning
    {
        get
        {
            if (!Mutex.TryOpenExisting(EngineMutex, out var m)) return false;
            m.Dispose();
            return true;
        }
    }

    /// <summary>Signals an engine event (if it is running).</summary>
    public static void Signal(string name)
    {
        if (!EventWaitHandle.TryOpenExisting(name, out var e)) return;
        using (e) e.Set();
    }
}
