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

/// <summary>
/// Peripherals: the HID devices connected now, one row per physical device, supported ones first. A device a driver claims (exact VID,
/// PID and collection) is read with getters when the page is shown and on Refresh, its battery again every 60 s while the page is
/// visible; nothing is written except by a click. Unclaimed devices are only enumerated (access-0 opens) and dumped. Device changes
/// re-read the list 2.5 s after Windows reports them.
/// </summary>
public sealed class PeripheralsPageViewModel : PageViewModel
{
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

    public PeripheralsPageViewModel() : base("peripherals", Txt.PagePeripherals, "", Txt.PagePeripheralsSubtitle) // a mouse (escaped: private-use glyph)
    {
        SelectCommand = new RelayCommand(p => { if (p is PeripheralRowViewModel row) Selected = row; });
        // A read still running when the timer fires: try again later rather than miss the change.
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            if (_loading) _debounce.Start();
            else MainViewModel.Fire(RefreshAsync());
        };
        _battery.Tick += (_, _) => MainViewModel.Fire(Batteries());
        SyncEffectCommand = new RelayCommand(p => { if (p is string k && Enum.TryParse<LightingEffect>(k, out var e)) { _syncEffect = e; Raise(nameof(SyncEffects)); Raise(nameof(SyncHasColor)); } });
        SyncSwatchCommand = new RelayCommand(p => { if (p is string hex) SyncColorText = hex; });
        SyncApplyCommand = new AsyncCommand(ApplySync);
        SyncGamemodeCommand = new RelayCommand(SyncGamemode);
    }

    /// <summary>The list and the selected device scroll on their own, side by side.</summary>
    public override bool ScrollsItself => true;
    public ICommand SelectCommand { get; }
    public IReadOnlyList<PeripheralRowViewModel> Devices
    {
        get => _devices;
        private set { Set(ref _devices, value); Raise(nameof(HasDevices)); Raise(nameof(Supported)); Raise(nameof(Unsupported)); }
    }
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
        }
    }

    public override async Task RefreshAsync()
    {
        if (_loading) return;
        IsLoading = true;
        var keep = _selected?.Device.Key;
        try
        {
            var devices = await Task.Run(() => Source().Select(d => (Device: d, Driver: SafeClaim(d))).ToList());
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
        // One device at a time: drivers on different devices are independent, but this keeps the bus quiet.
        foreach (var row in _devices.Where(r => r.IsSupported).ToList()) await row.ReadAsync();
        Raise(nameof(SyncRows));
        Raise(nameof(HasSync));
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
    public static IReadOnlyList<string> Swatches => PeripheralRowViewModel.Swatches;
    public ICommand SyncEffectCommand { get; }
    public ICommand SyncSwatchCommand { get; }
    public ICommand SyncApplyCommand { get; }
    public ICommand SyncGamemodeCommand { get; }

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

    /// <summary>The same light in each checked device's gamemode profile (off, or the effect and color); the rest of each profile kept.</summary>
    void SyncGamemode()
    {
        if (SyncChoice() is not { } choice) return;
        // A light bar takes off or one color, and needs a color set on its page to go back to
        var rows = choice.Rows.Where(r => r.CanGmLightChoice && (_syncEffect == LightingEffect.Off || r.CanGmEffect)
            && (!r.IsLightBar || r.LightBarNow is not null && _syncEffect is LightingEffect.Off or LightingEffect.Static)).ToList();
        try
        {
            if (!PeripheralRowViewModel.IsAdmin()) throw new InvalidOperationException(Txt.GpuGamemodeNeedsAdmin);
            if (rows.Count == 0) throw new InvalidOperationException(Txt.PeripheralSyncNone);
            var config = GamemodePeripheral.Load() ?? new GamemodePeripheral();
            foreach (var row in rows)
            {
                var e = config.Devices.FirstOrDefault(x => x.VendorId == row.Device.VendorId && x.ProductId == row.Device.ProductId);
                if (e is null) config.Devices.Add(e = new GamemodePeripheralEntry { VendorId = row.Device.VendorId, ProductId = row.Device.ProductId, Name = row.Name });
                var off = _syncEffect == LightingEffect.Off;
                if (row.IsLightBar) (e.LightBar, e.LightBarAfter) = (off ? 0 : choice.Color, row.LightBarNow);
                else (e.Brightness, e.Effect, e.Color) = (off ? 0 : null, off ? null : _syncEffect, SyncHasColor ? choice.Color : null);
            }
            config.Suspended = false;
            config.Save();
            foreach (var row in rows) row.ReloadGamemode();
            Toasts.Show(Txt.PeripheralSyncGamemodeSaved);
            Log.Info($"Peripherals: lighting sync saved for gamemode on {string.Join(", ", rows.Select(r => r.Name))}: {_syncEffect}.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            Toasts.Show(Txt.PeripheralWriteFailed(ex.Message), ToastKind.Error);
        }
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
