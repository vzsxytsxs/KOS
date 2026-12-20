using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Engine is never reopened, so each place where it builds a window, menu or notice reads the language again first
/// (UiLanguage.Reload; EngineLanguageTests in KosToolbox.Core.Tests pins what Reload does). This reads the engine's source: each
/// entry point below must call Reload within a few lines of where it starts, and no call may be added or removed without this list.
/// </summary>
public class EngineLanguageReloadTests
{
    const string Call = "UiLanguage.Reload()";

    /// <summary>File (under KosGovernor.Core), the line that starts the entry point, and how many lines after it the call may be.</summary>
    static readonly (string File, string Anchor, int Within)[] EntryPoints =
    [
        ("Engine/EngineHost.cs", "var guardOpen = true;", 3), // the worker's tick: tooltip, notices, texts for the Governor
        ("Engine/EngineHost.cs", "$\"The {what} hotkey couldn't be registered", 1), // the busy-hotkey balloon
        ("Engine/EngineHost.cs", "void ToggleKillswitch()", 2),
        ("Engine/EngineHost.cs", "void ShowMenu()", 2), // the tray menu
        ("Firewall/FirewallPopup.cs", "public void Add(FirewallAsk ask)", 2),
        ("Engine/HotkeyThread.cs", "$\"The {what} hotkey couldn't be registered", 1),
        ("Panel/QuickPanelHost.cs", "void Toggle(bool byPad)", 4), // its key, or the controller's hold
        ("Screenshot/ScreenshotHost.cs", "if (!_overlay.IsOpen && _settings().IsOn) {", 0), // the overlay opens on its key
        ("Screenshot/ScreenshotHost.cs", "screenshot hotkey couldn't be registered", 1),
        ("Ui/StatusWindow.cs", "public void Show()", 2),
    ];

    static string CoreSource([System.Runtime.CompilerServices.CallerFilePath] string self = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", "..", "src", "KosGovernor.Core"));

    [Fact]
    public void EveryEntryPointReadsTheLanguageFirst()
    {
        var missing = new List<string>();
        foreach (var (file, anchor, within) in EntryPoints)
        {
            var lines = File.ReadAllLines(Path.Combine(CoreSource(), file));
            var at = Array.FindIndex(lines, l => l.Contains(anchor, StringComparison.Ordinal));
            Assert.True(at >= 0, $"{file}: the entry point \"{anchor}\" is gone: update this list");
            if (!lines.Skip(at).Take(within + 1).Any(l => l.Contains(Call, StringComparison.Ordinal))) missing.Add($"{file}: {anchor}");
        }
        Assert.Empty(missing);
    }

    [Fact]
    public void NoCallIsOutsideTheList()
    {
        var calls = Directory.EnumerateFiles(CoreSource(), "*.cs", SearchOption.AllDirectories)
            .Sum(f => File.ReadAllLines(f).Count(l => l.Contains(Call, StringComparison.Ordinal)));
        Assert.Equal(EntryPoints.Length, calls); // a new window or notice gets its entry here, so removing its call later fails
    }
}
