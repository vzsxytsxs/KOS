using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Shell is off by default: with none of its switches in HKCU\Software\TheKOS\Shell the engine loads KosShell.dll into nothing
/// (no Explorer taskbar style, no dark mode for classic apps, no folder fix, no menu icons).
/// </summary>
public class ShellOffByDefaultTests
{
    const string Windows = @"C:\Windows";

    [Fact]
    public void WithoutAnySwitchNoProgramGetsTheDll()
    {
        Assert.Empty(DarkApps.Switches(_ => null));
        Assert.Empty(DarkApps.Paths(DarkApps.FolderApps, _ => null, Windows));
        Assert.Empty(DarkApps.Paths(DarkApps.MenuApps, _ => null, Windows));
    }

    [Fact]
    public void ASwitchThatIsZeroOrNotANumberDoesNotCount()
    {
        foreach (var table in new[] { DarkApps.FolderApps, DarkApps.MenuApps })
        {
            Assert.Empty(DarkApps.Paths(table, _ => 0, Windows));
            Assert.Empty(DarkApps.Paths(table, _ => "1", Windows)); // registry data of the wrong type: off, not on
        }
        Assert.Empty(DarkApps.Switches(_ => 0));
        Assert.Empty(DarkApps.Switches(_ => "1"));
    }

    [Fact]
    public void WithoutATaskbarStyleExplorerIsLeftAlone()
    {
        var (look, _, parts) = ShellHost.Wanted((_, _) => null);
        Assert.Null(look);
        Assert.Null(parts);
        // The style's own options without the style itself change nothing either.
        var (look2, _, parts2) = ShellHost.Wanted((key, name) => key.EndsWith(@"TheKOS\Shell") && name is "TaskbarColor" or "TaskbarButtons" ? "1" : null);
        Assert.Null(look2);
        Assert.Null(parts2);
    }

    [Fact]
    public void TheSwitchesDoTurnItOn()
    {
        // The positive control: the checks above are not vacuous.
        Assert.NotEmpty(DarkApps.Switches(n => n == "DarkWindows" ? 1 : null));
        Assert.NotEmpty(DarkApps.Paths(DarkApps.FolderApps, n => n == "NoBlankFolders" ? 1 : null, Windows));
        Assert.NotEmpty(DarkApps.Paths(DarkApps.MenuApps, n => n == "MenuIcons" ? 1 : null, Windows));
        var (look, _, _) = ShellHost.Wanted((key, name) => key.EndsWith(@"TheKOS\Shell") && name == "TransparentTaskbar" ? 1 : null);
        Assert.NotNull(look);
    }
}
