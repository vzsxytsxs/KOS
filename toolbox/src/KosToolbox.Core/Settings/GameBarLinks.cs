using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>
/// The ms-gamebar: and ms-gamingoverlay: links that games open. With the Game Bar uninstalled, Windows asks for an app to open them, so KOS
/// points them at systray.exe, which exits at once. The image removes the Game Bar and sets this for every user (data\image\components.json
/// and registry.json); the Toolbox checks it when it opens (user decision 2026-12-26), as the Game Bar may have come or gone.
/// </summary>
public static class GameBarLinks
{
    internal static string Classes { get; set; } = @"Software\Classes"; // tests set it
    /// <summary>The packages registered for this user.</summary>
    internal static string Packages { get; set; } = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"; // tests set it

    static readonly string[] Links = ["ms-gamebar", "ms-gamingoverlay"];
    static readonly string Command = $"\"{Path.Combine(ProcessRunner.WindowsFolder, @"System32\systray.exe")}\"";

    /// <summary>KOS's handler is there only while the Game Bar isn't installed; another program's handler is left alone.</summary>
    public static void Sync()
    {
        if (Installed()) { GiveBack(); return; }
        foreach (var link in Links.Where(l => CommandOf(l) is null))
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"{Classes}\{link}", writable: true);
            key.SetValue("", "URL:" + link);
            key.SetValue("URL Protocol", "");
            key.SetValue("NoOpenWith", "");
            using var command = key.CreateSubKey(@"shell\open\command", writable: true);
            command.SetValue("", Command);
            Log.Info($"The Game Bar isn't installed: {link}: links open nothing.");
        }
    }

    /// <summary>The Game Bar is back: KOS's handler goes. The key and its "URL Protocol" stay, as Windows writes them for the app.</summary>
    static void GiveBack()
    {
        foreach (var link in Links.Where(Ours))
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"{Classes}\{link}", writable: true)!;
            key.DeleteSubKeyTree("shell", throwOnMissingSubKey: false);
            key.DeleteValue("NoOpenWith", throwOnMissingValue: false);
            Log.Info($"The Game Bar is installed: {link}: links go to it again.");
        }
    }

    static bool Installed()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Packages);
        return key?.GetSubKeyNames().Any(n => n.StartsWith("Microsoft.XboxGamingOverlay_", StringComparison.OrdinalIgnoreCase)) == true;
    }

    static string? CommandOf(string link)
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{Classes}\{link}\shell\open\command");
        return key?.GetValue("") as string is { Length: > 0 } command ? command : null;
    }

    static bool Ours(string link) => string.Equals(CommandOf(link), Command, StringComparison.OrdinalIgnoreCase);
}
