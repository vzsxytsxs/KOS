using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>KOS Shell's dark mode switches (HKCU\Software\TheKOS\Shell): what the second one needs, and the five older ones it replaced.</summary>
public static class DarkMode
{
    public const string KeyPath = @"Software\TheKOS\Shell", Windows = "DarkWindows", FileDialogsId = "dark-file-dialogs";

    /// <summary>One switch per group of programs until 2026-12-28.</summary>
    internal static readonly string[] Older = ["DarkRegedit", "DarkConsoles", "DarkNotepad", "DarkDialogs", "DarkTools"];

    internal static object? Read(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        return key?.GetValue(name);
    }

    /// <summary>Open and Save windows of other programs go dark only with dark mode itself on.</summary>
    internal static string? Refusal(string? option, Func<string, object?> read) => option == Tweak.On && read(Windows) is not 1 ? Txt.DarkFileDialogsNeedsWindows : null;

    /// <summary>Turning it on while anti-cheat compatibility is on is asked first (user decision, 2026-12-28).</summary>
    internal static string? Question(string option, bool antiCheat) => option == Tweak.On && antiCheat ? Txt.DarkFileDialogsAsk : null;

    /// <summary>
    /// Whoever had any of the older switches on has the new one on; the older values go. KOS Engine and the toolbox both call it when they
    /// start (whichever comes first after an update). Returns whether it turned the new one on.
    /// </summary>
    public static bool CarryOver() => CarryOver(Registry.CurrentUser, KeyPath);

    internal static bool CarryOver(RegistryKey root, string path)
    {
        using var key = root.OpenSubKey(path, writable: true);
        if (key is null) return false;
        var on = Older.Any(name => key.GetValue(name) is 1) && key.GetValue(Windows) is null;
        if (on) key.SetValue(Windows, 1, RegistryValueKind.DWord); // before the older ones go: stopped between the two, it runs again
        foreach (var name in Older) key.DeleteValue(name, throwOnMissingValue: false);
        return on;
    }
}
