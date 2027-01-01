using System.Diagnostics;
using System.Runtime.InteropServices;
using KosToolbox.Core.Execution;
using Xunit;
using Xunit.Abstractions;

namespace KosGovernor.Core.Tests;

/// <summary>
/// The file index on a real NTFS volume: a small virtual disk these tests make, use and delete, never one of the PC's own.
/// Needs administrator (CI runs elevated).
/// </summary>
public sealed class FileIndexTests(FileIndexTests.TestDisk disk, ITestOutputHelper output) : IClassFixture<FileIndexTests.TestDisk>
{
    public sealed class TestDisk : IDisposable
    {
        readonly string _file = Path.Combine(Path.GetTempPath(), $"kos-index-test-{Guid.NewGuid():N}.vhd");
        public char Letter { get; }
        public string Root => $@"{Letter}:\";

        public TestDisk()
        {
            if (!Elevation.IsAdmin) return;
            Letter = "ZYXWVUTSRQPONMLKJIHG".First(l => !Directory.Exists($@"{l}:\") && DriveInfo.GetDrives().All(d => d.Name[0] != l));
            Run("diskpart", $"create vdisk file=\"{_file}\" maximum=64 type=expandable", $"select vdisk file=\"{_file}\"", "attach vdisk", "create partition primary",
                "format fs=ntfs quick label=KOSTEST", $"assign letter={Letter}");
            // Windows starts no change journal on a new data volume; the PC's own drives have one.
            Journal("createjournal", "m=1048576", "a=262144");
        }

        public void Journal(string verb, params string[] options) => Fsutil(["usn", verb, .. options, $"{Letter}:"]);

        /// <summary>Writes what Windows still holds in memory: without a journal nothing makes up for a table that lags behind.</summary>
        public void Flush() => Fsutil(["volume", "flush", $"{Letter}:"]);

        /// <summary>Another disk under the same letter, as far as Windows is concerned: a new serial number, nothing on it.</summary>
        public void Format()
        {
            Run("diskpart", $"select volume {Letter}", "format fs=ntfs quick label=KOSTEST override");
            Journal("createjournal", "m=1048576", "a=262144");
        }

        public void Detach() => Run("diskpart", $"select vdisk file=\"{_file}\"", "detach vdisk");
        public void Attach() => Run("diskpart", $"select vdisk file=\"{_file}\"", "attach vdisk");

        static void Fsutil(string[] arguments)
        {
            var info = new ProcessStartInfo("fsutil") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            foreach (var a in arguments) info.ArgumentList.Add(a);
            using var p = Process.Start(info)!;
            var said = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0) throw new InvalidOperationException($"fsutil {string.Join(' ', arguments)}: {said}");
        }

        static void Run(string program, params string[] lines)
        {
            var script = Path.GetTempFileName();
            try
            {
                File.WriteAllLines(script, lines);
                using var p = Process.Start(new ProcessStartInfo(program, $"/s \"{script}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
                var said = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException($"{program}: {said}");
            }
            finally { File.Delete(script); }
        }

        public void Dispose()
        {
            if (Letter == 0) return;
            try { Detach(); }
            catch (InvalidOperationException) { } // the test that removes the disk may have left it detached
            File.Delete(_file);
        }
    }

    bool NotHere()
    {
        if (Elevation.IsAdmin) return false;
        output.WriteLine("NOT RUN: needs an elevated shell; not exercised in this run.");
        return true;
    }

    string Folder(string name) => Directory.CreateDirectory(Path.Combine(disk.Root, name + "-" + Guid.NewGuid().ToString("N")[..8])).FullName;

    static readonly Func<string, bool> All = _ => true;

    static string[] Find(IndexedVolume v, string text)
    {
        v.CatchUp(Timeout.Infinite);
        Assert.False(v.Stale);
        return v.Search(text, 1000, All).Order(StringComparer.Ordinal).ToArray();
    }

    [Fact]
    public void ChangesAreFollowed()
    {
        if (NotHere()) return;
        var root = Folder("follow");
        File.WriteAllText(Path.Combine(root, "before-the-read.txt"), "");
        using var v = IndexedVolume.Read(disk.Letter);
        Assert.True(v.Followed);
        Assert.Equal([$@"{root}\before-the-read.txt"], Find(v, "BEFORE-THE"));

        // made
        var folder = Directory.CreateDirectory(Path.Combine(root, "Pasta Antiga", "Dentro")).FullName;
        var file = Path.Combine(folder, "Relatório 日本 😀.txt");
        File.WriteAllText(file, "x");
        Assert.Equal([file], Find(v, "relatorio"));

        // the folder above it renamed, then moved
        Directory.Move(Path.Combine(root, "Pasta Antiga"), Path.Combine(root, "Pasta Nova"));
        Assert.Equal([$@"{root}\Pasta Nova\Dentro\Relatório 日本 😀.txt"], Find(v, "relatorio"));
        Assert.Empty(Find(v, "pasta antiga"));
        Directory.CreateDirectory(Path.Combine(root, "Destino"));
        Directory.Move(Path.Combine(root, "Pasta Nova", "Dentro"), Path.Combine(root, "Destino", "Dentro"));
        file = $@"{root}\Destino\Dentro\Relatório 日本 😀.txt";
        Assert.Equal([file], Find(v, "relatorio"));

        // renamed itself, a change of case only
        File.Move(file, file = $@"{root}\Destino\Dentro\RELATORIO.txt");
        Assert.Equal([file], Find(v, "relatorio"));

        File.Delete(file);
        Assert.Empty(Find(v, "relatorio"));
    }

    [Fact]
    public void LinksAreFoundUnderEachOfTheirNames()
    {
        if (NotHere()) return;
        var root = Folder("links");
        var original = Path.Combine(root, "zlink original.txt");
        File.WriteAllText(original, "");
        // So many names that they don't fit in the file's own record: NTFS lists them in others.
        var before = Enumerable.Range(0, 40).Select(i => Path.Combine(root, $"zlink with quite a long name number {i:00}.txt")).ToList();
        foreach (var link in before) Assert.True(CreateHardLink(link, original, IntPtr.Zero));
        using var v = IndexedVolume.Read(disk.Letter);
        Assert.Equal(before.Append(original).Order(StringComparer.Ordinal), Find(v, "zlink"));

        var after = Path.Combine(root, "zlink made later.txt");
        Assert.True(CreateHardLink(after, original, IntPtr.Zero));
        File.Delete(before[7]);
        File.Delete(original);
        before.RemoveAt(7);
        Assert.Equal(before.Append(after).Order(StringComparer.Ordinal), Find(v, "zlink"));

        // A junction is found by its own name; what it leads to only where it really is.
        var target = Directory.CreateDirectory(Path.Combine(root, "zjunction target")).FullName;
        File.WriteAllText(Path.Combine(target, "zjunction file.txt"), "");
        Directory.CreateSymbolicLink(Path.Combine(root, "zjunction"), target);
        Assert.Equal([Path.Combine(root, "zjunction"), target, Path.Combine(target, "zjunction file.txt")], Find(v, "zjunction"));
    }

    [Fact]
    public void LongNamesAndDeepPathsAreWhole()
    {
        if (NotHere()) return;
        var root = Folder("long");
        var deep = root;
        for (var i = 0; i < 6; i++) deep = Path.Combine(deep, new string((char)('a' + i), 200));
        Directory.CreateDirectory(@"\\?\" + deep);
        var name = "ylongest" + new string('字', 247);
        File.WriteAllText(@"\\?\" + Path.Combine(deep, name), "");
        using var v = IndexedVolume.Read(disk.Letter);
        Assert.Equal([Path.Combine(deep, name)], Find(v, "ylongest"));
    }

    [Fact]
    public void EveryFileAWalkFindsIsFoundAndNothingElse()
    {
        if (NotHere()) return;
        var root = Folder("walk");
        var random = new Random(5);
        var folders = new List<string> { root };
        for (var i = 0; i < 60; i++) folders.Add(Directory.CreateDirectory(Path.Combine(folders[random.Next(folders.Count)], $"wdir{i}")).FullName);
        for (var i = 0; i < 1500; i++) File.WriteAllText(Path.Combine(folders[random.Next(folders.Count)], $"wfile{i}.dat"), "");
        using var v = IndexedVolume.Read(disk.Letter);
        for (var i = 0; i < 1500; i += 3)
            if (Directory.EnumerateFiles(root, $"wfile{i}.dat", SearchOption.AllDirectories).FirstOrDefault() is { } f)
                if (i % 2 == 0) File.Delete(f); else File.Move(f, Path.Combine(folders[random.Next(folders.Count)], $"wfile{i} moved.dat"));
        v.CatchUp(Timeout.Infinite);
        Assert.Equal(Directory.EnumerateFiles(root, "*wfile*", SearchOption.AllDirectories).Order(StringComparer.Ordinal), v.Search("wfile", 5000, All).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ADriveThatTakesTooMuchMemoryIsRefused()
    {
        if (NotHere()) return;
        Assert.Throws<OutOfMemoryException>(() => IndexedVolume.Read(disk.Letter, maxBytes: 1 << 20));
    }

    [Fact]
    public void AJournalMadeAgainOrGoneRoundAsksForANewRead()
    {
        if (NotHere()) return;
        var root = Folder("journal");
        using (var v = IndexedVolume.Read(disk.Letter))
        {
            // More changes than the 1 MB journal holds, until Windows has dropped the oldest (when it does is up to Windows).
            using var volume = new NtfsVolume(disk.Letter);
            var seen = volume.QueryJournal()!.Value.Next;
            var clock = Stopwatch.StartNew();
            for (var i = 0; i % 500 != 0 || volume.QueryJournal()!.Value.First <= seen; i++)
            {
                Assert.True(clock.ElapsedMilliseconds < 120_000, "the journal never went round");
                var f = Path.Combine(root, $"a rather long temporary name to fill the journal with {i}.tmp");
                File.WriteAllText(f, "");
                File.Delete(f);
            }
            v.CatchUp(Timeout.Infinite);
            Assert.True(v.Stale);
        }
        using (var v = IndexedVolume.Read(disk.Letter))
        {
            disk.Journal("deletejournal", "/d");
            disk.Journal("createjournal", "m=1048576", "a=262144");
            v.CatchUp(Timeout.Infinite);
            Assert.True(v.Stale);
            Assert.False(FileIndex.Due(v, v.ReadAt)); // not again at once
            Assert.True(FileIndex.Due(v, v.ReadAt + (long)FileIndex.RetryWait.TotalMilliseconds));
            Assert.False(v.Lost);
        }
        try
        {
            disk.Journal("deletejournal", "/d");
            disk.Flush();
            using var v = IndexedVolume.Read(disk.Letter); // no journal: read, but only a new read sees changes, and none is made on the user's disk
            Assert.False(v.Followed);
            Assert.False(v.Stale);
            Assert.NotEmpty(v.Search(Path.GetFileName(root), 10, All));
            Assert.False(FileIndex.Due(v, v.ReadAt + 60_000));
            Assert.True(FileIndex.Due(v, v.ReadAt + (long)FileIndex.Reread.TotalMilliseconds));
            using var volume = new NtfsVolume(disk.Letter);
            Assert.Null(volume.QueryJournal());
        }
        finally { disk.Journal("createjournal", "m=1048576", "a=262144"); }
    }

    [Fact]
    public void AnotherDiskUnderTheSameLetterIsNotFound()
    {
        if (NotHere()) return;
        var root = Folder("serial");
        using var v = IndexedVolume.Read(disk.Letter);
        Assert.Equal([root], v.Search(Path.GetFileName(root), 10, All));
        disk.Format();
        v.CatchUp(Timeout.Infinite);
        Assert.True(v.Lost);
        Assert.Empty(v.Search(Path.GetFileName(root), 10, All));
    }

    [Fact]
    public void ADriveThatCantBeReadIsTriedAgainOnlyLater()
    {
        if (NotHere()) return;
        var rounds = 0;
        // The letter of a disk that isn't there: asked for gamemode once as a round starts and once more before a read.
        using var index = new FileIndex(() => { Interlocked.Increment(ref rounds); return false; }, () => ['B']);
        index.Sync(wanted: true, firstWait: TimeSpan.Zero);
        Until(() => Volatile.Read(ref rounds) == 2, "the first try");
        index.Poke();
        Until(() => Volatile.Read(ref rounds) >= 3, "the next round");
        Thread.Sleep(300);
        Assert.Equal(3, rounds);
    }

    [Fact]
    public void OnlyTheNumberOneTurnsItOn()
    {
        var path = @"Software\KosIndexTest-" + Guid.NewGuid().ToString("N");
        Assert.False(FileIndex.Wanted(path));
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(path);
            Assert.False(FileIndex.Wanted(path));
            foreach (var (value, on) in new (object, bool)[] { (1, true), (0, false), (2, false), ("1", false), (1L, false) })
            {
                key.SetValue("Instant", value, value is string ? Microsoft.Win32.RegistryValueKind.String : value is long ? Microsoft.Win32.RegistryValueKind.QWord : Microsoft.Win32.RegistryValueKind.DWord);
                Assert.Equal(on, FileIndex.Wanted(path));
            }
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(path, false); }
    }

    [Fact]
    public void OnlyThisPcsNtfsDrivesAreRead()
    {
        Assert.True(FileIndex.Indexed(DriveType.Fixed, () => "NTFS"));
        Assert.False(FileIndex.Indexed(DriveType.Fixed, () => "ReFS"));
        foreach (var type in new[] { DriveType.Removable, DriveType.Network, DriveType.CDRom, DriveType.Ram, DriveType.Unknown, DriveType.NoRootDirectory })
            Assert.False(FileIndex.Indexed(type, () => throw new InvalidOperationException("its format was asked"))); // a network drive may take a minute to say
        var drives = FileIndex.FixedNtfs().ToList();
        Assert.Contains(Environment.SystemDirectory[0], drives);
        if (Elevation.IsAdmin) Assert.Contains(disk.Letter, drives);
    }

    static void Until(Func<bool> done, string what)
    {
        for (var clock = Stopwatch.StartNew(); !done(); Thread.Sleep(20)) Assert.True(clock.ElapsedMilliseconds < 30_000, what);
    }

    [Fact]
    public void TheWholeIndexWaitsForGamemodeFollowsTheDiskAndGivesEverythingBack()
    {
        if (NotHere()) return;
        var root = Folder("host");
        var gamemode = true;
        var here = true;
        using var index = new FileIndex(() => gamemode, () => here ? [disk.Letter] : []);
        Assert.Null(index.State);
        index.Sync(wanted: true, firstWait: TimeSpan.Zero);
        Thread.Sleep(500);
        Assert.Equal(0, index.Search("host-", 10, All).Count); // no drive is read in gamemode
        gamemode = false;
        index.Poke();
        Until(() => !index.Reading && index.Search(Path.GetFileName(root), 10, All).SequenceEqual([root]), "read after gamemode");

        // In gamemode the thread leaves the changes where they are; a search sees what was just made all the same.
        gamemode = true;
        var names = index.State;
        var file = Path.Combine(root, "vjust made.txt");
        File.WriteAllText(file, "");
        index.Poke();
        Thread.Sleep(500);
        Assert.Equal(names, index.State);
        Assert.Equal([file], index.Search("vjust", 10, All));

        // What the one who asks may not see takes no place among the results.
        Assert.Empty(index.Search("vjust", 10, _ => false));
        File.WriteAllText(Path.Combine(root, "vjust another.txt"), "");
        Assert.Equal([Path.Combine(root, "vjust another.txt")], index.Search("vjust", 1, p => p != file));
        File.Delete(Path.Combine(root, "vjust another.txt"));

        // The disk goes away: no error, and it can go (nothing holds it).
        disk.Detach();
        try
        {
            Assert.Empty(index.Search("vjust", 10, All)); // at once, in gamemode too
            gamemode = here = false;
            index.Poke();
            Until(() => index.State == KosToolbox.Core.Text.Txt.EngStSearchReading, "the drive's names are let go");
        }
        finally { disk.Attach(); }
        Until(() => Directory.Exists(root), "the disk is back");
        here = true;
        index.Poke();
        Until(() => index.Search("vjust", 10, All).SequenceEqual([file]), "read again");

        index.Sync(wanted: false);
        Assert.Null(index.State);
        Assert.Equal(0, index.Search("vjust", 10, All).Count);
        index.Sync(wanted: true, firstWait: TimeSpan.Zero);
        Until(() => index.Search("vjust", 10, All).Count == 1, "on again");

        // A disk that fails right after it was read isn't read in full again at once.
        gamemode = true;
        disk.Detach();
        try { Assert.Empty(index.Search("vjust", 10, All)); }
        finally { disk.Attach(); }
        Until(() => Directory.Exists(root), "the disk is back again");
        gamemode = false;
        index.Poke();
        Thread.Sleep(1500);
        Assert.Empty(index.Search("vjust", 10, All));
    }

    [Fact]
    public void GamemodeThatBeginsDuringARoundStopsTheNextRead()
    {
        if (NotHere()) return;
        var root = Folder("between");
        var asked = 0;
        using var index = new FileIndex(() => Interlocked.Increment(ref asked) > 1, () => [disk.Letter]); // off when the round starts, on before its first read
        index.Sync(wanted: true, firstWait: TimeSpan.Zero);
        Until(() => Volatile.Read(ref asked) >= 2, "the round ran");
        Thread.Sleep(1000); // this small disk is read in far less
        Assert.Empty(index.Search(Path.GetFileName(root), 10, All));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string link, string file, IntPtr security);
}
