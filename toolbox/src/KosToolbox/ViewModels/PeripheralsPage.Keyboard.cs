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

/// <summary>The keyboard part of a device row: the keys, key mode, remap, per-key colors and macros.</summary>
public sealed partial class PeripheralRowViewModel
{
    // ---------- the keyboard: one cap per key, chosen by click; the Switches editor then applies to the chosen keys only ----------
    readonly HashSet<int> _chosen = new();
    IReadOnlyList<KeyCapViewModel> _caps = Array.Empty<KeyCapViewModel>();
    public IReadOnlyList<KeyCapViewModel> KeyCaps { get => _caps; private set => Set(ref _caps, value); }
    public bool HasKeyCaps => _caps.Count > 0;
    public ICommand KeyCommand { get; }
    public ICommand SelectAllKeysCommand { get; }
    public ICommand ClearKeysCommand { get; }

    void BuildCaps()
    {
        if (Driver is not RoyuanDriver { Layout: { } layout, Keymap: { } keymap } r) { KeyCaps = Array.Empty<KeyCapViewModel>(); return; }
        _chosen.IntersectWith(layout.Select(k => k.Slot));
        KeyCaps = layout.Select(k => new KeyCapViewModel(k, keymap[k.Slot].Label, r.KeyTravel(new[] { k.Slot }) is { } t ? MmText(t.ActuationMm) : null)
            { IsSelected = _chosen.Contains(k.Slot), Paint = k.Slot < RoyuanCodec.PictureKeys ? _picture[k.Slot] : 0 }).ToList();
    }

    void Choose(IEnumerable<int> slots, bool? on = null)
    {
        foreach (var slot in slots)
        {
            var cap = _caps.FirstOrDefault(c => c.Slot == slot);
            if (cap is null) continue;
            cap.IsSelected = on ?? !cap.IsSelected;
            if (cap.IsSelected) _chosen.Add(slot); else _chosen.Remove(slot);
        }
        LoadSwitchFields();
        LoadKeyMode();
        LoadRemap();
        Raise(nameof(SwitchesMixed));
        Raise(nameof(SwitchesMixedText));
        Raise(nameof(KeysChosenText));
    }

    // ---------- key mode (one chosen key; two for snap tap) ----------
    byte _modeKind;
    bool _modeRepeat;
    string? _holdMsText, _dksPointText;
    UsageOption? _holdKey, _tapKey;
    /// <summary>The key codes a sub-layer can take: none, then the HID keyboard usages with their names.</summary>
    public static IReadOnlyList<UsageOption> Usages { get; } = new[] { new UsageOption(0, Txt.PeripheralModeNone) }
        .Concat(Enumerable.Range(0x04, 0x70).Concat(Enumerable.Range(0xE0, 8)).Select(u => new UsageOption((byte)u, RoyuanKey.Usage((byte)u)))).ToList();
    public IReadOnlyList<DksRowViewModel> DksRows { get; } = Enumerable.Range(0, 4).Select(i => new DksRowViewModel(i)).ToList();
    public bool CanKeyMode => Driver is RoyuanDriver && CanSwitches && _chosen.Count is 1 or 2;
    public string KeyModeHint => _chosen.Count switch { 1 when _modeKind == RoyuanCodec.KindSnap => Txt.PeripheralModeSnapNeedsTwo, 1 => "", 2 when _modeKind == RoyuanCodec.KindSnap => Txt.PeripheralModeSnapNote, 2 => Txt.PeripheralModeSnapNeedsTwo, _ => Txt.PeripheralModeOneKey };
    public IReadOnlyList<OptionItem> ModeKinds => new (byte Kind, string Label)[]
    {
        (RoyuanCodec.KindPlain, Txt.PeripheralModePlain), (RoyuanCodec.KindSnap, Txt.PeripheralModeSnap), (RoyuanCodec.KindToggle, Txt.PeripheralModeToggle),
        (RoyuanCodec.KindModTap, Txt.PeripheralModeModTap), (RoyuanCodec.KindDks, Txt.PeripheralModeDks),
    }.Select(k => new OptionItem(k.Kind.ToString(), k.Label) { IsSelected = k.Kind == (_modeKind == RoyuanCodec.KindToggleRepeat ? RoyuanCodec.KindToggle : _modeKind) }).ToList();
    public ICommand ModeKindCommand { get; }
    public ICommand ApplyModeCommand { get; }
    public bool ModeIsToggle => _modeKind is RoyuanCodec.KindToggle or RoyuanCodec.KindToggleRepeat;
    public bool ModeIsModTap => _modeKind == RoyuanCodec.KindModTap;
    public bool ModeIsDks => _modeKind == RoyuanCodec.KindDks;
    public string ModeNote => _modeKind switch
    {
        RoyuanCodec.KindToggle or RoyuanCodec.KindToggleRepeat => Txt.PeripheralModeToggleNote, RoyuanCodec.KindModTap => Txt.PeripheralModeModTapNote,
        RoyuanCodec.KindDks => Txt.PeripheralModeDksNote, _ => "",
    };
    public bool ModeRepeat { get => _modeRepeat; set => Set(ref _modeRepeat, value); }
    public string? HoldMsText { get => _holdMsText; set => Set(ref _holdMsText, value); }
    public string? DksPointText { get => _dksPointText; set => Set(ref _dksPointText, value); }
    public UsageOption? HoldKey { get => _holdKey; set => Set(ref _holdKey, value); }
    public UsageOption? TapKey { get => _tapKey; set => Set(ref _tapKey, value); }

    static UsageOption? Option(RoyuanKey k) => k.Type == 0 ? Usages.FirstOrDefault(u => u.Code == k.B) : null;

    void LoadKeyMode()
    {
        if (Driver is not RoyuanDriver r || _chosen.Count == 0 || r.KeyMode(_chosen.First()) is not { } m) { RaiseMode(); return; }
        _modeKind = _chosen.Count == 2 ? RoyuanCodec.KindSnap : m.Kind;
        ModeRepeat = m.Kind == RoyuanCodec.KindToggleRepeat;
        HoldMsText = (m.HoldMs > 0 ? m.HoldMs : 200).ToString();
        DksPointText = MmText(m.DksPointMm > 0 ? m.DksPointMm : 0.5);
        HoldKey = Option(m.Layers[0]);
        TapKey = Option(m.Layers[1]);
        for (var i = 0; i < 4; i++) DksRows[i].Load(Option(m.Layers[i]), m.Actions[i]);
        RaiseMode();
    }

    void RaiseMode()
    {
        foreach (var n in new[] { nameof(CanKeyMode), nameof(KeyModeHint), nameof(ModeKinds), nameof(ModeIsToggle), nameof(ModeIsModTap), nameof(ModeIsDks), nameof(ModeNote) }) Raise(n);
    }

    Task ApplyMode()
    {
        if (Driver is not RoyuanDriver r || _chosen.Count == 0 || r.KeyMode(_chosen.First()) is not { } now) return Task.CompletedTask;
        var slot = _chosen.First();
        RoyuanKeyMode? want = _modeKind switch
        {
            RoyuanCodec.KindSnap when _chosen.Count == 2 => now with { Kind = RoyuanCodec.KindSnap, Partner = _chosen.Last() },
            RoyuanCodec.KindPlain when _chosen.Count == 1 => now with { Kind = RoyuanCodec.KindPlain, Partner = null },
            RoyuanCodec.KindToggle or RoyuanCodec.KindToggleRepeat when _chosen.Count == 1 =>
                now with { Kind = _modeRepeat ? RoyuanCodec.KindToggleRepeat : RoyuanCodec.KindToggle, Partner = null },
            RoyuanCodec.KindModTap when _chosen.Count == 1 && Int(_holdMsText) is { } ms && _holdKey is { Code: > 0 } hold && _tapKey is { Code: > 0 } tap =>
                now with { Kind = RoyuanCodec.KindModTap, Partner = null, HoldMs = ms, Layers = new[] { hold.Key, tap.Key, now.Layers[2], now.Layers[3] } },
            RoyuanCodec.KindDks when _chosen.Count == 1 && Mm(_dksPointText) is { } mm && DksRows[0].Key is { Code: > 0 } =>
                now with { Kind = RoyuanCodec.KindDks, Partner = null, DksPointMm = mm, Actions = DksRows.Select(d => d.Actions).ToArray(),
                    Layers = DksRows.Select(d => d.Key?.Key ?? default).ToArray() },
            _ => null,
        };
        return want is null ? Invalid(Txt.PeripheralModeInvalid)
            : Write(Txt.PeripheralKeyMode, d => ((RoyuanDriver)d).SetKeyMode(slot, want), warning: Txt.PeripheralSwitchesStored(_state?.Profile));
    }

    // ---------- remap (one chosen key): base layer, Fn layer, factory default ----------
    UsageOption? _remapKey, _remapFn;
    public bool CanRemap => Driver is RoyuanDriver && CanSwitches && _chosen.Count == 1;
    public UsageOption? RemapKey { get => _remapKey; set => Set(ref _remapKey, value); }
    public UsageOption? RemapFn { get => _remapFn; set => Set(ref _remapFn, value); }
    /// <summary>What the chosen key has now, whatever its kind (a consumer key, Fn, a macro): a list choice left empty keeps it.</summary>
    public string RemapKeyLabel => $"{Txt.PeripheralRemapKey}: {KeyNow(r => r.Keymap)}";
    public string RemapFnLabel => $"{Txt.PeripheralRemapFn}: {KeyNow(r => r.FnLayer)}";
    string KeyNow(Func<RoyuanDriver, IReadOnlyList<RoyuanKey>?> layer) =>
        Driver is RoyuanDriver r && _chosen.Count == 1 && layer(r) is { } l && l[_chosen.First()] is var k ? (k.IsEmpty ? Txt.PeripheralModeNone : k.Label) : "";
    public ICommand ApplyRemapCommand { get; }
    public ICommand RemapDefaultCommand { get; }

    void LoadRemap()
    {
        if (Driver is RoyuanDriver r && _chosen.Count == 1)
        {
            var slot = _chosen.First();
            RemapKey = r.Keymap is { } k ? Option(k[slot]) : null;
            RemapFn = r.FnLayer is { } f ? Option(f[slot]) : null;
        }
        Raise(nameof(CanRemap));
        Raise(nameof(RemapKeyLabel));
        Raise(nameof(RemapFnLabel));
    }

    Task ApplyRemap()
    {
        if (Driver is not RoyuanDriver || _chosen.Count != 1) return Task.CompletedTask;
        var slot = _chosen.First();
        var key = _remapKey?.Key; // an empty choice keeps what the key has (it can be a kind the list doesn't offer)
        var fn = _remapFn?.Key;
        // Either list let go writes what differs from the keyboard; a choice it already has writes nothing.
        return Write(Txt.PeripheralRemap, () => Driver is RoyuanDriver now && (key is null || now.Keymap?[slot] == key) && (fn is null || now.FnLayer?[slot] == fn) ? null : d =>
        {
            var driver = (RoyuanDriver)d;
            var state = key is { } k && driver.Keymap?[slot] != k ? driver.SetKey(slot, 0, k) : d.Read();
            return fn is { } f && driver.FnLayer?[slot] != f ? driver.SetFnKey(slot, f) : state;
        }, warning: Txt.PeripheralSwitchesStored(_state?.Profile));
    }

    Task RemapDefault()
    {
        if (Driver is not RoyuanDriver { Identified: { } model } || _chosen.Count != 1 || model.Default(_chosen.First()) is not { } key) return Task.CompletedTask;
        var slot = _chosen.First();
        return Write(Txt.PeripheralRemapDefault, d => ((RoyuanDriver)d).SetKey(slot, 0, key));
    }

    // ---------- per-key colors: painted here (the keyboard can't report them), sent whole, never confirmed by a read ----------
    readonly int[] _picture = Enumerable.Repeat(0xFFFFFF, RoyuanCodec.PictureKeys).ToArray();
    string? _paintText = "#FFFFFF";
    public string? PaintText { get => _paintText; set => Set(ref _paintText, value); }
    /// <summary>The color keys are painted with; Paint, Fill and Send write (the picker only edits the box).</summary>
    public ColorPicker PaintPicker => _paintPicker ??= new(this, nameof(PaintText), () => _paintText, v => PaintText = v);
    ColorPicker? _paintPicker;
    public ICommand PaintCommand { get; }
    public ICommand FillCommand { get; }
    public ICommand SendPictureCommand { get; }

    Task Paint(bool all)
    {
        if (Hex(_paintText) is not { } color) return Invalid(Txt.PeripheralColorInvalid);
        foreach (var cap in _caps.Where(c => all || _chosen.Contains(c.Slot)))
            if (cap.Slot < RoyuanCodec.PictureKeys) { _picture[cap.Slot] = color; cap.Paint = color; }
        return Task.CompletedTask;
    }

    async Task SendPicture()
    {
        await Write(Txt.PeripheralPictureSend, d => ((RoyuanDriver)d).SendPicture(_picture.ToArray()), Txt.PeripheralPictureSent);
    }

    // ---------- macros ----------
    int _macroSlot, _macroMode;
    string? _macroRepeat = "1", _macroSteps;
    public bool HasMacros => Driver is RoyuanDriver { MacroWrites: true } && CanSwitches;
    public bool HasPicture => Driver is RoyuanDriver && CanSwitches;
    public IReadOnlyList<int> MacroSlots { get; } = Enumerable.Range(1, RoyuanMacro.Slots).ToList();
    public int MacroSlot { get => _macroSlot + 1; set => Set(ref _macroSlot, Math.Clamp(value - 1, 0, RoyuanMacro.Slots - 1)); }
    public string? MacroRepeat { get => _macroRepeat; set => Set(ref _macroRepeat, value); }
    public string? MacroSteps { get => _macroSteps; set => Set(ref _macroSteps, value); }
    public IReadOnlyList<string> MacroModes => Txt.PeripheralMacroModes;
    public int MacroMode { get => _macroMode; set => Set(ref _macroMode, value); }
    public ICommand MacroLoadCommand { get; }
    public ICommand MacroSaveCommand { get; }
    public ICommand MacroClearCommand { get; }
    public ICommand MacroBindCommand { get; }

    async Task MacroLoad()
    {
        if (Driver is not RoyuanDriver r || _busy) return;
        await _writes.WaitAsync();
        StopTravel();
        IsBusy = true;
        try
        {
            var m = await Task.Run(() => r.ReadMacro(_macroSlot));
            MacroRepeat = m?.Repeat.ToString();
            MacroSteps = m is null ? null : string.Join(Environment.NewLine, m.Steps.Select(StepText));
        }
        catch (Exception ex) when (ex is PeripheralException or ArgumentException or System.ComponentModel.Win32Exception or System.IO.IOException)
        {
            Say(Txt.PeripheralWriteFailed(ex.Message), "error");
        }
        finally
        {
            IsBusy = false;
            _writes.Release();
        }
    }

    static string StepText(RoyuanMacroStep s) => $"{(s.MouseButton ? $"Mouse{s.Code + 1}" : RoyuanKey.Usage(s.Code))} {(s.Pressed ? "down" : "up")} {s.DelayMs}";

    /// <summary>"key down|up ms" per line; null with the bad line's number.</summary>
    static (RoyuanMacroStep[]? Steps, int BadLine) ParseSteps(string? text)
    {
        var steps = new List<RoyuanMacroStep>();
        var lines = (text ?? "").Split('\n').Select(l => l.Trim()).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Length == 0) continue;
            var p = lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != 3 || p[1] is not ("down" or "up") || !int.TryParse(p[2], out var ms)) return (null, i + 1);
            if (p[0].StartsWith("Mouse", StringComparison.OrdinalIgnoreCase) && int.TryParse(p[0][5..], out var b) && b is >= 1 and <= 5)
                steps.Add(new RoyuanMacroStep((byte)(b - 1), true, p[1] == "down", ms));
            else if (Usages.FirstOrDefault(u => u.Code > 0 && string.Equals(u.Label, p[0], StringComparison.OrdinalIgnoreCase)) is { } u)
                steps.Add(new RoyuanMacroStep(u.Code, false, p[1] == "down", ms));
            else return (null, i + 1);
        }
        return (steps.ToArray(), 0);
    }

    Task MacroSave()
    {
        var (steps, bad) = ParseSteps(_macroSteps);
        if (steps is null) return Invalid(Txt.PeripheralMacroInvalid(bad));
        if (Int(_macroRepeat) is not { } repeat) return Invalid();
        var slot = _macroSlot;
        return Write(Txt.PeripheralMacros, d => ((RoyuanDriver)d).SetMacro(slot, new RoyuanMacro(repeat, steps)));
    }

    Task MacroClear()
    {
        var slot = _macroSlot;
        MacroSteps = null;
        return Write(Txt.PeripheralMacroClear, d => ((RoyuanDriver)d).SetMacro(slot, new RoyuanMacro(0, Array.Empty<RoyuanMacroStep>())));
    }

    Task MacroBind()
    {
        if (_chosen.Count != 1) return Invalid(Txt.PeripheralMacroBindNote);
        var slot = _chosen.First();
        var key = new RoyuanKey(9, (byte)_macroMode, (byte)_macroSlot, 0);
        return Write(Txt.PeripheralMacroBind, d => ((RoyuanDriver)d).SetKey(slot, 0, key), warning: Txt.PeripheralSwitchesStored(_state?.Profile));
    }

    void LoadSwitchFields()
    {
        if (SwitchTravel is not { } m) return;
        ActuationText = MmText(m.ActuationMm);
        RapidTrigger = m.RapidTrigger;
        RtPressText = MmText(m.RtPressMm);
        RtReleaseText = MmText(m.RtReleaseMm);
        DeadZoneText = MmText(m.BottomDeadZoneMm);
        Mark("switches"); // also when other keys are chosen: their travel is what the device has
    }
    public string SwitchesRange => Txt.PeripheralSwitchesRange(_state?.Magnetic?.StepMm ?? 0.01);
    public ICommand ApplySwitchesCommand { get; }
}
