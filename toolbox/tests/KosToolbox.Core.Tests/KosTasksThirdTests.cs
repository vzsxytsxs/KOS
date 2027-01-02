using System.Runtime.InteropServices;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Tasks' disk and network of each process, who used the most at a moment of the charts, and the task manager it gives back when it is removed
/// (shell\tasks\TasksCore.cpp and Register.cpp, through shell\bin\KosTasksCore.dll).
/// </summary>
public sealed class KosTasksThirdTests
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosTasksCore.dll");

    static KosTasksThirdTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string D = "KosTasksCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksParseFull(byte[] data, int size, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksTraffic(int opcode, byte[] data, int size, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksMoment(string processes, string left, int most, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksLeft(string before, string last, string now, string rates, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksKeep(int[] seconds, int count, int most, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksServiceCan(int state, int start, int acceptsStop, string path, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksGroupOf(string command, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksRestoreTaskManager(string root, string exe);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksInPlace(string commandLine);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern IntPtr KosTasksNew(string windows);
    [DllImport(D)] static extern void KosTasksFree(IntPtr list);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern void KosTasksUpdate(IntPtr list, string processes, long elapsed, int processors, int frozen, long since);
    [DllImport(D)] static extern int KosTasksDiskRate(IntPtr list);
    [DllImport(D)] static extern int KosTasksHeat(int column, double value);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosTasksAppsAreLight(string key);
    [DllImport(D)] static extern int KosTasksColors(int light, uint[] colors);

    static string Of(Func<char[], int> call)
    {
        var output = new char[4096];
        var n = call(output);
        Assert.True(n >= 0, $"{n}");
        return new string(output, 0, n);
    }

    // ---------- the disk ----------

    /// <summary>One record of the longer list: 256 bytes, threads of 136, then the bytes read and written.</summary>
    static byte[] Full(int threads, long read, long written)
    {
        var b = new byte[256 + threads * 136 + 16];
        BitConverter.GetBytes(threads).CopyTo(b, 4);
        BitConverter.GetBytes(88L).CopyTo(b, 80);
        for (var t = 0; t < threads; t++)
        {
            var at = 256 + t * 136;
            BitConverter.GetBytes(3).CopyTo(b, at + 64); BitConverter.GetBytes(5).CopyTo(b, at + 68); BitConverter.GetBytes(5).CopyTo(b, at + 72);
        }
        BitConverter.GetBytes(read).CopyTo(b, b.Length - 16);
        BitConverter.GetBytes(written).CopyTo(b, b.Length - 8);
        return b;
    }

    [Fact]
    public void AnAdministratorsListHasEachProcessesDisk()
    {
        var b = Full(3, 1000, 234);
        Assert.Equal("88||1234|9|1\n", Of(o => KosTasksParseFull(b, b.Length, o, o.Length))); // after three threads, each read where it is
        Assert.Equal("88||0|9|1\n", Of(o => KosTasksParseFull(b, b.Length - 8, o, o.Length))); // no room for both: nothing is read past the end
        Assert.Equal(-2, KosTasksParseFull(b, 256 + 2 * 136, new char[100], 100)); // the third thread is cut off
    }

    [Fact]
    public void TheDiskIsPerSecond_AndAnOldProcessSeenLateSaysNothingYet()
    {
        const long second = 10_000_000;
        var list = KosTasksNew(@"C:\Windows");
        try
        {
            static string At(long bytes) => $@"10|0|500|a.exe|C:\a.exe||||0|0|0||0|{bytes}|0";
            KosTasksUpdate(list, At(5000), second, 1, 0, 0);
            Assert.Equal(0, KosTasksDiskRate(list)); // it was there before: 5000 is its whole life
            KosTasksUpdate(list, At(6000), second / 2, 1, 0, 0);
            Assert.Equal(2000, KosTasksDiskRate(list));
            KosTasksUpdate(list, At(6000), second, 1, 0, 0);
            Assert.Equal(0, KosTasksDiskRate(list));
            KosTasksUpdate(list, @"11|0|900|b.exe|C:\b.exe||||0|0|0||0|700|0", second, 1, 0, 900); // born since the last reading
            Assert.Equal(700, KosTasksDiskRate(list));
        }
        finally { KosTasksFree(list); }
    }

    // ---------- the network ----------

    [Theory]
    [InlineData(10, "7|300")]  // sent, TCP
    [InlineData(11, "7|300")]
    [InlineData(42, "7|300")]  // UDP: games and QUIC
    [InlineData(43, "7|300")]
    [InlineData(12, "")]       // a connection: its size isn't traffic
    [InlineData(14, "")]       // sent again: it was counted
    [InlineData(18, "")]       // a copy inside Windows
    public void OnlyWhatWasSentOrReceivedCounts(int opcode, string expected)
    {
        byte[] data = [7, 0, 0, 0, 0x2C, 1, 0, 0];
        Assert.Equal(expected, Of(o => KosTasksTraffic(opcode, data, data.Length, o, o.Length)));
        Assert.Equal("", Of(o => KosTasksTraffic(opcode, data, 7, o, o.Length))); // cut short
    }

    [Theory]
    [InlineData(11, 0, 0)]
    [InlineData(11, 0.1, 1)]
    [InlineData(11, 90, 4)]
    [InlineData(12, 0, 0)]
    [InlineData(12, 0.02, 1)]
    [InlineData(12, 13, 4)]
    public void ADiskAndANetworkCellHaveTheirHeat(int column, double megabytes, int heat) => Assert.Equal(heat, KosTasksHeat(column, megabytes * 1024 * 1024));

    // ---------- dark and light ----------

    [Fact]
    public void ItIsLightWhereWindowsAppsAre()
    {
        var path = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        Assert.Equal(1, KosTasksAppsAreLight(path)); // nothing said: Windows itself is light then
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(path);
            key.SetValue("AppsUseLightTheme", 0, RegistryValueKind.DWord);
            Assert.Equal(0, KosTasksAppsAreLight(path));
            key.SetValue("AppsUseLightTheme", 1, RegistryValueKind.DWord);
            Assert.Equal(1, KosTasksAppsAreLight(path));
            key.SetValue("AppsUseLightTheme", "", RegistryValueKind.String); // not the kind Windows writes: its bytes would be a 0
            Assert.Equal(1, KosTasksAppsAreLight(path));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(path, false); }
    }

    /// <summary>Words are read on every color that can be behind them, and the others on the page's own (WCAG: 4.5 to 1).</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheWordsAreReadOnTheirColors(int light)
    {
        var c = new uint[32];
        Assert.Equal(21, KosTasksColors(light, c));
        static double Part(uint v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        static double Light(uint v) => 0.2126 * Part(v & 255) + 0.7152 * Part(v >> 8 & 255) + 0.0722 * Part(v >> 16 & 255);
        static double Contrast(uint a, uint b) => (Math.Max(Light(a), Light(b)) + 0.05) / (Math.Min(Light(a), Light(b)) + 0.05);
        for (var i = 0; i < 15; i++) Assert.True(Contrast(c[i], c[15]) >= 4.5, $"ink on {i}: {Contrast(c[i], c[15]):0.0}");
        for (var i = 16; i < 21; i++) Assert.True(Contrast(c[0], c[i]) >= 4.5, $"{i} on the page: {Contrast(c[0], c[i]):0.0}");
        Assert.Equal(light == 1, Light(c[0]) > Light(c[15]));
    }

    // ---------- a moment of the charts ----------

    [Fact]
    public void AMomentHasWhoUsedTheMost_AProgramsProcessesTogether()
    {
        // pid|parent|created|name|path|title|services|window|cpu (percent, here)|memory|gpu memory|engines|suspended|disk|network
        var processes = string.Join('\n',
            @"1|0|1|web.exe|C:\w\web.exe||||10|100|0|1:30 2:5|0|0|50",
            @"2|0|1|web.exe|C:\w\web.exe||||15|100|0|1:20|0|0|60",
            @"3|0|1|game.exe|C:\g\game.exe||||20|150|0|1:45 2:60|0|900|0",
            @"4|0|1|web.exe|C:\other\web.exe||||1|1|0||0|0|0",
            @"5|0|1|idle.exe|C:\i\idle.exe||||0|2|0||0|0|0");
        Assert.Equal([
            "web.exe (2) 25, game.exe (1) 20, web.exe (1) 1", // another program of the same name is another program; one at 0 isn't there
            "web.exe (2) 200, game.exe (1) 150, idle.exe (1) 2", // the first three
            "game.exe (1) 60, web.exe (2) 50", // the busiest engine, not the sum of all
            "game.exe (1) 900",
            "web.exe (2) 110"], Of(o => KosTasksMoment(processes, "", 3, o, o.Length)).TrimEnd('\n').Split('\n'));
        // one that closed since the last reading: its network came after it, and nothing else of it counts
        var left = @"9|0|1|web.exe|C:\w\web.exe||||0|100|0||0|0|200" + "\n" + @"8|0|1|get.exe|C:\d\get.exe||||0|100|0||0|0|500";
        var both = Of(o => KosTasksMoment(processes, left, 3, o, o.Length)).TrimEnd('\n').Split('\n');
        Assert.Equal("get.exe (1) 500, web.exe (3) 310", both[4]);
        Assert.Equal("web.exe (2) 200, game.exe (1) 150, idle.exe (1) 2", both[1]);
    }

    // ---------- the services ----------

    [Theory]
    [InlineData(@"C:\Windows\system32\svchost.exe -k netsvcs -p", "netsvcs")]
    [InlineData(@"C:\Windows\system32\svchost.exe -k LocalService", "LocalService")]
    [InlineData(@"C:\Windows\system32\svchost.exe -k ", "")]
    [InlineData(@"""C:\Program Files\A\a.exe"" --k x", "")]
    public void TheGroupOfAServiceHost(string command, string group) => Assert.Equal(group, Of(o => KosTasksGroupOf(command, o, o.Length)));

    [Theory]
    [InlineData(1, 3, false, "", "1|0|0|0")]                                                                  // stopped, manual
    [InlineData(1, 4, false, "", "0|0|0|0")]                                                                  // disabled: Windows wouldn't start it
    [InlineData(4, 2, true, @"C:\Windows\System32\spoolsv.exe", "0|1|1|0")]                                   // running
    [InlineData(4, 4, true, @"C:\Windows\System32\spoolsv.exe", "0|1|0|0")]                                   // running but disabled: a restart would leave it stopped
    [InlineData(4, 2, false, @"C:\Windows\System32\svchost.exe", "0|0|0|0")]                                  // takes no stop
    [InlineData(3, 2, true, @"C:\Windows\System32\spoolsv.exe", "0|0|0|0")]                                   // stopping already
    [InlineData(4, 3, true, @"C:\Program Files\Riot Vanguard\vgc.exe", "0|0|0|1")]                           // an anti-cheat's
    [InlineData(4, 3, true, @"C:\Program Files (x86)\EasyAntiCheat_EOS\EasyAntiCheat_EOS.exe", "0|0|0|1")]
    public void WhatMayBeDoneToAService(int state, int start, bool acceptsStop, string path, string can) => Assert.Equal(can, Of(o => KosTasksServiceCan(state, start, acceptsStop ? 1 : 0, path, o, o.Length)));

    /// <summary>The network's numbers are of the time between the last two readings: a program that closed before the second of them, or after it, is still named.</summary>
    [Fact]
    public void AProgramThatClosedKeepsItsLastNetwork()
    {
        static string At(int pid, string name, int created = 1) => $@"{pid}|0|{created}|{name}|C:\{name}||||0|0|0|";
        var before = string.Join('\n', At(1, "stays.exe"), At(2, "closed-first.exe"), At(3, "closed-later.exe"), At(4, "old.exe"));
        var last = string.Join('\n', At(1, "stays.exe"), At(3, "closed-later.exe"), At(4, "new.exe", 2)); // 4: the number of another program now
        Assert.Equal(["2 C:\\closed-first.exe 20", "3 C:\\closed-later.exe 30", "4 C:\\new.exe 40"], // 9: seen by no reading
            Of(o => KosTasksLeft(before, last, At(1, "stays.exe"), "1:10 2:20 3:30 4:40 9:90", o, o.Length)).TrimEnd('\n').Split('\n'));
    }

    /// <summary>What comes with a second is what the network did in the one before; a minimized second stays unknown.</summary>
    [Theory]
    [InlineData(new[] { -2, 10, 20, 30 }, 60, "10 20 30 30")]
    [InlineData(new[] { 10, -1, 20, 30 }, 60, "10 -1 30 30")]
    [InlineData(new[] { 10, 20, 30, 40 }, 2, "40 40")]
    public void TheNetworkOfAMomentIsItsOwn(int[] seconds, int most, string kept) => Assert.Equal(kept, Of(o => KosTasksKeep(seconds, seconds.Length, most, o, o.Length)));

    // ---------- the task manager ----------

    [Theory]
    [InlineData(@"""C:\Program Files\KOS\tasks\KosTasks.exe"" ""C:\Windows\System32\Taskmgr.exe"" /4", 1)]
    [InlineData(@"""C:\Program Files\KOS\tasks\KosTasks.exe"" taskmgr.exe", 1)]
    [InlineData(@"""C:\Program Files\KOS\tasks\KosTasks.exe""", 0)]
    [InlineData(@"KosTasks.exe --again", 0)]
    [InlineData(@"KosTasks.exe C:\nottaskmgr.exe", 0)]
    public void KnowsWhenWindowsStartedItInPlaceOfItsOwn(string line, int expected) => Assert.Equal(expected, KosTasksInPlace(line));

    /// <summary>What --unregister leaves is what the Toolbox's "off" leaves (TaskManagerTests has the same cases): each writes, the other reads.</summary>
    [Theory]
    [MemberData(nameof(TaskManagerTests.Backs), MemberType = typeof(TaskManagerTests))]
    public void RemovingKosTasksGivesTheTaskManagerBack(string? before, bool gone, string? after)
    {
        using var t = new TaskManagerTests.Place();
        if (before is not null) t.Redirect = before.Replace("<other>", t.Other);
        KosToolbox.Core.Settings.TaskManagerApp.TurnOn(t.Root, t.Exe);
        Assert.Equal($"\"{t.Exe}\"", t.Redirect);
        if (gone) File.Delete(t.Other);
        Assert.Equal(1, KosTasksRestoreTaskManager(t.Path, t.Exe));
        Assert.Equal(after?.Replace("<other>", t.Other), t.Redirect);
        Assert.Null(t.Root.OpenSubKey(KosToolbox.Core.Settings.TaskManagerApp.SavedKey));
        Assert.Equal(after is null, t.Root.OpenSubKey(KosToolbox.Core.Settings.TaskManagerApp.RedirectKey) is null);
    }

    [Fact]
    public void RemovingKosTasksLeavesSomethingElsesRedirectionAlone()
    {
        using var t = new TaskManagerTests.Place();
        KosToolbox.Core.Settings.TaskManagerApp.TurnOn(t.Root, t.Exe);
        t.Redirect = $"\"{t.Other}\""; // set by another program after it
        Assert.Equal(1, KosTasksRestoreTaskManager(t.Path, t.Exe));
        Assert.Equal($"\"{t.Other}\"", t.Redirect);
    }
}
