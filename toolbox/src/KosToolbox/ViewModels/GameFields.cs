using System.Windows.Input;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>
/// One setting of Every game or of a game's page, with the one way to inherit: on a game's page an empty field shows Every game's value in
/// grey with "Default", a field the user changes becomes "This game", and ↺ puts it back to the default. On Every game the empty value is
/// "Don't change". No box enables a field.
/// </summary>
public abstract class GameField : ObservableObject
{
    string? _note, _noteAction;

    protected GameField(string label, bool game, string? unavailable)
    {
        (Label, IsGame, Unavailable) = (label, game, unavailable);
        ResetCommand = new RelayCommand(Reset);
    }

    public override string ToString() => Label; // what UI Automation reads for the field

    public string Label { get; }
    /// <summary>A game's page (false: Every game).</summary>
    public bool IsGame { get; }
    /// <summary>A value of its own: the game's on a game's page, a value at all on Every game.</summary>
    public abstract bool IsOwn { get; }
    public bool IsInherited => !IsOwn;
    public string? Tag => IsGame ? IsOwn ? Txt.FieldThisGame : Txt.FieldDefault : null;
    public bool ShowReset => IsGame && IsOwn;
    public ICommand ResetCommand { get; }
    /// <summary>Why this PC can't do it (no NVIDIA card, no HDR); the field is shown disabled with the reason.</summary>
    public string? Unavailable { get; }
    public bool Available => Unavailable is null;
    /// <summary>A line under the field (RivaTuner's state), with an optional action.</summary>
    public string? Note { get => _note; set => Set(ref _note, value); }
    public string? NoteAction { get => _noteAction; set => Set(ref _noteAction, value); }
    public ICommand? NoteCommand { get; set; }
    /// <summary>The value changed (the tab and page counts follow).</summary>
    public event Action? Changed;

    protected void Touched()
    {
        Raise(nameof(IsOwn)); Raise(nameof(IsInherited)); Raise(nameof(Tag)); Raise(nameof(ShowReset));
        Changed?.Invoke();
    }

    public abstract void Reset();
    /// <summary>What the field holds now, as one text: against the one taken when the page was read, it says whether Apply has something to write.</summary>
    internal abstract string Token { get; }
}

/// <summary>A choice: its first option is the inherited value (Every game's, shown as its text) or "Don't change".</summary>
public class ChoiceField : GameField
{
    GameChoice _selected;

    public ChoiceField(string label, bool game, string inherited, IEnumerable<GameChoice> options, object? value, string? unavailable = null) : base(label, game, unavailable)
    {
        var list = new List<GameChoice> { new(inherited, null) };
        list.AddRange(options);
        // a saved value this PC doesn't list now (a screen mode, a profile renamed elsewhere) stays and shows
        if (value is not null && !list.Any(c => Same(c.Value, value))) list.Add(new(value.ToString() ?? "?", value));
        Choices = list;
        _selected = list.First(c => Same(c.Value, value));
    }

    public IReadOnlyList<GameChoice> Choices { get; }
    public GameChoice Selected
    {
        get => _selected;
        set { if (value is not null && Set(ref _selected, value)) { OnSelected(); Touched(); } }
    }
    public object? Value => _selected.Value;
    public override bool IsOwn => _selected.Value is not null;
    public override void Reset() => Selected = Choices[0];
    internal override string Token => Choices.TakeWhile(c => !ReferenceEquals(c, _selected)).Count().ToString();
    protected virtual void OnSelected() { }

    /// <summary>Screen modes compare by their text (a new object each read); the rest by value.</summary>
    internal static bool Same(object? a, object? b) =>
        a is KosGovernor.Core.DisplayModeSetting x && b is KosGovernor.Core.DisplayModeSetting y ? x.ToString() == y.ToString() : Equals(a, b);
}

/// <summary>A lighting choice: Off or an effect, with a color for static and breathing.</summary>
public sealed class LightingField : ChoiceField
{
    string _color;

    public LightingField(string label, bool game, string inherited, IEnumerable<GameChoice> options, object? value, int? color) : base(label, game, inherited, options, value)
        => _color = color is { } c ? $"#{c:X6}" : "#FFFFFF";

    public bool HasColor => Value is Core.Peripherals.LightingEffect.Static or Core.Peripherals.LightingEffect.Breathing;
    public string Color { get => _color; set { if (Set(ref _color, value ?? "")) Touched(); } }
    /// <summary>The picker on the color; the game's settings save it (the picker only edits the box).</summary>
    public ColorPicker Picker => _picker ??= new(this, nameof(Color), () => _color, v => Color = v ?? "");
    ColorPicker? _picker;
    protected override void OnSelected() => Raise(nameof(HasColor));
    internal override string Token => HasColor ? $"{base.Token} {_color.Trim()}" : base.Token;

    /// <summary>The color as 0xRRGGBB; null when it isn't one.</summary>
    public int? ColorValue() => int.TryParse(_color.Trim().TrimStart('#'), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out var c)
        && c is >= 0 and <= 0xFFFFFF && _color.Trim().TrimStart('#').Length == 6 ? c : null;
}

/// <summary>A whole number typed in; empty = inherited (its placeholder shows the inherited value).</summary>
public sealed class NumberField : GameField
{
    string _text;

    public NumberField(string label, bool game, string inherited, int? value, int min, int max, string? unavailable = null) : base(label, game, unavailable)
        => (Placeholder, _text, Min, Max) = (inherited, value?.ToString() ?? "", min, max);

    public string Placeholder { get; }
    public int Min { get; }
    public int Max { get; }
    public string Text { get => _text; set { if (Set(ref _text, value ?? "")) Touched(); } }
    public override bool IsOwn => _text.Trim().Length > 0;
    public override void Reset() => Text = "";
    internal override string Token => _text.Trim();

    /// <summary>The number (null when empty), or the problem with what was typed.</summary>
    public int? Value(out string? problem)
    {
        problem = null;
        if (!IsOwn) return null;
        if (!int.TryParse(_text.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n)) { problem = Txt.GameBadNumber(Label); return null; }
        if (n < Min || n > Max) { problem = Txt.GameNumberRange(Label, Min, Max); return null; }
        return n;
    }
}

/// <summary>A 0–100 % slider: inherited until moved (it then shows the inherited value, or 50, in grey).</summary>
public sealed class SliderField : GameField
{
    int? _own;
    readonly int? _inherited;
    readonly string _inheritedText;

    public SliderField(string label, bool game, int? inherited, string inheritedText, int? value, string? unavailable = null) : base(label, game, unavailable)
        => (_inherited, _inheritedText, _own) = (inherited, inheritedText, value);

    /// <summary>Where the slider sits; moving it makes the value this field's own.</summary>
    public int Position
    {
        get => _own ?? _inherited ?? 50;
        set { var v = Math.Clamp(value, 0, 100); if (_own == v) return; _own = v; Raise(); Raise(nameof(ValueText)); Touched(); }
    }
    public string ValueText => _own is { } v ? $"{v} %" : _inheritedText;
    public int? Value => _own;
    public override bool IsOwn => _own is not null;
    internal override string Token => _own?.ToString() ?? "";
    public override void Reset()
    {
        _own = null;
        Raise(nameof(Position)); Raise(nameof(ValueText));
        Touched();
    }
}

/// <summary>A card of fields: a device, an output device, or a tab's single group (no title). On Every game it is one group of the
/// page's list: a heading (its title, or its tab's), how many of its fields are set, open or closed.</summary>
public sealed class FieldGroup : ObservableObject
{
    bool _open;

    public FieldGroup(string? title, string? subtitle, IReadOnlyList<GameField> fields, bool isOff = false)
    {
        (Title, Subtitle, Fields, IsOff) = (title, subtitle, fields, isOff);
        foreach (var f in fields) f.Changed += () => Raise(nameof(SetText));
    }

    public string? Title { get; }
    public override string ToString() => Title ?? "";   // what UI Automation reads for it
    public string? Subtitle { get; }
    public bool HasTitle => Title is not null;
    public IReadOnlyList<GameField> Fields { get; }
    /// <summary>A device that isn't connected: dimmed, its values kept as they are.</summary>
    public bool IsOff { get; }
    public bool IsOn => !IsOff;
    /// <summary>Every game's list: the group's name (a tab's single group takes the tab's).</summary>
    public string Heading { get; internal set; } = "";
    public string SetText => Txt.FieldsSet(Fields.Count(f => f.IsOwn), Fields.Count);
    public bool IsOpen { get => _open; set => Set(ref _open, value); }
}

/// <summary>One tab of the page; on a game's page its title carries how many of its fields are the game's own.</summary>
public sealed class GameTab : ObservableObject
{
    bool _selected;

    public GameTab(string key, string title, IReadOnlyList<FieldGroup> groups, string? note = null, string? empty = null)
    {
        (Key, Title, Groups, Note, Empty) = (key, title, groups, note, empty);
        foreach (var f in Fields) f.Changed += () => { Raise(nameof(OwnCount)); Raise(nameof(CountText)); Raise(nameof(HasCount)); Raise(nameof(CountTip)); };
    }

    public string Key { get; }
    public string Title { get; }
    public override string ToString() => Title;   // what UI Automation reads for it
    public bool IsOverview => Key == "overview";
    public bool IsFields => !IsOverview;
    public bool IsPerformance => Key == "performance";
    public IReadOnlyList<FieldGroup> Groups { get; }
    public IEnumerable<GameField> Fields => Groups.SelectMany(g => g.Fields);
    public string? Note { get; }
    /// <summary>Shown when the tab has no card (no device connected, no equalizer).</summary>
    public string? Empty { get; }
    public bool IsEmpty => Empty is not null && Groups.Count == 0;
    public int OwnCount => Fields.Count(f => f.IsGame && f.IsOwn);
    public bool HasCount => OwnCount > 0;
    public string CountText => OwnCount.ToString();
    public string CountTip => Txt.TabOwnTip(OwnCount);
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
}
