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

    static GamemodePeripheral? Config()
    {
        try { return GamemodePeripheral.Load(); }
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

    // ---------- the battery's tray icon (KOS Governor), on unless turned off here ----------
    bool? _inTray;
    uint TrayId => (uint)Device.VendorId << 16 | Device.ProductId;
    public bool ShowInTray
    {
        get => _inTray ??= Config()?.TrayHidden.Contains(TrayId) != true;
        set
        {
            if (value == ShowInTray) return;
            try
            {
                if (!PeripheralRowViewModel.IsAdmin()) throw new InvalidOperationException(Txt.GpuGamemodeNeedsAdmin);
                var config = GamemodePeripheral.Load() ?? new GamemodePeripheral();
                config.TrayHidden.Remove(TrayId);
                if (!value) config.TrayHidden.Add(TrayId);
                config.Save(); // wakes the engine: the icon comes or goes in seconds
                _inTray = value;
                Toasts.Show(value ? Txt.PeripheralTrayShown : Txt.PeripheralTrayHidden);
                Log.Info($"Peripherals: {Name}: battery in the tray {(value ? "on" : "off")}.");
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                Toasts.Show(Txt.PeripheralWriteFailed(ex.Message), ToastKind.Error);
            }
            Raise(); // a failed save puts the switch back
        }
    }

    // ---------- gamemode profile: what KOS Governor writes while gamemode is on, put back when it ends ----------
    GamemodePeripheralEntry? _gamemode;
    bool _gmDpiOn, _gmLoaded;
    string? _gmDpiText, _gmColorText, _gmRtText;
    int? _gmHz;
    string _gmLight = "", _gmRt = ""; // light: "" keep, "off", or an effect name; rapid trigger: "" keep, "on", "off"
    public ICommand GamemodeCommand { get; }
    public ICommand GamemodeClearCommand { get; }
    public ICommand GmPollingCommand { get; }
    public ICommand GmLightCommand { get; }
    public ICommand GmSwatchCommand { get; }
    public ICommand GmRtCommand { get; }
    public bool CanGmDpi => Driver is { HasLiveDpi: true } or AttackSharkDriver && CanDpi && Dpi is not null;
    public bool CanGmPolling => CanPolling && HasPolling;
    /// <summary>A light gamemode can turn off: live on a mouse or the dock; stored on a keyboard that stores everything.</summary>
    public bool CanGmLight => (Driver is { HasLiveBrightness: true } or KosToolbox.Core.Peripherals.Royuan.RoyuanDriver or AttackSharkDriver && HasLight) || IsLightBar;
    /// <summary>Effects in gamemode: a Razer device's live effect, a stored-only keyboard's, or a DualShock 4's light bar color.</summary>
    public bool CanGmEffect => CanLighting && Driver is KosToolbox.Core.Peripherals.Razer.RazerDriver { IsDock: false } or KosToolbox.Core.Peripherals.Royuan.RoyuanDriver or AttackSharkDriver
        or KosToolbox.Core.Peripherals.Batteries.PlayStationDriver { HasLightBar: true };
    /// <summary>A DualShock 4 on its cable: gamemode sets its light bar and puts back the color last set here.</summary>
    public bool IsLightBar => Driver is KosToolbox.Core.Peripherals.Batteries.PlayStationDriver { HasLightBar: true };
    /// <summary>The light bar's color as last set from this page (0 = off); null when not set since the toolbox started.</summary>
    public int? LightBarNow => IsLightBar && _state?.Lighting is { } l ? l.Effect == LightingEffect.Off ? 0 : l.Color : null;
    public bool CanGmRt => Writable.Contains(PeripheralSetting.Magnetic) && Driver is KosToolbox.Core.Peripherals.Royuan.RoyuanDriver;
    public bool CanGamemode => Driver is { BatteryOnly: false } && (CanGmDpi || CanGmPolling || CanGmLight || CanGmRt || CanGmShark || CanGmWinLock);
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
    public bool GmDpiOn { get => _gmDpiOn; set => Set(ref _gmDpiOn, value); }
    public string? GmDpiText { get => _gmDpiText; set { if (Set(ref _gmDpiText, value)) Raise(nameof(GmDpiSlider)); } }
    public double GmDpiSlider { get => LogDpi(Int(_gmDpiText) ?? Dpi?.X); set => GmDpiText = Snap(Math.Exp(value)).ToString(); }
    /// <summary>A light that isn't a dock's ring: Keep, Off and the effects. The dock's ring has <see cref="GmRings"/> instead.</summary>
    public bool CanGmLightChoice => CanGmLight && !IsDock;
    public IReadOnlyList<OptionItem> GmLights => new[] { ("", Txt.PeripheralGamemodeKeep), ("off", Txt.PeripheralGamemodeRingOffShort) }
        .Concat(CanGmEffect ? Driver!.Effects.Where(e => e != LightingEffect.Off).Select(e => (e.ToString(), Txt.LightingEffectName(e))) : Array.Empty<(string, string)>())
        .Select(o => new OptionItem(o.Item1, o.Item2) { IsSelected = o.Item1 == _gmLight }).ToList();
    public bool GmHasColor => _gmLight is nameof(LightingEffect.Static) or nameof(LightingEffect.Breathing);
    public string? GmColorText { get => _gmColorText; set => Set(ref _gmColorText, value); }
    public bool CanGmRing => CanGmLight && IsDock;
    string _gmRing = ""; // "" keep, "off" ring off, "battery" / "nobattery" the mouse battery on the ring or not
    public ICommand GmRingCommand { get; }
    public IReadOnlyList<OptionItem> GmRings => new[]
    {
        ("", Txt.PeripheralGamemodeKeep), ("off", Txt.PeripheralGamemodeRingOffShort), ("battery", Txt.PeripheralGamemodeBattery), ("nobattery", Txt.PeripheralGamemodeNoBattery),
    }.Select(o => new OptionItem(o.Item1, o.Item2) { IsSelected = o.Item1 == _gmRing }).ToList();
    public IReadOnlyList<OptionItem> GmRts => new[] { ("", Txt.PeripheralGamemodeKeep), ("on", Txt.PeripheralTurnOn), ("off", Txt.PeripheralTurnOff) }
        .Select(o => new OptionItem(o.Item1, o.Item2) { IsSelected = o.Item1 == _gmRt }).ToList();
    public bool GmRtOn => _gmRt == "on";
    public string? GmRtText { get => _gmRtText; set => Set(ref _gmRtText, value); }
    /// <summary>"Keep" and each supported rate; the choice is saved only by Save.</summary>
    public IReadOnlyList<OptionItem> GmRates => _state?.Polling is { } p
        ? new[] { new OptionItem("", Txt.PeripheralGamemodeKeep) { IsSelected = _gmHz is null } }
            .Concat(p.Supported.Select(hz => new OptionItem(hz.ToString(), $"{hz} Hz") { IsSelected = hz == _gmHz })).ToList()
        : Array.Empty<OptionItem>();
    /// <summary>At most four per row: Keep and seven rates (a keyboard up to 8000 Hz) wrap instead of cutting their labels at 1280 px.</summary>
    public int GmRateColumns => Math.Clamp((_state?.Polling?.Supported.Count ?? 0) + 1, 1, 4);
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
        _gmDpiOn = _gamemode?.Dpi is not null;
        _gmDpiText = (_gamemode?.Dpi ?? _state.Dpi?.X)?.ToString();
        _gmHz = _gamemode?.PollingHz;
        _gmLight = _gamemode?.Brightness == 0 || _gamemode?.LightBar == 0 ? "off"
            : _gamemode?.LightBar is not null ? nameof(LightingEffect.Static) : _gamemode?.Effect?.ToString() ?? "";
        _gmColorText = $"#{(_gamemode?.LightBar is > 0 ? _gamemode.LightBar : null) ?? _gamemode?.Color ?? _state.Lighting?.Color ?? 0xFFFFFF:X6}";
        _gmRing = _gamemode?.Brightness == 0 ? "off" : _gamemode?.DockBattery switch { true => "battery", false => "nobattery", _ => "" };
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

    /// <summary>Saves (keep) or removes this device's gamemode profile, each value checked against what the device reported.</summary>
    void SaveGamemode(bool keep)
    {
        try
        {
            if (!PeripheralRowViewModel.IsAdmin()) throw new InvalidOperationException(Txt.GpuGamemodeNeedsAdmin);
            var entry = keep ? GamemodeEntry() : new GamemodePeripheralEntry { VendorId = Device.VendorId, ProductId = Device.ProductId, Name = Name };
            var config = GamemodePeripheral.Load() ?? new GamemodePeripheral();
            config.Devices.RemoveAll(e => e.VendorId == Device.VendorId && e.ProductId == Device.ProductId);
            if (keep) config.Devices.Add(entry);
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

    /// <summary>The profile chosen on the card, each value checked against what the device reported; throws when nothing is chosen.</summary>
    internal GamemodePeripheralEntry GamemodeEntry()
    {
        var entry = new GamemodePeripheralEntry { VendorId = Device.VendorId, ProductId = Device.ProductId, Name = Name };
        if (_gmDpiOn && CanGmDpi)
            entry.Dpi = Int(_gmDpiText) is { } v && v >= Dpi!.Min && v <= Dpi.Max ? v : throw new InvalidOperationException(Txt.PeripheralGamemodeDpiInvalid(Dpi!.Min, Dpi.Max));
        if (_gmHz is { } h && CanGmPolling && _state!.Polling!.Supported.Contains(h)) entry.PollingHz = h;
        if (IsLightBar && _gmLight != "")
        {
            entry.LightBar = _gmLight == "off" ? 0 : Hex(_gmColorText) ?? throw new InvalidOperationException(Txt.PeripheralColorInvalid);
            entry.LightBarAfter = LightBarNow ?? throw new InvalidOperationException(Txt.PeripheralGamemodeLightBarUnknown);
        }
        else if (CanGmLightChoice && _gmLight == "off") entry.Brightness = 0;
        else if (CanGmLightChoice && CanGmEffect && Enum.TryParse<LightingEffect>(_gmLight, out var fx))
        {
            entry.Effect = fx;
            if (GmHasColor) entry.Color = Hex(_gmColorText) ?? throw new InvalidOperationException(Txt.PeripheralColorInvalid);
        }
        if (CanGmRing && _gmRing != "")
        {
            if (_gmRing == "off") entry.Brightness = 0;
            else entry.DockBattery = _gmRing == "battery";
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
        if (entry is { Dpi: null, PollingHz: null, Brightness: null, Effect: null, DockBattery: null, RapidTrigger: null, LightBar: null,
            AngleSnap: null, Ripple: null, DebounceMs: null, WinLock: null })
            throw new InvalidOperationException(Txt.PeripheralGamemodeNothing);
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
