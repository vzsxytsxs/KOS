using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>KOS's clipboard history (shell\clip): its key, as KosClip.exe and KOS Engine read it.</summary>
public static class ClipSettings
{
    public const string Path = @"Software\TheKOS\Clip";
    /// <summary>The shortcuts by "HotkeyChoice", in the order of ClipCore.cpp's HotkeyOf.</summary>
    public static readonly string[] Hotkeys = ["Win+V", "Win+Alt+V", "Ctrl+Alt+V", "Win+Y"];

    public static bool Enabled(object? value) => value is int and 1;
    public static int Choice(object? value) => value is int i && i > 0 && i < Hotkeys.Length ? i : 0;

    /// <summary>The chosen shortcut when KosClip.exe said another program has it ("HotkeyTaken": the choice it tried, plus 1); else null.</summary>
    public static string? TakenHotkey(object? choice, object? taken) => taken is int t && t == Choice(choice) + 1 ? Hotkeys[t - 1] : null;

    /// <summary>The Toolbox's line under the shortcut (Tweak.Warning): what is wrong with it now, or null.</summary>
    public static string? HotkeyWarning()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Path);
        return HotkeyWarning(name => key?.GetValue(name));
    }
    internal static string? HotkeyWarning(Func<string, object?> value) =>
        Enabled(value("Enabled")) && TakenHotkey(value("HotkeyChoice"), value("HotkeyTaken")) is { } taken ? Txt.ClipHotkeyTaken(taken) : null;
}
