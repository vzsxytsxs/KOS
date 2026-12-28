using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Start's own logic (shell\start\StartCore.cpp: the user's config and the search ranking), through shell\bin\KosStartCore.dll, which
/// shell\build.cmd builds from the same source as KosStart.exe (CI runs it before the tests). A missing DLL fails: it is never skipped.
/// </summary>
public partial class KosStartCoreTests
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosStartCore.dll");

    static KosStartCoreTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll); // the DllImports below find it by name once it's loaded
    }

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartNormalizeConfig(string json, char[] output, int length);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartEditFolders(string json, string? folder, int index, char[] output, int length);

    static string[]? Folders(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("folders", out var f) ? f.EnumerateArray().Select(e => e.GetString()!).ToArray() : null;
    }

    static (int Result, string Json) EditFolders(string json, string? folder, int index)
    {
        var buffer = new char[16384];
        var n = KosStartEditFolders(json, folder, index, buffer, buffer.Length);
        return (n, n == -1 ? "" : new string(buffer, 0, Array.IndexOf(buffer, '\0')));
    }

    const string NoFolders = "{\"version\":1,\"layout\":\"B1\"}";

    [Fact]
    public void Folders_TheDefaultListStaysUnwritten_UntilTheUserChangesIt()
    {
        var buffer = new char[16384];
        var n = KosStartNormalizeConfig(NoFolders, buffer, buffer.Length);
        Assert.Null(Folders(new string(buffer, 0, n))); // not written: a later default list reaches users who never changed it
        // Removing the second default folder writes the whole list, without it.
        var (r, json) = EditFolders(NoFolders, null, 1);
        Assert.True(r > 0);
        Assert.Equal(["documents", "pictures", "videos", "music", "desktop"], Folders(json)!);
        // Removing them all is a choice that is kept: an empty list, not the defaults again.
        var all = json;
        for (var i = 0; i < 5; i++) all = EditFolders(all, null, 0).Json;
        Assert.Empty(Folders(all)!);
        var buffer2 = new char[16384];
        Assert.Empty(Folders(new string(buffer2, 0, KosStartNormalizeConfig(all, buffer2, buffer2.Length)))!);
    }

    [Theory]
    [InlineData(@"D:\Projects", true)]
    [InlineData(@"d:/games/", true)]
    [InlineData(@"C:\", true)]
    [InlineData("music", true)]          // one of Windows' folders by name
    [InlineData("Music", false)]         // names are exact
    [InlineData(@"Projects", false)]     // relative
    [InlineData(@"\\server\share", false)] // a network path: the menu never waits on a network to draw
    [InlineData(@"C:relative", false)]
    [InlineData("", false)]
    public void Folders_AddTakesWindowsFoldersAndLocalFullPaths(string folder, bool added)
    {
        var (r, json) = EditFolders("{\"version\":1,\"folders\":[]}", folder, -1);
        Assert.Equal(added, r > 0);
        Assert.Equal(added ? [folder] : [], Folders(json));
    }

    [Fact]
    public void Folders_NoDuplicates_AtMostTwelve_AndABrokenListIsCleaned()
    {
        var json = "{\"version\":1,\"folders\":[\"D:\\\\Projects\"]}";
        Assert.Equal(-2, EditFolders(json, @"d:/projects\", -1).Result); // the same folder, other case and slashes
        Assert.Equal(-2, EditFolders(json, null, 5).Result);              // no such index
        var full = "{\"version\":1,\"folders\":[" + string.Join(",", Enumerable.Range(0, 12).Select(i => $"\"D:\\\\f{i}\"")) + "]}";
        Assert.Equal(12, Folders(EditFolders(full, null, 99).Json)!.Length);
        Assert.Equal(-2, EditFolders(full, @"D:\one-more", -1).Result);
        // A hand-edited file: unusable entries, duplicates, other types and anything past 12 are dropped when it is read.
        var buffer = new char[16384];
        var n = KosStartNormalizeConfig("{\"version\":1,\"folders\":[\"music\",7,\"..\\\\x\",\"\\\\\\\\srv\\\\s\",\"MUSIC\",\"music\",\"E:\\\\a\"]}", buffer, buffer.Length);
        Assert.Equal(["music", @"E:\a"], Folders(new string(buffer, 0, n))!);
    }

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartRank(string query, [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] names,
        [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] keys, int[] kinds, int count, int[] output, int max);

    [DllImport("KosStartCore.dll")]
    static extern int KosStartWinKeys(int[] events, int count, int[] actions);

    [DllImport("KosStartCore.dll")]
    static extern int KosStartOwnKey(int injected, ulong extraInfo);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartKosState(string json, string build, out int changed);

    [DllImport("KosStartCore.dll")]
    static extern int KosStartClaimStep(int timer, int claim, int windowsStart);

    const int Post = 0, Wait = 1, Abandon = 2, Idle = 0, Pending = 1, Taken = 2, Abandoned = 3;

    [Theory]
    // A new press: to the menu, unless one is still pending (a busy menu opens once, not open/close/open), whatever Windows' menu does.
    [InlineData(0, Idle, 1, Post)]
    [InlineData(0, Taken, 0, Post)]
    [InlineData(0, Abandoned, 1, Post)]
    [InlineData(0, Pending, 1, Wait)]
    [InlineData(0, Pending, 0, Wait)]
    // The claim timer: a pending press goes to Windows' menu only when it is there; with it renamed away (KOS Start chosen) the press
    // stays for the menu, which opens late rather than never.
    [InlineData(1, Pending, 1, Abandon)]
    [InlineData(1, Pending, 0, Wait)]
    [InlineData(1, Taken, 1, Wait)]
    [InlineData(1, Taken, 0, Wait)]
    [InlineData(1, Idle, 1, Wait)]
    public void Claim_GoesToWindowsOnlyWhenItsMenuIsThere_AndQueuedPressesOpenOnce(int timer, int claim, int windowsStart, int next)
        => Assert.Equal(next, KosStartClaimStep(timer, claim, windowsStart));

    [DllImport("KosStartCore.dll")]
    static extern int KosStartHookWatch(int[] events, int count, int[] missed);

    [DllImport("KosStartCore.dll")]
    static extern void KosStartMenuSpot(uint edge, int left, int top, int right, int bottom, int width, int height, int centered, int gap, out int x, out int y);

    [DllImport("KosStartCore.dll")]
    static extern int KosStartNextFocus(float[] boxes, int count, int from, int dir);

    [DllImport("KosStartCore.dll")]
    static extern float KosStartPopupTop(float pointY, float height, float menuHeight, int bottomTaskbar);

    [DllImport("KosStartCore.dll")]
    static extern int KosStartPopupNext(int[] disabled, int count, int from, int step);

    sealed record Config(string Layout, string[] Quick, string[] Pins);

    // ---------- the Windows key ----------
    const int LWin = 0x5B, RWin = 0x5C, KeyE = 0x45, Mouse = 0, Down = 0x10000, Injected = 0x20000, MenuThere = 0x40000, MaskSent = 0x80000;
    const int Pass = 0, SendMask = 1, Open = 2, OpenSwallow = 3, Swallow = 4;
    const int LCtrl = 0xA2, Esc = 0x1B, CtrlHeld = 1 << 20, ShiftHeld = 2 << 20, AltHeld = 4 << 20;

    /// Only KOS Start's own tagged keys pass: a Win key injected by remote control (TeamViewer's SendInput, no tag) or an on-screen
    /// keyboard is a press like a physical one, and a physical key never passes, whatever its extra info.
    [Theory]
    [InlineData(1, 0x4B4F5353UL, 1)]
    [InlineData(1, 0UL, 0)]
    [InlineData(1, 0x12345678UL, 0)]
    [InlineData(0, 0x4B4F5353UL, 0)]
    [InlineData(0, 0UL, 0)]
    public void Only_KOS_Start_s_own_tagged_injected_keys_pass(int injected, ulong extraInfo, int own) =>
        Assert.Equal(own, KosStartOwnKey(injected, extraInfo));

    static int[] Keys(params int[] events)
    {
        var actions = new int[events.Length];
        Assert.Equal(events.Length, KosStartWinKeys(events, events.Length, actions));
        return actions;
    }

    [Fact]
    public void WinAlone_SendsTheMaskAtDown_AndOpensAtUp_NeverSwallowingAKey()
    {
        Assert.Equal([SendMask, Open], Keys(LWin | Down | MenuThere, LWin | MaskSent));
        Assert.Equal([SendMask, Open], Keys(RWin | Down | MenuThere, RWin | MaskSent));
    }

    [Fact]
    public void WinPlusAKeyOrAClick_IsAShortcut_NotTheMenu()
    {
        Assert.Equal([SendMask, Pass, Pass, Pass], Keys(LWin | Down | MenuThere, KeyE | Down, KeyE, LWin | MaskSent));
        Assert.Equal([SendMask, Pass, Pass], Keys(LWin | Down | MenuThere, Mouse | Down, LWin | MaskSent));
    }

    [Fact]
    public void WithoutTheMenu_OrWhenTheMaskWasRefused_WindowsOwnMenuOpens()
    {
        // No menu (gone or hung): no mask, so Windows opens its own menu on the up; KOS Start isn't asked.
        Assert.Equal([Pass, Pass], Keys(LWin | Down, LWin));
        // The mask was refused (an elevated window or the secure desktop came in front): nothing is asked of KOS Start either.
        Assert.Equal([SendMask, Pass], Keys(LWin | Down | MenuThere, LWin));
    }

    [Fact]
    public void InjectedKeys_ChangeNothing_TheMaskAndTheWinTapGoThrough()
    {
        Assert.Equal([SendMask, Pass, Pass, Open], Keys(LWin | Down | MenuThere, 0xE8 | Down | Injected, 0xE8 | Injected, LWin | MaskSent));
        Assert.Equal([Pass, Pass], Keys(LWin | Down | Injected | MenuThere, LWin | Injected | MaskSent)); // Windows' menu, opened by KOS Start
    }

    [Fact]
    public void AutoRepeat_SendsOneMask_AndAnUpWithoutADown_OpensNothing()
    {
        Assert.Equal([SendMask, Pass, Pass, Open], Keys(LWin | Down | MenuThere, LWin | Down | MenuThere, LWin | Down | MenuThere, LWin | MaskSent));
        Assert.Equal([Pass], Keys(LWin | MaskSent)); // held across a lock and released after: not the menu
        Assert.Equal([Pass, Pass], Keys(KeyE | Down, KeyE));
    }

    [Fact]
    public void CtrlEsc_OpensTheMenu_AndSwallowsOnlyItsEsc()
    {
        // Esc down with Ctrl really held asks the menu (swallowed: Windows would open its own menu on it); its repeats and up are swallowed too.
        // A second Ctrl+Esc after a missed up looks exactly like a repeat (swallowed, nothing opens); KosStart.exe resets the state when the menu closes.
        Assert.Equal([OpenSwallow, Swallow, Swallow], Keys(Esc | Down | MenuThere | CtrlHeld, Esc | Down | MenuThere | CtrlHeld, Esc));
        // After it, a plain Esc is the app's again.
        Assert.Equal([OpenSwallow, Swallow, Pass, Pass], Keys(Esc | Down | MenuThere | CtrlHeld, Esc, Esc | Down | MenuThere, Esc));
        // The taken Esc's up was missed (a dropped hook) and Ctrl was let go: the next Esc is a new press, not swallowed.
        Assert.Equal([OpenSwallow, Pass, Pass], Keys(Esc | Down | MenuThere | CtrlHeld, Esc | Down | MenuThere, Esc));
    }

    [Fact]
    public void CtrlEsc_WithAnotherModifier_OrWithoutTheMenu_GoesOnToWindows()
    {
        Assert.Equal([Pass, Pass], Keys(Esc | Down | MenuThere | CtrlHeld | ShiftHeld, Esc)); // Ctrl+Shift+Esc: Task Manager
        Assert.Equal([Pass, Pass], Keys(Esc | Down | MenuThere | CtrlHeld | AltHeld, Esc));
        Assert.Equal([SendMask, Pass, Pass], Keys(LWin | Down | MenuThere, Esc | Down | MenuThere | CtrlHeld, Esc)); // Win held: a shortcut
        Assert.Equal([Pass, Pass], Keys(Esc | Down | CtrlHeld, Esc)); // no menu: Windows' Start menu
        Assert.Equal([Pass, Pass], Keys(Esc | Down | MenuThere, Esc)); // Esc alone
        Assert.Equal([Pass, Pass], Keys(Esc | Down | MenuThere | CtrlHeld | Injected, Esc | Injected)); // injected
    }

    [Fact]
    public void CtrlEsc_FollowsTheRealModifiers_NotTheHooksEvents()
    {
        // A Ctrl down the hook saw, whose up it missed (it went to the secure desktop or an elevated window): Ctrl isn't held any more,
        // so a plain Esc stays the app's.
        Assert.Equal([Pass, Pass, Pass], Keys(LCtrl | Down, Esc | Down | MenuThere, Esc));
    }

    // ---------- the watchdog for a dropped hook ----------
    static int Hook(int ms) => ms << 1;
    static int Raw(int ms) => ms << 1 | 1;

    static int[] Watch(params int[] events)
    {
        var missed = new int[events.Length];
        Assert.Equal(events.Length, KosStartHookWatch(events, events.Length, missed));
        return missed;
    }

    [Fact]
    public void Watchdog_RawInputMatchesWhatTheHookSaw()
    {
        Assert.Equal([0, 0, 0, 0], Watch(Hook(10_000), Raw(10_000), Hook(10_080), Raw(10_081)));
        Assert.Equal([0, 0, 0, 0], Watch(Hook(10_000), Hook(10_080), Raw(10_090), Raw(10_500))); // the hook ran ahead; 500 ms is still in time
        Assert.Equal([0, 0, 0], Watch(Hook(10_000), Raw(10_001), Raw(10_200))); // a key only raw input got right after one the hook saw
    }

    [Fact]
    public void Watchdog_FindsEveryEventTheHookNeverSaw()
    {
        Assert.Equal([1], Watch(Raw(10_000))); // the hook is gone
        Assert.Equal([0, 0, 1], Watch(Hook(10_000), Raw(10_000), Raw(10_501))); // it went after that key
        // A miss is reported once, then again only if the hook stays silent for another 500 ms (no reinstall on every key).
        Assert.Equal([1, 0, 0, 1], Watch(Raw(10_000), Raw(10_100), Raw(10_500), Raw(10_501)));
        Assert.Equal([1, 0, 0, 0], Watch(Raw(10_000), Hook(10_400), Raw(10_400), Raw(10_900))); // installed again: it answers
    }

    // ---------- where the menu goes ----------
    const uint EdgeLeft = 0, EdgeTop = 1, EdgeRight = 2, EdgeBottom = 3;

    static (int X, int Y) Spot(uint edge, bool centered, int height = 500) // a 1920x1080 screen's work area beside a 48 px taskbar
    {
        var (l, t, r, b) = edge switch { EdgeLeft => (48, 0, 1920, 1080), EdgeTop => (0, 48, 1920, 1080), EdgeRight => (0, 0, 1872, 1080), _ => (0, 0, 1920, 1032) };
        KosStartMenuSpot(edge, l, t, r, b, 600, height, centered ? 1 : 0, 12, out var x, out var y);
        return (x, y);
    }

    [Fact]
    public void TheMenu_SitsByTheTaskbar()
    {
        Assert.Equal((12, 520), Spot(EdgeBottom, false));
        Assert.Equal((660, 520), Spot(EdgeBottom, true)); // a Windows 11 taskbar with centered icons
        Assert.Equal((12, 60), Spot(EdgeTop, false));
        Assert.Equal((660, 60), Spot(EdgeTop, true));
        Assert.Equal((60, 12), Spot(EdgeLeft, true)); // a side taskbar: at the top, by it (centering is for a bottom or top one)
        Assert.Equal((1260, 12), Spot(EdgeRight, false));
    }

    [Fact]
    public void ATallMenu_StartsAtTheTop()
    {
        Assert.Equal((12, 12), Spot(EdgeBottom, false, 1100));
    }

    // ---------- keyboard focus ----------
    const int Left = 0, Up = 1, Right = 2, Down2 = 3;

    // Two rows of three (0 1 2 / 3 4 5) and a wide part under them (6), like pins over the search box.
    static readonly float[] Grid = [0, 0, 100, 50, 100, 0, 200, 50, 200, 0, 300, 50, 0, 50, 100, 100, 100, 50, 200, 100, 200, 50, 300, 100, 0, 120, 300, 160];

    static int Next(int from, int dir) => KosStartNextFocus(Grid, Grid.Length / 4, from, dir);

    [Fact]
    public void Focus_MovesToTheNearestPartThatWay()
    {
        Assert.Equal(1, Next(0, Right));
        Assert.Equal(3, Next(0, Down2));
        Assert.Equal(3, Next(4, Left));
        Assert.Equal(1, Next(4, Up));
        Assert.Equal(6, Next(4, Down2));
        Assert.Equal(4, Next(6, Up)); // straight above beats the corners, which are as far up
    }

    [Fact]
    public void Focus_StaysAtAnEdge_StartsAtTheFirstPart_AndNeedsParts()
    {
        Assert.Equal(2, Next(2, Right));
        Assert.Equal(0, Next(0, Up));
        Assert.Equal(6, Next(6, Down2));
        Assert.Equal(0, Next(-1, Right));
        Assert.Equal(-1, KosStartNextFocus([], 0, -1, Down2));
    }

    [Fact]
    public void Focus_FromTheAllAppsHeader_GoesDownToTheFirstRowShown()
    {
        // B1's All apps: the search box (0), the header's Back link at the right (1), then full-width rows of 40 (2, 3, 4).
        float[] boxes = [24, 20, 396, 60, 330, 72, 396, 96, 24, 100, 396, 140, 24, 140, 396, 180, 24, 180, 396, 220];
        Assert.Equal(2, KosStartNextFocus(boxes, 5, 1, Down2));
        Assert.Equal(3, KosStartNextFocus(boxes, 5, 2, Down2));
        Assert.Equal(1, KosStartNextFocus(boxes, 5, 2, Up)); // the Back link is above the row's right end
        Assert.Equal(0, KosStartNextFocus(boxes, 5, 1, Up));
    }

    [Fact]
    public void Focus_AWidePartBelow_IsReachedFirst_AndIsNotRightOfWhatIsAboveIt()
    {
        // B1 as drawn: pins File Explorer (0) and Settings (1); Quick blocks Wi-Fi (2) and Bluetooth (3); the Documents folder (4).
        float[] boxes = [28, 260, 120, 330, 122, 260, 216, 330, 28, 380, 308, 428, 316, 380, 596, 428, 30, 535, 130, 565];
        Assert.Equal(2, KosStartNextFocus(boxes, 5, 0, Down2)); // not past the Quick row to the folder in line with the pin
        Assert.Equal(3, KosStartNextFocus(boxes, 5, 2, Right)); // not up to Settings, whose center is a pixel right of Wi-Fi's
        Assert.Equal(1, KosStartNextFocus(boxes, 5, 2, Up)); // both pins are above it: the one nearest its center
        // A part straight below wins over a nearer one off to the side.
        Assert.Equal(2, KosStartNextFocus([0, 0, 100, 50, 150, 60, 250, 110, 0, 80, 100, 130], 3, 0, Down2));
    }

    // ---------- the right-click menu ----------
    [Fact]
    public void Popup_StaysInsideTheMenuWhenItFits_ElseGoesAwayFromTheTaskbar()
    {
        Assert.Equal(100, KosStartPopupTop(100, 188, 400, 1)); // fits below the point
        Assert.Equal(204, KosStartPopupTop(204, 188, 400, 1)); // just fits (8 from the bottom)
        Assert.Equal(205 - 188, KosStartPopupTop(205, 188, 400, 1)); // a bottom taskbar: above the point
        Assert.Equal(60 - 188, KosStartPopupTop(60, 188, 110, 1)); // B5c on a bottom taskbar: past the menu's top
        // Top, left and right taskbars: the menu is at the top of the work area, so the menu goes down, past its bottom.
        Assert.Equal(60, KosStartPopupTop(60, 188, 110, 0));
    }

    [Fact]
    public void Popup_KeyboardWalksTheRowsThatCanBeChosen_RoundTheEnds()
    {
        int[] rows = [0, 0, 1, 0]; // row 2 can't be chosen
        Assert.Equal(0, KosStartPopupNext(rows, 4, -1, 1));
        Assert.Equal(3, KosStartPopupNext(rows, 4, -1, -1));
        Assert.Equal(3, KosStartPopupNext(rows, 4, 1, 1)); // past the one that can't
        Assert.Equal(1, KosStartPopupNext(rows, 4, 3, -1));
        Assert.Equal(0, KosStartPopupNext(rows, 4, 3, 1)); // round the end
        Assert.Equal(-1, KosStartPopupNext([1, 1], 2, -1, 1)); // none can
    }

    // ---------- the KOS state line ----------
    const int NotChecked = 0, AsSet = 1, WindowsChanged = 2, Changed = 3;

    [Theory]
    [InlineData("", NotChecked, 0)]
    [InlineData("nope", NotChecked, 0)]
    [InlineData("{\"build\":\"26300.9457\"}", NotChecked, 0)]
    [InlineData("{\"build\":26300,\"changed\":0}", NotChecked, 0)]
    [InlineData("{\"build\":\"26300.9457\",\"changed\":\"3\"}", NotChecked, 0)]
    [InlineData("{\"build\":\"26300.9457\",\"changed\":-1}", NotChecked, 0)]
    [InlineData("{\"build\":\"26300.9457\",\"changed\":1e12}", NotChecked, 0)]
    [InlineData("{\"build\":\"26300.9457\",\"changed\":2.5}", NotChecked, 0)]
    [InlineData("{\"build\":\"26300.9457\",\"changed\":0}", AsSet, 0)]
    [InlineData("{\"build\":\"26300.9457\",\"changed\":3}", Changed, 3)]
    [InlineData("{\"build\":\"26300.9000\",\"changed\":0}", WindowsChanged, 0)]
    public void TheKosStateLine(string json, int line, int changed)
    {
        Assert.Equal(line, KosStartKosState(json, "26300.9457", out var n));
        Assert.Equal(changed, n);
    }

    static Config Normalize(string json)
    {
        var buffer = new char[64 * 1024];
        var n = KosStartNormalizeConfig(json, buffer, buffer.Length);
        Assert.True(n > 0, $"normalize returned {n}");
        using var doc = JsonDocument.Parse(new string(buffer, 0, n));
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        return new(root.GetProperty("layout").GetString()!, root.GetProperty("quick").EnumerateArray().Select(e => e.GetString()!).ToArray(),
            root.GetProperty("pins").EnumerateArray().Select(e => e.GetString()!).ToArray());
    }

    static void Same(Config c, string layout, string[] quick, string[] pins)
    {
        Assert.Equal(layout, c.Layout);
        Assert.Equal(quick, c.Quick);
        Assert.Equal(pins, c.Pins);
    }

    static readonly string[] DefaultQuick = ["wifi", "bluetooth", "volume", "kos"];
    static readonly string[] DefaultPins = ["KOS Toolbox", "KOS Governor", "KOS Firewall", "File Explorer", "Settings", "Task Manager", "Terminal"];

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"version\":1,\"layout\":\"B3\"")] // cut short
    [InlineData("[1,2,3]")]
    [InlineData("{\"version\":2,\"layout\":\"B1\",\"quick\":[],\"pins\":[]}")] // a later format is not guessed at
    [InlineData("{\"layout\":\"B1\"}")] // no version
    [InlineData("{\"version\":\"1\",\"layout\":\"B1\"}")]
    public void AConfigItCantRead_IsTheDefaults(string json)
    {
        var c = Normalize(json);
        Assert.Equal("B5c", c.Layout);
        Assert.Equal(DefaultQuick, c.Quick);
        Assert.Equal(DefaultPins, c.Pins);
    }

    [Fact]
    public void AValidConfig_ComesBackAsItWas()
    {
        var c = Normalize("{\"version\":1,\"layout\":\"B3\",\"quick\":[\"gamemode\",\"volume\"],\"pins\":[\"Microsoft.WindowsTerminal_8wekyb3d8bbwe!App\",\"KOS Toolbox\"]}");
        Assert.Equal("B3", c.Layout);
        Assert.Equal(["gamemode", "volume"], c.Quick);
        Assert.Equal(["Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", "KOS Toolbox"], c.Pins);
    }

    [Fact]
    public void EachBrokenPart_FallsBackAlone_TheOthersStay()
    {
        // An unknown layout is the default; the valid buttons and pins are kept.
        var c = Normalize("{\"version\":1,\"layout\":\"B9\",\"quick\":[\"volume\"],\"pins\":[\"A\"]}");
        Same(c, "B5c", ["volume"], ["A"]);
        // A part of the wrong type keeps its default; the layout stays.
        c = Normalize("{\"version\":1,\"layout\":\"B1\",\"quick\":\"wifi\",\"pins\":{\"a\":1}}");
        Same(c, "B1", DefaultQuick, DefaultPins);
        c = Normalize("{\"version\":1,\"layout\":7}");
        Assert.Equal("B5c", c.Layout);
    }

    [Fact]
    public void QuickButtons_OnlyKnownOnes_NoDuplicates_AtMostFour_AndNoneIsAChoice()
    {
        var c = Normalize("{\"version\":1,\"quick\":[\"wifi\",\"telemetry\",\"wifi\",42,\"bluetooth\",\"volume\",\"kos\",\"gamemode\"]}");
        Assert.Equal(["wifi", "bluetooth", "volume", "kos"], c.Quick);
        Assert.Empty(Normalize("{\"version\":1,\"quick\":[]}").Quick);
        Assert.Equal(["gamemode"], Normalize("{\"version\":1,\"quick\":[\"GAMEMODE\",\"gamemode\"]}").Quick); // ids are exact
    }

    [Fact]
    public void Pins_NoEmptyOrHugeOnes_NoDuplicates_AtMost24()
    {
        var many = string.Join(",", Enumerable.Range(0, 40).Select(i => $"\"app{i}\""));
        var c = Normalize($"{{\"version\":1,\"pins\":[\"\",\"{new string('x', 5000)}\",\"a\",\"a\",{many}]}}");
        Assert.Equal(24, c.Pins.Length);
        Assert.Equal("a", c.Pins[0]);
        Assert.Equal("app0", c.Pins[1]);
        Assert.Equal(c.Pins.Length, c.Pins.Distinct().Count());
        Assert.Empty(Normalize("{\"version\":1,\"pins\":[]}").Pins); // the user unpinned everything
    }

    [Fact]
    public void TooSmallABuffer_IsRefused_NotCut()
    {
        var buffer = new char[10];
        Assert.Equal(-1, KosStartNormalizeConfig("", buffer, buffer.Length));
    }

    static string[] Rank(string query, params (string Name, string Keys, int Kind)[] items)
    {
        var output = new int[items.Length];
        var n = KosStartRank(query, items.Select(i => i.Name).ToArray(), items.Select(i => i.Keys).ToArray(), items.Select(i => i.Kind).ToArray(), items.Length, output, items.Length);
        Assert.True(n >= 0);
        return output.Take(n).Select(i => items[i].Name).ToArray();
    }

    const int App = 0, Setting = 1, Folder = 2, File_ = 3, Command = 4;

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartAnimations(string config, string toolboxSettings);

    [Theory]
    // KOS Start's own choice wins.
    [InlineData("{\"version\":1,\"animations\":\"on\"}", "{\"EnableAnimations\":false}", 1)]
    [InlineData("{\"version\":1,\"animations\":\"off\"}", "{\"EnableAnimations\":true}", 0)]
    // "kos", nothing, or anything else: KOS Toolbox's animations setting.
    [InlineData("{\"version\":1,\"animations\":\"kos\"}", "{\"EnableAnimations\":false}", 0)]
    [InlineData("{\"version\":1}", "{\"EnableAnimations\":false,\"NavCollapsed\":true}", 0)]
    [InlineData("{\"version\":1}", "{\"EnableAnimations\":true}", 1)]
    [InlineData("{\"version\":1,\"animations\":\"sometimes\"}", "{\"EnableAnimations\":false}", 0)]
    [InlineData("", "{\"EnableAnimations\":false}", 0)]
    // No readable toolbox setting: on, as the toolbox's own default.
    [InlineData("{\"version\":1}", "", 1)]
    [InlineData("{\"version\":1}", "not json", 1)]
    [InlineData("{\"version\":1}", "{\"NavCollapsed\":true}", 1)]
    [InlineData("{\"version\":1}", "{\"EnableAnimations\":\"no\"}", 1)]
    public void Animations_FollowKosToolbox_UnlessKosStartSaysOnOrOff(string config, string toolbox, int on) => Assert.Equal(on, KosStartAnimations(config, toolbox));

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartFrames(string config, double hertz);

    [Theory]
    [InlineData("{\"version\":1}", 240, 240)]                 // the monitor's own rate, unless the file says 60
    [InlineData("{\"version\":1,\"frames\":\"monitor\"}", 144, 144)]
    [InlineData("{\"version\":1,\"frames\":60}", 240, 240)]  // another type: the default
    [InlineData("{\"version\":1,\"frames\":\"60\"}", 240, 60)]
    [InlineData("{\"version\":1,\"frames\":\"60\"}", 120, 60)]
    [InlineData("{\"version\":1,\"frames\":\"60\"}", 165, 55)] // every third: the nearest a 165 Hz monitor shows evenly
    [InlineData("{\"version\":1,\"frames\":\"60\"}", 144, 72)]
    [InlineData("{\"version\":1,\"frames\":\"60\"}", 60, 60)]  // never fewer than a slow monitor shows
    [InlineData("{\"version\":1,\"frames\":\"60\"}", 30, 30)]
    public void Frames_TheMonitorsOwnRate_OrAbout60(string config, double hertz, int frames) => Assert.Equal(frames, KosStartFrames(config, hertz));

    [Fact]
    public void Frames_SurviveARewriteOfTheConfig_AndTheDefaultStaysUnwritten()
    {
        var buffer = new char[4096];
        var n = KosStartNormalizeConfig("{\"version\":1,\"frames\":\"60\"}", buffer, buffer.Length);
        Assert.Equal(60, KosStartFrames(new string(buffer, 0, n), 240));
        n = KosStartNormalizeConfig("{\"version\":1}", buffer, buffer.Length);
        Assert.DoesNotContain("frames", new string(buffer, 0, n));
    }

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    internal static extern int KosStartCpuDrawing(string config);

    [Fact]
    public void Drawing_SurvivesARewriteOfTheConfig_AndTheDefaultStaysUnwritten()
    {
        var buffer = new char[4096];
        var n = KosStartNormalizeConfig("{\"version\":1,\"drawing\":\"cpu\"}", buffer, buffer.Length);
        Assert.Equal(1, KosStartCpuDrawing(new string(buffer, 0, n)));
        n = KosStartNormalizeConfig("{\"version\":1}", buffer, buffer.Length);
        Assert.DoesNotContain("drawing", new string(buffer, 0, n));
    }

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartPanelLook(string config);

    [Theory]
    [InlineData("{\"version\":1}", 0)]
    [InlineData("{\"version\":1,\"panel\":\"columns\"}", 0)]
    [InlineData("{\"version\":1,\"panel\":\"plain\"}", 1)]
    [InlineData("{\"version\":1,\"panel\":\"list\"}", 2)]
    [InlineData("{\"version\":1,\"panel\":\"round\"}", 0)]
    [InlineData("{\"version\":1,\"panel\":2}", 0)]
    public void Panel_TheLookOfItsBlocks_KeptThroughARewrite(string config, int look)
    {
        Assert.Equal(look, KosStartPanelLook(config));
        var buffer = new char[4096];
        var again = new string(buffer, 0, KosStartNormalizeConfig(config, buffer, buffer.Length));
        Assert.Equal(look, KosStartPanelLook(again));
        Assert.Equal(look != 0, again.Contains("\"panel\"")); // the default stays unwritten
    }

    [Fact]
    public void Animations_SurviveARewriteOfTheConfig()
    {
        var buffer = new char[4096];
        var n = KosStartNormalizeConfig("{\"version\":1,\"animations\":\"off\",\"quick\":[\"wifi\"]}", buffer, buffer.Length);
        Assert.Equal(0, KosStartAnimations(new string(buffer, 0, n), "{\"EnableAnimations\":true}"));
    }

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartCommand(string query, char[] output, int outLength);

    static string? AsCommand(string query)
    {
        var buffer = new char[512];
        var n = KosStartCommand(query, buffer, buffer.Length);
        return n < 0 ? null : new string(buffer, 0, n);
    }

    [Fact]
    public void Ranking_AnExactCommandComesFirst_BeforeAppsWithASimilarName()
    {
        // KosStart.exe adds the Command item when the query's command resolved to a file (cmd.exe in System32).
        (string, string, int)[] items = [("Command Prompt", "cmd", App), ("cmder", "", App), ("CMD Tools", "", App), ("cmd.exe", "", Command)];
        Assert.Equal(["cmd.exe", "CMD Tools", "cmder", "Command Prompt"], Rank("cmd", items));
        Assert.Equal("cmd.exe", Rank("CMD.EXE", items)[0]);
        Assert.Equal(["cmd.exe"], Rank("cmd /k dir", items)); // with arguments: only the command
        // A part of the command's name is not the command.
        Assert.DoesNotContain("cmd.exe", Rank("cm", items));
        Assert.DoesNotContain("cmd.exe", Rank("cmdx", items));
        Assert.Equal(["services.msc"], Rank("services.msc", ("Services", "", App), ("services.msc", "", Command)).Take(1));
        // "services" is the console: KosStart.exe looks for services.msc before the system's services.exe (the .msc first in the
        // theory below), so that is the Command item it adds.
        Assert.Equal("services.msc", Rank("services", ("Services", "", App), ("services.msc", "", Command))[0]);
    }

    [Fact]
    public void Ranking_ACommandWithArguments_GivesWayToWhatMatchesTheWholeQuery()
    {
        (string, string, int)[] items = [("Control Panel", "", App), ("control.exe", "", Command), ("Sound", "control panel sound", Setting)];
        Assert.Equal(["Control Panel", "Sound", "control.exe"], Rank("control panel", items));
        Assert.Equal(["control.exe", "Control Panel", "Sound"], Rank("control", items)); // the bare command still first
        Assert.Equal(["control.exe"], Rank("control /name Microsoft.Sound", items)); // nothing else matches: the command
    }

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartCommandDirs(string system, string windows, string path, string remoteDrives, char[] output, int outLength);

    [Theory]
    [InlineData(@"C:\Tools;D:\bin\", @"C:\Windows\System32;C:\Windows;C:\Tools;D:\bin\")]
    // Never the current folder (relative and empty entries), never a network path.
    [InlineData(@".;bin;;C:\Tools;..\x; ;\\server\share\bin;\\?\C:\x", @"C:\Windows\System32;C:\Windows;C:\Tools")]
    [InlineData(@"""C:\Program Files\Git\cmd"" ; c:/tools", @"C:\Windows\System32;C:\Windows;C:\Program Files\Git\cmd;c:/tools")]
    [InlineData("", @"C:\Windows\System32;C:\Windows")]
    [InlineData("C:relative;C:", @"C:\Windows\System32;C:\Windows")]
    public void CommandFolders_AreSystem32_Windows_AndOnlyFullLocalPathEntries(string path, string expected)
    {
        var buffer = new char[2048];
        var n = KosStartCommandDirs(@"C:\Windows\System32", @"C:\Windows", path, "", buffer, buffer.Length);
        Assert.Equal(expected, new string(buffer, 0, n));
    }

    [Theory]
    // Z: and Y: are mapped network drives here: their entries are dropped, either slash, either case; the others are kept in order.
    [InlineData(@"Z:\bin;C:\Tools;z:/x;D:\bin;y:\a", @"C:\Windows\System32;C:\Windows;C:\Tools;D:\bin")]
    [InlineData(@"Z:\only", @"C:\Windows\System32;C:\Windows")]
    public void CommandFolders_LeaveOutMappedNetworkDrives(string path, string expected)
    {
        var buffer = new char[2048];
        var n = KosStartCommandDirs(@"C:\Windows\System32", @"C:\Windows", path, "ZY", buffer, buffer.Length);
        Assert.Equal(expected, new string(buffer, 0, n));
    }

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartFindCommand(string dirs, string name, string files, char[] output, int outLength);

    static string Find(string name, params string[] files)
    {
        var buffer = new char[1024];
        var n = KosStartFindCommand(@"C:\Windows\System32;C:\Windows;C:\Users\u\AppData\Local\Microsoft\WindowsApps;D:\tools\", name, string.Join("|", files), buffer, buffer.Length);
        return new string(buffer, 0, n);
    }

    [Fact]
    public void FindCommand_GoesFolderByFolder_SoSystem32WinsOverAPlantedFile()
    {
        // A cmd.msc dropped into a PATH folder the user can write to must not beat System32's cmd.exe (it would get the admin row).
        Assert.Equal(@"C:\Windows\System32\cmd.exe", Find("cmd", @"C:\Users\u\AppData\Local\Microsoft\WindowsApps\cmd.msc", @"C:\Windows\System32\cmd.exe"));
        Assert.Equal(@"C:\Windows\regedit.exe", Find("regedit", @"D:\tools\regedit.msc", @"C:\Windows\regedit.exe"));
        // Inside one folder the console comes first: services is the Services console, not the system's services.exe.
        Assert.Equal(@"C:\Windows\System32\services.msc", Find("services", @"C:\Windows\System32\services.exe", @"C:\Windows\System32\services.msc"));
        Assert.Equal(@"D:\tools\mytool.exe", Find("mytool", @"D:\tools\mytool.exe"));
        Assert.Equal(@"D:\tools\x.cmd", Find("x.cmd", @"D:\tools\x.cmd", @"D:\tools\x.exe"));
        Assert.Equal("", Find("nothing", @"C:\Windows\System32\cmd.exe"));
    }

    [Theory]
    [InlineData("regedit", "regedit\n\nregedit.msc|regedit.exe|regedit.com|regedit.bat|regedit.cmd|regedit.cpl")]
    [InlineData("  Services.MSC ", "services.msc\n\nservices.msc")]
    [InlineData("cmd /k  dir c:\\", "cmd\n/k  dir c:\\\ncmd.msc|cmd.exe|cmd.com|cmd.bat|cmd.cmd|cmd.cpl")]
    [InlineData("ncpa.cpl", "ncpa.cpl\n\nncpa.cpl")]
    [InlineData("notepad.exe file.txt", "notepad.exe\nfile.txt\nnotepad.exe")]
    public void Command_IsTheFirstWord_WithTheProgramExtensionsToTry(string query, string expected) => Assert.Equal(expected, AsCommand(query));

    [Theory]
    [InlineData("")]
    [InlineData("a")]               // too short to be meant as a command
    [InlineData("c:\\windows\\notepad")] // a path: not looked up
    [InlineData("..\\x")]
    [InlineData("readme.txt")]      // not a program's extension
    [InlineData("what?")]
    [InlineData("a|b")]
    [InlineData(".exe")]
    [InlineData("cmd.")]
    public void Command_IsNotOne(string query) => Assert.Null(AsCommand(query));

    [Fact]
    public void Ranking_NameStart_ThenWordStart_ThenInside_ThenKeyword()
    {
        var r = Rank("dis",
            ("Media Discovery", "", App),       // a word of the name starts with it
            ("Kosdisk", "", App),               // inside the name
            ("Sound", "display speakers", Setting), // only a keyword
            ("Discord", "", App),               // the name starts with it
            ("Notepad", "", App));              // no match
        Assert.Equal(["Discord", "Media Discovery", "Kosdisk", "Sound"], r);
    }

    [Fact]
    public void Ranking_TiesGoByKind_ThenByName_IgnoringCase()
    {
        var r = Rank("st",
            ("Storage", "", Setting),
            ("steam", "", App),
            ("Stats.txt", "", File_),
            ("Start", "", App),
            ("Stuff", "", Folder));
        Assert.Equal(["Start", "steam", "Storage", "Stuff", "Stats.txt"], r);
    }

    [Fact]
    public void Ranking_IgnoresCaseAndOuterSpaces_AnEmptyQueryFindsNothing_AndMaxHolds()
    {
        Assert.Equal(["Discord"], Rank("  DISC ", ("Discord", "", App)));
        Assert.Empty(Rank("", ("Discord", "", App)));
        Assert.Empty(Rank("   ", ("Discord", "", App)));
        var items = Enumerable.Range(0, 20).Select(i => ($"App {i:00}", "", App)).ToArray();
        var output = new int[20];
        Assert.Equal(8, KosStartRank("app", items.Select(i => i.Item1).ToArray(), items.Select(i => i.Item2).ToArray(), items.Select(i => i.Item3).ToArray(), 20, output, 8));
    }

    [Theory]
    [InlineData(null, null, null, true)] // nothing set: Windows keeps them
    [InlineData(0, 0, 1, true)]
    [InlineData(1, null, null, false)]   // the user's policy
    [InlineData(null, 1, null, false)]   // the machine's policy
    [InlineData(null, null, 0, false)]   // the user's switch
    public void RecentFiles_AreOffByEitherPolicy_OrTheUsersSwitch(int? user, int? machine, int? trackDocs, bool on) =>
        Assert.Equal(on, KosToolbox.Core.Settings.StartMenus.RecentFilesOn(user, machine, trackDocs));

    /// <summary>The toolbox reads recent files where KOS Start does: the same keys and values in KosStart.cpp's RecentOff.</summary>
    [Fact]
    public void RecentFiles_AreReadFromTheKeysKosStartReads()
    {
        var repo = Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
        var source = File.ReadAllText(Path.Combine(repo, "shell", "start", "KosStart.cpp"));
        var recentOff = source[source.IndexOf("bool RecentOff(", StringComparison.Ordinal)..];
        recentOff = recentOff[..recentOff.IndexOf("\n    }", StringComparison.Ordinal)];
        static string Cpp(string path) => path.Replace(@"\", @"\\");
        Assert.Equal(2, CountOf(recentOff, $"L\"{Cpp(KosToolbox.Core.Settings.StartMenus.ExplorerPolicies)}\", L\"NoRecentDocsHistory\""));
        Assert.Contains("HKEY_CURRENT_USER", recentOff);
        Assert.Contains("HKEY_LOCAL_MACHINE", recentOff);
        Assert.Contains($"L\"{Cpp(KosToolbox.Core.Settings.StartMenus.ExplorerAdvanced)}\", L\"Start_TrackDocs\", 1) == 0", recentOff);
        static int CountOf(string s, string part) => (s.Length - s.Replace(part, "").Length) / part.Length;
    }

    /// <summary>Every C++ file the engine's publish carries beside KosEngine.exe is one the release check requires (KOS Start is on by default).</summary>
    [Fact]
    public void TheReleaseCheck_RequiresEveryShellFileTheEngineCarries()
    {
        var repo = Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
        var project = File.ReadAllText(Path.Combine(repo, "governor", "src", "KosGovernor.Engine", "KosGovernor.Engine.csproj"));
        var carried = System.Text.RegularExpressions.Regex.Matches(project, @"Include=""\.\.\\\.\.\\\.\.\\shell\\bin\\([^""]+)""").Select(m => m.Groups[1].Value).ToList();
        Assert.Contains("KosStart.exe", carried);
        Assert.Contains("KosShell.dll", carried);
        var check = File.ReadAllText(Path.Combine(repo, "scripts", "check-release-build.ps1"));
        foreach (var file in carried) Assert.Contains($@"'engine\publish\win-x64\{file}'", check);
    }

    /// <summary>KosStartCoreTests load shell\bin\KosStartCore.dll: every workflow that runs the toolbox tests builds the shell first.</summary>
    [Theory]
    [InlineData("ci.yml")]
    [InlineData("release.yml")]
    public void EveryWorkflow_BuildsTheShellBeforeTheToolboxTests(string workflow)
    {
        var repo = Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
        var text = File.ReadAllText(Path.Combine(repo, ".github", "workflows", workflow));
        var build = text.IndexOf(@"run: shell\build.cmd", StringComparison.Ordinal);
        var tests = text.IndexOf("dotnet test toolbox/tests/KosToolbox.Core.Tests", StringComparison.Ordinal);
        Assert.True(build >= 0 && tests >= 0, $"{workflow}: the shell build or the toolbox tests weren't found");
        Assert.True(build < tests, $"{workflow} runs the toolbox tests before building the shell");
    }

    /// <summary>What KOS Start opens in the toolbox ("--item id", "--page key") exists: a renamed entry or page would only open Home.</summary>
    [Fact]
    public void TheToolboxLinksOfKosStart_NameARealEntryOrPage()
    {
        var repo = Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
        var source = File.ReadAllText(Path.Combine(repo, "shell", "start", "KosStart.cpp"));
        var links = System.Text.RegularExpressions.Regex.Matches(source, @"OpenToolbox\(L""--(item|page) ([a-z0-9-]+)""\)").Select(m => (m.Groups[1].Value, m.Groups[2].Value)).Distinct().ToList();
        Assert.True(links.Count >= 4, $"only {links.Count} links found: the pattern no longer matches KosStart.cpp");
        var pages = string.Join('\n', Directory.EnumerateFiles(Path.Combine(repo, "toolbox", "src", "KosToolbox", "ViewModels"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));
        foreach (var (kind, id) in links)
            if (kind == "item") Assert.True(Catalog.KosCatalog.Tweaks.Any(t => t.Id == id), $"--item {id} is not a catalog entry");
            else Assert.True(pages.Contains($"(\"{id}\",", StringComparison.Ordinal), $"--page {id} is not a toolbox page");
    }
}
