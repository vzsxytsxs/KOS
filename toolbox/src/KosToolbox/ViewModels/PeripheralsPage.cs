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

/// <summary>A collection of the selected device, as the HID collections table shows it (usage page:usage, and its name when known).</summary>
public sealed record HidCollectionRow(string Location, string Usage, string? UsageName, string Input, string Output, string Feature);

/// <summary>
/// A device of the list; selected, its settings and Info show beside the list. A device with a driver is read on the page's refresh
/// (getters only) and changed only by a click: the value is validated, written once, read back, and the toast says what the device has.
/// </summary>
public sealed partial class PeripheralRowViewModel : ObservableObject
{
    /// <summary>Whether the toolbox runs as administrator (saving a gamemode profile or the tray choice needs it). Tests swap it.</summary>
    internal static Func<bool> IsAdmin { get; set; } = () => KosToolbox.Core.Execution.Elevation.IsAdmin;

    PeripheralState? _state;
    string? _error, _dpiText, _sleepText, _lowText, _brightText, _colorText, _actText, _rtPressText, _rtReleaseText, _deadZoneText;
    bool _selected, _busy, _rapidTrigger;

    public PeripheralRowViewModel(HidDevice device, PeripheralDriver? driver)
    {
        Device = device;
        Driver = driver;
        Name = driver?.Model ?? device.Product ?? Txt.PeripheralUnnamed(device.VendorId, device.ProductId);
        CopyReportCommand = new RelayCommand(CopyReport);
        Info = new InfoSection(Txt.PeripheralInfo, columns: 1) { Rows = InfoRows() };
        static string Length(int n) => n == 0 ? "—" : n.ToString();
        Collections = device.Collections.Select(c => new HidCollectionRow(Txt.HidLocation(c.Interface, c.Collection), $"{c.UsagePage:X4}:{c.Usage:X4}",
            Txt.HidUsageName(c.UsagePage, c.Usage), Length(c.InputLength), Length(c.OutputLength), Length(c.FeatureLength))).ToList();
        ApplyDpiCommand = new AsyncCommand(() => Int(_dpiText) is { } v ? Write(Txt.PeripheralDpi, d => d.SetDpi(v, v)) : Invalid());
        ApplySwitchesCommand = new AsyncCommand(() => Mm(_actText) is { } a && Mm(_deadZoneText) is { } dz
            && (!_rapidTrigger || Mm(_rtPressText) is not null && Mm(_rtReleaseText) is not null)
            ? Write(Txt.PeripheralSwitches, d => new PeripheralMagnetic(a, _rapidTrigger, Mm(_rtPressText) ?? 0, Mm(_rtReleaseText) ?? 0, dz) is var travel
                    && d is RoyuanDriver r && _chosen.Count > 0 ? r.SetKeyTravel(_chosen.ToList(), travel) : d.SetMagnetic(travel),
                warning: Txt.PeripheralSwitchesStored(_state?.Profile))
            : Invalid(Txt.PeripheralSwitchesInvalid));
        TravelCommand = new AsyncCommand(ToggleTravel);
        KeyCommand = new RelayCommand(p => { if (p is int slot) Choose(new[] { slot }); });
        ModeKindCommand = new RelayCommand(p => { if (p is string k && byte.TryParse(k, out var kind)) { _modeKind = kind; RaiseMode(); } });
        ApplyModeCommand = new AsyncCommand(ApplyMode);
        ApplyRemapCommand = new AsyncCommand(ApplyRemap);
        RemapDefaultCommand = new AsyncCommand(RemapDefault);
        MacroLoadCommand = new AsyncCommand(MacroLoad);
        PaintCommand = new AsyncCommand(() => Paint(false));
        FillCommand = new AsyncCommand(() => Paint(true));
        SendPictureCommand = new AsyncCommand(SendPicture);
        MacroSaveCommand = new AsyncCommand(MacroSave);
        MacroClearCommand = new AsyncCommand(MacroClear);
        MacroBindCommand = new AsyncCommand(MacroBind);
        SelectAllKeysCommand = new RelayCommand(_ => Choose(_caps.Select(c => c.Slot), true));
        ClearKeysCommand = new RelayCommand(_ => Choose(_caps.Select(c => c.Slot), false));
        ProfileCommand = new AsyncCommand(p => p is string k && int.TryParse(k, out var n) && n != _state?.Profile
            ? Write(Txt.PeripheralProfile, d => d.SetProfile(n), Txt.PeripheralProfileApplied(n)) : Task.CompletedTask);
        StageCommand = new AsyncCommand(p => p is string k && int.TryParse(k, out var n) ? Write(Txt.PeripheralDpiStages, d => d.SetActiveStage(n)) : Task.CompletedTask);
        PollingCommand = new AsyncCommand(p => p is string k && int.TryParse(k, out var hz) && hz != _state?.Polling?.Hz
            ? Write(Txt.PeripheralPolling, d => d.SetPollingRate(hz), Txt.PeripheralPollingApplied(hz)) : Task.CompletedTask);
        ApplySleepCommand = new AsyncCommand(() => Minutes(_sleepText) is { } sec ? Write(Txt.PeripheralSleep, d => d.SetSleep(sec)) : Invalid());
        ApplyLowCommand = new AsyncCommand(() => Int(_lowText) is { } v ? Write(Txt.PeripheralLowBattery, d => d.SetLowBattery(v)) : Invalid());
        ApplyBrightnessCommand = new AsyncCommand(() => Int(_brightText) is { } v ? Write(Txt.PeripheralBrightness, d => d.SetBrightness(v)) : Invalid());
        HostModeCommand = new AsyncCommand(() => Write(Txt.PeripheralUseHostMode, d => d.SetHostMode()));
        GamemodeCommand = new RelayCommand(() => SaveGamemode(keep: true));
        GamemodeClearCommand = new RelayCommand(() => SaveGamemode(keep: false));
        EffectCommand = new AsyncCommand(p => p is string k && Enum.TryParse<LightingEffect>(k, out var e) && e != _state?.Lighting?.Effect
            ? Write(Txt.PeripheralEffect, d => d.SetLighting(e, Hex(_colorText) ?? _state?.Lighting?.Color ?? 0x00FF00)) : Task.CompletedTask);
        // A color on an effect without one (off, spectrum) switches to static
        ApplyColorCommand = new AsyncCommand(() => Hex(_colorText) is { } c
            ? Write(Txt.PeripheralColor, d => d.SetLighting(_state?.Lighting?.Effect == LightingEffect.Breathing ? LightingEffect.Breathing : LightingEffect.Static, c))
            : Invalid(Txt.PeripheralColorInvalid));
        GmLightCommand = new RelayCommand(p => { if (p is string k) { _gmLight = k; Raise(nameof(GmLights)); Raise(nameof(GmHasColor)); } });
        GmSwatchCommand = new RelayCommand(p => { if (p is string hex) GmColorText = hex; });
        GmRtCommand = new RelayCommand(p => { if (p is string k) { _gmRt = k; Raise(nameof(GmRts)); Raise(nameof(GmRtOn)); } });
        GmRingCommand = new RelayCommand(p => { if (p is string k) { _gmRing = k; Raise(nameof(GmRings)); } });
        GmPollingCommand = new RelayCommand(p => { if (p is string k) { _gmHz = int.TryParse(k, out var hz) ? hz : null; Raise(nameof(GmRates)); } });
        SwatchCommand = new RelayCommand(p => { if (p is string hex) ColorText = hex; });
        DockBatteryOnCommand = new AsyncCommand(() => SaveDockBattery(true));
        DockBatteryOffCommand = new AsyncCommand(() => SaveDockBattery(false));
        _gamemode = Gamemode();
        _dockBattery = IsDock && Config()?.DockBattery == true;
    }

    // ---------- the picture: a drawing per model family, its light in the color and brightness the controls show ----------
    /// <summary>Which picture: Dock, Mouse, Headset, Keyboard, Controller or Other.</summary>
    public string Art => (Driver?.Model ?? Name) switch
    {
        var m when Driver is not null && m.Contains("Dock", StringComparison.OrdinalIgnoreCase) => "Dock", // not a laptop dock's HID interface
        _ => Kind is PeripheralKind.Mouse or PeripheralKind.Headset or PeripheralKind.Keyboard or PeripheralKind.Controller ? Kind.ToString() : "Other",
    };
    /// <summary>The device has a light the toolbox reads: the drawing shows it.</summary>
    public bool HasLight => HasBrightness || HasLighting;
    static readonly Brush Rainbow = Frozen(new LinearGradientBrush(new GradientStopCollection(new[] { 0xFF0000, 0xFFFF00, 0x00FF00, 0x00FFFF, 0x0000FF, 0xFF00FF, 0xFF0000 }
        .Select((c, i) => new GradientStop(Rgb(c), i / 6.0))), 45));
    /// <summary>The light as the controls show it (a typed brightness or color included, before Apply); null while it is off.</summary>
    public Brush? LedBrush
    {
        get
        {
            if (!HasLight) return null;
            var level = Int(_brightText) ?? _state?.Brightness ?? 100;
            var effect = _state?.Lighting?.Effect ?? LightingEffect.Static;
            if (level <= 0 || effect == LightingEffect.Off) return null;
            var brush = effect == LightingEffect.Spectrum ? Rainbow.Clone() : new SolidColorBrush(Rgb(Hex(_colorText) ?? _state?.Lighting?.Color ?? 0xFFFFFF));
            brush.Opacity = 0.3 + 0.7 * Math.Min(level, 100) / 100;
            return Frozen(brush);
        }
    }
    public string LedText => !HasLight ? "" : LedBrush is null ? Txt.PeripheralLightOff
        : _state?.Lighting is { } l ? Txt.LightingEffectName(l.Effect) + (l.Effect is LightingEffect.Static or LightingEffect.Breathing && l.Color is { } c ? $" · #{c:X6}" : "")
        : Txt.PeripheralLightOn;
    static Color Rgb(int c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
    static Brush Frozen(Brush b) { b.Freeze(); return b; }
    /// <summary>Color presets: they fill the color box (and the picture); Apply writes.</summary>
    public static IReadOnlyList<string> Swatches { get; } = new[] { "#FF0000", "#FF6A00", "#FFD000", "#00FF40", "#00E5FF", "#0050FF", "#9000FF", "#FFFFFF" };
    public ICommand SwatchCommand { get; }

    public HidDevice Device { get; }
    public PeripheralDriver? Driver { get; }
    public string Name { get; private set; }
    public bool IsSupported => Driver is not null;
    public bool IsUntested => Driver is { Tested: false };
    public bool IsBatteryOnly => Driver is { BatteryOnly: true };
    public PeripheralKind Kind => Driver?.Kind ?? Device.Kind;
    /// <summary>Connection, VID:PID and the battery, for the list.</summary>
    public string Sub => string.Join(" · ", new[] { ConnectionText, Txt.HidIds(Device.VendorId, Device.ProductId), BatteryText }.Where(s => !string.IsNullOrEmpty(s)));
    string? ConnectionText => (Driver?.Connection ?? (Device.Bluetooth ? PeripheralConnection.Bluetooth : null)) is { } c ? Txt.PeripheralConnectionName(c) : null;
    public string BatteryText => Txt.PeripheralBatteryText(_state?.Battery) + (_state?.Battery?.Charging == true ? Txt.PeripheralChargingSuffix : "");
    public string KindText => Txt.PeripheralKindName(Kind);
    public string Glyph => Kind switch
    {
        PeripheralKind.Mouse => "", PeripheralKind.Keyboard => "", PeripheralKind.Headset => "",
        PeripheralKind.Controller => "", _ => "", // mouse, keyboard, headphones, gamepad, a USB plug (escaped: the glyphs are private-use characters)
    };
    public string StatusText => Driver is null ? Txt.PeripheralNotSupported : Driver.Tested ? Driver.Family : Txt.PeripheralUntested;
    public string? Note => Driver is null ? Txt.PeripheralNotSupportedNote
        : _state?.Battery?.Asleep == true ? Txt.PeripheralAsleepNote
        : IsBatteryOnly ? Txt.PeripheralBatteryOnlyNote
        : Driver is KosToolbox.Core.Peripherals.Batteries.PlayStationDriver { HasLightBar: true } ? Txt.PeripheralLightBarNote
        : IsUntested ? Txt.PeripheralUntestedNote : null;
    /// <summary>A vendor app for this brand is running (it may overwrite what the toolbox writes).</summary>
    public string? VendorNote { get; private set; }
    public string? Error { get => _error; private set => Set(ref _error, value); }
    public bool IsBusy { get => _busy; private set => Set(ref _busy, value); }
    public bool IsSelected { get => _selected; set { if (Set(ref _selected, value) && !value) StopTravel(); } }

    public InfoSection Info { get; }
    public IReadOnlyList<HidCollectionRow> Collections { get; }
    public ICommand CopyReportCommand { get; }
    public ICommand ApplyDpiCommand { get; }
    public ICommand StageCommand { get; }
    public ICommand PollingCommand { get; }
    public ICommand ApplySleepCommand { get; }
    public ICommand ApplyLowCommand { get; }
    public ICommand ApplyBrightnessCommand { get; }
    public ICommand HostModeCommand { get; }

    // ---------- what the device has ----------
    IReadOnlySet<PeripheralSetting> Writable => Driver?.Writable ?? new HashSet<PeripheralSetting>();
    public PeripheralDpi? Dpi => _state?.Dpi;
    public string DpiRange => Dpi is { } d ? Txt.PeripheralDpiRange(d) : "";
    public bool CanDpi => Writable.Contains(PeripheralSetting.Dpi);
    public IReadOnlyList<OptionItem> Stages => Dpi?.Stages is { } s
        ? s.Select((st, i) => new OptionItem((i + 1).ToString(), Txt.PeripheralStage(i + 1, st)) { IsSelected = Dpi.ActiveStage == i + 1 }).ToList()
        : Array.Empty<OptionItem>();
    public bool HasStages => Stages.Count > 0;
    public bool CanStage => Writable.Contains(PeripheralSetting.ActiveStage);
    public IReadOnlyList<OptionItem> Rates => _state?.Polling is { } p
        ? p.Supported.Select(hz => new OptionItem(hz.ToString(), $"{hz} Hz") { IsSelected = hz == p.Hz }).ToList()
        : Array.Empty<OptionItem>();
    /// <summary>Up to four rates per row: seven don't fit one row of the controls column.</summary>
    public int RateColumns => Math.Clamp(_state?.Polling?.Supported.Count ?? 1, 1, 4);
    public bool HasPolling => _state?.Polling is not null;
    public bool CanPolling => Writable.Contains(PeripheralSetting.PollingRate);
    public bool HasPerformance => Dpi is not null || HasPolling || HasProfile;
    public bool HasSwitches => _state?.Magnetic is not null;
    public bool CanSwitches => Writable.Contains(PeripheralSetting.Magnetic);
    public bool SwitchesMixed => SwitchTravel is { Uniform: false };
    public string SwitchesMixedText => _chosen.Count > 0 ? Txt.PeripheralKeysMixed : Txt.PeripheralSwitchesMixed;
    public string KeysChosenText => _chosen.Count > 0 ? Txt.PeripheralKeysChosen(_chosen.Count) : Txt.PeripheralKeysAll;
    /// <summary>The travel the editor shows: the chosen keys', or every key's.</summary>
    PeripheralMagnetic? SwitchTravel => _chosen.Count > 0 && Driver is RoyuanDriver r ? r.KeyTravel(_chosen) : _state?.Magnetic;

    static int? Int(string? s) => int.TryParse(s?.Trim(), out var v) ? v : null;
    /// <summary>Minutes typed as 2, 0.5 or 0,5, in whole seconds (the Attack Shark X11 sleeps in half minutes).</summary>
    static int? Minutes(string? s) => double.TryParse(s?.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out var m) && m is > 0 and < 1000 ? (int)Math.Round(m * 60) : null;

    /// <summary>#RRGGBB (the # is optional) as 0xRRGGBB.</summary>
    internal static int? Hex(string? s) => s?.Trim().TrimStart('#') is { Length: 6 } h
        && int.TryParse(h, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;

    async Task Write(string what, Func<PeripheralDriver, PeripheralState> set, string? success = null, string? warning = null)
    {
        if (Driver is not { } driver || _busy) return;
        StopTravel(); // the travel reads hold the device's HID lock while they wait
        IsBusy = true;
        try
        {
            Show(await Task.Run(() => set(driver)));
            Toasts.Show(success ?? Txt.PeripheralApplied(what));
            if (warning is not null) Toasts.Show(warning, ToastKind.Warning);
            if (driver is { Tested: false }) Toasts.Show(Txt.PeripheralUntestedApplied(what), ToastKind.Warning);
            Log.Info($"Peripherals: {Name}: {what} written and read back.");
        }
        catch (ReadBackException ex)
        {
            Show(ex.State);
            Toasts.Show(Txt.PeripheralWriteFailed(ex.Message), ToastKind.Error);
            Log.Warn($"Peripherals: {Name}: {what}: {ex.Message}");
        }
        catch (Exception ex) when (ex is PeripheralException or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception or System.IO.IOException or TimeoutException)
        {
            Toasts.Show(Txt.PeripheralWriteFailed(ex.Message), ToastKind.Error);
            Log.Warn($"Peripherals: {Name}: {what} failed: {ex.Message}");
        }
        finally { IsBusy = false; }
    }

    void Show(PeripheralState state)
    {
        _state = state;
        if (state.Name is { Length: > 0 } n) Name = n;
        DpiText = state.Dpi?.X.ToString();
        SleepText = state.SleepSeconds is { } s ? (s / 60.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : null;
        LowText = state.LowBatteryPercent?.ToString();
        BrightnessText = state.Brightness?.ToString();
        if (state.Lighting?.Color is { } color) ColorText = $"#{color:X6}"; // an effect without a color keeps what was typed
        BuildCaps();
        LoadSwitchFields();
        LoadKeyMode();
        LoadRemap();
        LoadShark();
        LoadCorsair();
        Info.Rows = InfoRows();
        LoadGamemodeEditor();
        KeepLightBarAfter();
        Raise(string.Empty); // every derived property
    }

    /// <summary>A light bar color set here while the controller has a gamemode light bar: gamemode off now puts this one back.</summary>
    void KeepLightBarAfter()
    {
        if (LightBarNow is not { } now || _gamemode is not { LightBar: not null } g || g.LightBarAfter == now || !PeripheralRowViewModel.IsAdmin()) return;
        try
        {
            var config = GamemodePeripheral.Load() ?? new GamemodePeripheral();
            if (config.Devices.FirstOrDefault(e => e.VendorId == Device.VendorId && e.ProductId == Device.ProductId) is not { } e) return;
            e.LightBarAfter = now;
            config.Save();
            _gamemode = Gamemode();
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Log.Warn($"Peripherals: {Name}: saving the light bar for after gamemode failed: {ex.Message}");
        }
    }

    List<InfoRow> InfoRows()
    {
        var ids = Txt.HidIds(Device.VendorId, Device.ProductId);
        var rows = new List<InfoRow> { new(Txt.PeripheralVidPid, ids), new(Txt.PeripheralProduct, Device.Product ?? "—") };
        if (Driver is not null) rows.Add(new(Txt.PeripheralFamily, Driver.Family));
        else rows.Add(new(Txt.PeripheralKindLabel, KindText));
        if (ConnectionText is { } c) rows.Add(new(Txt.PeripheralConnection, c));
        rows.Add(new(Txt.PeripheralRevision, Txt.HidRevision(Device.Version)));
        if (_state?.Firmware is { } fw) rows.Add(new(Txt.PeripheralFirmware, fw));
        if (_state?.Serial is { } sn) rows.Add(new(Txt.PeripheralSerial, sn));
        if (_state?.Protocol is { } pr) rows.Add(new(Txt.PeripheralFamily, pr));
        if (_state?.Layers is { } l) rows.Add(new(Txt.PeripheralLayers, l.ToString()));
        return rows;
    }

    void CopyReport()
    {
        try
        {
            Clipboard.SetText(Txt.PeripheralReport(Device));
            Toasts.Show(Txt.DeviceReportCopied, ToastKind.Success);
        }
        catch (ExternalException) { Toasts.Show(Txt.ClipboardBusy, ToastKind.Error); }
    }
}

