namespace KosToolbox.Core.Phone;

/// <summary>
/// A Stream Deck button: set up only in the toolbox (the phone gets its id, name and icon, and sends back only the id). Tap opens the
/// program, or closes it politely when it runs; hold ends it.
/// </summary>
public sealed class DeckButton
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The program (a full path to an .exe); never sent to the phone.</summary>
    public string Path { get; set; } = "";
    /// <summary>Optional arguments; never sent to the phone.</summary>
    public string Arguments { get; set; } = "";
    /// <summary>The icon as PNG (base64), made by the toolbox from the chosen image or the program's own icon; null = none.</summary>
    public string? Icon { get; set; }
    /// <summary>Came from an imported .kosprofile: its program isn't sent to the phone or run until the user saves it on the Phone page.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unconfirmed { get; set; }
}

/// <summary>The Stream Deck's rules (docs/phone-api.md): a short closed list on the PC, each button checked before it is saved and again before it runs.</summary>
public static class PhoneDeck
{
    public const int MaxButtons = 24, MaxName = 32, MaxArguments = 512, MaxIconBytes = 16 * 1024;

    /// <summary>Null when the button can be saved; otherwise why not (Txt).</summary>
    public static string? Problem(DeckButton button)
    {
        if (string.IsNullOrWhiteSpace(button.Name) || button.Name.Length > MaxName || button.Name.Any(char.IsControl))
            return Text.Txt.DeckBadName(MaxName);
        if (PathProblem(button.Path) is { } path) return path;
        if (button.Arguments.Length > MaxArguments || button.Arguments.Any(char.IsControl))
            return Text.Txt.DeckBadArguments(MaxArguments);
        if (button.Icon is { } icon && IconBytes(icon) is null) return Text.Txt.DeckBadIcon;
        return null;
    }

    /// <summary>Null for a full local path to an .exe with no quotes; the file itself is checked when the button runs.</summary>
    public static string? PathProblem(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 260 || path.Any(c => char.IsControl(c) || c == '"')
            || !System.IO.Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)
            || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return Text.Txt.DeckBadPath;
        return null;
    }

    /// <summary>The icon's PNG bytes; null when it isn't base64 of a PNG of at most <see cref="MaxIconBytes"/>.</summary>
    public static byte[]? IconBytes(string icon)
    {
        if (icon.Length > (MaxIconBytes + 2) / 3 * 4) return null;
        var bytes = new byte[icon.Length];
        if (!Convert.TryFromBase64String(icon, bytes, out var length) || length is < 8 or > MaxIconBytes) return null;
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        return bytes.AsSpan(0, 8).SequenceEqual(png) ? bytes[..length] : null;
    }

    /// <summary>The button with that id (the phone's only input); null for any other value.</summary>
    public static DeckButton? Find(IEnumerable<DeckButton> deck, string? id) =>
        id is { Length: > 0 and <= 32 } ? deck.FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.Ordinal)) : null;

    /// <summary>Adds or replaces (same id) a button after <see cref="Problem"/>; a new one gets a random id. Returns why not, or null.</summary>
    public static string? Save(PhoneApiState state, DeckButton button)
    {
        if (Problem(button) is { } problem) return problem;
        var at = state.Deck.FindIndex(b => b.Id == button.Id && button.Id.Length > 0);
        if (at >= 0) { state.Deck[at] = button; return null; }
        if (state.Deck.Count >= MaxButtons) return $"The Stream Deck holds at most {MaxButtons} buttons.";
        button.Id = PhoneApi.NewSecret(6);
        state.Deck.Add(button);
        return null;
    }

    public static bool Remove(PhoneApiState state, string id) => state.Deck.RemoveAll(b => b.Id == id) > 0;

    /// <summary>Moves a button one place up (-1) or down (+1).</summary>
    public static void Move(PhoneApiState state, string id, int by)
    {
        var at = state.Deck.FindIndex(b => b.Id == id);
        var to = at + by;
        if (at < 0 || to < 0 || to >= state.Deck.Count) return;
        (state.Deck[at], state.Deck[to]) = (state.Deck[to], state.Deck[at]);
    }
}
