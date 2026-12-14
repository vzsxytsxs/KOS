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
/// (getters only) and changed when a control is let go (never by a read or by typing): the value is validated, written once, read back,
/// and a line says what the device has. Writes run one at a time, in the order the controls were let go.
/// </summary>
public sealed partial class PeripheralRowViewModel : ObservableObject
{
    /// <summary>Whether the toolbox runs as administrator (saving a gamemode profile or the tray choice needs it). Tests swap it.</summary>
    internal static Func<bool> IsAdmin { get; set; } = () => KosToolbox.Core.Execution.Elevation.IsAdmin;

    PeripheralState? _state;
    string? _error, _dpiText, _sleepText, _lowText, _brightText, _colorText, _actText, _rtPressText, _rtReleaseText, _deadZoneText;
    bool _selected, _busy, _rapidTrigger;

    // ---------- written on release ----------
    /// <summary>One write or read at a time, in the order they were asked for.</summary>
    readonly SemaphoreSlim _writes = new(1, 1);
    /// <summary>The fields a release writes: what each shows now, and how to put a value back in it.</summary>
    readonly Dictionary<string, (Func<object?> Get, Action<object?> Set)> _fields = new();
    /// <summary>What each field showed after the last read: a release of that same value writes nothing, a failed write goes back to it.</summary>
    readonly Dictionary<string, object?> _shown = new();
    string? _result;
    string _resultKind = "good";
    /// <summary>What the last change did, as read back from the device (or why it was not made).</summary>
    public string? Result => _result;
    /// <summary>good, warn or error.</summary>
    public string ResultKind => _resultKind;
    void Say(string text, string kind = "good")
    {
        (_result, _resultKind) = (text, kind);
        Raise(nameof(Result));
        Raise(nameof(ResultKind));
    }
    /// <summary>Waits for the writes asked for so far (tests, and the page before it reads again).</summary>
    internal async Task SettleAsync()
    {
        await _writes.WaitAsync();
        _writes.Release();
    }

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
        _fields["dpi"] = (() => _dpiText, v => DpiText = (string?)v);
        _fields["sleep"] = (() => _sleepText, v => SleepText = (string?)v);
        _fields["low"] = (() => _lowText, v => LowText = (string?)v);
        _fields["brightness"] = (() => _brightText, v => BrightnessText = (string?)v);
        _fields["color"] = (() => _colorText, v => ColorText = (string?)v);
        _fields["switches"] = (() => (_actText, _rapidTrigger, _rtPressText, _rtReleaseText, _deadZoneText),
            v => (ActuationText, RapidTrigger, RtPressText, RtReleaseText, DeadZoneText) = ((string?, bool, string?, string?, string?))v!);
        _fields["deepSleep"] = (() => _deepSleepText, v => DeepSleepText = (string?)v);
        _fields["debounce"] = (() => _debounceText, v => DebounceText = (string?)v);
        ApplyDpiCommand = new AsyncCommand(() => Release("dpi", Txt.PeripheralDpi, () => Int(_dpiText) is { } v ? d => d.SetDpi(v, v) : null));
        // One travel for the chosen keys (or every key): any of its controls let go writes it whole.
        ApplySwitchesCommand = new AsyncCommand(() => Release("switches", Txt.PeripheralSwitches, () => Mm(_actText) is { } a && Mm(_deadZoneText) is { } dz
            && (!_rapidTrigger || Mm(_rtPressText) is not null && Mm(_rtReleaseText) is not null)
            ? d => new PeripheralMagnetic(a, _rapidTrigger, Mm(_rtPressText) ?? 0, Mm(_rtReleaseText) ?? 0, dz) is var travel
                    && d is RoyuanDriver r && _chosen.Count > 0 ? r.SetKeyTravel(_chosen.ToList(), travel) : d.SetMagnetic(travel)
            : null, Txt.PeripheralSwitchesInvalid, Txt.PeripheralSwitchesStored(_state?.Profile)));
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
        ApplySleepCommand = new AsyncCommand(() => Release("sleep", Txt.PeripheralSleep, () => Minutes(_sleepText) is { } sec ? d => d.SetSleep(sec) : null));
        ApplyLowCommand = new AsyncCommand(() => Release("low", Txt.PeripheralLowBattery, () => Int(_lowText) is { } v ? d => d.SetLowBattery(v) : null));
        ApplyBrightnessCommand = new AsyncCommand(() => Release("brightness", Txt.PeripheralBrightness, () => Int(_brightText) is { } v ? d => d.SetBrightness(v) : null));
        HostModeCommand = new AsyncCommand(() => Write(Txt.PeripheralUseHostMode, d => d.SetHostMode()));
        GamemodeCommand = new RelayCommand(() => SaveGamemode(keep: true));
        GamemodeClearCommand = new RelayCommand(() => SaveGamemode(keep: false));
        EffectCommand = new AsyncCommand(p => p is string k && Enum.TryParse<LightingEffect>(k, out var e) && e != _state?.Lighting?.Effect
            ? Write(Txt.PeripheralEffect, d => d.SetLighting(e, Hex(_colorText) ?? _state?.Lighting?.Color ?? 0x00FF00)) : Task.CompletedTask);
        // A color on an effect without one (off, spectrum) switches to static
        // A wrong number in the picker is said, and the picker goes back to the device's color (typing "999" passed through 9 and 99 first)
        ApplyColorCommand = new AsyncCommand(() => _picker?.Invalid == true
            ? Write(Txt.PeripheralColor, () =>
            {
                ColorText = _state?.Lighting?.Color is { } had ? Hsv.Hex(had) : null;
                _picker.TakeInvalid();
                throw new FormatException(Txt.PeripheralColorNumberInvalid);
            })
            : Release("color", Txt.PeripheralColor, () => Hex(_colorText) is { } c
            ? d => d.SetLighting(_state?.Lighting?.Effect == LightingEffect.Breathing ? LightingEffect.Breathing : LightingEffect.Static, c)
            : null, Txt.PeripheralColorInvalid));
        GmLightCommand = new RelayCommand(p => { if (p is string k) { _gmLight = k; Raise(nameof(GmLights)); Raise(nameof(GmHasColor)); } });
        GmSwatchCommand = new RelayCommand(p => { if (p is string hex) GmColorText = hex; });
        GmRtCommand = new RelayCommand(p => { if (p is string k) { _gmRt = k; Raise(nameof(GmRts)); Raise(nameof(GmRtOn)); } });
        SwatchCommand = new RelayCommand(p => { if (p is string hex) { ColorText = hex; ApplyColorCommand.Execute(null); } }); // a click is a release
        DockBatteryOnCommand = new AsyncCommand(() => SaveDockBattery(true));
        DockBatteryOffCommand = new AsyncCommand(() => SaveDockBattery(false));
        _gamemode = Gamemode();
        _dockBattery = IsDock && Config()?.DockBattery == true;
        BuildTabs();
    }

    // ---------- the tabs over the cards: what the device has, Details last ----------
    readonly TabViewModel _tabMain = new(Txt.PeripheralPerformance, []), _tabBattery = new(Txt.PeripheralBatteryLabel, []), _tabLighting = new(Txt.PeripheralLighting, []),
        _tabKeys = new(Txt.PeripheralKeysTab, []), _tabTest = new(Txt.PeripheralTestTab, []), _tabDetails = new(Txt.Details, []);
    IReadOnlyList<TabViewModel> _tabs = [];
    TabViewModel? _tab;
    public IReadOnlyList<TabViewModel> Tabs => _tabs;
    /// <summary>The first tab until one is chosen (Details before the first read: it is all there is); a chosen tab the device no longer has falls back to it.</summary>
    TabViewModel Tab => _tab is not null && _tabs.Contains(_tab) ? _tab : _tabs[0];
    /// <summary>The list's chosen tab. The list lets go of its item (null) while it takes new tabs: that is not a choice.</summary>
    public TabViewModel? SelectedTab
    {
        get => Tab;
        set { if (value is not null && !ReferenceEquals(value, Tab)) { _tab = value; RaiseTab(); } }
    }
    /// <summary>The chosen tab by its title: the page hands it to the row a new read of the list builds for the same device.</summary>
    internal string? TabTitle
    {
        get => _tab?.Title;
        set { _tab = new[] { _tabMain, _tabBattery, _tabLighting, _tabKeys, _tabTest, _tabDetails }.FirstOrDefault(t => t.Title == value); RaiseTab(); }
    }
    bool OnMain => ReferenceEquals(Tab, _tabMain) || ReferenceEquals(Tab, _tabBattery);
    public bool ShowsPerformance => HasPerformance && OnMain;
    public bool ShowsCorsair => HasCorsair && OnMain;
    public bool ShowsShark => HasShark && OnMain;
    public bool ShowsPower => HasPower && OnMain;
    public bool ShowsLighting => ReferenceEquals(Tab, _tabLighting);
    public bool ShowsKeys => ReferenceEquals(Tab, _tabKeys);
    public bool ShowsTest => ReferenceEquals(Tab, _tabTest);
    public bool ShowsDetails => ReferenceEquals(Tab, _tabDetails);
    /// <summary>The gamemode profile is under every tab of settings.</summary>
    public bool ShowsGamemode => CanGamemode && !ShowsDetails && !ShowsTest;
    void RaiseTab()
    {
        foreach (var n in new[] { nameof(SelectedTab), nameof(ShowsPerformance), nameof(ShowsCorsair), nameof(ShowsShark), nameof(ShowsPower), nameof(ShowsLighting),
                     nameof(ShowsKeys), nameof(ShowsTest), nameof(ShowsDetails), nameof(ShowsGamemode) }) Raise(n);
    }
    /// <summary>After each read: the first tab is Performance (the device's own settings and its power with it) or Battery when that is all it has; a keyboard's light comes before it.</summary>
    void BuildTabs()
    {
        var main = HasPerformance || HasCorsair || HasShark ? _tabMain : HasPower ? _tabBattery : null;
        var light = HasLightingCard ? _tabLighting : null;
        var tabs = (Kind == PeripheralKind.Keyboard ? new[] { light, main } : new[] { main, light })
            .Append(HasSwitches ? _tabKeys : null).Append(Kind == PeripheralKind.Controller ? _tabTest : null).Append(_tabDetails).OfType<TabViewModel>().ToList();
        if (!tabs.SequenceEqual(_tabs))
        {
            _tabs = tabs;
            Raise(nameof(Tabs));
        }
        RaiseTab();
    }
    /// <summary>A headset's sound is the Audio page's; a controller's test is Latency's.</summary>
    public static Action? OpenAudio { get; set; }
    public bool IsHeadset => Kind == PeripheralKind.Headset;
    public ICommand OpenAudioCommand { get; } = new RelayCommand(() => OpenAudio?.Invoke());
    public ICommand OpenLatencyCommand { get; } = new RelayCommand(() => SlowPageViewModel.OpenLatency?.Invoke());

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
    /// <summary>The light as the controls show it (a brightness or color still being chosen included); null while it is off.</summary>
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
    public string LedText => _state?.Lighting is { LastSetByKos: true } k
        ? k.Effect == LightingEffect.Other ? Txt.PeripheralNotSetByKos : Txt.PeripheralLastSetByKos(EffectText(k))
        : !HasLight ? "" : LedBrush is null ? Txt.PeripheralLightOff
        : _state?.Lighting is { } l ? EffectText(l)
        : Txt.PeripheralLightOn;
    static string EffectText(PeripheralLighting l) =>
        Txt.LightingEffectName(l.Effect) + (l.Effect is LightingEffect.Static or LightingEffect.Breathing && l.Color is { } c ? $" · #{c:X6}" : "");
    static Color Rgb(int c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
    static Brush Frozen(Brush b) { b.Freeze(); return b; }
    /// <summary>Color presets: a click fills the color box and writes it.</summary>
    public static IReadOnlyList<string> Swatches { get; } = new[] { "#FF0000", "#FF6A00", "#FFD000", "#00FF40", "#00E5FF", "#0050FF", "#9000FF", "#FFFFFF" };
    public ICommand SwatchCommand { get; }

    public HidDevice Device { get; }
    public PeripheralDriver? Driver { get; }
    public string Name { get; private set; }
    public bool IsSupported => Driver is not null;
    public bool IsUntested => Driver is { Tested: false };
    public bool IsBatteryOnly => Driver is { BatteryOnly: true };
    public PeripheralKind Kind => Driver?.Kind ?? Device.Kind;
    public override string ToString() => Name; // UI Automation names the tile with this
    /// <summary>The tile's second line: how it is connected and its battery (VID:PID when neither is known: it tells two alike apart).</summary>
    public string TileSub => string.Join(" · ", new[] { ConnectionText, BatteryText }.Where(s => !string.IsNullOrEmpty(s))) is { Length: > 0 } t ? t : Txt.HidIds(Device.VendorId, Device.ProductId);
    /// <summary>The state said over the cards; "not supported" and "untested" are in Details (and the picture's tag).</summary>
    public string? HeadNote => Driver is null || Note == Txt.PeripheralUntestedNote ? null : Note;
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
    public string? Note => Driver is null ? Device.Collections.Any(KosToolbox.Core.Peripherals.Asus.AuraLink.IsAura) ? Txt.PeripheralAuraNotRead : Txt.PeripheralNotSupportedNote
        : _state?.Battery?.Asleep == true ? Txt.PeripheralAsleepNote
        : IsBatteryOnly ? Txt.PeripheralBatteryOnlyNote
        : Driver is KosToolbox.Core.Peripherals.Batteries.PlayStationDriver { HasLightBar: true } ? Txt.PeripheralLightBarNote
        : Driver is KosToolbox.Core.Peripherals.Asus.AuraDriver a ? Txt.PeripheralAuraNote(a.IsMainboard)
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
    internal static int? Hex(string? s) => Hsv.ParseHex(s);

    Task Write(string what, Func<PeripheralDriver, PeripheralState> set, string? success = null, string? warning = null) =>
        Write(what, () => set, success, warning);

    /// <summary>
    /// A control of <paramref name="field"/> was let go: writes it, unless it shows what the device has. <paramref name="parse"/> returns
    /// null for an entry that can't be written (the line says <paramref name="invalid"/>; the entry stays to be corrected).
    /// </summary>
    Task Release(string field, string what, Func<Func<PeripheralDriver, PeripheralState>?> parse, string? invalid = null, string? warning = null) =>
        Write(what, () => Unchanged(field) ? null : parse() ?? throw new FormatException(invalid ?? Txt.PeripheralEnterWholeNumber), warning: warning, field: field);

    bool Unchanged(string field) => _shown.TryGetValue(field, out var was) && Equals(_fields[field].Get(), was);
    /// <summary>The field shows what the device has (called where a field is loaded outside <see cref="Show"/>).</summary>
    void Mark(string field) => _shown[field] = _fields[field].Get();

    /// <summary>
    /// One write, read back. It waits for the writes before it instead of being dropped (the control would then show a value the device
    /// doesn't have), and only then asks <paramref name="make"/> what to write: null when there is nothing to write by now (two quick
    /// releases of one control write its last value once), a FormatException for a wrong entry. A failure the device gave no state for
    /// puts the written field back to what the device has (<paramref name="back"/> for a field of a row of its own).
    /// </summary>
    async Task Write(string what, Func<Func<PeripheralDriver, PeripheralState>?> make, string? success = null, string? warning = null, string? field = null, Action? back = null)
    {
        if (Driver is not { } driver) return;
        await _writes.WaitAsync();
        try
        {
            Func<PeripheralDriver, PeripheralState>? set;
            try { set = make(); }
            catch (FormatException ex)
            {
                Say(Txt.PeripheralWriteFailed(ex.Message), "error");
                return;
            }
            if (set is null) return;
            // What the control showed when it was let go. Changed again before the read-back, it is a newer edit: it stays, and its own release writes it.
            var sent = field is null ? null : _fields[field].Get();
            string? Written() => field is not null && Equals(_fields[field].Get(), sent) ? field : null;
            StopTravel(); // the travel reads hold the device's HID lock while they wait
            IsBusy = true;
            try
            {
                Show(await Task.Run(() => set(driver)), Written());
                var cautions = new[] { warning, driver is { Tested: false } ? Txt.PeripheralUntestedApplied(what) : null }.Where(c => c is not null).ToList();
                Say(string.Join(" ", cautions.Prepend(success ?? Txt.PeripheralApplied(what))), cautions.Count > 0 ? "warn" : "good");
                Log.Info($"Peripherals: {Name}: {what} written and read back.");
            }
            catch (ReadBackException ex)
            {
                Show(ex.State, Written());
                Say(Txt.PeripheralWriteFailed(ex.Message), "error");
                Log.Warn($"Peripherals: {Name}: {what}: {ex.Message}");
            }
            catch (Exception ex) when (ex is PeripheralException or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception or System.IO.IOException or TimeoutException)
            {
                if (Written() is { } f && _shown.TryGetValue(f, out var was)) _fields[f].Set(was); // nothing was read back: the control returns to what the device has
                back?.Invoke();
                Say(Txt.PeripheralWriteFailed(ex.Message), "error");
                Log.Warn($"Peripherals: {Name}: {what} failed: {ex.Message}");
            }
        }
        finally
        {
            IsBusy = false;
            _writes.Release();
        }
    }

    /// <summary>
    /// The device as read. A field the user changed since the last read and has not let go of yet keeps what it shows (a read-back of
    /// another field must not wipe it); <paramref name="written"/> is the field this read answers, which always takes the device's value.
    /// </summary>
    void Show(PeripheralState state, string? written = null)
    {
        var edits = _fields.Where(f => f.Key != written && _shown.TryGetValue(f.Key, out var was) && !Equals(f.Value.Get(), was))
            .Select(f => (f.Value.Set, Value: f.Value.Get())).ToList();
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
        foreach (var f in _fields) _shown[f.Key] = f.Value.Get();
        foreach (var (set, value) in edits) set(value);
        Raise(string.Empty); // every derived property
        BuildTabs();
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

