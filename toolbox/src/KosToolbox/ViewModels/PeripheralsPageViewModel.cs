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

/// <summary>What the window's drawer shows for Lighting sync: the page's own fields.</summary>
public sealed record PeripheralsSyncDrawer(PeripheralsPageViewModel Page);

/// <summary>
/// Peripherals: the HID devices connected now, one row per physical device, supported ones first. A device a driver claims (exact VID,
/// PID and collection) is read with getters when the page is shown and on Refresh, its battery again every 60 s while the page is
/// visible; nothing is written except when a control is let go or a named button is clicked. Unclaimed devices are only enumerated (access-0 opens) and dumped. Device changes
/// re-read the list 2.5 s after Windows reports them.
/// </summary>
public sealed class PeripheralsPageViewModel : PageViewModel
{
    readonly PeripheralsSyncDrawer _sync;
    IReadOnlyList<PeripheralRowViewModel> _tiles = [];
    bool _others;
    const int WmDeviceChange = 0x0219, DbtDevNodesChanged = 0x0007;
    readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromSeconds(2.5) };
    readonly DispatcherTimer _battery = new() { Interval = TimeSpan.FromSeconds(60) };
    IReadOnlyList<PeripheralRowViewModel> _devices = Array.Empty<PeripheralRowViewModel>();
    PeripheralRowViewModel? _selected;
    HwndSource? _window;
    string? _loadError;
    bool _loading, _loaded;

    /// <summary>Where the devices come from; the ui-shot probe swaps in a sample list.</summary>
    public static Func<List<HidDevice>> Source { get; set; } = HidDevices.List;
    /// <summary>Which driver claims a device; the ui-shot probe swaps in sample drivers (records only, nothing opened).</summary>
    public static Func<HidDevice, PeripheralDriver?> Claim { get; set; } = PeripheralRegistry.Claim;
    /// <summary>A device that is several on the page (the ASUS Aura controller: one row per channel); empty for the others.</summary>
    public static Func<HidDevice, IReadOnlyList<PeripheralDriver>> Channels { get; set; } = Core.Peripherals.Asus.AuraDriver.Channels;

    public PeripheralsPageViewModel() : base("peripherals", Txt.PagePeripherals, "", Txt.PagePeripheralsSubtitle + " " + Txt.PeripheralsAuraScope) // a mouse (escaped: private-use glyph)
    {
        SelectCommand = new RelayCommand(p => { if (p is PeripheralRowViewModel row) Selected = row; });
        _sync = new PeripheralsSyncDrawer(this);
        SyncCommand = new RelayCommand(() => Drawer = Drawer is null ? _sync : null);
        OthersCommand = new RelayCommand(() =>
        {
            _others = !ShowOthers;
            if (!_others && _selected is { IsSupported: false } && Supported.FirstOrDefault() is { } first) Selected = first; // its tile is leaving
            RaiseTiles();
        });
        // A read still running when the timer fires: try again later rather than miss the change.
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            if (_loading) _debounce.Start();
            else MainViewModel.Fire(RefreshAsync());
        };
        _battery.Tick += (_, _) => MainViewModel.Fire(Batteries());
        SyncEffectCommand = new RelayCommand(p => { if (p is string k && Enum.TryParse<LightingEffect>(k, out var e)) { _syncEffect = e; Raise(nameof(SyncEffects)); Raise(nameof(SyncHasColor)); } });
        SyncApplyCommand = new AsyncCommand(ApplySync);
    }

    /// <summary>The list and the selected device scroll on their own, side by side.</summary>
    public override bool ScrollsItself => true;
    public ICommand SelectCommand { get; }
    public IReadOnlyList<PeripheralRowViewModel> Devices
    {
        get => _devices;
        private set { Set(ref _devices, value); Raise(nameof(HasDevices)); Raise(nameof(Supported)); Raise(nameof(Unsupported)); RaiseTiles(); }
    }
    // ---------- the tiles on top: the supported devices; the others once asked for ----------
    public ICommand OthersCommand { get; }
    /// <summary>The devices without support are tiles too once asked for, when there is no other, and while one of them is the chosen device.</summary>
    public bool ShowOthers => _others || !HasSupported || _selected is { IsSupported: false };
    public bool HasOthers => HasSupported && HasUnsupported;
    public string OthersText => Txt.PeripheralsOthers(Unsupported.Count);
    public IReadOnlyList<PeripheralRowViewModel> Tiles => _tiles;
    /// <summary>The list's chosen device. The list lets go of its item (null) while it takes new tiles: that is not a choice.</summary>
    public PeripheralRowViewModel? SelectedDevice { get => _selected; set => SelectCommand.Execute(value); }
    void RaiseTiles()
    {
        var tiles = ShowOthers ? _devices : Supported;
        if (!tiles.SequenceEqual(_tiles)) // the same tiles stay the same list: the one with the keyboard focus keeps it
        {
            _tiles = tiles;
            Raise(nameof(Tiles));
        }
        foreach (var n in new[] { nameof(SelectedDevice), nameof(ShowOthers), nameof(HasOthers), nameof(OthersText) }) Raise(n);
    }
    /// <summary>Lighting sync, in the window's drawer.</summary>
    public ICommand SyncCommand { get; }
    public IReadOnlyList<PeripheralRowViewModel> Supported => _devices.Where(d => d.IsSupported).ToList();
    public IReadOnlyList<PeripheralRowViewModel> Unsupported => _devices.Where(d => !d.IsSupported).ToList();
    public bool HasSupported => Supported.Count > 0;
    public bool HasUnsupported => Unsupported.Count > 0;
    public bool HasDevices => _devices.Count > 0;
    public bool IsEmpty => _loaded && _devices.Count == 0 && _loadError is null;
    public bool IsLoading { get => _loading; private set => Set(ref _loading, value); }
    public string? LoadError { get => _loadError; private set => Set(ref _loadError, value); }

    public PeripheralRowViewModel? Selected
    {
        get => _selected;
        private set
        {
            if (!Set(ref _selected, value)) return;
            foreach (var d in _devices) d.IsSelected = ReferenceEquals(d, value);
            RaiseTiles();
        }
    }

    public override async Task RefreshAsync()
    {
        if (_loading) return;
        IsLoading = true;
        var (keep, tab) = (_selected?.Device.Key, _selected?.TabTitle);
        try
        {
            var devices = await Task.Run(() => Source().SelectMany(d => SafeChannels(d) is { Count: > 0 } channels
                ? channels.Select(c => (c.Device, Driver: (PeripheralDriver?)c)) : new[] { (Device: d, Driver: SafeClaim(d)) }).ToList());
            Devices = devices.Select(d => new PeripheralRowViewModel(d.Device, d.Driver))
                .OrderBy(r => r.IsSupported ? 0 : 1).ThenBy(r => r.Kind).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            Raise(nameof(HasSupported));
            Raise(nameof(HasUnsupported));
            LoadError = null;
        }
        catch (Exception ex)
        {
            Log.Error("Reading HID devices failed", ex);
            Devices = Array.Empty<PeripheralRowViewModel>();
            LoadError = Txt.PeripheralsReadFailed(ex.Message);
        }
        finally
        {
            _loaded = true;
            IsLoading = false;
            Raise(nameof(IsEmpty));
        }
        Selected = _devices.FirstOrDefault(r => r.Device.Key == keep) ?? _devices.FirstOrDefault();
        if (_selected is { } same && same.Device.Key == keep) same.TabTitle = tab; // the same device on a new read: the tab it was on
        // One device at a time: drivers on different devices are independent, but this keeps the bus quiet.
        foreach (var row in _devices.Where(r => r.IsSupported).ToList()) await row.ReadAsync();
        Raise(nameof(SyncRows));
        Raise(nameof(HasSync));
    }

    /// <summary>One device that fails while its channels are read is listed as itself; the others stay.</summary>
    static IReadOnlyList<PeripheralDriver> SafeChannels(HidDevice d)
    {
        try { return Channels(d); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or UnauthorizedAccessException)
        {
            Log.Warn($"Peripherals: reading the channels of {d.VendorId:X4}:{d.ProductId:X4} failed: {ex.Message}");
            return [];
        }
    }

    static PeripheralDriver? SafeClaim(HidDevice d)
    {
        try { return Claim(d); }
        catch (ArgumentException) { return null; }
    }

    // ---------- lighting sync: one effect and color on the checked devices, applied now or saved for gamemode ----------
    LightingEffect _syncEffect = LightingEffect.Static;
    string? _syncColor = "#FF0000";
    public IReadOnlyList<PeripheralRowViewModel> SyncRows => _devices.Where(d => d.CanSync).ToList();
    public bool HasSync => SyncRows.Count >= 2;
    public IReadOnlyList<OptionItem> SyncEffects => new[] { LightingEffect.Off, LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Spectrum }
        .Select(e => new OptionItem(e.ToString(), Txt.LightingEffectName(e)) { IsSelected = e == _syncEffect }).ToList();
    public bool SyncHasColor => _syncEffect is LightingEffect.Static or LightingEffect.Breathing;
    public string? SyncColorText { get => _syncColor; set => Set(ref _syncColor, value); }
    /// <summary>The color applied to every checked device; Apply to all writes (the picker only edits the box).</summary>
    public ColorPicker SyncPicker => _syncPicker ??= new(this, nameof(SyncColorText), () => _syncColor, v => SyncColorText = v);
    ColorPicker? _syncPicker;
    public ICommand SyncEffectCommand { get; }
    public ICommand SyncApplyCommand { get; }

    /// <summary>The checked devices and the color, or null after an error toast.</summary>
    (List<PeripheralRowViewModel> Rows, int Color)? SyncChoice()
    {
        var rows = SyncRows.Where(r => r.IsSynced).ToList();
        if (rows.Count == 0) { Toasts.Show(Txt.PeripheralWriteFailed(Txt.PeripheralSyncNone), ToastKind.Error); return null; }
        if (!SyncHasColor) return (rows, 0);
        if (PeripheralRowViewModel.Hex(_syncColor) is { } c) return (rows, c);
        Toasts.Show(Txt.PeripheralWriteFailed(Txt.PeripheralColorInvalid), ToastKind.Error);
        return null;
    }

    /// <summary>Each checked device in turn, each write read back (a toast per device).</summary>
    async Task ApplySync()
    {
        if (SyncChoice() is not { } choice) return;
        foreach (var row in choice.Rows) await row.ApplySync(_syncEffect, choice.Color);
    }

    async Task Batteries()
    {
        foreach (var row in _devices.Where(r => r.IsSupported && r.HasBattery).ToList()) await row.ReadBatteryAsync();
    }

    /// <summary>While shown, device changes re-read the list (DBT_DEVNODES_CHANGED reaches top-level windows without registering).</summary>
    public override void OnShown(bool shown)
    {
        if (shown)
        {
            _battery.Start();
            if (_window is null && Application.Current?.MainWindow is { } w && PresentationSource.FromVisual(w) is HwndSource source)
            {
                _window = source;
                source.AddHook(OnMessage);
            }
        }
        else
        {
            foreach (var d in _devices) d.StopTravel();
            _battery.Stop();
            _window?.RemoveHook(OnMessage);
            _window = null;
            _debounce.Stop();
        }
    }

    IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmDeviceChange && wParam == DbtDevNodesChanged)
        {
            _debounce.Stop(); // a burst of changes (a receiver's interfaces arriving one by one) gives one read
            _debounce.Start();
        }
        return IntPtr.Zero;
    }
}
