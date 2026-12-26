using System.Runtime.InteropServices;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Tasks' Details page and what decides an action (shell\tasks\Details.cpp), through KosTasksCore.dll's test exports.
/// </summary>
public sealed class KosTasksDetailsTests : IDisposable
{
    static KosTasksDetailsTests()
    {
        var dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosTasksCore.dll");
        Assert.True(File.Exists(dll), $"{dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(dll);
    }

    const string D = "KosTasksCore.dll";
    [DllImport(D)] static extern IntPtr KosDetailsNew();
    [DllImport(D)] static extern void KosDetailsFree(IntPtr list);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern void KosDetailsUpdate(IntPtr list, string processes, int frozen, int early);
    [DllImport(D)] static extern void KosDetailsSort(IntPtr list, int field, int descending);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern void KosDetailsFilter(IntPtr list, string text);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosDetailsRows(IntPtr list, int[] fields, int count, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksBranch(string processes, uint pid, long created, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksWhyLeave(string process, int gamesToo);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksProgramOf(string command, string windows, char[] output, int length);
    [DllImport(D)] static extern int KosTasksStartsWithWindows(byte[] mark, int size);

    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksMarkCores(int[] cores, int count, int amd, char[] output, int length);

    const int Name = 0, Pid = 1, Memory = 5, WorkingSetDelta = 13, MemoryDelta = 14, Switches = 27, SwitchDelta = 28;
    const long Mb = 1024 * 1024;
    readonly IntPtr _list = KosDetailsNew();
    readonly char[] _buffer = new char[1 << 15];
    public void Dispose() => KosDetailsFree(_list);

    /// <summary><paramref name="switches"/>: the context switches so far.</summary>
    static string P(int pid, string name, long switches = 0, long memory = 0, int parent = 0, long created = 0, string? path = null) =>
        $"{pid}|{parent}|{(created == 0 ? pid : created)}|{name}|{path ?? @"C:\x\" + name}|||0|{switches}|{memory}|0|";
    void Update(params string[] processes) => KosDetailsUpdate(_list, string.Join('\n', processes), 0, 0);
    string[] Rows(params int[] fields)
    {
        var n = KosDetailsRows(_list, fields, fields.Length, _buffer, _buffer.Length);
        return new string(_buffer, 0, n).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public void AChangeIsSinceTheReadingBefore_AndAnEarlyReadingKeepsIt()
    {
        Update(P(1, "a.exe", 1000, 10 * Mb));
        Assert.Equal(["1,000|0|0 K|0 K"], Rows(Switches, SwitchDelta, MemoryDelta, WorkingSetDelta));
        Update(P(1, "a.exe", 3500, 9 * Mb));
        Assert.Equal(["3,500|2,500|-1,024 K|-2,048 K"], Rows(Switches, SwitchDelta, MemoryDelta, WorkingSetDelta));
        KosDetailsUpdate(_list, P(1, "a.exe", 3600, 9 * Mb), 0, 1);
        Assert.Equal(["3,600|2,500"], Rows(Switches, SwitchDelta));
        Update(P(1, "a.exe", 3700, 9 * Mb)); // since the last regular one
        Assert.Equal(["3,700|200"], Rows(Switches, SwitchDelta));
        Update(P(1, "a.exe", 50)); // a thread ended and took its count
        Assert.Equal(["50|0"], Rows(Switches, SwitchDelta));
        Update(P(1, "a.exe", 900, created: 77)); // the same number, another process
        Assert.Equal(["900|0"], Rows(Switches, SwitchDelta));
    }

    [Fact]
    public void ItSortsByAnyColumn_AndSearches()
    {
        Update(P(3, "b.exe", 5), P(1, "c.exe", 50), P(2, "a.exe", 7));
        Assert.Equal(["a.exe", "b.exe", "c.exe"], Rows(Name));
        KosDetailsSort(_list, Switches, 1);
        Assert.Equal(["c.exe", "a.exe", "b.exe"], Rows(Name));
        KosDetailsSort(_list, Pid, 0);
        Assert.Equal(["1", "2", "3"], Rows(Pid));
        KosDetailsFilter(_list, " B.e ");
        Assert.Equal(["b.exe"], Rows(Name));
    }

    [Fact]
    public void UnderTheMouseOnlyTheNumbersChange()
    {
        KosDetailsSort(_list, Switches, 1);
        Update(P(1, "a.exe", 5), P(2, "b.exe", 3), P(3, "c.exe", 1));
        KosDetailsUpdate(_list, string.Join('\n', P(1, "a.exe", 6), P(3, "c.exe", 100), P(4, "d.exe", 999)), 1, 0);
        Assert.Equal(["a.exe|6", "b.exe|3 x", "c.exe|100"], Rows(Name, Switches));
        Update(P(1, "a.exe", 6), P(3, "c.exe", 100), P(4, "d.exe", 999));
        Assert.Equal(["d.exe", "c.exe", "a.exe"], Rows(Name));
    }

    /// <summary>"End process tree" takes what the process opened and what those opened, never one older than its "parent" (a number used again), nor its own opener.</summary>
    [Fact]
    public void ATreeIsWhatItOpened_AndNothingElse()
    {
        string[] all = [P(10, "opener", created: 1), P(20, "root", parent: 10, created: 5), P(21, "child", parent: 20, created: 6), P(22, "grandchild", parent: 21, created: 7), P(23, "older", parent: 20, created: 2), P(30, "other", parent: 10, created: 8)];
        var n = KosTasksBranch(string.Join('\n', all), 20, 5, _buffer, _buffer.Length);
        Assert.Equal("20 21 22", new string(_buffer, 0, n));
        n = KosTasksBranch(string.Join('\n', P(1, "a", parent: 2, created: 3), P(2, "b", parent: 1, created: 3)), 1, 3, _buffer, _buffer.Length); // each says the other opened it
        Assert.Equal("1 2", new string(_buffer, 0, n));
    }

    [Theory]
    [InlineData(4, "System", "System", 0, 1)]
    [InlineData(99, "Registry", "Registry", 0, 1)]
    [InlineData(99, "EasyAntiCheat_EOS.exe", @"C:\x\EasyAntiCheat_EOS.exe", 0, 2)]
    [InlineData(99, "vgc.exe", @"C:\x\vgc.exe", 1, 2)]
    [InlineData(99, "vgc.exe", @"C:\Users\me\AppData\vgc.exe", 1, 0)] // a name alone hides nothing
    [InlineData(99, "game.exe", @"D:\Steam\steamapps\common\Game\game.exe", 1, 3)]
    [InlineData(99, "game.exe", @"D:\Steam\steamapps\common\Game\game.exe", 0, 0)]
    [InlineData(99, "steam.exe", @"D:\Steam\steam.exe", 1, 0)]
    public void WindowsAntiCheatsAndGamesAreLeftAlone(int pid, string name, string path, int antiCheat, int why) => Assert.Equal(why, KosTasksWhyLeave(P(pid, name, path: path), antiCheat));

    /// <summary>The kinds of core, with the same rules as KOS Governor. Each processor as (how many, class, cache, L3 in MB).</summary>
    [Theory]
    [InlineData(0, "- - - -", new[] { 4, 0, 0, 9 })] // one kind: nothing to say
    [InlineData(0, "P P E E", new[] { 2, 1, 0, 30, 2, 0, 0, 30 })] // 12th to 14th generation
    [InlineData(0, "P P E E L L", new[] { 2, 1, 0, 24, 2, 0, 0, 24, 2, 0, 5, 0 })] // the low-power ones have no part in that cache
    [InlineData(1, "D0 D0 D1 D1", new[] { 2, 0, 0, 32, 2, 0, 8, 32 })] // 5950X, 9950X
    [InlineData(1, "D0V D0V D1 D1", new[] { 2, 0, 0, 96, 2, 0, 8, 32 })] // 7950X3D, 9950X3D
    [InlineData(1, "- - - -", new[] { 4, 0, 0, 96 })] // 7800X3D: one CCD
    [InlineData(1, "X0 X0 X1 X1 X2 X2", new[] { 2, 0, 0, 16, 2, 0, 4, 16, 2, 0, 8, 16 })] // Ryzen 3000: two caches in a CCD
    [InlineData(1, "X0 X0 X1 X1", new[] { 2, 0, 0, 16, 2, 0, 4, 8 })] // a laptop's two unequal caches are no V-Cache
    [InlineData(0, "- - - -", new[] { 2, 0, 0, 32, 2, 0, 8, 32 })] // another maker's two sockets have no CCD
    public void AProcessorsKindsOfCore(int amd, string marks, int[] cores)
    {
        var all = new List<int>();
        for (var i = 0; i < cores.Length; i += 4) for (var n = 0; n < cores[i]; n++) all.AddRange(cores[(i + 1)..(i + 4)]);
        var length = KosTasksMarkCores([.. all], all.Count / 3, amd, _buffer, _buffer.Length);
        Assert.Equal(marks, new string(_buffer, 0, length));
    }

    [Fact]
    public void TheProgramOfACommandLine()
    {
        var folder = Directory.CreateTempSubdirectory("kos tasks ").FullName;
        try
        {
            var exe = Path.Combine(folder, "my app.exe");
            File.WriteAllText(exe, "");
            string Of(string command) { var n = KosTasksProgramOf(command, @"C:\Windows", _buffer, _buffer.Length); return new string(_buffer, 0, n); }
            Assert.Equal(exe, Of($"\"{exe}\" -x \"y\""));
            Assert.Equal(exe, Of($"  {exe} -x"));
            Assert.Equal(exe, Of(Path.Combine(folder, "my app") + " /tray"));
            Assert.Equal(@"C:\Windows\System32\rundll32.exe", Of("rundll32.exe shell32.dll,Control"), ignoreCase: true);
            Assert.Equal(@"C:\gone\a.exe", Of(@"C:\gone\a.exe -x"));
            Assert.Equal("", Of("nosuchprogram-kos"));
            Assert.Equal("", Of("  "));
            Assert.Equal(@"\\pc\share\a.exe", Of(@"\\pc\share\a.exe -x"));
            Assert.Equal(@"\/pc\share\a.exe", Of(@"\/pc\share\a.exe -x"));
            Assert.Equal(@"C:\open.exe", Of("\"C:\\open.exe")); // a quote never closed
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void WindowsMarkOfAProgramThatStartsWithIt()
    {
        Assert.Equal(1, KosTasksStartsWithWindows([], 0));
        Assert.Equal(1, KosTasksStartsWithWindows([2, 0, 0], 3));
        Assert.Equal(1, KosTasksStartsWithWindows([6], 1));
        Assert.Equal(0, KosTasksStartsWithWindows([3, 0, 0], 3));
        Assert.Equal(0, KosTasksStartsWithWindows([7], 1));
    }
}
