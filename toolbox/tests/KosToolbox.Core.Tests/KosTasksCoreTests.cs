using System.Runtime.InteropServices;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Tasks' logic (shell\tasks\TasksCore.cpp) through shell\bin\KosTasksCore.dll, which shell\build.cmd builds from the same source as
/// KosTasks.exe (CI runs it before the tests): Windows' process list read out of its buffer, the CPU and GPU arithmetic, the groups, the
/// tree, and the order that holds still under the mouse.
/// </summary>
public sealed class KosTasksCoreTests : IDisposable
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosTasksCore.dll");

    static KosTasksCoreTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string D = "KosTasksCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksParse(IntPtr data, int size, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern IntPtr KosTasksNew(string windows);
    [DllImport(D)] static extern void KosTasksFree(IntPtr list);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern void KosTasksUpdate(IntPtr list, string processes, long elapsed, int processors, int frozen, long since);
    [DllImport(D)] static extern void KosTasksSort(IntPtr list, int column, int descending);
    [DllImport(D)] static extern void KosTasksView(IntPtr list, int view);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern void KosTasksFilter(IntPtr list, string text);
    [DllImport(D)] static extern void KosTasksToggle(IntPtr list, int row);
    [DllImport(D)] static extern int KosTasksWaiting(IntPtr list);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksBurst(long[] times, int count, char[] output, int length);
    [DllImport(D)] static extern void KosTasksExpand(IntPtr list, int what);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksMegabytes(long bytes, int comma, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksRows(IntPtr list, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksGpuInstance(string name, uint[] info);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern ulong KosTasksGpuMemory(string local, string dedicated, uint pid);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksDosPath(string path, string devices, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksIsDrivePath(string path);
    [DllImport(D)] static extern int KosTasksHeat(int column, double value);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksMemoryModules(byte[] table, int size, char[] output, int length);
    [DllImport(D)] static extern void KosTasksSimple(IntPtr list, int simple);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksRegister(string exe, string programs, int remove);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksVerb(string commandLine);

    const int Name = 0, Pid = 1, Cpu = 2, Memory = 3, Gpu = 4, GpuMemory = 5;
    const long Second = 10_000_000, Mb = 1024 * 1024;

    readonly IntPtr _list = KosTasksNew(@"C:\Windows");
    readonly char[] _buffer = new char[1 << 16];
    public void Dispose() => KosTasksFree(_list);

    /// <summary>One process as the test export reads it. <paramref name="cpu"/>: its time so far, in 100 ns.</summary>
    static string P(int pid, int parent, string path, bool window = false, long created = 0, long cpu = 0, long memory = 0, string gpu = "", string services = "", string title = "", long gpuMemory = 0) =>
        $"{pid}|{parent}|{(created == 0 ? pid : created)}|{path[(path.LastIndexOf('\\') + 1)..]}|{(path.Contains('\\') ? path : "")}|{title}|{services}|{(window ? 1 : 0)}|{cpu}|{memory}|{gpuMemory}|{gpu}";

    void Update(params string[] processes) => KosTasksUpdate(_list, string.Join('\n', processes), Second, 1, 0, 0);
    void Frozen(params string[] processes) => KosTasksUpdate(_list, string.Join('\n', processes), Second, 1, 1, 0);

    string[] Rows()
    {
        var n = KosTasksRows(_list, _buffer, _buffer.Length);
        Assert.True(n >= 0);
        return new string(_buffer, 0, n).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>The rows without their numbers.</summary>
    string[] Names() => Rows().Select(r => r[..r.IndexOf('|')]).ToArray();
    void Open(string row) => KosTasksToggle(_list, Array.FindIndex(Names(), n => n.TrimStart().StartsWith("+" + row, StringComparison.Ordinal)) is >= 0 and var i ? i : throw new Xunit.Sdk.XunitException(row + " isn't a closed row"));

    const string Explorer = @"C:\Windows\explorer.exe", Svchost = @"C:\Windows\System32\svchost.exe";

    // ---------- groups and tree ----------

    [Fact]
    public void AnAppHasItsChildrenInside_TheShellIsNobodysApp_AndTheRestIsBackgroundOrWindows()
    {
        Update(P(4, 0, "System"), P(100, 4, Explorer), P(200, 100, @"C:\Apps\Fox\fox.exe", window: true, title: "Fox"), P(210, 200, @"C:\Apps\Fox\fox.exe"),
            P(211, 210, @"C:\Windows\System32\conhost.exe"), P(300, 100, @"C:\Apps\tray.exe"), P(400, 4, Svchost));
        Open("Fox");
        Open("[Background]");
        Open("[Windows]");
        KosTasksSort(_list, Pid, 0);
        Assert.Equal(["-[Apps] (1)", "-Fox (3)", " fox.exe", " conhost.exe", "-[Background] (1)", "tray.exe", "-[Windows] (3)", "System", "explorer.exe", "svchost.exe"], Names());
    }

    [Fact]
    public void AWindowOfAProgramsHelperIsTheProgramsApp_ButAGameInItsStoresFolderIsItsOwn()
    {
        const string steam = @"C:\Steam\steam.exe";
        Update(P(100, 0, Explorer), P(200, 100, steam), P(210, 200, @"C:\Steam\bin\cef\webhelper.exe", window: true), P(211, 210, @"C:\Steam\bin\cef\webhelper.exe"),
            P(220, 200, @"C:\Steam\steamapps\common\Game\game.exe", window: true), P(221, 220, @"C:\Steam\steamapps\common\Game\crash.exe"),
            P(230, 200, @"C:\Other\other.exe", window: true));
        KosTasksSort(_list, Pid, 0);
        Assert.Equal(["-[Apps] (3)", "+steam.exe (3)", "+game.exe (2)", "other.exe"], Names()[..4]);
    }

    /// <summary>Windows' own processes are the ones the PC or the desktop stops without, from their own place; the rest of Windows' folder
    /// (a driver's service, a COM server) is in the background.</summary>
    [Theory]
    [InlineData(@"C:\Windows\System32\svchost.exe", "[Windows]")]
    [InlineData(@"c:\windows\system32\CSRSS.exe", "[Windows]")]
    [InlineData(@"C:\Windows\explorer.exe", "[Windows]")]
    [InlineData(@"C:\Windows\System32\DriverStore\FileRepository\nv.inf_amd64\Display.NvContainer\NVDisplay.Container.exe", "[Background]")]
    [InlineData(@"C:\Windows\System32\conhost.exe", "[Background]")]
    [InlineData(@"C:\Windows\Temp\svchost.exe", "[Background]")]
    [InlineData(@"C:\Apps\explorer.exe", "[Background]")]
    public void OnlyWindowsOwnProcessesAreWindows(string path, string group)
    {
        Update(P(10, 0, path));
        Assert.Contains($"+{group} (1)", Names());
    }

    /// <summary>File Explorer with a folder open is an app, without the programs it opened; the desktop's own pieces never are.</summary>
    [Fact]
    public void AnOpenFolderIsAnApp_TheDesktopsPiecesAreNot()
    {
        Update(P(100, 0, Explorer, window: true, title: "Windows Explorer"), P(200, 100, @"C:\x\a.exe", window: true),
            P(300, 0, @"C:\Windows\System32\sihost.exe"), P(310, 300, @"C:\Windows\System32\ShellHost.exe", window: true), P(400, 0, @"C:\x\ShellHost.exe", window: true));
        KosTasksSort(_list, Pid, 0);
        KosTasksExpand(_list, 0);
        Assert.Equal(["-[Apps] (3)", "Windows Explorer", "a.exe", "ShellHost.exe", "-[Background] (1)", "ShellHost.exe", "-[Windows] (1)", "sihost.exe"], Names());
    }

    /// <summary>What is in no app has its program's own name; a piece of an app its file's.</summary>
    [Fact]
    public void ABackgroundProcessHasItsProgramsName()
    {
        Update(P(10, 0, @"C:\x\a.exe", window: true, title: "App"), P(11, 10, @"C:\x\a.exe", title: "App"), P(20, 0, @"C:\x\b.exe", title: "Helper"));
        KosTasksExpand(_list, 1);
        Assert.Equal(["-App (2)", " a.exe", "-[Background] (1)", "Helper"], Names()[1..5]);
    }

    /// <summary>The kernel's own processes have a name where others have a file ("Registry").</summary>
    [Fact]
    public void WhatHasNoFileIsWindows()
    {
        Update($"100|4|1|Registry|Registry|||0|0|0|0|");
        Assert.Contains("+[Windows] (1)", Names());
    }

    [Fact]
    public void TheTreeIsWhoOpenedWhom()
    {
        KosTasksView(_list, 1);
        KosTasksSort(_list, Pid, 0);
        Update(P(4, 0, "System"), P(50, 4, @"C:\Windows\System32\smss.exe"), P(100, 90, Explorer), P(200, 100, @"C:\a.exe"), P(210, 200, @"C:\b.exe"));
        Assert.Equal(["-System (2)", " smss.exe", "-explorer.exe (2)", " -a.exe (2)", "  b.exe"], Names());
        KosTasksToggle(_list, 3);
        Assert.Equal(["-System (2)", " smss.exe", "-explorer.exe (2)", " +a.exe (2)"], Names());
    }

    /// <summary>The number of a closed parent went to a newer program: that one opened nothing older than itself.</summary>
    [Fact]
    public void AReusedPidIsNotAParent()
    {
        KosTasksView(_list, 1);
        KosTasksSort(_list, Pid, 0);
        Update(P(200, 1, @"C:\new.exe", created: 500), P(300, 200, @"C:\old.exe", created: 100), P(310, 200, @"C:\child.exe", created: 600));
        Assert.Equal(["-new.exe (2)", " child.exe", "old.exe"], Names());
        // two that name each other as parent (both numbers reused): no loop, both are shown
        Update(P(200, 300, @"C:\a.exe", created: 7), P(300, 200, @"C:\b.exe", created: 7));
        Assert.Equal(["-a.exe (2)", " b.exe"], Names());
    }

    /// <summary>The same number with another start time is another process: it doesn't take the old one's CPU time as its own.</summary>
    [Fact]
    public void AReusedPidStartsItsCpuFromZero()
    {
        Update(P(10, 0, @"C:\a.exe", window: true, created: 1, cpu: 0));
        Update(P(10, 0, @"C:\a.exe", window: true, created: 1, cpu: Second / 2));
        Assert.StartsWith("a.exe|50.0%|", Rows()[1]);
        Update(P(10, 0, @"C:\b.exe", window: true, created: 2, cpu: Second));
        Assert.StartsWith("b.exe|0%|", Rows()[1]);
    }

    /// <summary>One born since the last reading used all its time in between; an older one seen late says nothing yet.</summary>
    [Fact]
    public void AProcessBornBetweenTwoReadingsCountsAtOnce()
    {
        Update(P(1, 0, @"C:\z.exe"));
        KosTasksUpdate(_list, string.Join('\n', P(10, 0, @"C:\a.exe", window: true, created: 500, cpu: Second / 4), P(11, 0, @"C:\b.exe", window: true, created: 499, cpu: Second / 2)), Second, 1, 0, 500);
        Assert.Equal(["a.exe|25.0%", "b.exe|0%"], Rows()[1..3].Select(r => string.Join('|', r.Split('|')[..2])));
    }

    // ---------- numbers ----------

    [Fact]
    public void CpuIsAShareOfEveryProcessor_AndAnAppCountsWithItsChildrenWhileClosed()
    {
        string[] At(long a, long b) => [P(10, 0, @"C:\x\a.exe", window: true, cpu: a, memory: 100 * Mb), P(11, 10, @"C:\x\a.exe", cpu: b, memory: 1948 * Mb)];
        KosTasksUpdate(_list, string.Join('\n', At(0, 0)), 0, 4, 0, 0);
        Assert.Contains("|0%|", Rows()[1]); // one reading says nothing yet
        KosTasksUpdate(_list, string.Join('\n', At(Second, 2 * Second)), Second, 4, 0, 0);
        Assert.Equal("+a.exe (2)|75.0%|2.0 GB|0%|0 MB", Rows()[1]);
        Open("a.exe");
        Assert.Equal(["-a.exe (2)|25.0%|100 MB|0%|0 MB", " a.exe|50.0%|1.9 GB|0%|0 MB"], Rows()[1..3]);
        KosTasksUpdate(_list, string.Join('\n', At(100 * Second, 0)), Second, 4, 0, 0); // never over 100, never under 0
        Assert.Equal(["100.0%", "0%"], Rows()[1..3].Select(r => r.Split('|')[1]));
    }

    [Fact]
    public void GpuIsTheBusiestEngine_NotTheSumOfAllOfThem()
    {
        Update(P(10, 0, @"C:\x\a.exe", window: true, gpu: "1:40 2:50"), P(11, 10, @"C:\x\a.exe", gpu: "1:20 2:5"));
        Assert.Equal("60.0%", Rows()[1].Split('|')[3]); // engine 1: 40 + 20; engine 2: 55
        Open("a.exe");
        Assert.Equal(["50.0%", "20.0%"], Rows()[1..3].Select(r => r.Split('|')[3]));
        Update(P(10, 0, @"C:\x\a.exe", window: true, gpu: "1:90"), P(11, 10, @"C:\x\a.exe", gpu: "1:90"));
        Assert.Equal("100.0%", Rows()[0].Split('|')[3]);
    }

    [Theory]
    [InlineData("pid_1234_luid_0x00000000_0x0000D3F5_phys_0_eng_3_engtype_3D", 1, new uint[] { 1234, 0xD3F5, 3, 0xD3F5, 1, 1 })]
    [InlineData("pid_8_luid_0x00000000_0x0000D3F5_phys_1", 1, new uint[] { 8, 0xD3F5, 0x10000, 0xD3F5, 1, 0 })]
    [InlineData("luid_0x00000000_0x0000D3F5_phys_0", 1, new uint[] { 0, 0xD3F5, 0, 0xD3F5, 0, 0 })]
    [InlineData("_Total", 0, null)]
    [InlineData("pid_12_luid_0x", 0, null)]
    [InlineData("", 0, null)]
    public void TheNamesOfWindowsGpuCounters(string name, int ok, uint[]? expected)
    {
        var info = new uint[6];
        Assert.Equal(ok, KosTasksGpuInstance(name, info));
        if (expected is not null) Assert.Equal(expected, info);
    }

    /// <summary>Read together on a 4 GB card with 280 MB in use: Windows' Task Manager showed the local number (84,600 K for dwm.exe).</summary>
    [Fact]
    public void AProgramNeverShowsMoreVideoMemoryThanItHolds()
    {
        const string dwm = "pid_1188_luid_0x00000000_0x00007781_phys_0", start = "pid_1072_luid_0x00000000_0x00007781_phys_0", other = "pid_1188_luid_0x00000000_0x00009995_phys_0";
        const string local = $"{dwm}=86630400;{start}=8077312;{other}=0", dedicated = $"{dwm}=4535140352;{start}=13987840;{other}=0";
        Assert.Equal(86630400ul, KosTasksGpuMemory(local, dedicated, 1188));
        Assert.Equal(8077312ul, KosTasksGpuMemory(local, dedicated, 1072));
        Assert.Equal(0ul, KosTasksGpuMemory(local, dedicated, 4));
        Assert.Equal(86630500ul, KosTasksGpuMemory($"{dwm}=86630400;{other}=100", $"{dwm}=4535140352;{other}=100", 1188)); // both cards
        Assert.Equal(1024ul, KosTasksGpuMemory($"{dwm}=50000000", $"{dwm}=1024", 1188)); // graphics inside the processor: local is the PC's memory
        Assert.Equal(86630400ul, KosTasksGpuMemory($"{dwm}=86630400", "", 1188));
    }

    [Fact]
    public void TheVideoMemoryReadIsTheLocalOne()
    {
        var sampler = File.ReadAllText(Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "tasks", "Sampler.cpp"));
        Assert.Contains(@"\\GPU Process Memory(*)\\Local Usage"", &GpuLocal", sampler);
    }

    [Theory]
    [InlineData(Cpu, 0.0, 0)]
    [InlineData(Cpu, 0.1, 1)]
    [InlineData(Cpu, 12.0, 1)]
    [InlineData(Cpu, 19.9, 3)]
    [InlineData(Cpu, 52.3, 4)]
    [InlineData(Memory, 0.4 * Mb, 1)]
    [InlineData(Memory, 7000.0 * Mb, 4)]
    [InlineData(GpuMemory, 0.0, 0)]
    [InlineData(GpuMemory, 500.0 * Mb, 2)]
    [InlineData(Pid, 9999, 0)]
    public void AnyUseIsAStepUpFromNone(int column, double value, int heat) => Assert.Equal(heat, KosTasksHeat(column, value));

    /// <summary>A structure of the firmware's table: its type, its length, its fields, then its texts.</summary>
    static byte[] Smbios(byte type, int length, string texts, params (int At, byte Value)[] fields)
    {
        var s = new byte[length];
        s[0] = type; s[1] = (byte)length;
        foreach (var (at, value) in fields) s[at] = value;
        return [.. s, .. System.Text.Encoding.ASCII.GetBytes(texts), 0, .. texts.Length == 0 ? new byte[] { 0 } : [0]];
    }

    static string Modules(byte[] table) { var o = new char[200]; Assert.True(KosTasksMemoryModules(table, table.Length, o, o.Length) >= 0); return new string(o).TrimEnd('\0'); }

    [Fact]
    public void TheMemorySlotsComeFromTheFirmwaresTable()
    {
        var used = Smbios(17, 0x28, "DIMM_A1\0Maker", (0x0D, 0x20), (0x0E, 9), (0x12, 0x1A), (0x15, 0x80), (0x16, 0x0C), (0x20, 0x6B), (0x21, 0x0A)); // can do 3200, runs at 2667
        var empty = Smbios(17, 0x28, "", (0x0E, 9));
        byte[] table = [.. Smbios(1, 0x1B, "Board"), .. used, .. empty, .. Smbios(127, 4, "")];
        Assert.Equal("2|1|2667|DDR4|DIMM", Modules(table));
        Assert.Equal("1|1|3200|DDR5|SODIMM", Modules(Smbios(17, 0x1C, "x", (0x0D, 0x40), (0x0E, 13), (0x12, 0x22), (0x15, 0x80), (0x16, 0x0C)))); // an older, shorter one
        Assert.Equal("0|0|0||", Modules([]));
        for (var cut = 0; cut < table.Length; cut++) Modules(table[..cut]); // cut anywhere: it ends
        Assert.Equal("0|0|0||", Modules([17, 0xFF, 0, 0, 1, 2])); // a length longer than the table
    }

    [Theory]
    [InlineData(0L, 0, "0.0 MB")]
    [InlineData(100L * Mb, 0, "100.0 MB")]
    [InlineData(1234L * Mb + Mb / 2, 0, "1,234.5 MB")]
    [InlineData(1234L * Mb + Mb / 2, 1, "1.234,5 MB")]
    [InlineData(1234567L * Mb, 0, "1,234,567.0 MB")]
    public void MemoryIsAlwaysInMegabytes(long bytes, int comma, string expected)
    {
        var n = KosTasksMegabytes(bytes, comma, _buffer, _buffer.Length);
        Assert.Equal(expected, new string(_buffer, 0, n));
    }

    // ---------- the order ----------

    static string[] Three(long a, long b, long c) => [P(10, 0, @"C:\a.exe", window: true, memory: a * Mb), P(20, 0, @"C:\b.exe", window: true, memory: b * Mb), P(30, 0, @"C:\c.exe", window: true, memory: c * Mb)];

    [Fact]
    public void UnderTheMouseOnlyTheNumbersChange_AndItSortsWhenTheMouseLeaves()
    {
        KosTasksSort(_list, Memory, 1);
        Update(Three(30, 20, 10));
        Assert.Equal(["-[Apps] (3)", "a.exe", "b.exe", "c.exe"], Names()[..4]);
        Frozen(Three(30, 20, 99));
        Assert.Equal(["-[Apps] (3)", "a.exe", "b.exe", "c.exe"], Names()[..4]);
        Assert.Contains("|99 MB|", Rows()[3]);
        Update(Three(30, 20, 99));
        Assert.Equal(["c.exe", "a.exe", "b.exe"], Names()[1..4]);
    }

    [Fact]
    public void UnderTheMouseAClosedProcessKeepsItsPlace_AndANewOneWaits()
    {
        KosTasksSort(_list, Memory, 1);
        Update(Three(30, 20, 10));
        Frozen([.. Three(30, 20, 10).Where((_, i) => i != 1), P(40, 0, @"C:\d.exe", window: true, memory: 500 * Mb), P(20, 0, @"C:\e.exe", window: true, created: 999)]);
        Assert.Equal(["-[Apps] (3)", "a.exe", "b.exe x", "c.exe"], Names()[..4]); // 20 again, but it is another process
        Assert.Equal("b.exe x|0%|0 MB|0%|0 MB", Rows()[2]);
        Assert.Equal(2, KosTasksWaiting(_list));
        Update([.. Three(30, 20, 10).Where((_, i) => i != 1), P(40, 0, @"C:\d.exe", window: true, memory: 500 * Mb)]);
        Assert.Equal(["-[Apps] (3)", "d.exe", "a.exe", "c.exe"], Names()[..4]);
        Assert.Equal(0, KosTasksWaiting(_list));
    }

    [Fact]
    public void OpeningARowUnderTheMouseMovesNoOther()
    {
        string[] With(long a, long b) => [P(10, 0, @"C:\x\a.exe", window: true, memory: a * Mb), P(11, 10, @"C:\x\h.exe"), P(20, 0, @"C:\y\b.exe", window: true, memory: b * Mb)];
        KosTasksSort(_list, Memory, 1);
        Update(With(30, 20));
        Frozen(With(30, 90));
        Open("a.exe");
        Assert.Equal(["-[Apps] (2)", "-a.exe (2)", " h.exe", "b.exe"], Names()[..4]);
    }

    [Fact]
    public void EqualNumbersKeepOneOrder_AndBothDirectionsWork()
    {
        KosTasksSort(_list, Memory, 1);
        Update(Three(5, 5, 5).Reverse().ToArray());
        Assert.Equal(["a.exe", "b.exe", "c.exe"], Names()[1..4]);
        Update(Three(1, 2, 3));
        KosTasksSort(_list, Memory, 0);
        Assert.Equal(["a.exe", "b.exe", "c.exe"], Names()[1..4]);
        KosTasksSort(_list, Name, 1);
        Assert.Equal(["c.exe", "b.exe", "a.exe"], Names()[1..4]);
    }

    [Fact]
    public void SortedByStatus_TheSuspendedComeTogether()
    {
        Update(P(1, 0, @"C:\x\a.exe"), P(2, 0, @"C:\x\b.exe") + "|1", P(3, 0, @"C:\x\c.exe"));
        KosTasksExpand(_list, 0);
        const int status = 10;
        KosTasksSort(_list, status, 1);
        Assert.Equal(["b.exe", "a.exe", "c.exe"], Names()[2..5]);
        KosTasksSort(_list, status, 0);
        Assert.Equal(["a.exe", "c.exe", "b.exe"], Names()[2..5]);
    }

    [Fact]
    public void EverythingOpensAndCloses_AndTheGroupsOnlyOpen()
    {
        string[] processes = [P(10, 0, @"C:\x\a.exe", window: true), P(11, 10, @"C:\x\h.exe"), P(20, 0, @"C:\y\b.exe")];
        Update(processes);
        KosTasksExpand(_list, 0);
        Assert.Equal(["-[Apps] (1)", "+a.exe (2)", "-[Background] (1)", "b.exe", "[Windows] (0)"], Names());
        KosTasksExpand(_list, 1);
        Assert.Equal(["-[Apps] (1)", "-a.exe (2)", " h.exe", "-[Background] (1)", "b.exe", "[Windows] (0)"], Names());
        KosTasksExpand(_list, 2);
        Assert.Equal(["-[Apps] (1)", "+a.exe (2)", "-[Background] (1)", "b.exe", "[Windows] (0)"], Names());
        KosTasksView(_list, 1);
        KosTasksSort(_list, Pid, 0);
        KosTasksExpand(_list, 2);
        Assert.Equal(["+a.exe (2)", "b.exe"], Names());
        KosTasksExpand(_list, 1);
        Assert.Equal(["-a.exe (2)", " h.exe", "b.exe"], Names());
    }

    [Fact]
    public void FewerDetailsIsTheAppsAlone_InEitherView()
    {
        Update(P(10, 0, @"C:\x\b.exe", window: true), P(11, 10, @"C:\x\h.exe"), P(20, 0, @"C:\y\back.exe"), P(30, 10, @"C:\z\a.exe", window: true));
        KosTasksSort(_list, Name, 0);
        var whole = Names();
        KosTasksFilter(_list, "back");
        KosTasksSimple(_list, 1);
        Assert.Equal(["a.exe", "b.exe"], Names()); // whatever was searched
        KosTasksView(_list, 1);
        Assert.Equal(["a.exe", "b.exe"], Names());
        KosTasksView(_list, 0);
        KosTasksFilter(_list, "");
        KosTasksSimple(_list, 0);
        Assert.Equal(whole, Names());
    }

    [Theory]
    [InlineData(new long[] { 5000, 5001, 5002, 5003, 5004, 5005, 5006, 6000 }, "11111100")] // six, then none
    [InlineData(new long[] { 5000, 5001, 5002, 5003, 5004, 5005, 6000, 7005, 7006, 7007 }, "1111110011")] // refused ones don't make the wait longer
    [InlineData(new long[] { 5000, 7001, 9002, 11003, 13004, 15005, 17006, 19007 }, "11111111")] // apart: all of them
    public void WindowsWithoutEndDontGetAReadingEach(long[] times, string expected)
    {
        var n = KosTasksBurst(times, times.Length, _buffer, _buffer.Length);
        Assert.Equal(expected, new string(_buffer, 0, n));
    }

    // ---------- searching ----------

    [Theory]
    [InlineData("AUDIO", new[] { "-[Windows] (1)", "svchost.exe" })] // a service of a svchost
    [InlineData("helper", new[] { "-[Apps] (1)", "-Fox (2)", " helper.exe" })] // inside an app: the app is shown, open
    [InlineData(" apps\\fox ", new[] { "-[Apps] (1)", "-Fox (2)", " helper.exe" })] // a folder; spaces around it don't count
    [InlineData("210", new[] { "-[Apps] (1)", "-Fox (2)", " helper.exe" })]
    [InlineData("nothing like it", new string[0])]
    public void SearchesNamePidPathAndService(string text, string[] rows)
    {
        Update(P(200, 0, @"C:\Apps\Fox\fox.exe", window: true, title: "Fox"), P(210, 200, @"C:\Apps\Fox\helper.exe"), P(400, 0, Svchost, services: "Audiosrv, Dhcp"), P(500, 0, @"C:\z.exe"));
        KosTasksFilter(_list, text);
        Assert.Equal(rows, Names());
        KosTasksFilter(_list, "");
        Assert.Equal(["-[Apps] (1)", "+Fox (2)", "+[Background] (1)", "+[Windows] (1)"], Names());
    }

    [Fact]
    public void ASearchsGroupAddsUpWhatItFound()
    {
        Update(P(10, 0, @"C:\a.exe", memory: 30 * Mb), P(20, 0, @"C:\b.exe", memory: 50 * Mb));
        KosTasksFilter(_list, "a.exe");
        Assert.Equal("-[Background] (1)|0%|30 MB|0%|0 MB", Rows()[0]);
    }

    // ---------- Windows' list ----------

    /// <summary>SYSTEM_PROCESS_INFORMATION as Windows lays it out: 256 bytes, 80 for each thread, then the name.</summary>
    sealed class Table : IDisposable
    {
        readonly IntPtr _memory = Marshal.AllocHGlobal(1 << 16);
        int _last = -1;
        public int Size { get; private set; }
        public void Dispose() => Marshal.FreeHGlobal(_memory);

        public int Add(int pid, int parent, string name, (int State, int Wait)[] threads)
        {
            var at = Size;
            for (var i = 0; i < 256 + threads.Length * 80; i++) Marshal.WriteByte(_memory, at + i, 0);
            if (_last >= 0) Write32(_last, at - _last);
            _last = at;
            Write32(at + 4, threads.Length);
            Marshal.WriteInt64(_memory, at + 8, 7 * Mb);
            Marshal.WriteInt64(_memory, at + 32, 1000 + pid);
            Marshal.WriteInt64(_memory, at + 40, 30);
            Marshal.WriteInt64(_memory, at + 48, 12);
            Marshal.WriteInt64(_memory, at + 80, pid);
            Marshal.WriteInt64(_memory, at + 88, parent);
            Write32(at + 96, 55);
            for (var i = 0; i < threads.Length; i++) { Write32(at + 256 + i * 80 + 68, threads[i].State); Write32(at + 256 + i * 80 + 72, threads[i].Wait); }
            Size = at + 256 + threads.Length * 80;
            if (name.Length > 0)
            {
                Marshal.WriteInt16(_memory, at + 56, (short)(name.Length * 2));
                Marshal.WriteInt64(_memory, at + 64, _memory + Size);
                Marshal.Copy(name.ToCharArray(), 0, _memory + Size, name.Length);
                Size += (name.Length * 2 + 7) & ~7;
            }
            return at;
        }

        public void Write32(int at, int value) => Marshal.WriteInt32(_memory, at, value);
        public void Write64(int at, long value) => Marshal.WriteInt64(_memory, at, value);

        public string? Read(int? size = null)
        {
            var output = new char[4096];
            var n = KosTasksParse(_memory, size ?? Size, output, output.Length);
            return n == -2 ? null : new string(output, 0, n);
        }
    }

    [Fact]
    public void ReadsWindowsList_WithoutTheIdleProcess()
    {
        using var t = new Table();
        t.Add(0, 0, "", [(2, 0)]);
        t.Add(4, 0, "System", [(5, 0), (5, 5)]);
        var app = t.Add(88, 4, "app.exe", [(5, 5), (5, 5)]);
        t.Write32(app + 100, 3); t.Write32(app + 72, 13); t.Write64(app + 144, 5000); t.Write64(app + 184, 6000); t.Write64(app + 240, 7000);
        t.Write32(app + 256 + 64, 10); t.Write32(app + 256 + 80 + 64, 5); // the switches of its two threads
        Assert.Equal($"4|0|1004|System|42|{7 * Mb}|2|55|0|0|0|0|0|0|0\n88|4|1088|app.exe|42|{7 * Mb}|2|55|1|3|13|5000|6000|15|7000\n", t.Read()); // suspended: every thread is
    }

    [Theory]
    [InlineData('\u202E')] // turns what follows
    [InlineData('\u061C')]
    [InlineData('\u2060')] // isn't seen
    [InlineData('\u00AD')]
    [InlineData('\u0085')]
    public void ANameThatHidesOrTurnsItsLettersShowsIt(char hidden)
    {
        using var t = new Table();
        t.Add(8, 0, $"a{hidden}gpj.exe", [(5, 0)]);
        Assert.Contains("|a\uFFFDgpj.exe|", t.Read());
    }

    [Fact]
    public void AListThatDoesntAddUpIsRefused_NeverReadPastItsEnd()
    {
        using var t = new Table();
        var first = t.Add(4, 0, "System", [(5, 0)]);
        var second = t.Add(8, 4, "a.exe", [(5, 0)]);
        Assert.NotNull(t.Read());
        Assert.Null(t.Read(0));
        Assert.Null(t.Read(255));
        Assert.Null(t.Read(second + 256)); // the second one's thread is cut off
        t.Write32(first, 8);              // the next one starts inside this one
        Assert.Null(t.Read());
        t.Write32(first, 1 << 20);
        Assert.Null(t.Read());
        t.Write32(first, second - first);
        t.Write32(second + 4, int.MaxValue);
        Assert.Null(t.Read());
        t.Write32(second + 4, 1);
        t.Write64(second + 64, 16);       // a name outside the buffer: the process is there, nameless
        Assert.Contains("\n8|4|1008||", t.Read());
    }

    // ---------- paths, the shortcut ----------

    [Theory]
    [InlineData(@"\Device\HarddiskVolume3\Windows\a.exe", @"C:\Windows\a.exe", 1)]
    [InlineData(@"\Device\HarddiskVolume30\a.exe", @"\Device\HarddiskVolume30\a.exe", 0)] // not volume 3
    [InlineData(@"\Device\Mup\server\share\a.exe", @"\\server\share\a.exe", 0)]
    [InlineData("Registry", "Registry", 0)]
    [InlineData("", "", 0)]
    public void AKernelPathAsADrives_AndOnlyADrivesFileIsOpened(string path, string expected, int drive)
    {
        var n = KosTasksDosPath(path, @"\Device\HarddiskVolume1=D:|\Device\HarddiskVolume3=C:", _buffer, _buffer.Length);
        Assert.Equal(expected, new string(_buffer, 0, n));
        Assert.Equal(drive, KosTasksIsDrivePath(expected));
    }

    [Fact]
    public void TheShortcutIsWrittenAndTakenBack()
    {
        var folder = Directory.CreateTempSubdirectory("KosTasksTests-").FullName;
        try
        {
            Assert.Equal(1, KosTasksRegister(@"C:\Program Files\KOS\tasks\KosTasks.exe", folder, 0));
            var link = Path.Combine(folder, "KOS Tasks.lnk");
            Assert.Contains("KosTasks.exe", System.Text.Encoding.Unicode.GetString(File.ReadAllBytes(link)) + System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(link)));
            Assert.Equal(1, KosTasksRegister("", folder, 1));
            Assert.Empty(Directory.GetFileSystemEntries(folder));
            Assert.Equal(1, KosTasksRegister("", folder, 1)); // it wasn't there: fine
            Assert.Equal(0, KosTasksRegister(@"C:\a.exe", Path.Combine(folder, "missing"), 0));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Theory]
    [InlineData("KosTasks.exe --register", 1)]
    [InlineData("\"C:\\Program Files\\KOS\\tasks\\KosTasks.exe\" --register ", 1)]
    [InlineData("KosTasks.exe --unregister", 2)]
    [InlineData("KosTasks.exe", 0)]
    [InlineData("KosTasks.exe --register x", 0)]
    [InlineData("KosTasks.exe --REGISTER", 0)]
    public void WhatTheCommandLineAsks(string line, int verb) => Assert.Equal(verb, KosTasksVerb(line));
}
