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

/// <summary>The live key travel of a device row (ROYUAN magnetic boards).</summary>
public sealed partial class PeripheralRowViewModel
{
    // ---------- live key travel (ROYUAN magnetic boards; a RAM flag on the keyboard, off when the page or the device is left) ----------
    RoyuanTravelStream? _travel;
    CancellationTokenSource? _travelStop;
    string? _travelText;
    double _travelMm;
    public bool CanTravel => Driver is RoyuanDriver && CanSwitches;
    public bool TravelOn => _travel is not null;
    public string TravelButtonText => TravelOn ? Txt.PeripheralTravelStop : Txt.PeripheralTravelStart;
    public string? TravelText { get => _travelText; private set => Set(ref _travelText, value); }
    public double TravelMm { get => _travelMm; private set => Set(ref _travelMm, value); }
    public ICommand TravelCommand { get; }

    async Task ToggleTravel()
    {
        if (TravelOn) { StopTravel(); return; }
        if (Driver is not RoyuanDriver driver || _busy) return;
        try { _travel = await Task.Run(driver.StartTravelStream); }
        catch (Exception ex) when (ex is PeripheralException or System.ComponentModel.Win32Exception or System.IO.IOException or TimeoutException)
        {
            Toasts.Show(Txt.PeripheralTravelFailed(ex.Message), ToastKind.Error);
            return;
        }
        TravelText = Txt.PeripheralTravelHint;
        TravelMm = 0;
        Raise(nameof(TravelOn));
        Raise(nameof(TravelButtonText));
        var stream = _travel;
        var stop = _travelStop = new CancellationTokenSource();
        var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        _ = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
                if (stream.Next(200) is { } k)
                    ui.BeginInvoke(() =>
                    {
                        if (stop.IsCancellationRequested) return;
                        TravelText = Txt.PeripheralTravelKey(k.Slot, k.Mm);
                        TravelMm = k.Mm;
                        if (_caps.FirstOrDefault(c => c.Slot == k.Slot) is { } cap) cap.LiveMm = k.Mm;
                    });
            stream.Dispose(); // turns the stream off on the keyboard
        });
    }

    /// <summary>Stops the live travel (the reading loop turns it off on the keyboard and closes the collection).</summary>
    public void StopTravel()
    {
        if (_travel is null) return;
        _travelStop?.Cancel();
        _travel = null;
        TravelText = null;
        TravelMm = 0;
        foreach (var cap in _caps) cap.LiveMm = 0;
        Raise(nameof(TravelOn));
        Raise(nameof(TravelButtonText));
    }
    public string? ActuationText { get => _actText; set { if (Set(ref _actText, value)) Raise(nameof(ActuationSlider)); } }
    public double ActuationSlider { get => Mm(_actText) ?? _state?.Magnetic?.ActuationMm ?? 2; set => ActuationText = MmText(SnapMm(value)); }
    public bool RapidTrigger { get => _rapidTrigger; set => Set(ref _rapidTrigger, value); }
    public string? RtPressText { get => _rtPressText; set => Set(ref _rtPressText, value); }
    public string? RtReleaseText { get => _rtReleaseText; set => Set(ref _rtReleaseText, value); }
    public string? DeadZoneText { get => _deadZoneText; set => Set(ref _deadZoneText, value); }
    double SnapMm(double mm) => _state?.Magnetic?.StepMm is { } s and > 0 ? Math.Round(mm / s) * s : Math.Round(mm, 2);
    static string MmText(double mm) => mm.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>Millimetres typed with a dot or a comma.</summary>
    static double? Mm(string? s) => double.TryParse(s?.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
    public ICommand ProfileCommand { get; }
    public IReadOnlyList<OptionItem> Profiles => _state is { Profile: { } active, Profiles: { } count }
        ? Enumerable.Range(1, count).Select(n => new OptionItem(n.ToString(), Txt.PeripheralProfileItem(n)) { IsSelected = n == active }).ToList()
        : Array.Empty<OptionItem>();
    public bool HasProfile => Profiles.Count > 0;
    public bool CanProfile => Writable.Contains(PeripheralSetting.Profile);
    public bool OnboardMode => _state?.OnboardMode == true && Writable.Contains(PeripheralSetting.HostMode);

    public bool HasBattery => _state?.Battery is not null;
    public bool HasSleep => _state?.SleepSeconds is not null;
    public bool HasLow => _state?.LowBatteryPercent is not null;
    public bool HasPower => HasBattery || HasSleep || HasLow;
    public bool CanSleep => Writable.Contains(PeripheralSetting.Sleep);
    public bool CanLow => Writable.Contains(PeripheralSetting.LowBattery);
    public bool HasBrightness => _state?.Brightness is not null;
    public bool CanBrightness => Writable.Contains(PeripheralSetting.Brightness);
    public bool HasLighting => _state?.Lighting is not null;
    public bool CanLighting => Writable.Contains(PeripheralSetting.Lighting);
    public bool HasLightingCard => HasBrightness || HasLighting || IsDock;
    /// <summary>The effects offered; none is selected when the device has one the toolbox doesn't offer.</summary>
    public IReadOnlyList<OptionItem> Effects => _state?.Lighting is { } l && Driver is { } d
        ? d.Effects
            .Select(e => new OptionItem(e.ToString(), Txt.LightingEffectName(e)) { IsSelected = e == l.Effect }).ToList()
        : Array.Empty<OptionItem>();
    public ICommand EffectCommand { get; }
    public ICommand ApplyColorCommand { get; }

    public string? DpiText { get => _dpiText; set { if (Set(ref _dpiText, value)) Raise(nameof(DpiSlider)); } }
    /// <summary>The sliders only move the text (and the picture); Apply is the one write.</summary>
    /// <summary>Logarithmic: 400, 800 and 1600 sit apart instead of in the first tenth of a 100–20000 track.</summary>
    public double DpiSlider { get => LogDpi(Int(_dpiText) ?? Dpi?.X); set => DpiText = Snap(Math.Exp(value)).ToString(); }
    public double DpiLogMin => LogDpi(Dpi?.Min);
    public double DpiLogMax => LogDpi(Dpi?.Max);
    static double LogDpi(int? v) => Math.Log(Math.Max(1, v ?? 1));
    double DpiStep => Dpi?.Step is > 0 and var step ? step : 50;
    int Snap(double v) => Math.Clamp((int)(Math.Round(v / DpiStep) * DpiStep), Dpi?.Min ?? 1, Dpi?.Max ?? int.MaxValue);
    public string? SleepText { get => _sleepText; set => Set(ref _sleepText, value); }
    public string? LowText { get => _lowText; set => Set(ref _lowText, value); }
    public string? BrightnessText { get => _brightText; set { if (Set(ref _brightText, value)) { Raise(nameof(BrightnessSlider)); Raise(nameof(LedBrush)); Raise(nameof(LedText)); } } }
    public double BrightnessSlider { get => Int(_brightText) ?? _state?.Brightness ?? 0; set => BrightnessText = ((int)Math.Round(value)).ToString(); }
    public string? ColorText
    {
        get => _colorText;
        set
        {
            if (!Set(ref _colorText, value)) return;
            foreach (var n in new[] { nameof(LedBrush), nameof(RedSlider), nameof(GreenSlider), nameof(BlueSlider) }) Raise(n);
        }
    }
    /// <summary>The color's red, green and blue (0-255), from the box (or the device's color while the box isn't a color); a move rewrites the box.</summary>
    public double RedSlider { get => ColorPart(16); set => SetColorPart(16, value); }
    public double GreenSlider { get => ColorPart(8); set => SetColorPart(8, value); }
    public double BlueSlider { get => ColorPart(0); set => SetColorPart(0, value); }
    int ShownColor => Hex(_colorText) ?? _state?.Lighting?.Color ?? 0;
    double ColorPart(int shift) => (ShownColor >> shift) & 0xFF;
    void SetColorPart(int shift, double value)
    {
        var part = (int)Math.Clamp(Math.Round(value), 0, 255);
        if (part != (int)ColorPart(shift)) ColorText = $"#{(ShownColor & ~(0xFF << shift)) | part << shift:X6}";
    }

    /// <summary>Reads everything the driver knows (getters only). Runs off the UI thread; the result is applied on it.</summary>
    public async Task ReadAsync()
    {
        if (Driver is not { } driver || _busy) return;
        await _writes.WaitAsync(); // free: a write would have the row busy
        StopTravel(); // the travel reads hold the device's HID lock while they wait
        IsBusy = true;
        try
        {
            var (state, vendor) = await Task.Run(() => (driver.Read(), PeripheralRegistry.RunningVendorApp(driver.Family)));
            VendorNote = vendor is null ? null : driver is KosToolbox.Core.Peripherals.Asus.AuraDriver ? Txt.PeripheralAuraVendorApp : Txt.PeripheralVendorApp(vendor);
            Show(state);
            Error = null;
        }
        catch (Exception ex) when (ex is PeripheralException or System.ComponentModel.Win32Exception or System.IO.IOException or TimeoutException or InvalidOperationException)
        {
            Log.Warn($"Peripherals: reading {Name} failed: {ex.Message}");
            Error = Txt.PeripheralReadFailed(ex.Message);
        }
        finally
        {
            IsBusy = false;
            _writes.Release();
        }
    }

    /// <summary>The battery only (the 60 s refresh while the page is shown).</summary>
    public async Task ReadBatteryAsync()
    {
        if (Driver is not { } driver || _busy || _state is null) return;
        await _writes.WaitAsync(); // a control let go meanwhile is written after this read
        try
        {
            var battery = await Task.Run(driver.ReadBattery);
            _state = _state with { Battery = battery };
            Raise(string.Empty); // the battery line and the picture; the fields keep what they show
        }
        catch (Exception ex) when (ex is PeripheralException or System.ComponentModel.Win32Exception or System.IO.IOException or TimeoutException) { } // the battery line keeps its last value; the next refresh tries again
        finally { _writes.Release(); }
    }

    Task Invalid(string? problem = null)
    {
        Say(Txt.PeripheralWriteFailed(problem ?? Txt.PeripheralEnterWholeNumber), "error");
        return Task.CompletedTask;
    }
}
