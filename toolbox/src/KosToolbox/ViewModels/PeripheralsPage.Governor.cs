using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.AttackShark;
using KosToolbox.Core.Peripherals.Royuan;
using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>The part of a device row that works with KOS Governor (battery dock and tray icon, gamemode profile) and the lighting sync card.</summary>
public sealed partial class PeripheralRowViewModel
{
    // ---------- the dock showing the mouse battery (KOS Governor, live color only) ----------
    bool _dockBattery;
    public bool IsDock => Driver is KosToolbox.Core.Peripherals.Razer.RazerDriver { IsDock: true };
    public bool DockBattery { get => _dockBattery; private set { Set(ref _dockBattery, value); Raise(nameof(DockBatteryText)); } }
    public string DockBatteryText => _dockBattery ? Txt.PeripheralDockBatteryOn : Txt.PeripheralDockBatteryOff;
    public ICommand DockBatteryOnCommand { get; }
    public ICommand DockBatteryOffCommand { get; }

    // The engine's file of these choices (administrators only): the tests read and write it in memory
    internal static Func<GamemodePeripheral?> LoadOptions { get; set; } = GamemodePeripheral.Load;
    internal static Action<GamemodePeripheral> SaveOptions { get; set; } = c => c.Save();

    static GamemodePeripheral? Config()
    {
        try { return LoadOptions(); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return null; }
    }

    async Task SaveDockBattery(bool on)
    {
        try
        {
            if (!PeripheralRowViewModel.IsAdmin()) throw new InvalidOperationException(Txt.GpuGamemodeNeedsAdmin);
            var config = GamemodePeripheral.Load() ?? new GamemodePeripheral();
            config.DockBattery = on;
            config.Save();
            DockBattery = on;
            Toasts.Show(on ? Txt.PeripheralDockBatterySaved : Txt.PeripheralDockBatteryRemoved);
            if (on && _state?.Brightness == 0) Toasts.Show(Txt.PeripheralDockBatteryDark, ToastKind.Warning);
            Log.Info($"Peripherals: {Name}: mouse battery on the ring {(on ? "on" : "off")}.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Toasts.Show(Txt.PeripheralWriteFailed(ex.Message), ToastKind.Error);
            return;
        }
        // Off: the engine stops coloring; the ring gets back the effect stored in the dock (written stored and live, read back)
        if (!on && _state?.Lighting is { Effect: not LightingEffect.Other } l) await Write(Txt.PeripheralLighting, d => d.SetLighting(l.Effect, l.Color ?? 0));
    }

    // ---------- the battery's tray icon and KOS Bar (KOS Engine), each on unless turned off here ----------
    bool? _inTray, _onBar;
    uint TrayId => (uint)Device.VendorId << 16 | Device.ProductId;
    public bool ShowInTray
    {
        get => _inTray ??= Config()?.TrayHidden.Contains(TrayId) != true;
        set
        {
            if (value != ShowInTray && Choose(c => c.TrayHidden, value, value ? Txt.PeripheralTrayShown : Txt.PeripheralTrayHidden, "in the tray")) _inTray = value;
            Raise(); // a failed save puts the switch back
        }
    }
    public bool ShowOnBar
    {
        get => _onBar ??= Config()?.BarHidden.Contains(TrayId) != true;
        set
        {
            if (value != ShowOnBar && Choose(c => c.BarHidden, value, value ? Txt.PeripheralBarShown : Txt.PeripheralBarHidden, "on KOS Bar")) _onBar = value;
            Raise();
        }
    }

    bool Choose(Func<GamemodePeripheral, List<uint>> hidden, bool shown, string done, string where)
    {
        try
        {
            if (!PeripheralRowViewModel.IsAdmin()) throw new InvalidOperationException(Txt.GpuGamemodeNeedsAdmin);
            var config = LoadOptions() ?? new GamemodePeripheral();
            hidden(config).Remove(TrayId);
            if (!shown) hidden(config).Add(TrayId);
            SaveOptions(config); // the save wakes the engine: it comes or goes in seconds
            Toasts.Show(done);
            Log.Info($"Peripherals: {Name}: battery {where} {(shown ? "on" : "off")}.");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Toasts.Show(Txt.PeripheralWriteFailed(ex.Message), ToastKind.Error);
            return false;
        }
    }

    // ---------- gamemode profile: what KOS Governor writes while gamemode is on, put back when it ends ----------
    GamemodePeripheralEntry? _gamemode;
    bool _gmLoaded;
    string? _gmColorText, _gmRtText;
    string _gmLight = "", _gmRt = ""; // light bar: "" keep, "off", or Static; rapid trigger: "" keep, "on", "off"
    public ICommand GamemodeCommand { get; }
    public ICommand GamemodeClearCommand { get; }
    public ICommand GmLightCommand { get; }
    /// <summary>The light bar's color in gamemode; a form (saved with the profile), so the picker only edits the box.</summary>
    public ColorPicker GmPicker => _gmPicker ??= new(this, nameof(GmColorText), () => _gmColorText, v => GmColorText = v);
    ColorPicker? _gmPicker;
    public ICommand GmRtCommand { get; }
    public bool CanGmDpi => Driver is { HasLiveDpi: true } or AttackSharkDriver && CanDpi && Dpi is not null;
    public bool CanGmPolling => CanPolling && HasPolling;
    /// <summary>A light gamemode can turn off: live on a mouse or the dock; stored on a keyboard that stores everything.</summary>
    public bool CanGmLight => (Driver is { HasLiveBrightness: true } or KosToolbox.Core.Peripherals.Royuan.RoyuanDriver or AttackSharkDriver && HasLight) || IsLightBar;
    /// <summary>Effects in gamemode: a Razer device's live effect, a stored-only keyboard's, or a PlayStation pad's light bar color.</summary>
    public bool CanGmEffect => CanLighting && Driver is KosToolbox.Core.Peripherals.Razer.RazerDriver { IsDock: false } or KosToolbox.Core.Peripherals.Royuan.RoyuanDriver or AttackSharkDriver
        or KosToolbox.Core.Peripherals.Batteries.PlayStationDriver;
    /// <summary>A DualShock 4 or DualSense: gamemode sets its light bar and puts back the color last set here.</summary>
    public bool IsLightBar => Driver is KosToolbox.Core.Peripherals.Batteries.PlayStationDriver;
    /// <summary>The light bar as last set from this page, its brightness applied (0 = off); null when not set since the toolbox started.</summary>
    public int? LightBarNow => IsLightBar && _state?.Lighting is { } l
        ? l.Effect == LightingEffect.Off ? 0 : l.Color is { } c ? KosToolbox.Core.Peripherals.Batteries.PlayStationCodec.Scale(c, _state.Brightness ?? 100) : null
        : null;
    // ---------- a PlayStation pad's light bar in couch mode (phase 26d): the option KOS Governor follows while couch mode is on ----------
    KosGovernor.Core.CouchLight? _couchLight;
    KosGovernor.Core.CouchLight CouchLight => _couchLight ??= KosGovernor.Core.CouchLight.Read();
    public IReadOnlyList<OptionItem> CouchLights => new[] // shown with Off second; the number is what is kept
    {
        (KosGovernor.Core.LightMode.Own, Txt.PeripheralCouchLightOwn), (KosGovernor.Core.LightMode.Off, Txt.PeripheralCouchLightOff), (KosGovernor.Core.LightMode.Fixed, Txt.PeripheralCouchLightFixed),
        (KosGovernor.Core.LightMode.Battery, Txt.PeripheralCouchLightBattery), (KosGovernor.Core.LightMode.Game, Txt.PeripheralCouchLightGame),
    }.Select(m => new OptionItem($"m{(int)m.Item1}", m.Item2) { IsSelected = m.Item1 == CouchLight.Mode }).ToList();
    public IReadOnlyList<OptionItem> CouchLightColors => Txt.PeripheralCouchLightColors.Select((label, i) => new OptionItem($"c{i}", label) { IsSelected = i == CouchLight.Color }).ToList();
    public bool CouchLightFixed => CouchLight.Mode == KosGovernor.Core.LightMode.Fixed;
    /// <summary>A mode ("m" and its number) or a color ("c" and its place) was chosen: kept where couch mode keeps it, and the engine
    /// reads it within two seconds. One that can't be kept changes nothing here.</summary>
    public ICommand CouchLightCommand => _couchLightCommand ??= new RelayCommand(p =>
    {
        if (p is not string { Length: 2 } k || !int.TryParse(k[1..], out var i)) return;
        var now = KosGovernor.Core.CouchLight.Read(); // not the one shown: couch mode may have changed the other half since
        var next = KosGovernor.Core.CouchLight.From(k[0] == 'm' ? i : (int)now.Mode, k[0] == 'c' ? i : now.Color);
        if (!next.Save()) return;
        _couchLight = next;
        Raise(nameof(CouchLights)); Raise(nameof(CouchLightColors)); Raise(nameof(CouchLightFixed));
    });
    ICommand? _couchLightCommand;
    public bool CanGmRt => Writable.Contains(PeripheralSetting.Magnetic) && Driver is KosToolbox.Core.Peripherals.Royuan.RoyuanDriver;
    public bool CanGamemode => Driver is { BatteryOnly: false } && (CanGmDpi || CanGmPolling || CanGmLight || CanGmRt || CanGmShark || CanGmWinLock);
    /// <summary>What this card still sets in gamemode: the device's own extras. DPI, polling rate and lighting are set in Games › Every game.</summary>
    public bool HasGmExtras => CanGmRt || CanGmShark || CanGmWinLock || CanGmLightBar;
    /// <summary>A PlayStation pad's light bar: still set on this card (Every game sets the other lights).</summary>
    public bool CanGmLightBar => IsLightBar && CanGmLight;
    public ICommand ChangeInGamesCommand { get; } = new RelayCommand(() => GamesPageViewModel.OpenEveryGame?.Invoke("peripherals"));
    /// <summary>A keyboard with a Windows key lock (the driver read one): gamemode can lock or unlock it.</summary>
    public bool CanGmWinLock => Driver is { WinLock: not null };
    string _gmWinLock = ""; // "" keep, "on" locked, "off" unlocked
    public IReadOnlyList<OptionItem> GmWinLocks => new[] { ("", Txt.PeripheralGamemodeKeep), ("on", Txt.PeripheralGamemodeWinLocked), ("off", Txt.PeripheralGamemodeWinUnlocked) }
        .Select(o => new OptionItem(o.Item1, o.Item2) { IsSelected = o.Item1 == _gmWinLock }).ToList();
    public ICommand GmWinLockCommand => _gmWinLockCommand ??= new RelayCommand(p => { if (p is string k) { _gmWinLock = k; Raise(nameof(GmWinLocks)); } });
    ICommand? _gmWinLockCommand;
    /// <summary>The driver isn't marked tested on hardware for this device (its catalog's own flag): gamemode is Experimental there.</summary>
    public bool GmExperimental => Driver is not { Tested: true };
    /// <summary>The device stores every write: gamemode writes its flash on each start and stop.</summary>
    public bool GmStoredOnly => Driver is { StoredOnly: true };
    /// <summary>A light that isn't a dock's ring: Keep, Off and the effects. The dock's ring has <see cref="GmRings"/> instead.</summary>
    public bool CanGmLightChoice => CanGmLight && !IsDock;
    public IReadOnlyList<OptionItem> GmLights => new[] { ("", Txt.PeripheralGamemodeKeep), ("off", Txt.PeripheralGamemodeRingOffShort), (nameof(LightingEffect.Static), Txt.LightingEffectName(LightingEffect.Static)) }
        .Select(o => new OptionItem(o.Item1, o.Item2) { IsSelected = o.Item1 == _gmLight }).ToList();
    public bool GmHasColor => _gmLight is nameof(LightingEffect.Static) or nameof(LightingEffect.Breathing);
    public string? GmColorText { get => _gmColorText; set => Set(ref _gmColorText, value); }
    /// <summary>The light bar's brightness in gamemode (a form value, saved with the profile; nothing is sent from here).</summary>
    public string? GmBrightnessText { get => _gmBrightText; set { if (Set(ref _gmBrightText, value)) Raise(nameof(GmBrightnessSlider)); } }
    public double GmBrightnessSlider { get => Int(_gmBrightText) ?? 100; set => GmBrightnessText = ((int)Math.Round(value)).ToString(); }
    string? _gmBrightText;
    public IReadOnlyList<OptionItem> GmRts => new[] { ("", Txt.PeripheralGamemodeKeep), ("on", Txt.PeripheralTurnOn), ("off", Txt.PeripheralTurnOff) }
        .Select(o => new OptionItem(o.Item1, o.Item2) { IsSelected = o.Item1 == _gmRt }).ToList();
    public bool GmRtOn => _gmRt == "on";
    public string? GmRtText { get => _gmRtText; set => Set(ref _gmRtText, value); }
    public string GamemodeText => _gamemode is { } g ? Txt.PeripheralGamemodeValues(g, IsDock) : Txt.PeripheralGamemodeNone;
    public bool HasGamemode => _gamemode is not null;

    GamemodePeripheralEntry? Gamemode()
    {
        try { return GamemodePeripheral.Load()?.Devices.FirstOrDefault(e => e.VendorId == Device.VendorId && e.ProductId == Device.ProductId); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return null; }
    }

    /// <summary>The editor starts from the saved profile, else from what the device has now (nothing chosen).</summary>
    void LoadGamemodeEditor()
    {
        if (_gmLoaded || _state is null) return;
        _gmLoaded = true;
        _gmLight = _gamemode?.LightBar switch { 0 => "off", not null => nameof(LightingEffect.Static), _ => "" };
        _gmColorText = $"#{(_gamemode?.LightBar is > 0 ? _gamemode.LightBar : null) ?? _state.Lighting?.Color ?? 0xFFFFFF:X6}";
        _gmBrightText = $"{_gamemode?.LightBarBrightness ?? (_gamemode?.LightBar is null ? _state.Brightness : null) ?? 100}";
        _gmRt = _gamemode?.RapidTrigger switch { true => "on", false => "off", _ => "" };
        _gmWinLock = _gamemode?.WinLock switch { true => "on", false => "off", _ => "" };
        _gmRtText = (_gamemode?.RapidTriggerMm ?? 0.1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        LoadSharkGamemode();
    }

    /// <summary>Another place changed the saved profile (the lighting sync): the editor shows it again.</summary>
    public void ReloadGamemode()
    {
        _gamemode = Gamemode();
        _gmLoaded = false;
        LoadGamemodeEditor();
        Raise(string.Empty);
    }

    /// <summary>Saves (keep) or removes this card's gamemode values, each checked against what the device reported; what Every game sets stays.</summary>
    void SaveGamemode(bool keep)
    {
        try
        {
            if (!PeripheralRowViewModel.IsAdmin()) throw new InvalidOperationException(Txt.GpuGamemodeNeedsAdmin);
            var config = GamemodePeripheral.Load() ?? new GamemodePeripheral();
            var saved = config.Devices.FirstOrDefault(e => e.VendorId == Device.VendorId && e.ProductId == Device.ProductId); // as saved now (Every game may have changed it)
            var entry = keep ? GamemodeEntry(saved) : EveryGameValues(saved);
            config.Devices.RemoveAll(e => e.VendorId == Device.VendorId && e.ProductId == Device.ProductId);
            if (keep || !IsEmpty(entry)) config.Devices.Add(entry);
            config.Suspended = false; // choosing again lifts a pause
            config.Save();
            _gamemode = Gamemode();
            Raise(nameof(GamemodeText));
            Raise(nameof(HasGamemode));
            Toasts.Show(keep ? Txt.PeripheralGamemodeSaved : Txt.PeripheralGamemodeRemoved);
            if (keep && GmStoredOnly) Toasts.Show(Txt.PeripheralGamemodeStoredNote, ToastKind.Warning);
            Log.Info($"Peripherals: gamemode profile for {Name}: {(_gamemode is null ? "none" : GamemodeText)}.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            Toasts.Show(Txt.PeripheralWriteFailed(ex.Message), ToastKind.Error);
        }
    }

    /// <summary>What Games › Every game set for this device (DPI, polling rate, light, the dock's ring): kept as it is by this card.</summary>
    internal GamemodePeripheralEntry EveryGameValues(GamemodePeripheralEntry? saved) => new()
    {
        VendorId = Device.VendorId, ProductId = Device.ProductId, Name = Name,
        Dpi = saved?.Dpi, PollingHz = saved?.PollingHz, Brightness = saved?.Brightness, Effect = saved?.Effect, Color = saved?.Color, DockBattery = saved?.DockBattery,
    };

    static bool IsEmpty(GamemodePeripheralEntry e) => e is { Dpi: null, PollingHz: null, Brightness: null, Effect: null, DockBattery: null, RapidTrigger: null, LightBar: null,
        KeyboardLight: null, KeyboardSwitches: null, AngleSnap: null, Ripple: null, DebounceMs: null, WinLock: null };

    /// <summary>The card's extras over what Every game set, each value checked against what the device reported; throws when nothing is set at all.</summary>
    internal GamemodePeripheralEntry GamemodeEntry(GamemodePeripheralEntry? saved)
    {
        var entry = EveryGameValues(saved);
        if (CanGmLightBar && _gmLight != "")
        {
            entry.LightBar = _gmLight == "off" ? 0 : Hex(_gmColorText) ?? throw new InvalidOperationException(Txt.PeripheralColorInvalid);
            entry.LightBarBrightness = _gmLight == "off" ? null
                : Int(_gmBrightText) is { } pct and >= 0 and <= 100 ? pct : throw new InvalidOperationException(Txt.PeriBrightnessRange);
            entry.LightBarAfter = LightBarNow ?? throw new InvalidOperationException(Txt.PeripheralGamemodeLightBarUnknown);
        }
        if (CanGmRt && _gmRt != "")
        {
            entry.RapidTrigger = _gmRt == "on";
            if (GmRtOn)
                entry.RapidTriggerMm = double.TryParse(_gmRtText?.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var mm) && mm is >= 0.01 and <= PeripheralMagnetic.RtMaxMm
                    ? mm : throw new InvalidOperationException(Txt.PeripheralGamemodeRtInvalid(PeripheralMagnetic.RtMaxMm));
        }
        if (CanGmWinLock && _gmWinLock != "") entry.WinLock = _gmWinLock == "on";
        SaveSharkGamemode(entry);
        if (IsEmpty(entry)) throw new InvalidOperationException(Txt.PeripheralGamemodeNothing);
        return entry;
    }

    // ---------- lighting sync (the page's card): one effect and color on several devices ----------
    bool _synced = true;
    /// <summary>Part of the lighting sync: a device whose light the toolbox writes (not a dock showing the mouse battery).</summary>
    public bool CanSync => CanLighting && !(IsDock && _dockBattery);
    public bool IsSynced { get => _synced; set => Set(ref _synced, value); }

    /// <summary>The sync's choice on this device: off (brightness 0 on a keyboard, the off effect elsewhere) or an effect lit.</summary>
    public Task ApplySync(LightingEffect effect, int color) => Write(Txt.PeripheralLighting, d => d switch
    {
        KosToolbox.Core.Peripherals.Royuan.RoyuanDriver r => effect == LightingEffect.Off ? r.SetBrightness(0) : r.SetLightingLit(effect, color),
        _ => d.SetLighting(effect, color),
    });
}
