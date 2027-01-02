using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Media;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;

namespace KosToolbox.ViewModels;

/// <summary>
/// A row of the KOS page: its name, a short line under it, its control, and, while what it depends on is off, why it can't be used.
/// A catalog entry gets a <see cref="KosOption"/> by itself; the other kinds are for options that are not in the catalog (toolbox/README.md, "The KOS page").
/// </summary>
public abstract class KosRow(string name, string? hint) : ObservableObject
{
    (KosOption Parent, Func<string, bool> Serves, string Why)? _needs;
    string? _error;

    public string Name { get; } = name;
    public string? Hint { get; } = hint;
    /// <summary>What UI Automation (a screen reader) reads for the item: its container has no other name.</summary>
    public override string ToString() => Name;
    /// <summary>Why the last change was not made; null after one that was.</summary>
    public string? Error { get => _error; protected set => Set(ref _error, value); }

    /// <summary>The row only works while <paramref name="parent"/> has a value <paramref name="serves"/> accepts; with another one it is dimmed and says <paramref name="why"/>.</summary>
    public void Needs(KosOption parent, Func<string, bool> serves, string why)
    {
        _needs = (parent, serves, why);
        parent.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(KosOption.Value)) Changed(); };
    }

    /// <summary>A parent that couldn't be read blocks nothing: nothing is known against the row.</summary>
    public bool IsBlocked => _needs is { } n && n.Parent.Value is { } v && !n.Serves(v);
    public string? Why => IsBlocked ? _needs!.Value.Why : null;

    /// <summary>Reads the row's value again. Catalog rows are read by the page.</summary>
    public virtual void Refresh() { }

    protected virtual void Changed()
    {
        Raise(nameof(IsBlocked));
        Raise(nameof(Why));
        CommandManager.InvalidateRequerySuggested();
    }
}

/// <summary>A catalog entry on the KOS page: a click applies it at once, and the notice offers Undo. Entries that confirm first still do.</summary>
public sealed class KosOption : KosRow
{
    internal delegate Task<OperationResult?> UndoFunc(Tweak tweak, HistoryEntry change);
    readonly Func<string, HistoryEntry?> _lastChange;
    readonly UndoFunc _undo;

    public KosOption(TweakViewModel tweak) : this(tweak, null, null) { }

    /// <summary>The history and the undo are replaceable so a test touches neither the user's history nor the system.</summary>
    internal KosOption(TweakViewModel tweak, Func<string, HistoryEntry?>? lastChange, UndoFunc? undo) : base(ShortName(tweak.Name), Txt.KosHint(tweak.Tweak.Id))
    {
        Tweak = tweak;
        _lastChange = lastChange ?? (id => TweakEngine.Instance.History.Load().LastOrDefault(e => e.TweakId == id));
        _undo = undo ?? ((t, change) => SettingsViewModel.UndoConfirmedAsync(TweakEngine.Instance, t, change, new DialogRiskConfirmer()));
        SelectCommand = new RelayCommand(p => PageViewModel.Fire(SelectAsync((string)p!)), _ => CanChange);
        tweak.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TweakViewModel.State)) Raise(nameof(Value));
            if (e.PropertyName is nameof(TweakViewModel.CanChange)) Raise(nameof(CanChange));
            if (e.PropertyName == nameof(TweakViewModel.IsOn)) Raise(nameof(IsOn));
        };
    }

    public TweakViewModel Tweak { get; }
    public string Id => Tweak.Tweak.Id;
    /// <summary>The option the system reads as; null while it isn't read or matches none.</summary>
    public string? Value => Tweak.State is { Status: TweakStatus.Matched } s ? s.Option : null;
    /// <summary>The switch. Set by the control itself and not by a command, which a screen reader's toggle would skip.</summary>
    public bool IsOn { get => Tweak.IsOn; set { if (value != IsOn) PageViewModel.Fire(ToggleAsync()); } }
    /// <summary>Stays true while a change is applied: a control turned off for that moment loses the keyboard focus. SelectAsync ignores a second click.</summary>
    public bool CanChange => !IsBlocked && (Tweak.CanChange || Tweak.IsBusy);
    /// <summary>A choice shown as color dots instead of segments; null = segments.</summary>
    public IReadOnlyList<KosDot>? Dots { get; internal set; }
    /// <summary>Chosen on pictures right under the row, which then has no control of its own.</summary>
    public bool OnPictures { get; internal set; }
    public bool ShowsSegments => Tweak.IsChoice && Dots is null && !OnPictures;
    public ICommand SelectCommand { get; }

    /// <summary>The catalog's name without what the page already says: "KOS Bar: memory" is "Memory", "Taskbar tint (KOS Shell)" is "Taskbar tint".</summary>
    internal static string ShortName(string name)
    {
        var s = System.Text.RegularExpressions.Regex.Replace(name, @"\s\([^)]*KOS[^)]*\)$", "");
        if (s.IndexOf(": ", StringComparison.Ordinal) is > 0 and var i) s = s[(i + 2)..];
        return char.ToUpperInvariant(s[0]) + s[1..];
    }

    protected override void Changed()
    {
        base.Changed();
        Raise(nameof(CanChange));
    }

    internal async Task ToggleAsync()
    {
        await SelectAsync(IsOn ? Core.Tweaks.Tweak.Off : Core.Tweaks.Tweak.On);
        Raise(nameof(IsOn)); // the switch flipped by itself: it goes back to what was read when nothing was applied
    }

    internal async Task SelectAsync(string key)
    {
        if (IsBlocked || !Tweak.CanChange || key == Value) return;
        if (!await Tweak.ApplyAsync(key))
        {
            // The row opens on a failure, but a picture has no row: said in the notice too.
            if (!Tweak.Declined && Tweak.IsError) Toasts.Show($"{Name}: {Tweak.Message}", ToastKind.Error);
            return;
        }
        var change = await Task.Run(() => _lastChange(Id));
        var text = Txt.KosPageApplied(Name, Tweak.Label(key) ?? key);
        if (change?.Option == key) Toasts.Show(text, ToastKind.Success, Txt.HistoryUndo, () => PageViewModel.Fire(UndoAsync(change)));
        else Toasts.Show(text);
    }

    internal async Task UndoAsync(HistoryEntry change)
    {
        var r = await _undo(Tweak.Tweak, change);
        if (r is null) return; // declined: nothing changed
        Toasts.Show($"{Name}: {r.Message}", r.Success ? ToastKind.Success : ToastKind.Error);
        if (r.Success && TweakViewModel.WarningFor(Tweak.Tweak, change.Before.Option) is { } note) Toasts.Show($"{Name}: {note}", ToastKind.Warning);
        await Tweak.RefreshAsync();
    }
}

/// <summary>A color dot: the value it stands for, its name and what fills it.</summary>
public sealed class KosDot(string key, string label, Brush fill) : ObservableObject
{
    bool _isSelected;
    public string Key { get; } = key;
    public string Label { get; } = label;
    public Brush Fill { get; } = fill;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public override string ToString() => Label;

    /// <summary>A dot of a "#RRGGBB" color; its value is the color unless it has a key of its own.</summary>
    public static KosDot Of(string hex, string label, string? key = null)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return new(key ?? hex, label, b);
    }
}

/// <summary>A color: dots to pick from, and the color picker when the row is open. The value is "#RRGGBB".</summary>
public sealed class KosColorRow : KosRow
{
    readonly Func<string?> _read;
    readonly Func<string, string?> _write;
    string? _hex;
    bool _isOpen;

    /// <param name="write">Writes the color; returns why it couldn't, or null.</param>
    public KosColorRow(string name, string? hint, IReadOnlyList<KosDot> dots, Func<string?> read, Func<string, string?> write) : base(name, hint)
    {
        (Dots, _read, _write) = (dots, read, write);
        Picker = new ColorPicker(this, nameof(Hex), () => Hex, v => Hex = v, () => Core.Peripherals.Hsv.ParseHex(_read()), new RelayCommand(() => Write(Hex)));
        SelectCommand = new RelayCommand(p => Write((string)p!), _ => !IsBlocked);
        Refresh();
    }

    public IReadOnlyList<KosDot> Dots { get; }
    public ColorPicker Picker { get; }
    public bool IsOpen { get => _isOpen; set => Set(ref _isOpen, value); }
    public ICommand SelectCommand { get; }
    /// <summary>What the picker shows; written when a control of it is let go.</summary>
    public string? Hex { get => _hex; set { if (Set(ref _hex, value)) Mark(); } }

    public override void Refresh() => Hex = _read();

    void Write(string? hex)
    {
        if (IsBlocked || string.Equals(hex, _read(), StringComparison.OrdinalIgnoreCase)) return; // let go without a change
        Error = Core.Peripherals.Hsv.ParseHex(hex) is { } rgb ? _write(Core.Peripherals.Hsv.Hex(rgb)) : Txt.PeripheralWriteFailed(Txt.PeripheralColorNumberInvalid);
        Refresh();
    }

    void Mark() { foreach (var d in Dots) d.IsSelected = string.Equals(d.Key, _hex, StringComparison.OrdinalIgnoreCase); }
}

/// <summary>A number on a slider, written when the slider is let go.</summary>
public sealed class KosSliderRow : KosRow
{
    readonly Func<double> _read;
    readonly Func<double, string?> _write;
    readonly Func<double, string> _text;
    double _value;

    /// <param name="text">The value as shown beside the slider ("80 %").</param>
    public KosSliderRow(string name, string? hint, double min, double max, double step, Func<double> read, Func<double, string?> write, Func<double, string> text) : base(name, hint)
    {
        (Min, Max, Step, _read, _write, _text) = (min, max, step, read, write, text);
        ReleaseCommand = new RelayCommand(Release);
        Refresh();
    }

    public double Min { get; }
    public double Max { get; }
    public double Step { get; }
    public double Value { get => _value; set { if (Set(ref _value, value)) Raise(nameof(Text)); } }
    public string Text => _text(_value);
    public ICommand ReleaseCommand { get; }

    public override void Refresh() => Value = Math.Clamp(_read(), Min, Max);

    void Release()
    {
        if (IsBlocked || _value == Math.Clamp(_read(), Min, Max)) return; // let go without a change
        Error = _write(_value);
        Refresh();
    }
}

/// <summary>A list of texts: a box that adds one, and a button on each that removes it.</summary>
public sealed class KosListRow : KosRow
{
    readonly Func<IReadOnlyList<string>> _read;
    readonly Func<string, string?> _add;
    string _newText = "";

    public KosListRow(string name, string? hint, string placeholder, Func<IReadOnlyList<string>> read, Func<string, string?> add, Func<string, string?> remove) : base(name, hint)
    {
        (Placeholder, _read, _add) = (placeholder, read, add);
        AddCommand = new RelayCommand(Add, () => !IsBlocked && NewText.Trim().Length > 0);
        RemoveCommand = new RelayCommand(p => { Error = remove((string)p!); Refresh(); }, _ => !IsBlocked);
        Refresh();
    }

    public string Placeholder { get; }
    public ObservableCollection<string> Items { get; } = new();
    public string NewText { get => _newText; set { if (Set(ref _newText, value)) CommandManager.InvalidateRequerySuggested(); } }
    public ICommand AddCommand { get; }
    public ICommand RemoveCommand { get; }

    public override void Refresh()
    {
        Items.Clear();
        foreach (var i in _read()) Items.Add(i);
    }

    void Add()
    {
        var text = NewText.Trim();
        Error = Items.Contains(text, StringComparer.OrdinalIgnoreCase) ? Txt.KosListHasIt : _add(text);
        if (Error is null) NewText = ""; // a refused text stays to be corrected
        Refresh();
    }
}

/// <summary>A key with the modifiers held with it.</summary>
public readonly record struct KosHotkey(ModifierKeys Modifiers, Key Key)
{
    public override string ToString() => string.Join("+", new[]
    {
        Modifiers.HasFlag(ModifierKeys.Windows) ? "Win" : null, Modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl" : null,
        Modifiers.HasFlag(ModifierKeys.Alt) ? "Alt" : null, Modifiers.HasFlag(ModifierKeys.Shift) ? "Shift" : null,
        Key is >= Key.D0 and <= Key.D9 ? ((int)(Key - Key.D0)).ToString() : Key.ToString(),
    }.Where(p => p is not null));
}

/// <summary>A keyboard shortcut: a click on its box waits for the keys (Esc or leaving the box gives up), and a button clears it.</summary>
public sealed class KosHotkeyRow : KosRow
{
    readonly Func<KosHotkey?> _read;
    readonly Func<KosHotkey?, string?> _write;
    KosHotkey? _value;
    bool _capturing;

    /// <param name="write">Saves the shortcut (null: none); returns why it couldn't (in use, for example), or null.</param>
    public KosHotkeyRow(string name, string? hint, Func<KosHotkey?> read, Func<KosHotkey?, string?> write) : base(name, hint)
    {
        (_read, _write) = (read, write);
        CaptureCommand = new RelayCommand(() => IsCapturing = true, () => !IsBlocked);
        ClearCommand = new RelayCommand(() => Save(null), () => !IsBlocked && _value is not null);
        Refresh();
    }

    public bool IsCapturing { get => _capturing; set { if (Set(ref _capturing, value)) Raise(nameof(Text)); } }
    public string Text => _capturing ? Txt.GcPressKeys : _value?.ToString() ?? Txt.KosNoShortcut;
    public ICommand CaptureCommand { get; }
    public ICommand ClearCommand { get; }

    public override void Refresh()
    {
        _value = _read();
        Raise(nameof(Text));
    }

    /// <summary>A key pressed while the box waits; false when it isn't waiting (the key goes on as usual).</summary>
    public bool Press(ModifierKeys modifiers, Key key)
    {
        if (!_capturing) return false;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return true; // more to come
        IsCapturing = false;
        if (key == Key.Escape && modifiers == ModifierKeys.None) return true;
        if (modifiers == ModifierKeys.None) Error = Txt.GcUseModifier; // a key alone is typing
        else Save(new(modifiers, key));
        return true;
    }

    void Save(KosHotkey? value)
    {
        Error = _write(value);
        Refresh();
    }
}
