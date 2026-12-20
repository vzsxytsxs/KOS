using System.Runtime.InteropServices;
using System.Text.Json;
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
    static extern int KosStartBarRows(int windows, int[] processes, int count, int pin, int[] output);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartTogglePin(string json, string id, string name, int known, out int change, char[] output, int length);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartEndCheck(int opened, ulong created, ulong createdNow, int critical, string? image, string windows, string kos);

    [DllImport("KosStartCore.dll")]
    static extern void KosStartBarSpot(int centerX, int top, int bottom, int width, int height, int left, int monitorTop, int right, int gap, out int x, out int y);

    const int Visible = 1, Tool = 2, AppWindow = 4, Owned = 8, Cloaked = 16;
    const int NoWindows = 0, Close = 1, CloseAll = 2, EndTask = 3, EndDenied = 4;
    const int Allowed = 0, Denied = 1, Gone = 2, Critical = 3, Explorer = 4, Kos = 5;
    const int Pin = 5, Unpin = 6, PinFull = 7;                   // rows
    const int NoPinRow = 0, PinRow = 1, UnpinRow = 2, FullRow = 3; // what PinFor says
    const int Pinned = 0, Unpinned = 1, Full = 2;                // what TogglePin did

    static int[] BarWindows(string? appId, params (string? Id, int Flags)[] windows)
    {
        var output = new int[windows.Length + 1];
        var n = KosStartBarWindows(appId, windows.Select(w => w.Id).ToArray(), windows.Select(w => w.Flags).ToArray(), windows.Length, output);
        return output[..n];
    }

    static int[] BarRows(int windows, params int[] processes) => BarRowsPin(windows, NoPinRow, processes);

    static int[] BarRowsPin(int windows, int pin, params int[] processes)
    {
        var output = new int[8];
        return output[..KosStartBarRows(windows, processes, processes.Length, pin, output)];
    }

    static (int Row, int Change, string[] Pins) TogglePin(string[] pins, string id, string name, bool known = true)
    {
        var json = JsonSerializer.Serialize(new { version = 1, pins });
        var buffer = new char[64 * 1024];
        var row = KosStartTogglePin(json, id, name, known ? 1 : 0, out var change, buffer, buffer.Length);
        using var doc = JsonDocument.Parse(new string(buffer, 0, Array.IndexOf(buffer, '\0')));
        return (row, change, doc.RootElement.GetProperty("pins").EnumerateArray().Select(e => e.GetString()!).ToArray());
    }

    static int EndCheck(bool opened = true, ulong created = 1000, ulong createdNow = 1000, bool critical = false, string? image = @"C:\Apps\App.exe") =>
        KosStartEndCheck(opened ? 1 : 0, created, createdNow, critical ? 1 : 0, image, @"C:\Windows", @"C:\Program Files\KOS");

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

    // ---------- end task ----------
    [Fact]
    public void EndTask_AnOrdinaryAppIsEnded()
    {
        Assert.Equal(Allowed, EndCheck());
    }

    [Fact]
    public void EndTask_NeverACriticalWindowsProcess()
    {
        Assert.Equal(Critical, EndCheck(critical: true));
        Assert.Equal(Critical, EndCheck(critical: true, opened: false));
    }

    [Fact]
    public void EndTask_NeverAProcessThatTookThePid()
    {
        Assert.Equal(Gone, EndCheck(created: 1000, createdNow: 1001)); // another process started since with the same pid
        Assert.Equal(Gone, EndCheck(created: 1000, createdNow: 0));    // its start time can't be read
        Assert.Equal(Gone, EndCheck(created: 0, createdNow: 0));
    }

    [Theory]
    [InlineData(@"C:\Windows\explorer.exe", Explorer)]
    [InlineData(@"c:\windows\EXPLORER.EXE", Explorer)]
    [InlineData(@"C:\Program Files\KOS\toolbox\KosToolbox.exe", Kos)]
    [InlineData(@"C:\Program Files\KOS\engine\KosStart.exe", Kos)]
    [InlineData(@"c:\program files\kos\photos\KosPhotos.exe", Kos)]
    [InlineData(@"C:\Program Files\KOSMOS\app.exe", Allowed)]   // a folder that only starts like KOS's
    [InlineData(@"C:\Apps\explorer.exe", Allowed)]              // another program of that name isn't Windows' Explorer
    [InlineData(@"C:\Windows\System32\notepad.exe", Allowed)]
    [InlineData("", Denied)]                                    // unreadable: it can't be told from Explorer or a KOS program
    public void EndTask_NeverExplorerOrAKosProgram(string image, int expected)
    {
        Assert.Equal(expected, EndCheck(image: image));
    }

    [Fact]
    public void EndTask_AnAppRunningAsAdministratorIsRefused_AndSaysSo()
    {
        Assert.Equal(Denied, EndCheck(opened: false));
        // What Windows refuses never hides the stronger refusals.
        Assert.Equal(Explorer, EndCheck(opened: false, image: @"C:\Windows\explorer.exe"));
        Assert.Equal(Gone, EndCheck(opened: false, createdNow: 7));
    }

    [Fact]
    public void BarRows_EndTask_WhenAProcessMayBeEnded_ALineWhenWindowsRefuses_NothingForProtectedOnes()
    {
        Assert.Equal([Close, EndTask], BarRows(1, Allowed));
        Assert.Equal([CloseAll, EndTask], BarRows(3, Allowed, Allowed));
        Assert.Equal([CloseAll, EndTask], BarRows(2, Denied, Allowed)); // one of them may be ended
        Assert.Equal([Close, EndDenied], BarRows(1, Denied));
        Assert.Equal([Close, EndDenied], BarRows(1, Explorer, Denied));
        Assert.Equal([Close], BarRows(1, Explorer));                   // a File Explorer window: closed, never ended
        Assert.Equal([Close], BarRows(1, Kos));
        Assert.Equal([Close], BarRows(1, Critical));
        Assert.Equal([Close], BarRows(1, Gone));
        Assert.Equal([Close], BarRows(1));                             // a packaged app's frame with no process of its own now
        Assert.Equal([NoWindows], BarRows(0, Allowed));                // no windows: nothing to end
    }

    // ---------- pin to Start, unpin from Start ----------
    const string Spotify = @"C:\Users\me\AppData\Roaming\Spotify\Spotify.exe";

    [Fact]
    public void Pin_AnAppThatIsntPinnedIsPinnedByItsId_AtTheEnd()
    {
        var (row, change, pins) = TogglePin(["KOS Toolbox", "Settings"], Spotify, "Spotify");
        Assert.Equal((PinRow, Pinned), (row, change));
        Assert.Equal(["KOS Toolbox", "Settings", Spotify], pins);
    }

    [Fact]
    public void Pin_APinnedAppIsUnpinned_ByItsIdOrItsName()
    {
        var (row, change, pins) = TogglePin(["KOS Toolbox", Spotify.ToUpperInvariant(), "Settings"], Spotify, "Spotify");
        Assert.Equal((UnpinRow, Unpinned), (row, change));
        Assert.Equal(["KOS Toolbox", "Settings"], pins);
        // The default pins are names: the app whose name it is unpins it.
        (row, change, pins) = TogglePin(["KOS Toolbox", "Settings"], "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel", "settings");
        Assert.Equal((UnpinRow, Unpinned), (row, change));
        Assert.Equal(["KOS Toolbox"], pins);
        // A game matches by its id only: one named like a pinned app doesn't unpin the app.
        (row, change, pins) = TogglePin(["Settings"], "game:steam:730", "Settings");
        Assert.Equal((PinRow, Pinned), (row, change));
        Assert.Equal(["Settings", "game:steam:730"], pins);
    }

    [Fact]
    public void Pin_At24TheRowIsGreyed_AndNothingIsPinned_ButUnpinStillWorks()
    {
        var full = Enumerable.Range(0, 24).Select(i => $"app{i}").ToArray();
        var (row, change, pins) = TogglePin(full, Spotify, "Spotify");
        Assert.Equal((FullRow, Full), (row, change));
        Assert.Equal(full, pins);
        (row, change, pins) = TogglePin(full, "app5", "Five");
        Assert.Equal((UnpinRow, Unpinned), (row, change));
        Assert.Equal(23, pins.Length);
        // One below the limit still pins, and that fills it.
        (row, change, pins) = TogglePin(full[..23], Spotify, "Spotify");
        Assert.Equal((PinRow, Pinned), (row, change));
        Assert.Equal(24, pins.Length);
    }

    [Fact]
    public void Pin_AnAppKosStartCantShowGetsNoRow_UnlessItIsPinned()
    {
        Assert.Equal(NoPinRow, TogglePin(["Settings"], "*PID000022c4", "", known: false).Row); // a window with no app behind it
        Assert.Equal(UnpinRow, TogglePin(["Settings", Spotify], Spotify, "", known: false).Row);
    }

    [Fact]
    public void BarRows_ThePinRowComesLast_AlsoForAnAppWithNoWindows()
    {
        Assert.Equal([Close, EndTask, Pin], BarRowsPin(1, PinRow, Allowed));
        Assert.Equal([CloseAll, EndTask, Unpin], BarRowsPin(2, UnpinRow, Allowed));
        Assert.Equal([Close, PinFull], BarRowsPin(1, FullRow, Explorer));
        Assert.Equal([NoWindows, Pin], BarRowsPin(0, PinRow));
        Assert.Equal([NoWindows], BarRowsPin(0, NoPinRow));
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
