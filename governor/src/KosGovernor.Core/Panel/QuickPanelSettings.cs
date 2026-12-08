namespace KosGovernor.Core;

/// <summary>
/// KOS Engine's quick panel (governor/README.md, Quick panel): a window of its own over the game, opened by a hotkey, with what the
/// user chose to see in it. Nothing is put into the game; over a game in exclusive full screen it doesn't open and says why.
/// </summary>
public sealed class QuickPanelSettings
{
    /// <summary>Every part the panel can show, in its default order (the ids <see cref="Items"/> holds).</summary>
    public static readonly string[] AllItems = ["gamemode", "profile", "fps-limit", "volume", "apps", "output", "readings", "clip", "screenshot", "deck", "gpu"];

    public bool Enabled { get; set; } = true;
    public Hotkey Hotkey { get; set; } = new() { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x7B }; // Ctrl+Shift+F12 (no Ctrl+Alt: that is AltGr, a character on many layouts)
    /// <summary>What the panel shows, in order (ids of <see cref="AllItems"/>).</summary>
    public List<string> Items { get; set; } = [.. AllItems];
    /// <summary>Whether screenshots and the instant replay see the panel (off: Windows leaves it out of every capture).</summary>
    public bool ShowInCaptures { get; set; }

    public static IEnumerable<string> Problems(GovernorConfig c)
    {
        var p = c.Panel;
        if (p is null) { yield return "The quick panel settings are missing."; yield break; }
        if (p.Items is null || p.Items.Any(i => Array.IndexOf(AllItems, i) < 0) || p.Items.Distinct().Count() != p.Items.Count)
            yield return "The quick panel's parts must be from its list, each once.";
        if (ScreenshotSettings.HotkeyProblem(p.Hotkey) is { } e) yield return $"The quick panel hotkey {e}";
    }

    /// <summary>A configuration from before the panel: the defaults, and its key moved aside when another feature has it.</summary>
    internal static void Migrate(GovernorConfig c)
    {
        var d = new QuickPanelSettings();
        c.Panel ??= d;
        c.Panel.Items ??= [.. AllItems];
        c.Panel.Hotkey ??= d.Hotkey;
        var keys = new[] { d.Hotkey, new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x7A }, new Hotkey { Modifiers = Hotkey.Alt | Hotkey.Shift, Key = 0x7B }, new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x77 } }; // F11, Alt+Shift+F12, F8
        if (Hotkeys.TakenElsewhere(c, c.Panel.Hotkey, "panel")) c.Panel.Hotkey = Hotkeys.FirstFree(c, keys, "panel") ?? c.Panel.Hotkey;
    }
}
