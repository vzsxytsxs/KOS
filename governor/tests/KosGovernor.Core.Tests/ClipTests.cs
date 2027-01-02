using System.Runtime.InteropServices;
using KosGovernor.Core;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>KOS's clipboard history without its window (shell\clip\ClipCore.cpp through KosClipCore.dll) and what the engine reads of it.</summary>
public class ClipTests : IDisposable
{
    const string D = "KosClipCore.dll";
    [DllImport(D)] static extern int KosClipPrivate(int excluded, int ignore, int has, int readable, uint value);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosClipFiles(byte[] block, int size, char[] output, int max);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosClipKind(string text);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosClipColor(string text);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosClipManager(string exe);
    [DllImport(D)] static extern void KosClipPlace(int[] anchor, int w, int h, int[] work, int gap, int[] at);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern void KosClipColors(string? back, string? selection, uint accent, uint[] output);
    [DllImport(D)] static extern double KosClipContrast(uint a, uint b);
    [DllImport(D)] static extern int KosClipHotkey(uint choice, out uint modifiers);
    [DllImport(D)] static extern IntPtr KosClipNew();
    [DllImport(D)] static extern void KosClipFree(IntPtr h);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern long KosClipAdd(IntPtr h, int kind, string text, string app, int htmlBytes);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern long KosClipAddRaw(IntPtr h, string name, int rawBytes);
    [DllImport(D)] static extern int KosClipImage(IntPtr h, long id, int pngBytes);
    [DllImport(D)] static extern int KosClipPin(IntPtr h, long id, int pinned);
    [DllImport(D)] static extern int KosClipRemove(IntPtr h, long id);
    [DllImport(D)] static extern void KosClipClear(IntPtr h);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosClipView(IntPtr h, string query, int filter, long[] ids, int max);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosClipText(IntPtr h, long id, char[] output, int max);
    [DllImport(D)] static extern int KosClipSave(IntPtr h, byte[] output, int max);
    [DllImport(D)] static extern int KosClipLoad(IntPtr h, byte[] data, int size);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern void KosClipRows(long[] first, int n1, long[] second, int n2, float between, float at, float ms, char[] output, int max);

    static ClipTests()
    {
        var dll = "";
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && dll == ""; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "shell", "clip", "ClipCore.cpp"))) dll = Path.Combine(dir.FullName, "shell", "bin", D);
        if (dll == "") dll = Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "..", "shell", "bin", D);
        Assert.True(File.Exists(dll), $"{dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Path.GetFullPath(dll));
    }
    static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    const int Text = 0, Image = 1, Link = 2, Files = 3;
    readonly IntPtr _h = KosClipNew();
    public void Dispose() => KosClipFree(_h);

    long Add(string text, int kind = Text, string app = "Notepad", int html = 0) => KosClipAdd(_h, kind, text, app, html);
    long[] View(string query = "", int filter = 0) { var ids = new long[400]; return ids[..KosClipView(_h, query, filter, ids, ids.Length)]; }
    string? Read(long id, IntPtr? h = null) { var c = new char[4096]; return KosClipText(h ?? _h, id, c, c.Length) < 0 ? null : new string(c, 0, Array.IndexOf(c, '\0')); }

    [Theory]
    [InlineData(0, 0, 0, 0, 0u, false)]
    [InlineData(1, 0, 0, 0, 0u, true)]  // ExcludeClipboardContentFromMonitorProcessing
    [InlineData(0, 1, 0, 0, 0u, true)]  // Clipboard Viewer Ignore
    [InlineData(0, 0, 1, 1, 0u, true)]  // CanIncludeInClipboardHistory = 0
    [InlineData(0, 0, 1, 1, 1u, false)] // = 1: may be kept
    [InlineData(1, 0, 1, 1, 1u, true)]  // one mark is enough
    [InlineData(0, 0, 1, 0, 1u, true)]  // there, but unreadable: not kept
    public void WhatIsMarkedPrivateIsNeverKept(int excluded, int ignore, int has, int readable, uint value, bool isPrivate) =>
        Assert.Equal(isPrivate, KosClipPrivate(excluded, ignore, has, readable, value) == 1);

    [Theory]
    [InlineData("Bitwarden.exe", true)]
    [InlineData("keepassxc.EXE", true)]
    [InlineData("1Password.exe", true)]
    [InlineData("notepad.exe", false)]
    [InlineData("", false)]
    public void ThePasswordManagersAreIgnoredFromTheStart(string exe, bool ignored) => Assert.Equal(ignored, KosClipManager(exe) == 1);

    [Theory]
    [InlineData("https://example.com/a?b=c", Link)]
    [InlineData("  HTTP://example.com \r\n", Link)]
    [InlineData("see https://example.com", Text)]
    [InlineData("https://example.com and more", Text)]
    [InlineData("https://", Text)]
    [InlineData("javascript:alert(1)", Text)]
    public void ALinkIsOneAddressAlone(string text, int kind) => Assert.Equal(kind, KosClipKind(text));

    [Theory]
    [InlineData("#1E90FF", 0x1E90FF)]
    [InlineData(" #abc ", 0xAABBCC)]
    [InlineData("#12345", -1)]
    [InlineData("1E90FF", -1)]
    [InlineData("#GGGGGG", -1)]
    [InlineData("#", -1)]
    [InlineData("", -1)]
    public void AColorIsReadFromItsHex(string text, int rgb) => Assert.Equal(rgb, KosClipColor(text));

    [Fact]
    public void CopyingTheSameAgainOnlyMovesItUp()
    {
        var a = Add("a"); var b = Add("b");
        Assert.Equal(new[] { b, a }, View());
        Assert.Equal(a, Add("a"));
        Assert.Equal(new[] { a, b }, View());
        Assert.NotEqual(a, Add("A")); // not the same text
        var picture = Add("pixels", Image);
        Assert.Equal(picture, Add("pixels", Image));
        Assert.NotEqual(picture, Add("others", Image));
    }

    [Fact]
    public void TheOldestLeavesAfter200_ThePinnedNever()
    {
        var pinned = Add("keep me");
        Assert.Equal(1, KosClipPin(_h, pinned, 1));
        var second = Add("second");
        for (var i = 0; i < 1000; i++) Add("n" + i);
        var view = View();
        Assert.Equal(200, view.Length);
        Assert.Equal(pinned, view[0]); // first, though the oldest
        Assert.DoesNotContain(second, view);
        Assert.Equal("n999", Read(view[1]));
        Assert.Equal("n801", Read(view[^1]));
    }

    [Fact]
    public void PinsLeaveRoomForNewCopies()
    {
        for (var i = 0; i < 150; i++) Assert.Equal(1, KosClipPin(_h, Add("p" + i), 1));
        var extra = Add("one more");
        Assert.Equal(0, KosClipPin(_h, extra, 1));
        Assert.Contains(extra, View());
    }

    [Fact]
    public void PicturesStayUnder64MB_ThePinnedNeverLeaveForThem()
    {
        const int Mb = 1 << 20;
        long[] ids = [Add("1", Image), Add("2", Image), Add("3", Image), Add("4", Image)];
        Assert.Equal(1, KosClipPin(_h, ids[0], 1));
        foreach (var id in ids) Assert.Equal(1, KosClipImage(_h, id, 20 * Mb));
        Assert.Equal(new[] { ids[0], ids[3], ids[2] }, View()); // 80 MB: the oldest that isn't pinned left
        Add("text"); // costs a picture nothing
        Assert.Equal(4, View().Length);
        var large = Add("5", Image);
        Assert.Equal(0, KosClipImage(_h, large, 50 * Mb)); // beside the pinned 20 it can't fit: it leaves, nothing else does
        Assert.Equal(4, View().Length);
        Assert.Contains(ids[3], View());
    }

    [Fact]
    public void LargeTextsStayUnderTheirTotal()
    {
        for (var i = 0; i < 60; i++) Assert.NotEqual(0, Add("t" + i, html: 1 << 20));
        Assert.Equal(31, View().Length); // 32 MB of about 1 MB each
        Assert.Equal(0, Add("too large", html: 3 << 20));
    }

    [Fact]
    public void ClearKeepsThePinned_DeleteTakesAny()
    {
        var a = Add("a"); Add("b"); var c = Add("c");
        KosClipPin(_h, a, 1);
        KosClipClear(_h);
        Assert.Equal(new[] { a }, View());
        Assert.Equal(1, KosClipRemove(_h, a));
        Assert.Equal(0, KosClipRemove(_h, c));
        Assert.Empty(View());
    }

    [Fact]
    public void TheSearchTakesEveryWord_InTheTextOrTheProgram_AndTheFilterItsKind()
    {
        var note = Add("Lista de compras: MAÇÃ e pão", app: "Bloco de Notas");
        var link = Add("https://example.com/compras", Link, "Chrome");
        var file = Add(@"C:\docs\compras.txt", Files, "Explorer");
        Assert.Equal(new[] { file, link, note }, View("compras"));
        Assert.Equal(new[] { note }, View("maçã  LISTA"));
        Assert.Equal(new[] { note }, View("notas compras"));
        Assert.Empty(View("compras zebra"));
        Assert.Equal(new[] { note }, View("", 1));
        Assert.Equal(new[] { link }, View("", 3));
        Assert.Equal(new[] { file }, View("compras", 4));
        Assert.Empty(View("", 2));
    }

    [Fact]
    public void OnlyThePinnedAreSaved_EncryptedAndReadBack()
    {
        const string Secret = "a-text-nobody-else-may-read";
        var a = Add(Secret, html: 10); Add("not pinned"); var picture = Add("px", Image);
        KosClipImage(_h, picture, 5000);
        KosClipPin(_h, a, 1); KosClipPin(_h, picture, 1);
        var file = new byte[1 << 20];
        file = file[..KosClipSave(_h, file, file.Length)];
        var raw = System.Text.Encoding.Unicode.GetString(file) + System.Text.Encoding.Unicode.GetString(file, 1, file.Length - 1);
        Assert.DoesNotContain(Secret, raw);

        var other = KosClipNew();
        try
        {
            Assert.Equal(1, KosClipLoad(other, file, file.Length));
            var ids = new long[10];
            Assert.Equal(2, KosClipView(other, "", 0, ids, 10));
            Assert.Equal(Secret, Read(ids[1], other));
            Assert.Equal(5000, KosClipText(other, ids[0], new char[100], 100)); // the picture, whole
            file[file.Length / 2] ^= 1; // a changed file isn't read at all
            Assert.Equal(0, KosClipLoad(other, file, file.Length));
            Assert.Equal(0, KosClipLoad(other, [1, 2, 3], 3));
            Assert.Equal(2, KosClipView(other, "", 0, ids, 10));
        }
        finally { KosClipFree(other); }
    }

    [Theory]
    [InlineData(100, 100, 120, 100, 126)]    // under the caret
    [InlineData(100, 900, 920, 100, 374)]    // no room under it: above
    [InlineData(1900, 100, 120, 1520, 126)]  // the right edge
    [InlineData(-50, 100, 120, 0, 126)]
    [InlineData(100, 500, 1000, 100, 520)]   // room nowhere: whole in the work area all the same
    public void TheWindowIsAlwaysWholeOnTheScreen(int left, int top, int bottom, int x, int y)
    {
        var at = new int[2];
        KosClipPlace([left, top, left + 1, bottom], 400, 520, [0, 0, 1920, 1040], 6, at);
        Assert.Equal((x, y), (at[0], at[1]));
    }

    [Fact]
    public void WithoutAThemeTheColorsAreKoss_AndABrokenOneIsIgnored()
    {
        uint[] Of(string? back, string? chosen) { var c = new uint[8]; KosClipColors(back, chosen, 0x0078D4, c); return c; }
        uint[] kos = [0x0A0A0B, 0x151517, 0x222226, 0xF2F2F2, 0x8C8C93, 0xF2F2F2, 0x8C8C93, 0x222226];
        Assert.Equal(kos, Of(null, null));
        foreach (var broken in new[] { "", "red", "#12345", "#12345G", "#abc" }) Assert.Equal(kos, Of(broken, broken));
        Assert.Equal(0x0078D4u, Of(null, "accent")[2]);
        Assert.Equal(0x132119u, Of("#132119", null)[0]);
        foreach (var back in new[] { "#FFFFFF", "#000000", "#FFFF00", "#808080", "#767676", "#132119", "accent" })
            foreach (var chosen in new[] { null, "#FFFFFF", "#000000", "#FFFF00", "#808080", "accent" })
            {
                var c = Of(back, chosen);
                Assert.True(KosClipContrast(c[3], c[0]) >= 4.5, $"text on {back}");
                Assert.True(KosClipContrast(c[4], c[0]) >= 3, $"faint text on {back}");
                Assert.True(KosClipContrast(c[5], c[2]) >= 4.5, $"selected text on {back}, {chosen}");
                Assert.True(KosClipContrast(c[6], c[2]) >= 3, $"selected faint text on {back}, {chosen}");
            }
    }

    static string Rows(long[] first, long[] second, float at, float ms = 160, float between = 1000)
    {
        var o = new char[500];
        KosClipRows(first, first.Length, second, second.Length, between, at, ms, o, o.Length);
        return new string(o, 0, Array.IndexOf(o, '\0'));
    }

    [Fact]
    public void ARowThatStaysSlides_OneThatLeftFadesWhereItWas_ANewOneAppearsInItsPlace()
    {
        Assert.Equal("busy 1:0:100 2:100:100 3:100:0", Rows([1, 2], [2, 3], 0));
        Assert.Equal("busy 1:0:13 2:13:100 3:100:88", Rows([1, 2], [2, 3], 80));
        Assert.Equal("still 2:0:100 3:100:100", Rows([1, 2], [2, 3], 161));
        Assert.Equal("still 2:0:100 3:100:100", Rows([1, 2], [2, 3], 0, ms: 0)); // animations off
        Assert.Equal("busy 1:0:88 2:100:88", Rows([1, 2], [1, 2], 0, between: 80)); // the same list midway: nothing starts again
    }

    [Fact]
    public void TheShortcutsAreTheOnesTheToolboxOffers()
    {
        const uint Alt = 1, Ctrl = 2, Win = 8;
        for (uint i = 0; i < 6; i++)
        {
            var key = (char)KosClipHotkey(i, out var modifiers);
            var name = ((modifiers & Ctrl) != 0 ? "Ctrl+" : "") + ((modifiers & Win) != 0 ? "Win+" : "") + ((modifiers & Alt) != 0 ? "Alt+" : "") + key;
            Assert.Equal(ClipSettings.Hotkeys[ClipSettings.Choice((int)i)], name);
        }
    }

    [Theory]
    [InlineData(null, 1, "Win+V")]
    [InlineData(0, 1, "Win+V")]
    [InlineData(3, 4, "Win+Y")]
    [InlineData(1, 1, null)] // about the choice from before
    [InlineData(0, 0, null)]
    [InlineData(0, null, null)]
    [InlineData(9, 1, "Win+V")]
    [InlineData(0, "1", null)]
    public void ATakenShortcutIsNamedOnlyWhileItIsTheChosenOne(object? choice, object? taken, string? name) => Assert.Equal(name, ClipSettings.TakenHotkey(choice, taken));

    [Fact]
    public void ItsStateIsALineOfTheEnginesStatus()
    {
        var sample = new TaskMeter.Sample(0, 0, new TaskMeter.Usage[Enum.GetValues<EngineTask>().Length]);
        StatusLine Line(EngineFacts f) => EngineStatus.Build(f, sample).Lines.Single(l => l.Name == "KOS clipboard history");
        Assert.Equal(("Off", false), (Line(new()).State, Line(new()).Active));
        Assert.True(Line(new EngineFacts { Clip = "On" }).Active);
        Assert.False(Line(new EngineFacts { Clip = "KosClip.exe isn't beside the engine." }).Active);
    }

    static byte[] Drop(uint at, bool wide, byte[] names) => [.. BitConverter.GetBytes(at), .. new byte[12], .. BitConverter.GetBytes(wide ? 1 : 0), .. names];
    static byte[] W(string s) => System.Text.Encoding.Unicode.GetBytes(s);
    static string? FilesIn(byte[] block, int? size = null)
    {
        var c = new char[4096];
        return KosClipFiles(block, size ?? block.Length, c, c.Length) < 0 ? null : new string(c, 0, Array.IndexOf(c, '\0'));
    }

    [Fact]
    public void AFileList_IsReadWhole_WideOrNot()
    {
        Assert.Equal("C:\\a.txt\nD:\\ç", FilesIn(Drop(20, true, W("C:\\a.txt\0D:\\ç\0\0"))));
        Assert.Equal("C:\\a.txt\nD:\\b", FilesIn(Drop(20, false, "C:\\a.txt\0D:\\b\0\0"u8.ToArray())));
        Assert.Equal("C:\\a", FilesIn(Drop(24, true, [1, 2, 3, 4, .. W("C:\\a\0\0")])));
    }

    /// <summary>Any program can put any bytes there: DragQueryFileW ends the process on some of these.</summary>
    [Fact]
    public void AFileListThatIsBroken_IsRefused()
    {
        var names = W("C:\\a\0\0");
        foreach (var at in new uint[] { 0, 19, (uint)(20 + names.Length), 0x7ffffff0, 0xffffffff }) Assert.Null(FilesIn(Drop(at, true, names)));
        Assert.Null(FilesIn(Drop(20, true, W("C:\\never ends"))));
        Assert.Null(FilesIn(Drop(20, true, W("C:\\one zero only\0"))));
        Assert.Null(FilesIn(Drop(20, true, W("\0\0"))));
        Assert.Null(FilesIn(Drop(20, true, [])));
        Assert.Null(FilesIn(Drop(20, true, names), 19));
        Assert.Null(FilesIn([], 0));
    }

    [Fact]
    public void AHugeFileList_IsReadAtOnce_OrRefused()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.NotNull(FilesIn(Drop(20, true, W(string.Concat(Enumerable.Repeat("a\0", 200_000)) + "\0")))); // 15 s with DragQueryFileW
        Assert.Null(FilesIn(Drop(20, true, W(string.Concat(Enumerable.Repeat("a\0", 300_000)) + "\0")))); // over 1 MB
        Assert.InRange(clock.ElapsedMilliseconds, 0, 2000);
    }

    [Fact]
    public void WhatIsKept_CanAlwaysBeReadBack_UpToTheLargestText()
    {
        Assert.Equal(0, Add(new string('a', (1 << 19) + 1), Files)); // one character over 1 MB
        var largest = Add(new string('a', 1 << 19), Files);
        Assert.NotEqual(0, largest);
        Assert.Equal(1, KosClipPin(_h, largest, 1));
        var file = new byte[4 << 20];
        var size = KosClipSave(_h, file, file.Length);
        Assert.InRange(size, 1, file.Length);
        var again = KosClipNew();
        try { Assert.Equal(1, KosClipLoad(again, file[..size], size)); Assert.Equal(1, KosClipView(again, "", 0, new long[4], 4)); }
        finally { KosClipFree(again); }
    }

    [Fact]
    public void PicturesStillAsCopied_LeaveOldestFirst_OverTheirOwnLimit()
    {
        var ids = Enumerable.Range(0, 5).Select(i => KosClipAddRaw(_h, "p" + i, 33 << 20)).ToArray(); // 4K bitmaps: three fit in 128 MB
        Assert.Equal([ids[4], ids[3], ids[2]], View());
    }

    [Fact]
    public void APicturePinnedWhileItWasBeingMade_StaysEvenWhenThePinnedOnesFillTheLimit()
    {
        var first = Add("a", Image); Assert.Equal(1, KosClipImage(_h, first, 60 << 20)); Assert.Equal(1, KosClipPin(_h, first, 1));
        var second = KosClipAddRaw(_h, "b", 100); Assert.Equal(1, KosClipPin(_h, second, 1));
        Assert.Equal(1, KosClipImage(_h, second, 10 << 20));
        Assert.Equal(2, View().Length);
        Assert.Equal(0, KosClipImage(_h, KosClipAddRaw(_h, "c", 100), 10 << 20)); // not pinned: there is no room for it
        Assert.Equal(2, View().Length);
    }
}

/// <summary>KOS Engine's side of the clipboard history: when it starts KosClip.exe, when it stops trying, and how it closes it.</summary>
public class ClipHostTests
{
    readonly Dictionary<string, object?> _settings = new() { ["Enabled"] = 1 };
    readonly List<int> _running = [], _asked = [], _ended = [];
    readonly List<string> _warned = [];
    string? _problem;
    bool _desktop = true;
    int _starts;
    DateTime _now = new(2027, 1, 1, 10, 0, 0, DateTimeKind.Utc);
    readonly ClipHost _host;

    public ClipHostTests() => _host = new ClipHost((_, text) => _warned.Add(text), new ClipHost.World(n => _settings.GetValueOrDefault(n), () => [.. _running],
        () => _problem, () => _desktop, () => _starts++, _asked.AddRange, _ended.AddRange, () => _now));

    void Tick(int times = 1) { for (var i = 0; i < times; i++) { _host.Sync(); _now = _now.AddSeconds(2); } }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    [InlineData(null, 0)]
    [InlineData("1", 0)]
    public void ItStartsOnlyWhenChosen_AndOnlyOnce(object? enabled, int starts)
    {
        _settings["Enabled"] = enabled;
        Tick();
        if (_starts > 0) _running.Add(7);
        Tick(5);
        Assert.Equal(starts, _starts);
        Assert.Equal(starts == 1 ? Txt.On : Txt.Off, _host.State);
    }

    [Fact]
    public void AFileItMustNotRun_IsNeverStarted_AndTheReasonIsSaid()
    {
        _problem = "someone else owns it";
        Tick(3);
        Assert.Equal(0, _starts);
        Assert.Equal(_problem, _host.State);
    }

    /// <summary>The engine is elevated: a KosClip.exe this user could have put there is refused, Windows' own file isn't.</summary>
    [Fact]
    public void OnlyAFileAdministratorsOwn_MayBeStarted()
    {
        var file = Path.GetTempFileName();
        try
        {
            var acl = new FileInfo(file).GetAccessControl();
            acl.SetOwner(System.Security.Principal.WindowsIdentity.GetCurrent().User!);
            new FileInfo(file).SetAccessControl(acl);
            Assert.NotNull(ClipHost.ExeProblem(file));
        }
        finally { File.Delete(file); }
        Assert.Equal(Txt.ClipExeMissing, ClipHost.ExeProblem(file));
        Assert.Null(ClipHost.ExeProblem(Path.Combine(Environment.SystemDirectory, "cmd.exe")));
    }

    [Fact]
    public void BeforeTheDesktop_ItWaits_ThenStarts()
    {
        _desktop = false; Tick(3); Assert.Equal(0, _starts);
        _desktop = true; Tick(); Assert.Equal(1, _starts);
    }

    [Fact]
    public void WhenItKeepsEnding_ThreeStartsThenItGivesUpAndSaysItOnce_UntilChosenAgain()
    {
        Tick(20);
        Assert.Equal(3, _starts);
        Assert.Equal([Txt.ClipKeptClosing], _warned);
        Assert.Equal(Txt.ClipKeptClosing, _host.State);
        _now = _now.AddHours(1); Tick(3);
        Assert.Equal(3, _starts);
        _settings["Enabled"] = 0; Tick();
        _settings["Enabled"] = 1; Tick();
        Assert.Equal(4, _starts);
    }

    [Fact]
    public void ATakenShortcut_IsSaidOnce_AndAgainForAnotherOne()
    {
        _running.Add(7); _settings["HotkeyTaken"] = 1;
        Tick(4);
        Assert.Equal([Txt.ClipHotkeyTaken("Win+V")], _warned);
        Assert.Equal(Txt.ClipHotkeyTaken("Win+V"), _host.State);
        _settings["HotkeyChoice"] = 1; _settings["HotkeyTaken"] = 2;
        Tick(4);
        Assert.Equal(2, _warned.Count);
    }

    [Fact]
    public void TurnedOff_ItIsAskedToClose_ThenEndedIfItDoesNot()
    {
        _running.Add(7); Tick();
        _settings["Enabled"] = 0;
        Tick(); Assert.Equal([7], _asked); Assert.Empty(_ended);
        Tick(); Assert.Equal([7], _ended); Assert.Equal([7], _asked);
    }
}
