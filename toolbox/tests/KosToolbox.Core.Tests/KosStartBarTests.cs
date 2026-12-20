using System.Runtime.InteropServices;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Start's menu for a right click on a taskbar app's button (shell\start\StartCore.cpp, through KosStartCore.dll): which windows are
/// the clicked app's, the rows it shows and where it goes.
/// </summary>
public partial class KosStartCoreTests
{
    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartBarWindows(string? appId, string?[] ids, int[] flags, int count, int[] output);

    [DllImport("KosStartCore.dll")]
    static extern int KosStartBarRows(int windows, int[] output);

    [DllImport("KosStartCore.dll")]
    static extern void KosStartBarSpot(int centerX, int top, int bottom, int width, int height, int left, int monitorTop, int right, int gap, out int x, out int y);

    const int Visible = 1, Tool = 2, AppWindow = 4, Owned = 8, Cloaked = 16;
    const int NoWindows = 0, Close = 1, CloseAll = 2;

    static int[] BarWindows(string? appId, params (string? Id, int Flags)[] windows)
    {
        var output = new int[windows.Length + 1];
        var n = KosStartBarWindows(appId, windows.Select(w => w.Id).ToArray(), windows.Select(w => w.Flags).ToArray(), windows.Length, output);
        return output[..n];
    }

    static int[] BarRows(int windows)
    {
        var output = new int[8];
        return output[..KosStartBarRows(windows, output)];
    }

    // ---------- which windows are the clicked app's ----------
    [Fact]
    public void BarWindows_OnlyTheClickedAppsWindows_NeverAnotherApps()
    {
        const string notepad = "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App";
        var mine = BarWindows(notepad,
            (notepad, Visible),
            ("com.discord.libdiscord", Visible),
            (notepad.ToUpperInvariant(), Visible), // an id is compared ignoring case
            (notepad + "2", Visible),              // exactly that id: not one that starts with it
            ("Microsoft.WindowsNotepad", Visible),
            (null, Visible));                      // a window the shell gave no id
        Assert.Equal([0, 2], mine);
    }

    [Fact]
    public void BarWindows_OnlyTheWindowsTheTaskbarShows()
    {
        const string id = @"C:\Apps\App.exe";
        var mine = BarWindows(id,
            (id, 0),                             // hidden
            (id, Visible | Cloaked),             // on another desktop, or a suspended app's
            (id, Visible | Tool),                // a tool window
            (id, Visible | Owned),               // a dialog owned by another window
            (id, Visible | Tool | AppWindow),    // marked as an app window: shown all the same
            (id, Visible | Owned | AppWindow),
            (id, Visible | AppWindow | Cloaked), // cloaked wins
            (id, Visible));
        Assert.Equal([4, 5, 7], mine);
    }

    [Fact]
    public void BarWindows_AnEmptyIdIsNoApps()
    {
        Assert.Empty(BarWindows("", ("", Visible), (null, Visible)));
        Assert.Empty(BarWindows(null, ("", Visible)));
    }

    // ---------- close one window, or all of them ----------
    [Fact]
    public void BarRows_OneWindowCloses_SeveralCloseAll_NoneSaysSo()
    {
        Assert.Equal(NoWindows, BarRows(0)[0]);
        Assert.Equal(Close, BarRows(1)[0]);
        Assert.Equal(CloseAll, BarRows(2)[0]);
        Assert.Equal(CloseAll, BarRows(7)[0]);
    }

    // ---------- where the menu goes ----------
    [Fact]
    public void BarSpot_CenteredAboveTheButton_InsideTheScreen_BelowATopTaskbar()
    {
        // A 1920x1080 screen, the taskbar at the bottom (buttons from 1032 to 1080), a 200x90 menu, 8 between.
        KosStartBarSpot(961, 1032, 1080, 200, 90, 0, 0, 1920, 8, out var x, out var y);
        Assert.Equal((861, 934), (x, y)); // centered on the button, its bottom 8 above the button's top
        KosStartBarSpot(30, 1032, 1080, 200, 90, 0, 0, 1920, 8, out x, out y);
        Assert.Equal((8, 934), (x, y)); // a button at the left edge: kept inside
        KosStartBarSpot(1900, 1032, 1080, 200, 90, 0, 0, 1920, 8, out x, out y);
        Assert.Equal((1712, 934), (x, y)); // and at the right edge
        KosStartBarSpot(961, 0, 48, 200, 90, 0, 0, 1920, 8, out x, out y);
        Assert.Equal((861, 56), (x, y)); // a taskbar at the top: no room above, so below the button
        KosStartBarSpot(-960, 1032, 1080, 200, 90, -1920, 0, 0, 8, out x, out y);
        Assert.Equal((-1060, 934), (x, y)); // a monitor to the left of the main one
    }
}
