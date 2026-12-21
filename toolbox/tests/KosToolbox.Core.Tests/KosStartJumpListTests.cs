using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Start's taskbar menu, the app's jump list part (shell\start\StartCore.cpp, through KosStartCore.dll): the files' name, the
/// readers of Windows' automaticDestinations-ms (an OLE compound file with a DestList stream) and customDestinations-ms (the app's
/// own categories and tasks, as shell links), what the menu shows of them, and the rows under the lists. Every file here is built by
/// the test (never one of a real PC: they hold personal paths).
/// </summary>
public partial class KosStartCoreTests
{
    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern ulong KosStartJumpHash(string appId);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartParseAutomatic(byte[] data, int size, char[] output, int length);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartParseCustom(byte[] data, int size, char[] output, int length);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartJumpMenu(byte[] automatic, int automaticSize, byte[] custom, int customSize, int max, int explorer, char[] output, int length);

    [DllImport("KosStartCore.dll")]
    static extern int KosStartBarMenuRows(int open, int admin, int pin, int taskbar, int windows, int[] processes, int count, int[] output);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartRunAsAdmin(string appId, string exe, string kos);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartTaskbarIdPath(string appId);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartResourceTitle(string text);

    /// <summary>A title that names a resource file is read from a package, a bare name or a local fixed drive only; every way of
    /// writing a network path (as Windows reads it: mixed slashes, variables) is refused.</summary>
    [Fact]
    public void ResourceTitle_NeverFromANetworkPath()
    {
        Environment.SetEnvironmentVariable("KOS_TEST_SHARE", @"\\server\share");
        Assert.Equal(1, KosStartResourceTitle("@{Microsoft.WindowsCalculator_11.2502.2.0_x64__8wekyb3d8bbwe?ms-resource:///Resources/ScientificModeText}"));
        Assert.Equal(1, KosStartResourceTitle(@"@%SystemRoot%\system32\shell32.dll,-21787"));
        Assert.Equal(1, KosStartResourceTitle("@shell32.dll,-21787"));
        Assert.Equal(0, KosStartResourceTitle(@"@\\server\share\x.dll,-1"));
        Assert.Equal(0, KosStartResourceTitle(@"@\/server\share\x.dll,-1"));
        Assert.Equal(0, KosStartResourceTitle(@"@/\server\share\x.dll,-1"));
        Assert.Equal(0, KosStartResourceTitle("@//server/share/x.dll,-1"));
        Assert.Equal(0, KosStartResourceTitle(@"@%KOS_TEST_SHARE%\x.dll,-1"));
        Assert.Equal(0, KosStartResourceTitle(@"@\\?\UNC\server\share\x.dll,-1"));
        Assert.Equal(0, KosStartResourceTitle(@"@Q:\x.dll,-1"));   // no such drive here: not a local fixed one
        Assert.Equal(0, KosStartResourceTitle("Plain title"));
    }

    [DllImport("KosStartCore.dll")]
    static extern int KosStartStraightAlpha(byte[] bgra, int pixels);

    /// <summary>An app icon's bitmap is read as straight alpha when a color is above its alpha (a soft edge pixel as the shell gives
    /// it), else as premultiplied (every pixel valid that way); only the pixels given are looked at.</summary>
    [Fact]
    public void StraightAlpha_OnlyWhenAColorIsAboveItsAlpha()
    {
        byte[] premultiplied = [0, 0, 0, 0, 10, 20, 30, 30, 255, 255, 255, 255];
        Assert.Equal(0, KosStartStraightAlpha(premultiplied, 3));
        byte[] edge = [0, 0, 0, 0, 200, 200, 200, 40, 255, 255, 255, 255]; // light pixel, alpha 40
        Assert.Equal(1, KosStartStraightAlpha(edge, 3));
        Assert.Equal(0, KosStartStraightAlpha(edge, 1));
        byte[] onlyRed = [0, 0, 41, 40];
        Assert.Equal(1, KosStartStraightAlpha(onlyRed, 1));
    }

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartSearchEdit(char[] query, int length, ref int all, int key, char ch);

    const int Char = 0, SelectAll = 1, Back = 2, WordBack = 3, Delete = 4, Other = 5; // SearchKey

    /// <summary>Runs keys on the search box from query and selected; returns "query|selected after|what each key returned".</summary>
    static string Search(string query, bool all, params (int Key, char Ch)[] keys)
    {
        var buffer = new char[128];
        query.CopyTo(0, buffer, 0, query.Length);
        int a = all ? 1 : 0;
        var changed = keys.Select(k => KosStartSearchEdit(buffer, buffer.Length, ref a, k.Key, k.Ch)).ToArray();
        return $"{new string(buffer, 0, Array.IndexOf(buffer, '\0'))}|{a}|{string.Join(",", changed)}";
    }

    /// <summary>Ctrl+A in the search box selects the whole query (never an empty one); a typed character replaces it, Backspace,
    /// Ctrl+Backspace and Delete clear it, an arrow drops it, a control character (a key already handled) keeps it.</summary>
    [Fact]
    public void SearchEdit_CtrlA_SelectsTheWholeQuery()
    {
        Assert.Equal("|0|0", Search("", false, (SelectAll, '\x1')));
        Assert.Equal("ste|1|0", Search("ste", false, (SelectAll, '\x1')));
        Assert.Equal("x|0|0,1", Search("ste", false, (SelectAll, '\x1'), (Char, 'x')));
        Assert.Equal("|0|1", Search("ste", true, (Back, '\0')));
        Assert.Equal("|0|1", Search("two words", true, (WordBack, '\0')));
        Assert.Equal("|0|1", Search("ste", true, (Delete, '\0')));
        Assert.Equal("stex|0|0,1", Search("ste", true, (Other, '\0'), (Char, 'x')));
        Assert.Equal("ste|1|0", Search("ste", true, (Char, '\b')));
        Assert.Equal("x|0|1", Search("", true, (Char, 'x'))); // a selection left from a query cleared another way (Esc)
        // without a selection: as before Ctrl+A existed
        Assert.Equal("st|0|1", Search("ste", false, (Back, '\0')));
        Assert.Equal("two |0|1", Search("two words", false, (WordBack, '\0')));
        Assert.Equal("ste|0|0", Search("ste", false, (Delete, '\0')));
        Assert.Equal("|0|0,0", Search("", false, (Back, '\0'), (Char, '\x7f')));
        Assert.Equal(new string('a', 100) + "|0|0", Search(new string('a', 100), false, (Char, 'b')));
        Assert.Equal("b|0|1", Search(new string('a', 100), true, (Char, 'b')));
    }

    const int AppName = 8, RunAdmin = 9, TaskbarPin = 10, TaskbarUnpin = 11; // BarMenuRows' own rows (with BarRows' ones)

    static string[] Lines(Func<char[], int, int> call, out int result)
    {
        var buffer = new char[256 * 1024];
        result = call(buffer, buffer.Length);
        var text = new string(buffer, 0, Math.Max(0, Array.IndexOf(buffer, '\0')));
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    static string[] Automatic(byte[] file) => Lines((b, n) => KosStartParseAutomatic(file, file.Length, b, n), out _);
    static string[] Custom(byte[] file) => Lines((b, n) => KosStartParseCustom(file, file.Length, b, n), out _);
    static string[] Menu(byte[] automatic, byte[] custom, int max = 10, bool explorer = false) =>
        Lines((b, n) => KosStartJumpMenu(automatic, automatic.Length, custom, custom.Length, max, explorer ? 1 : 0, b, n), out _);

    // ---------- building the files ----------

    /// One DestList entry (version 3 and later: 130 bytes, the path, 4 more).
    record Dest(string Path, int Pin = -1, long Time = 1000, uint Uses = 1);

    static byte[] DestList(int version, params Dest[] entries)
    {
        var s = new MemoryStream();
        var w = new BinaryWriter(s);
        w.Write(version); w.Write(entries.Length); w.Write(entries.Count(e => e.Pin >= 0)); w.Write(0f);
        w.Write(entries.Length); w.Write(0); w.Write(1); w.Write(0);
        var fixedSize = version == 1 ? 114 : 130;
        foreach (var e in entries)
        {
            var entry = new byte[fixedSize];
            BitConverter.GetBytes(e.Time).CopyTo(entry, 100);
            BitConverter.GetBytes(e.Pin).CopyTo(entry, 108);
            if (version != 1) BitConverter.GetBytes(e.Uses).CopyTo(entry, 116);
            BitConverter.GetBytes((ushort)e.Path.Length).CopyTo(entry, fixedSize - 2);
            w.Write(entry);
            w.Write(Encoding.Unicode.GetBytes(e.Path));
            if (version != 1) w.Write(0);
        }
        return s.ToArray();
    }

    const uint EndOfChain = 0xFFFFFFFE, FreeSector = 0xFFFFFFFF, FatSector = 0xFFFFFFFD;

    /// A version 3 compound file (512-byte sectors) with one stream, DestList: in the mini stream when it is under 4096 bytes (as
    /// Windows writes small lists), else in regular sectors. Sector 0 is the FAT, 1 the directory.
    static byte[] Compound(byte[] stream, string name = "DestList")
    {
        const int sector = 512;
        var mini = stream.Length < 4096;
        var sectors = new List<byte[]>();
        var fat = new List<uint> { FatSector, EndOfChain };
        uint streamStart, rootStart = EndOfChain, miniFatStart = EndOfChain;
        long rootSize = 0;
        byte[] Chunk(byte[] data, int at, int size) { var b = new byte[size]; Array.Copy(data, at, b, 0, Math.Min(size, data.Length - at)); return b; }
        uint Chain(byte[] data)
        {
            var start = (uint)(2 + sectors.Count);
            var count = Math.Max(1, (data.Length + sector - 1) / sector);
            for (var i = 0; i < count; i++)
            {
                sectors.Add(Chunk(data, i * sector, sector));
                fat.Add(i == count - 1 ? EndOfChain : (uint)(2 + sectors.Count));
            }
            return start;
        }
        if (mini)
        {
            var miniCount = (stream.Length + 63) / 64;
            var miniFat = new byte[sector];
            for (var i = 0; i < miniFat.Length / 4; i++) BitConverter.GetBytes(i < miniCount ? (i == miniCount - 1 ? EndOfChain : (uint)(i + 1)) : FreeSector).CopyTo(miniFat, i * 4);
            miniFatStart = Chain(miniFat);
            var container = new byte[miniCount * 64];
            stream.CopyTo(container, 0);
            rootStart = Chain(container);
            rootSize = container.Length;
            streamStart = 0;
        }
        else streamStart = Chain(stream);

        var dir = new byte[sector];
        void Entry(int index, string entryName, byte type, uint start, long size)
        {
            var o = index * 128;
            Encoding.Unicode.GetBytes(entryName).CopyTo(dir, o);
            BitConverter.GetBytes((ushort)((entryName.Length + 1) * 2)).CopyTo(dir, o + 64);
            dir[o + 66] = type;
            BitConverter.GetBytes(FreeSector).CopyTo(dir, o + 68); BitConverter.GetBytes(FreeSector).CopyTo(dir, o + 72);
            BitConverter.GetBytes(index == 0 ? 1u : FreeSector).CopyTo(dir, o + 76);
            BitConverter.GetBytes(start).CopyTo(dir, o + 116);
            BitConverter.GetBytes(size).CopyTo(dir, o + 120);
        }
        Entry(0, "Root Entry", 5, rootStart, rootSize);
        Entry(1, name, 2, streamStart, stream.Length);

        var header = new byte[sector];
        new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }.CopyTo(header, 0);
        BitConverter.GetBytes((ushort)0x3E).CopyTo(header, 0x18); BitConverter.GetBytes((ushort)3).CopyTo(header, 0x1A);
        BitConverter.GetBytes((ushort)0xFFFE).CopyTo(header, 0x1C); BitConverter.GetBytes((ushort)9).CopyTo(header, 0x1E);
        BitConverter.GetBytes((ushort)6).CopyTo(header, 0x20);
        BitConverter.GetBytes(1).CopyTo(header, 0x2C); BitConverter.GetBytes(1).CopyTo(header, 0x30);
        BitConverter.GetBytes(4096).CopyTo(header, 0x38); BitConverter.GetBytes(miniFatStart).CopyTo(header, 0x3C);
        BitConverter.GetBytes(mini ? 1 : 0).CopyTo(header, 0x40); BitConverter.GetBytes(EndOfChain).CopyTo(header, 0x44);
        for (var i = 0; i < 109; i++) BitConverter.GetBytes(i == 0 ? 0u : FreeSector).CopyTo(header, 0x4C + 4 * i);

        var fatSector = new byte[sector];
        for (var i = 0; i < sector / 4; i++) BitConverter.GetBytes(i < fat.Count ? fat[i] : FreeSector).CopyTo(fatSector, i * 4);
        var file = new MemoryStream();
        file.Write(header); file.Write(fatSector); file.Write(dir);
        foreach (var s in sectors) file.Write(s);
        return file.ToArray();
    }

    static byte[] AutomaticFile(params Dest[] entries) => Compound(DestList(4, entries));

    /// A shell link (MS-SHLLINK) as an app's jump list holds one: its target in LinkInfo, a name, arguments, an icon, and a property
    /// store with the title and the separator flag when given.
    static byte[] Link(string? title = "Task", string? name = null, string target = @"C:\Apps\App.exe", string arguments = "--task", string icon = @"C:\Apps\App.exe", bool separator = false)
    {
        var s = new MemoryStream();
        var w = new BinaryWriter(s);
        const int HasLinkInfo = 0x2, HasName = 0x4, HasArguments = 0x20, HasIcon = 0x40, IsUnicode = 0x80;
        var header = new byte[0x4C];
        BitConverter.GetBytes(0x4C).CopyTo(header, 0);
        new Guid("00021401-0000-0000-C000-000000000046").ToByteArray().CopyTo(header, 4);
        BitConverter.GetBytes(HasLinkInfo | (name != null ? HasName : 0) | HasArguments | HasIcon | IsUnicode).CopyTo(header, 0x14);
        BitConverter.GetBytes(3).CopyTo(header, 0x38);
        w.Write(header);
        var path = Encoding.Default.GetBytes(target + "\0");
        w.Write(0x1C + path.Length + 1); w.Write(0x1C); w.Write(1); w.Write(0); w.Write(0x1C); w.Write(0); w.Write(0x1C + path.Length);
        w.Write(path); w.Write((byte)0);
        void Str(string text) { w.Write((ushort)text.Length); w.Write(Encoding.Unicode.GetBytes(text)); }
        if (name != null) Str(name);
        Str(arguments); Str(icon);
        var store = new MemoryStream();
        var p = new BinaryWriter(store);
        void Storage(Guid format, uint id, Action<BinaryWriter> value)
        {
            var v = new MemoryStream(); var vw = new BinaryWriter(v); value(vw);
            var body = v.ToArray();
            var valueSize = 9 + body.Length;
            p.Write(24 + valueSize + 4); p.Write(0x53505331); p.Write(format.ToByteArray());
            p.Write(valueSize); p.Write(id); p.Write((byte)0); p.Write(body); p.Write(0);
        }
        if (title != null) Storage(new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), 2, v => { v.Write((ushort)0x1F); v.Write((ushort)0); v.Write(title.Length + 1); v.Write(Encoding.Unicode.GetBytes(title + "\0")); });
        if (separator) Storage(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 6, v => { v.Write((ushort)0x0B); v.Write((ushort)0); v.Write((short)-1); v.Write((short)0); });
        p.Write(0);
        var block = store.ToArray();
        w.Write(8 + block.Length); w.Write(unchecked((int)0xA0000009)); w.Write(block);
        w.Write(0); // the terminal block
        return s.ToArray();
    }

    /// A category of a customDestinations-ms file: kind 0 the app's own (name), 1 Windows' (known), 2 tasks.
    record Category(int Kind, string Name = "", int Known = 0, byte[][]? Links = null);

    static byte[] CustomFile(params Category[] categories)
    {
        var s = new MemoryStream();
        var w = new BinaryWriter(s);
        w.Write(2); w.Write(categories.Length); w.Write(0);
        foreach (var c in categories)
        {
            w.Write(c.Kind);
            if (c.Kind == 0) { w.Write((ushort)c.Name.Length); w.Write(Encoding.Unicode.GetBytes(c.Name)); }
            if (c.Kind == 1) w.Write(c.Known);
            else
            {
                w.Write((c.Links ?? []).Length);
                foreach (var l in c.Links ?? []) { w.Write(new Guid("00021401-0000-0000-C000-000000000046").ToByteArray()); w.Write(l); }
            }
            w.Write(0xBABFFBAB);
        }
        return s.ToArray();
    }

    // ---------- the files' name ----------

    [Theory]
    [InlineData("Microsoft.Windows.Explorer", 0xf01b4d95cf55d32aUL)]                          // File Explorer's well-known one
    [InlineData(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\notepad.exe", 0x9b9cdc69c1c24e2bUL)] // Notepad (System32), as the taskbar names it
    [InlineData("com.discord.libdiscord", 0x48b9fd1a434facd6UL)]                              // an app's own explicit id
    public void JumpHash_IsTheShellsCrcOfTheIdInUpperCase(string appId, ulong expected)
    {
        Assert.Equal(expected, KosStartJumpHash(appId));
        Assert.Equal(expected, KosStartJumpHash(appId.ToLowerInvariant()));
    }

    [Fact]
    public void JumpHash_DiffersPerApp_AndAnEmptyIdIsTheCrcStart()
    {
        Assert.NotEqual(KosStartJumpHash("App.One"), KosStartJumpHash("App.Two"));
        Assert.Equal(ulong.MaxValue, KosStartJumpHash(""));
    }

    // ---------- automaticDestinations-ms ----------

    [Fact]
    public void Automatic_ReadsEachItem_PinTimeUsesAndPath_FromTheMiniStream()
    {
        var lines = Automatic(AutomaticFile(new Dest(@"C:\Docs\a.txt", -1, 500, 3), new Dest(@"C:\Docs\b.txt", 0, 900, 7)));
        Assert.Equal([@"-1	500	3	C:\Docs\a.txt", @"0	900	7	C:\Docs\b.txt"], lines);
    }

    [Fact]
    public void Automatic_APathWithAQuoteOrAControlCharacterIsLeftOut()
    {
        // The path goes quoted on the app's command line: a quote in it would add arguments of the file's choosing.
        var lines = Automatic(AutomaticFile(new Dest(@"C:\x"" --flag ""\report.docx"), new Dest("C:\\Docs\\a\tb.txt"), new Dest(@"C:\Docs\ok.txt")));
        Assert.Equal([@"-1	1000	1	C:\Docs\ok.txt"], lines);
    }

    [Fact]
    public void Automatic_ReadsALongListFromRegularSectors()
    {
        var entries = Enumerable.Range(0, 40).Select(i => new Dest($@"C:\Some\Longer\Folder\Name\document number {i:00}.txt", -1, 1000 + i)).ToArray();
        var destList = DestList(4, entries);
        Assert.True(destList.Length >= 4096); // the stream isn't in the mini stream
        var lines = Automatic(Compound(destList));
        Assert.Equal(40, lines.Length);
        Assert.EndsWith(@"document number 39.txt", lines[39]);
    }

    [Fact]
    public void Automatic_ReadsVersion1Lists()
    {
        var lines = Automatic(Compound(DestList(1, new Dest(@"C:\Old\x.txt", -1, 42))));
        Assert.Equal([@"-1	42	0	C:\Old\x.txt"], lines);
    }

    [Fact]
    public void Automatic_AFileWithoutADestListOrNotACompoundFileGivesNothing()
    {
        Assert.Empty(Automatic(Compound(DestList(4, new Dest(@"C:\a.txt")), "Other")));
        Assert.Empty(Automatic(Encoding.ASCII.GetBytes("not a compound file at all, just text that is long enough to pass for one".PadRight(1024, '.'))));
        Assert.Empty(Automatic([]));
    }

    [Fact]
    public void Automatic_ACutFileGivesNothing_AtEveryLength()
    {
        var file = AutomaticFile(new Dest(@"C:\Docs\a.txt"), new Dest(@"C:\Docs\b.txt"));
        for (var length = 0; length < file.Length; length += 7)
            Assert.Empty(Automatic(file[..length]));
    }

    [Fact]
    public void Automatic_APathLongerThanTheStreamGivesNothing()
    {
        var destList = DestList(4, new Dest(@"C:\Docs\a.txt"));
        BitConverter.GetBytes((ushort)900).CopyTo(destList, 32 + 128); // the path's length, past the end of the stream
        Assert.Empty(Automatic(Compound(destList)));
    }

    [Fact]
    public void Automatic_AHugeCountGivesNothing()
    {
        var destList = DestList(4, new Dest(@"C:\Docs\a.txt"));
        BitConverter.GetBytes(int.MaxValue).CopyTo(destList, 4);
        Assert.Empty(Automatic(Compound(destList)));
    }

    [Fact]
    public void Automatic_AStreamSizeOverTheFileOrASectorLoopGivesNothing()
    {
        var file = AutomaticFile(new Dest(@"C:\Docs\a.txt"));
        var sizeOver = (byte[])file.Clone();
        BitConverter.GetBytes((long)int.MaxValue).CopyTo(sizeOver, 1024 + 128 + 120); // DestList's directory entry: its size
        Assert.Empty(Automatic(sizeOver));

        var entries = Enumerable.Range(0, 40).Select(i => new Dest($@"C:\Some\Longer\Folder\Name\document number {i:00}.txt")).ToArray();
        var destList = DestList(4, entries);
        var loop = Compound(destList);
        var last = 2 + (destList.Length + 511) / 512 - 1; // the stream's sectors start at 2 (0 is the FAT, 1 the directory)
        BitConverter.GetBytes((uint)last).CopyTo(loop, 512 + 4 * last); // its last sector chains to itself: everything read is right, but the chain never ends
        Assert.Equal(40, Automatic(Compound(destList)).Length);
        Assert.Empty(Automatic(loop));
    }

    [Fact]
    public void Automatic_RandomBytesNeverCrash()
    {
        var random = new Random(20261220);
        var good = AutomaticFile(new Dest(@"C:\Docs\a.txt"), new Dest(@"C:\Docs\b.txt", 0));
        for (var i = 0; i < 300; i++)
        {
            var file = (byte[])good.Clone();
            for (var k = 0; k < 8; k++) file[random.Next(file.Length)] = (byte)random.Next(256);
            Automatic(file); // a result or nothing, never a crash
        }
    }

    // ---------- customDestinations-ms ----------

    [Fact]
    public void Custom_ReadsTheTasks_TitleTargetArgumentsAndIcon()
    {
        var lines = Custom(CustomFile(new Category(2, Links: [Link("New window", target: @"C:\Apps\Browser.exe", arguments: "--new-window", icon: @"C:\Apps\Browser.exe")])));
        Assert.Equal("C	2		0", lines[0]);
        var fields = lines[1].Split('\t');
        Assert.Equal(["L", "New window", @"C:\Apps\Browser.exe", "--new-window", @"C:\Apps\Browser.exe", "3", "0"], [fields[0], .. fields[3..]]);
        Assert.Equal("36", fields[1]); // the link starts after the file's header (12), the kind and count (8) and its class id (16)
    }

    [Fact]
    public void Custom_ALinkWithoutATitleUsesItsName_AndSeparatorsAreMarked()
    {
        var lines = Custom(CustomFile(new Category(2, Links: [Link(title: null, name: "From the name"), Link(separator: true)])));
        Assert.Equal("From the name", lines[1].Split('\t')[3]);
        Assert.Equal("1", lines[2].Split('\t')[^1]);
    }

    [Fact]
    public void Custom_ReadsTheAppsOwnCategoryAndWindowsKnownOne()
    {
        var lines = Custom(CustomFile(new Category(0, "Most visited", Links: [Link("Site")]), new Category(1, Known: 1)));
        Assert.Equal(["C	0	Most visited	0", "C	1		1"], lines.Where(l => l.StartsWith('C')).ToArray());
    }

    [Fact]
    public void Custom_ACategoryThatDoesntAddUpIsLeftOut_WithWhatFollows_TheOnesBeforeStay()
    {
        var good = CustomFile(new Category(2, Links: [Link("One")]));
        var file = CustomFile(new Category(2, Links: [Link("One")]), new Category(0, "Bad", Links: [Link("Two")]), new Category(2, Links: [Link("Three")]));
        var broken = (byte[])file.Clone();
        BitConverter.GetBytes(0x12345678).CopyTo(broken, good.Length + 4 + 2 + 6 + 4); // the second category's link: another class id
        Assert.Equal(["C	2		0"], Custom(broken).Where(l => l.StartsWith('C')).ToArray());
    }

    [Fact]
    public void Custom_AHugeLinkCountOrAWrongFooterGivesNothingForThatCategory()
    {
        var huge = CustomFile(new Category(2, Links: [Link("One")]));
        BitConverter.GetBytes(int.MaxValue).CopyTo(huge, 16);
        Assert.Empty(Custom(huge));
        var footer = CustomFile(new Category(2, Links: [Link("One")]));
        footer[^1] ^= 0xFF;
        Assert.Empty(Custom(footer));
    }

    [Fact]
    public void Custom_ACutFileGivesNoCut_Category_AtEveryLength()
    {
        var file = CustomFile(new Category(2, Links: [Link("One"), Link("Two")]));
        for (var length = 0; length < file.Length; length += 5)
            Assert.Empty(Custom(file[..length]));
        Assert.Single(Custom(file), l => l.StartsWith('C'));
    }

    [Fact]
    public void Custom_ALinkLengthPastTheEndGivesNothing()
    {
        var file = CustomFile(new Category(2, Links: [Link("One")]));
        BitConverter.GetBytes(0x7FFFFFF0).CopyTo(file, 36 + 0x4C); // the LinkInfo's size
        Assert.Empty(Custom(file));
    }

    [Fact]
    public void Custom_RandomBytesNeverCrash()
    {
        var random = new Random(1220);
        var good = CustomFile(new Category(0, "Mine", Links: [Link("A")]), new Category(2, Links: [Link("B"), Link("C", separator: true)]));
        for (var i = 0; i < 300; i++)
        {
            var file = (byte[])good.Clone();
            for (var k = 0; k < 8; k++) file[random.Next(file.Length)] = (byte)random.Next(256);
            Custom(file);
        }
    }

    // ---------- what the menu shows of them ----------

    [Fact]
    public void Menu_PinnedFirstInTheirOrder_ThenRecentByTime_PinnedNotRepeated()
    {
        var lines = Menu(AutomaticFile(new Dest(@"C:\old.txt", -1, 100), new Dest(@"C:\pin2.txt", 1, 50), new Dest(@"C:\new.txt", -1, 300), new Dest(@"C:\pin1.txt", 0, 10)), []);
        Assert.Equal(["R", @"P	C:\pin1.txt", @"P	C:\pin2.txt", @"L	C:\new.txt", @"L	C:\old.txt"], lines);
    }

    [Fact]
    public void Menu_FrequentWhenTheAppAskedForIt_OrForExplorer_ByUses()
    {
        var automatic = AutomaticFile(new Dest(@"C:\a", -1, 300, 1), new Dest(@"C:\b", -1, 100, 9));
        Assert.Equal(["F", @"L	C:\b", @"L	C:\a"], Menu(automatic, CustomFile(new Category(1, Known: 1))));
        Assert.Equal(["F", @"L	C:\b", @"L	C:\a"], Menu(automatic, [], explorer: true));
        Assert.Equal(["R", @"L	C:\a", @"L	C:\b"], Menu(automatic, CustomFile(new Category(1, Known: 2))));
    }

    [Fact]
    public void Menu_ShowsAtMostWindowsNumberOfItemsPerList()
    {
        var automatic = AutomaticFile(Enumerable.Range(0, 15).Select(i => new Dest($@"C:\f{i}.txt", -1, i)).ToArray());
        var custom = CustomFile(new Category(0, "Mine", Links: Enumerable.Range(0, 15).Select(i => Link($"Item {i}")).ToArray()));
        var lines = Menu(automatic, custom, max: 4);
        Assert.Equal(4, lines.Count(l => l.StartsWith("L\t")));
        Assert.Equal(4, lines.Count(l => l.StartsWith("I\t")));
        Assert.Equal(@"L	C:\f14.txt", lines.First(l => l.StartsWith("L\t")));
    }

    [Fact]
    public void Menu_TheAppsCategoriesAndTasks_EmptyOnesLeftOut_NoSeparatorAtTheEnd()
    {
        var custom = CustomFile(new Category(0, "Empty"), new Category(0, "Mine", Links: [Link("Site")]), new Category(2, Links: [Link("New window"), Link(separator: true), Link("Private"), Link(separator: true)]));
        Assert.Equal(["R", "C	Mine", "I	Site", "T	New window", "S	Task", "T	Private"], Menu([], custom));
    }

    [Fact]
    public void Menu_NoFilesNoItems()
    {
        Assert.Equal(["R"], Menu([], []));
        Assert.Equal(["R"], Menu(AutomaticFile(), CustomFile()));
    }

    // ---------- the rows under the lists ----------

    static int[] MenuRows(bool open, bool admin, int pin, int taskbar, int windows, params int[] processes)
    {
        var output = new int[16];
        return output[..KosStartBarMenuRows(open ? 1 : 0, admin ? 1 : 0, pin, taskbar, windows, processes, processes.Length, output)];
    }

    [Fact]
    public void MenuRows_AProgramFile_NameAdminPinsCloseAndEnd_InWindowsOrder()
    {
        Assert.Equal([AppName, RunAdmin, Pin, TaskbarPin, Close, EndTask], MenuRows(true, true, PinRow, 1, 1, Allowed));
        Assert.Equal([AppName, RunAdmin, Unpin, TaskbarUnpin, CloseAll, EndTask], MenuRows(true, true, UnpinRow, 2, 3, Allowed, Denied));
    }

    [Fact]
    public void MenuRows_APackagedOrKosApp_HasNoRunAsAdministrator()
    {
        Assert.Equal(0, KosStartRunAsAdmin("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", @"C:\Program Files\WindowsApps\Calc\Calculator.exe", @"C:\Program Files\KOS"));
        Assert.Equal(0, KosStartRunAsAdmin(@"C:\Program Files\KOS\toolbox\KosToolbox.exe", @"C:\Program Files\KOS\toolbox\KosToolbox.exe", @"C:\Program Files\KOS"));
        Assert.Equal(0, KosStartRunAsAdmin("Some.App", "", @"C:\Program Files\KOS"));
        Assert.Equal(0, KosStartRunAsAdmin("Some.App", @"C:\Apps\readme.txt", @"C:\Program Files\KOS"));
        Assert.Equal(1, KosStartRunAsAdmin(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\notepad.exe", @"C:\Windows\System32\notepad.exe", @"C:\Program Files\KOS"));
        Assert.Equal(1, KosStartRunAsAdmin("Some.App", @"C:\Program Files\KOSMOS\App.EXE", @"C:\Program Files\KOS")); // a folder only named alike
        Assert.Equal([AppName, Unpin, Close], MenuRows(true, false, UnpinRow, 0, 1, Kos));
    }

    /// <summary>Pin to the taskbar: an id that isn't the Start menu's item is pinned as a program only when the id itself is the
    /// program's path; an app id that names no program is never pinned through one of its windows' program (another button).</summary>
    [Theory]
    [InlineData(@"C:\Users\Someone\AppData\Roaming\Spotify\Spotify.exe", 1)]
    [InlineData(@"C:\Tools\Tool.EXE", 1)]
    [InlineData(@"\\server\share\Tool.exe", 0)]      // a network path: never reached from Explorer
    [InlineData(@"\\?\C:\Tools\Tool.exe", 0)]
    [InlineData(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\notepad.exe", 2)]
    [InlineData(@"{6D809377-6AF0-444B-8957-A3773F02200E}\obs-studio\bin\64bit\obs64.exe", 2)]
    [InlineData("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", 0)]
    [InlineData("com.squirrel.Discord.Discord", 0)]
    [InlineData("Some.App.exe", 0)]                   // ends like a program, names none
    [InlineData(@"C:\Apps\readme.txt", 0)]
    [InlineData(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}notepad.exe", 0)] // no separator after the folder
    [InlineData(@"C:notepad.exe", 0)]                 // relative to a drive's current folder
    [InlineData("", 0)]
    public void TaskbarIdPath_OnlyAnIdThatIsAProgramsPath(string appId, int expected)
    {
        Assert.Equal(expected, KosStartTaskbarIdPath(appId));
        Assert.Equal(0, KosStartTaskbarIdPath(@"C:\" + new string('a', 300) + ".exe")); // longer than a path can be
    }

    [Fact]
    public void MenuRows_APinnedAppThatIsntOpen_HasNoCloseOrEndTask()
    {
        Assert.Equal([AppName, RunAdmin, Unpin, TaskbarUnpin], MenuRows(true, true, UnpinRow, 2, 0));
        Assert.DoesNotContain(NoWindows, MenuRows(true, false, PinRow, 0, 0));
    }

    [Fact]
    public void MenuRows_RowsThatCantBeShownAreLeftOut()
    {
        Assert.Equal([PinFull, Close], MenuRows(false, false, FullRow, 0, 1, Explorer)); // nothing to start it with, Explorer didn't say about the taskbar
        Assert.Empty(MenuRows(false, false, NoPinRow, 0, 0));
        Assert.Empty(MenuRows(false, false, NoPinRow, 7, 0)); // an unknown taskbar state is no row
    }
}
