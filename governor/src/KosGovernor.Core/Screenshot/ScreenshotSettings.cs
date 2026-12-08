using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>
/// KOS Engine's screenshots: one hotkey for a region, one for the whole screen under the mouse; then the frozen screen with a bar to draw,
/// copy and save. Nothing leaves the PC.
/// </summary>
public sealed class ScreenshotSettings
{
    public const int MaxFolderLength = 240;
    public static readonly string[] Formats = ["png", "bmp"];

    /// <summary>Null: on with a KOS image (it frees both keys from Windows' own screenshot tool), off on any other Windows, where those
    /// keys belong to the Snipping Tool.</summary>
    public bool? Enabled { get; set; }
    public Hotkey RegionHotkey { get; set; } = new() { Modifiers = Hotkey.Win | Hotkey.Shift, Key = 0x53 }; // Win+Shift+S
    public Hotkey FullHotkey { get; set; } = new() { Modifiers = 0, Key = 0x2C };                         // Print Screen
    /// <summary>Null: the signed-in user's Pictures\Screenshots.</summary>
    public string? Folder { get; set; }
    public string Format { get; set; } = "png";

    public bool IsOn => IsOnWith(KosImage);
    internal bool IsOnWith(bool kosImage) => Enabled ?? kosImage;

    /// <summary>A KOS image, by the marker KOS Setup uses: the security profile its RunOnce writes (HKLM\SOFTWARE\TheKOS\Profile), or
    /// ProgramData\TheKOS\bin (older images; the online installer's scripts part has no bin). The key alone isn't one: the Toolbox
    /// creates HKLM\SOFTWARE\TheKOS on any Windows.</summary>
    public static bool KosImage => KosImageFrom(Registry.LocalMachine, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TheKOS"));

    /// <summary>The marker read from <paramref name="hklm"/>\SOFTWARE\TheKOS and <paramref name="theKos"/>\bin (tests pass a scratch key
    /// and folder).</summary>
    internal static bool KosImageFrom(RegistryKey hklm, string theKos)
    {
        object? profile;
        try { using var k = hklm.OpenSubKey(@"SOFTWARE\TheKOS"); profile = k?.GetValue("Profile"); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { profile = null; }
        return IsKosImage(profile, Directory.Exists(Path.Combine(theKos, "bin")));
    }

    internal static bool IsKosImage(object? profile, bool binFolder) => profile is string { Length: > 0 } || binFolder;

    /// <summary>What is wrong with the screenshot settings of <paramref name="c"/>, if anything.</summary>
    public static IEnumerable<string> Problems(GovernorConfig c)
    {
        var s = c.Screenshots;
        if (s is null) { yield return KosToolbox.Core.Text.Txt.EngShotSettingsMissing; yield break; }
        if (HotkeyProblem(s.RegionHotkey) is { } r) yield return KosToolbox.Core.Text.Txt.EngHotkeyProblem(KosToolbox.Core.Text.Txt.EngKeyShotRegion, r);
        if (HotkeyProblem(s.FullHotkey) is { } f) yield return KosToolbox.Core.Text.Txt.EngHotkeyProblem(KosToolbox.Core.Text.Txt.EngKeyShotFull, f);
        if (s.RegionHotkey is { } a && s.FullHotkey is { } b)
        {
            if (Same(a, b)) yield return KosToolbox.Core.Text.Txt.EngShotKeysSame;
            foreach (var (other, name) in new[] { (c.Hotkey, KosToolbox.Core.Text.Txt.EngKeyGamemode), (c.KillswitchHotkey, KosToolbox.Core.Text.Txt.EngKeyKillswitch) })
                if (other is not null && (Same(a, other) || Same(b, other))) yield return KosToolbox.Core.Text.Txt.EngShotKeySameAs(name);
        }
        if (FolderProblem(s.Folder) is { } folder) yield return folder;
        if (s.Format is null || Array.IndexOf(Formats, s.Format) < 0) yield return KosToolbox.Core.Text.Txt.EngShotFormat;
    }

    internal static bool Same(Hotkey a, Hotkey b) => a.Modifiers == b.Modifiers && a.Key == b.Key;

    public const uint PrintScreen = 0x2C;

    /// <summary>What is wrong with a screenshot key, if anything: a known modifier set and a key; no modifier only for Print Screen,
    /// so a plain letter is never taken from every program.</summary>
    public static string? HotkeyProblem(Hotkey? h) =>
        h is null ? KosToolbox.Core.Text.Txt.EngHkMissing
        : (h.Modifiers & ~0xFu) != 0 || h.Key is < 0x08 or > 0xFE ? KosToolbox.Core.Text.Txt.EngHkInvalid
        : h.Modifiers == 0 && h.Key != PrintScreen ? KosToolbox.Core.Text.Txt.EngHkNeedsModifier : null;

    /// <summary>
    /// A configuration from before the screenshots, or one edited by hand: missing parts get the defaults, and a screenshot key that is
    /// already the gamemode or killswitch hotkey moves aside (those keep theirs), so saving the configuration never fails on it.
    /// </summary>
    internal static void Migrate(GovernorConfig c)
    {
        var d = new ScreenshotSettings();
        c.Screenshots ??= d;
        var s = c.Screenshots;
        s.RegionHotkey ??= d.RegionHotkey;
        s.FullHotkey ??= d.FullHotkey;
        s.Format ??= d.Format;
        // Four candidates against at most three taken keys (gamemode, killswitch, the other screenshot key): one is always free.
        bool Taken(Hotkey h, Hotkey? other) => new[] { c.Hotkey, c.KillswitchHotkey, other }.Any(o => o is not null && Same(h, o));
        if (Taken(s.RegionHotkey, null))
            s.RegionHotkey = new[] { new Hotkey { Modifiers = Hotkey.Win | Hotkey.Shift | Hotkey.Ctrl, Key = 0x53 }, new Hotkey { Modifiers = Hotkey.Win | Hotkey.Alt, Key = 0x53 },
                                     new Hotkey { Modifiers = Hotkey.Win | Hotkey.Ctrl | Hotkey.Alt, Key = 0x53 }, new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Alt, Key = 0x53 } }
                .First(h => !Taken(h, s.FullHotkey));
        if (Taken(s.FullHotkey, s.RegionHotkey))
            s.FullHotkey = new[] { new Hotkey { Modifiers = 0, Key = PrintScreen }, new Hotkey { Modifiers = Hotkey.Ctrl, Key = PrintScreen }, new Hotkey { Modifiers = Hotkey.Alt, Key = PrintScreen },
                                   new Hotkey { Modifiers = Hotkey.Shift, Key = PrintScreen } }
                .First(h => !Taken(h, s.RegionHotkey));
    }

    /// <summary>A folder the engine may save to: a full local path (a drive letter, not a share or a device path), not too long.</summary>
    public static string? FolderProblem(string? folder)
    {
        if (folder is null) return null;
        var bad = KosToolbox.Core.Text.Txt.EngShotFolder;
        if (folder.Length is 0 or > MaxFolderLength) return bad;
        if (folder.Length < 3 || !char.IsAsciiLetter(folder[0]) || folder[1] != ':' || folder[2] != '\\') return bad; // no \\server, \\?\, \\.\ or relative path
        if (folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || folder.IndexOf(':', 2) >= 0 || folder.IndexOfAny(['*', '?', '"', '<', '>', '|']) >= 0) return bad;
        if (folder.Split('\\').Any(p => p is "." or "..")) return bad;
        return null;
    }
}
