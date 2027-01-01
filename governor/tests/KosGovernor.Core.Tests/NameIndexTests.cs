using System.Text;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The file index's names in memory, with no disk: what is stored, found, changed and put back together.</summary>
public class NameIndexTests
{
    static string[] Found(NameIndex index, string text)
    {
        var count = index.Search(text);
        var found = new List<string>();
        for (var s = index.Next(0); s >= 0; s = index.Next(s + 1)) found.Add(index.PathOf(s) ?? "?");
        Assert.Equal(count, found.Count);
        return found.ToArray();
    }
    static List<(int, string, bool)> Names(params (int, string, bool)[] names) => names.ToList();

    [Theory]
    [InlineData("relatorio", true)]
    [InlineData("RELATÓRIO", true)]
    [InlineData("relato\u0301rio", true)] // the accent as a character of its own
    [InlineData("tório f", true)]
    [InlineData(".pdf", true)]
    [InlineData("relatorios", false)]
    [InlineData("relat0rio", false)]
    [InlineData("", false)]
    [InlineData("a\u0001", false)]
    [InlineData("\0", false)]
    public void ANameIsFoundWhateverItsCaseAndAccents(string text, bool found)
    {
        using var index = new NameIndex();
        index.Add(30, NameIndex.Root, "Relatório Final.PDF", false);
        index.Add(31, NameIndex.Root, "other.txt", false);
        Assert.Equal(found ? [@"\Relatório Final.PDF"] : [], Found(index, text));
    }

    [Fact]
    public void BytesThatOnlyLookLikeALetterDontMatch()
    {
        using var index = new NameIndex();
        index.Add(30, NameIndex.Root, "a@b[c", false); // |0x20 makes ` and { of @ and [
        Assert.Empty(Found(index, "a`b"));
        Assert.Empty(Found(index, "b{c"));
        Assert.Equal([@"\a@b[c"], Found(index, "A@B["));
    }

    [Fact]
    public void AnyNtfsNameComesBackExactly()
    {
        var longest = new string('ç', 255);
        string[] names = ["日本語 レポート.txt", "Привет.doc", "😀 smile", "lone \uD83D half", longest, "ŁÓDŹ", "İstanbul", new string('字', 255)];
        using var index = new NameIndex();
        for (var i = 0; i < names.Length; i++) Assert.True(index.Add(40 + i, NameIndex.Root, names[i], false));
        foreach (var name in names) Assert.Equal(["\\" + name], Found(index, name));
        Assert.Equal([@"\Привет.doc"], Found(index, "ПРИВЕТ"));
        Assert.Equal(["\\" + longest], Found(index, new string('C', 255)));
        Assert.False(index.Add(60, NameIndex.Root, "bad\u0001name", false));
    }

    [Fact]
    public void ARenamedFolderMovesEverythingInItAndALinkHasEachOfItsPaths()
    {
        using var index = new NameIndex();
        index.Add(50, 40, "deep.txt", false); // a file may come before the folders it is in
        index.Add(40, 30, "inner", true);
        index.Add(30, NameIndex.Root, "Old", true);
        index.Add(30 + 1, NameIndex.Root, "Else", true);
        Assert.Equal([@"\Old\inner\deep.txt"], Found(index, "deep"));

        index.Set(30, Names((NameIndex.Root, "New", true)));
        Assert.Equal([@"\New\inner\deep.txt"], Found(index, "deep"));
        Assert.Empty(Found(index, "old"));

        index.Set(50, Names((40, "deep.txt", false), (31, "deep link.txt", false)));
        Assert.Equal([@"\Else\deep link.txt", @"\New\inner\deep.txt"], Found(index, "deep").Order());

        index.Set(40, []);
        Assert.Equal(["?", @"\Else\deep link.txt"], Found(index, "deep").Order()); // its folder is gone: no path, so nobody shows it
        index.Set(50, []);
        Assert.Empty(Found(index, "deep"));
        Assert.Equal(2, index.Count);
    }

    [Fact]
    public void ALoopOfFoldersHasNoPath()
    {
        using var index = new NameIndex();
        index.Add(30, 31, "a", true);
        index.Add(31, 30, "b", true);
        Assert.Equal(["?"], Found(index, "a"));
    }

    [Fact]
    public void ARecordNumberNoTableHasDoesntTakeTheMemory()
    {
        using var index = new NameIndex(64 << 20);
        Assert.Throws<OutOfMemoryException>(() => index.Add(0x3FFFFFFF, NameIndex.Root, "x", false));
        Assert.True(index.Bytes < 64 << 20);
    }

    [Fact]
    public void AFullIndexCanStillBeSearched()
    {
        using var index = new NameIndex(8 << 20);
        Assert.Throws<OutOfMemoryException>(() => { for (var i = 100; i < 10_000_000; i++) index.Add(i, NameIndex.Root, $"file {i}", false); });
        Assert.Equal([@"\file 777"], Found(index, "file 777").Take(1));
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData(@"a\b")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    public void ANameThatIsNoPartOfAPathIsLeftOut(string name)
    {
        using var index = new NameIndex();
        Assert.False(index.Add(50, NameIndex.Root, name, false));
        Assert.True(index.Add(51, NameIndex.Root, "..a.", false));
    }

    [Fact]
    public void APathEndsAtSoManyFolders()
    {
        using var index = new NameIndex();
        index.Add(100, NameIndex.Root, "d", true);
        for (var i = 1; i <= NameIndex.MaxDepth; i++) index.Add(100 + i, 99 + i, i == NameIndex.MaxDepth ? "too deep" : i == NameIndex.MaxDepth - 1 ? "deepest" : "d", true);
        Assert.EndsWith(@"\deepest", Found(index, "deepest").Single());
        Assert.Equal(["?"], Found(index, "too deep"));
    }

    [Fact]
    public void TypingOnFindsTheSameAsANewSearchAndSeesWhatWasAddedMeanwhile()
    {
        using var typed = new NameIndex();
        for (var i = 0; i < 5000; i++) typed.Add(100 + i, NameIndex.Root, $"{i} {(i % 70 == 0 ? "report" : "reply")} {i % 13}.txt", false);
        var word = "report 1"; // few enough from "repo" on that only those are looked at again
        for (var n = 1; n <= word.Length; n++)
        {
            if (n == 4) typed.Set(100, []);                                                    // "0 report 0.txt" deleted between two keys
            if (n == 5) typed.Set(9000, Names((NameIndex.Root, "a new REPORT 1.txt", false))); // and one made
            var narrowed = Found(typed, word[..n]);
            typed.EndSearch();
            Assert.Equal(Found(typed, word[..n]), narrowed);
            Found(typed, word[..n]);
        }
        Assert.Contains(@"\a new REPORT 1.txt", Found(typed, word));
        Assert.Equal(5000, Found(typed, "re").Length); // back to a shorter text: everything again
    }

    [Fact]
    public void ClosingTheHolesKeepsEveryNameAndPath()
    {
        using var index = new NameIndex();
        index.Add(30, NameIndex.Root, "Folder", true);
        for (var i = 0; i < 1000; i++) index.Add(100 + i, 30, $"file{i}é", false);
        for (var i = 0; i < 1000; i++) if (i % 3 != 0) index.Set(100 + i, []);
        index.Set(100, Names((30, "file0é", false), (NameIndex.Root, "file0 link", false)));
        var before = Found(index, "file").Order().ToArray();
        index.Search("fil");
        index.Compact();
        Assert.Equal(before, Found(index, "file").Order());
        Assert.Equal(335 + 1, index.Count);
        index.Set(103, []);
        Assert.Equal(before.Length - 1, Found(index, "file").Length);
    }

    [Fact]
    public void FilesMadeAndDeletedAllDayDontMakeItGrow()
    {
        using var index = new NameIndex();
        index.Add(30, NameIndex.Root, "keep", false);
        for (var i = 0; i < 400_000; i++)
        {
            index.Set(31, Names((NameIndex.Root, $"temporary file {i}.tmp", false)));
            index.Set(31, []);
        }
        Assert.Equal([@"\keep"], Found(index, "keep"));
        Assert.True(index.Bytes < 6 << 20, $"{index.Bytes} bytes");
    }

    [Fact]
    public void MatchesAcrossManyNamesAreTheOnesAPlainSearchFinds()
    {
        var random = new Random(7);
        var names = Enumerable.Range(0, 150_000) // enough of them for the search to be shared by threads
            .Select(_ => string.Concat(Enumerable.Range(0, random.Next(1, 30)).Select(_ => "abAB.@é_"[random.Next(8)]))).ToArray();
        using var index = new NameIndex();
        for (var i = 0; i < names.Length; i++) index.Add(30 + i, NameIndex.Root, names[i], false);
        foreach (var text in new[] { "a", "ab", "b.a", "e", "aé", "@_", "abab", "aaaaa", "_ab.@" })
        {
            string Plain(string s) => s.ToLowerInvariant().Replace('é', 'e');
            Assert.Equal(names.Where(n => Plain(n).Contains(Plain(text), StringComparison.Ordinal)).Select(n => "\\" + n), Found(index, text));
        }
    }

    // ---------- the names in one MFT record ----------

    static byte[] Attribute(uint type, byte[] content, bool resident = true)
    {
        var a = new byte[(24 + content.Length + 7) / 8 * 8];
        BitConverter.GetBytes(type).CopyTo(a, 0);
        BitConverter.GetBytes(a.Length).CopyTo(a, 4);
        a[8] = (byte)(resident ? 0 : 1);
        BitConverter.GetBytes(content.Length).CopyTo(a, 0x10);
        BitConverter.GetBytes((ushort)24).CopyTo(a, 0x14);
        content.CopyTo(a, 24);
        return a;
    }

    static byte[] FileName(int parent, string name, byte space, bool folder = false)
    {
        var c = new byte[0x42 + name.Length * 2];
        BitConverter.GetBytes((long)parent | 7L << 48).CopyTo(c, 0); // with the folder's sequence number above it
        BitConverter.GetBytes(folder ? 0x10000000u : 0).CopyTo(c, 0x38);
        (c[0x40], c[0x41]) = ((byte)name.Length, space);
        Encoding.Unicode.GetBytes(name).CopyTo(c, 0x42);
        return Attribute(0x30, c);
    }

    static byte[] ListEntry(uint type, int record)
    {
        var e = new byte[32];
        BitConverter.GetBytes(type).CopyTo(e, 0);
        BitConverter.GetBytes((ushort)32).CopyTo(e, 4);
        BitConverter.GetBytes((long)record | 3L << 48).CopyTo(e, 16);
        return e;
    }

    static byte[] Record(int number, params byte[][] attributes)
    {
        var r = new byte[1024];
        BitConverter.GetBytes((ushort)0x38).CopyTo(r, 0x14);
        BitConverter.GetBytes(number).CopyTo(r, 0x2C);
        var at = 0x38;
        foreach (var a in attributes) { a.CopyTo(r, at); at += a.Length; }
        BitConverter.GetBytes(0xFFFFFFFFu).CopyTo(r, at);
        return r;
    }

    static (bool Complete, List<(int, string, bool)> Names, List<int> Others) Read(byte[] record)
    {
        var (names, others) = (new List<(int, string, bool)>(), new List<int>());
        return (NtfsVolume.Names(record, (p, n, f) => names.Add((p, n.ToString(), f)), others), names, others);
    }

    [Fact]
    public void ARecordGivesItsLongNamesAndWhereTheOthersAre()
    {
        var list = ListEntry(0x30, 77).Concat(ListEntry(0x30, 900)).Concat(ListEntry(0x80, 901)).Concat(ListEntry(0x30, 900)).ToArray();
        var (complete, names, others) = Read(Record(77, Attribute(0x20, list), FileName(31, "LONGNA~1.TXT", 2), FileName(31, "long name.txt", 1), FileName(32, "link", 0)));
        Assert.True(complete);
        Assert.Equal([(31, "long name.txt", false), (32, "link", false)], names);
        Assert.Equal([900], others);
        Assert.Equal([(5, "Folder", true)], Read(Record(78, FileName(5, "Folder", 3, folder: true))).Names);
        Assert.False(Read(Record(79, Attribute(0x20, new byte[48], resident: false))).Complete);
    }

    [Fact]
    public void ABrokenRecordIsReadWithoutGoingOutsideIt()
    {
        var random = new Random(3);
        var good = Record(77, Attribute(0x20, ListEntry(0x30, 900)), FileName(31, "long name.txt", 1), FileName(32, "link", 0));
        for (var i = 0; i < 20_000; i++)
        {
            var bad = (byte[])good.Clone();
            for (var n = 0; n < 4; n++) bad[random.Next(0x14, 0x140)] = (byte)random.Next(256);
            Read(bad); // no exception
        }
        Read([]);
        Read(new byte[0x30]);
    }
}
