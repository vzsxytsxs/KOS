using System.Buffers.Binary;
using System.Runtime.InteropServices;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Bar (phase 19 item 11): the engine's block (<see cref="BarChannel"/>) read back by KosBar's own parser, the parser refusing
/// anything off, the widget's placement and settings (shell\bar\BarCore.cpp through shell\bin\KosBarCore.dll, built by
/// shell\build.cmd; a missing DLL fails, it is never skipped), and the section only SYSTEM and administrators may open.
/// </summary>
public sealed class BarTests
{
    static readonly string Dll = FindDll();

    static string FindDll([System.Runtime.CompilerServices.CallerFilePath] string self = "")
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(self) ?? "" })
            for (var dir = start.Length == 0 ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "shell", "bar", "BarCore.cpp"))) return Path.Combine(dir.FullName, "shell", "bin", "KosBarCore.dll");
        throw new Xunit.Sdk.XunitException("shell\\ was not found above " + AppContext.BaseDirectory + " or " + self);
    }

    static BarTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string D = "KosBarCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosBarParse(byte[] data, int length, char[] output, int outLength);
    [DllImport(D)] static extern int KosBarPlaceX(int[] bar, int[] tray, int[] tasks, int[] taken, int takenCount, int width, int where, int centred, int gap);
    [DllImport(D)] static extern void KosBarSettings(long parts, long allMonitors, long where, long backdrop, long cpuDrawing, int[] output);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosBarPackagedAppId(string? id);
    [DllImport(D)] static extern int KosBarClassicRoom(int width, int left, int right);
    [DllImport(D)] static extern int KosBarRuns(uint[] targets, int count, int[] output);
    [DllImport(D)] static extern uint KosBarReadSpot(long value);
    [DllImport(D)] static extern int KosBarSpotX(long spot, int lo, int hi, int width, int dpi);
    [DllImport(D)] static extern uint KosBarSpotAt(int x, int lo, int hi, int width, int dpi);
    [DllImport(D)] static extern int KosBarShownButton(int state, int role, int left, int top, int width, int height, int[] box);
    [DllImport(D)] static extern int KosBarArrangeClassic(int lo, int hi, int[] blocked, int blockedCount, int[] parts, int count, int gap, int between, int[] output, int[] buttons);
    [DllImport(D)] static extern void KosBarArrange(int lo, int hi, int[] blocked, int blockedCount, int[] parts, int count, int gap, int between, int[] output);
    [DllImport(D)] static extern void KosBarPlaceOrder(uint[] spots, int count, int held, int[] output);
    [DllImport(D)] static extern void KosBarPackEnd(int end, int left, int[] widths, int count, int between, int[] output);
    [DllImport(D)] static extern void KosBarTasksRun(int[] bar, int[] start, int[] buttons, int centred, int[] output);
    [DllImport(D)] static extern uint KosBarClassicTurn(int x, int width, int lo, int hi, int left, int held);
    [DllImport(D)] static extern uint KosBarDropKeeps(int[] before, int[] now, int count, int held, int classic);
    [DllImport(D)] static extern int KosBarDragStep(int wanted, int last, int width, int lo, int hi, int[] others, int count, int speed, int fast, int[] output);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosBarPlayerWindow(string? app, string? windowId, string? processId, string? image);
    [DllImport(D)] static extern uint KosBarLayout(long value, int allLeft);
    [DllImport(D)] static extern uint KosBarMovePart(uint packed, uint part, int left, uint before);
    [DllImport(D)] static extern int KosBarDropAt(int x, int split, int[] shown, int count, uint dragged);
    [DllImport(D)] static extern int KosBarPlaceLeft(int[] bar, int[] tray, int[] tasks, int[] taken, int takenCount, int width, int centred, int gap, int rightX);

    static (bool Ok, string Text) Parse(byte[] block, int? length = null)
    {
        var output = new char[4096];
        var ok = KosBarParse(block, length ?? block.Length, output, output.Length) == 1;
        return (ok, new string(output, 0, Array.IndexOf(output, '\0')));
    }

    static readonly BarChannel.Battery Viper = new(0x1532_00A6, 72, true, false, false, TrayGlyph.Mouse, 15, "Viper Ultimate");
    static readonly BarChannel.Battery Headset = new(0x1038_12AD, 9, false, false, true, TrayGlyph.Headset, 15, "Arctis Nova");

    [Fact]
    public void TheEnginesBlockReadsBackAsMeant()
    {
        var (ok, text) = Parse(BarChannel.Block(6, 123456, 41, 63, 58, [Viper, Headset]));
        Assert.True(ok, text);
        Assert.Equal($"gpu=41;gpuTemp=63;cpuTemp=58;written=123456;n=2|{0x1532_00A6},72,1,1,15,Viper Ultimate|{0x1038_12AD},9,4,2,15,Arctis Nova", text);
        Assert.Equal(776, BarChannel.BlockBytes); // BarCore.h's static_assert
    }

    [Fact]
    public void TheEngineNeverWritesABlockKosBarRefuses()
    {
        var random = new Random(19);
        string Wild() => new(Enumerable.Range(0, random.Next(0, 80)).Select(_ => (char)random.Next(0, 0xFFFF)).ToArray());
        for (var i = 0; i < 2000; i++)
        {
            var batteries = Enumerable.Range(0, random.Next(0, 12)).Select(_ => new BarChannel.Battery((uint)random.Next(), random.Next(-50, 200),
                random.Next(2) == 0, random.Next(2) == 0, random.Next(2) == 0, (TrayGlyph)random.Next(0, 5), random.Next(-5, 300), Wild())).ToList();
            var block = BarChannel.Block((uint)random.Next(), (ulong)random.NextInt64(), random.Next(-9, 200), random.Next(-9, 300), random.Next(-9, 300), batteries);
            var (ok, why) = Parse(block);
            Assert.True(ok, $"round {i}: {why}");
        }
    }

    [Fact]
    public void ANameLosesControlCharactersAndFitsTheField()
    {
        Assert.Equal("Viper Ultimate", BarChannel.Name("Vi\u0007per\u0085 Ultimate\n"));
        Assert.Equal(BarChannel.NameChars - 1, BarChannel.Name(new string('x', 200)).Length);
        var emoji = new string('x', BarChannel.NameChars - 2) + "\U0001F5B1"; // a surrogate pair across the cut: dropped whole
        Assert.Equal(new string('x', BarChannel.NameChars - 2), BarChannel.Name(emoji));
        Assert.Equal("", BarChannel.Name(null));
    }

    public static IEnumerable<object[]> Broken()
    {
        yield return [(Action<byte[]>)(b => b[0] ^= 1), "not a KOS Bar block"];
        yield return [(Action<byte[]>)(b => b[4] = 2), "another version"];
        yield return [(Action<byte[]>)(b => b[8] = 0), "wrong size"];
        yield return [(Action<byte[]>)(b => b[12] |= 1), "being written"];
        yield return [(Action<byte[]>)(b => b[36] = 9), "too many devices"];
        yield return [(Action<byte[]>)(b => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(24), 101)), "reading out of range"];
        yield return [(Action<byte[]>)(b => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(32), -2)), "reading out of range"];
        yield return [(Action<byte[]>)(b => BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(44), 101)), "device out of range"];
        yield return [(Action<byte[]>)(b => b[46] = 8), "device out of range"];
        yield return [(Action<byte[]>)(b => b[47] = 5), "device out of range"];
        yield return [(Action<byte[]>)(b => b[48] = 101), "device out of range"];
        yield return [(Action<byte[]>)(b => b[52] = 0x07), "control character in a name"];
        yield return [(Action<byte[]>)(b => { for (var i = 52; i < 52 + 80; i += 2) b[i] = (byte)'a'; }), "name not terminated"];
    }

    [Theory]
    [MemberData(nameof(Broken))]
    public void ABlockWithAnythingOffIsRefusedWhole(Action<byte[]> breakIt, string why)
    {
        var block = BarChannel.Block(2, 1, 10, 50, 50, [Viper]);
        breakIt(block);
        Assert.Equal((false, why), Parse(block));
    }

    [Fact]
    public void ShortOrRandomBytesNeverPass()
    {
        var good = BarChannel.Block(2, 1, 10, 50, 50, [Viper]);
        Assert.Equal((false, "too short"), Parse(good, good.Length - 1));
        var random = new Random(1919);
        for (var i = 0; i < 20000; i++)
        {
            var bytes = new byte[random.Next(0, 1200)];
            random.NextBytes(bytes);
            if (i % 2 == 0 && bytes.Length >= 16) good.AsSpan(0, 12).CopyTo(bytes); // a right header, the rest noise
            Parse(bytes); // never crashes; noise with a right header may only pass if every field is in range
        }
        var noise = new byte[776];
        random.NextBytes(noise);
        Assert.False(Parse(noise).Ok);
    }

    static int[] Box(int l, int t, int r, int b) => [l, t, r, b];
    const int NoRoom = int.MinValue;

    [Theory]
    // bar 0..1024, tray from 846; widget 100 wide, gap 4
    [InlineData(55, 187, 0, 0, 0, 0, 742)]          // left-aligned icons (the VM): right against the tray
    [InlineData(418, 605, 0, 1, 0, 0, 742)]         // centred icons: the same
    [InlineData(55, 800, 0, 0, 0, 0, NoRoom)]       // the icons reach the tray: not shown
    [InlineData(55, 187, 0, 0, 700, 846, 596)]      // another program's window by the tray: beside it
    [InlineData(418, 605, 1, 1, 0, 0, 4)]           // the left edge, with centred icons
    [InlineData(55, 187, 1, 0, 0, 0, 742)]          // the left edge without centred icons: near the tray
    [InlineData(60, 605, 1, 1, 0, 0, NoRoom)]       // the left edge but the centred icons start too far left
    public void TheWidgetGoesBesideTheTrayOrAtTheLeftEdgeNeverOverButtons(int tasksLeft, int tasksRight, int leftEdge, int centred, int takenLeft, int takenRight, int x)
    {
        int[] taken = takenRight > 0 ? Box(takenLeft, 720, takenRight, 768) : [];
        Assert.Equal(x, KosBarPlaceX(Box(0, 720, 1024, 768), Box(846, 720, 1024, 768), Box(tasksLeft, 720, tasksRight, 768), taken, taken.Length / 4, 100, leftEdge, centred, 4));
    }

    [Fact]
    public void AVerticalTaskbarNeverHasIt() =>
        Assert.Equal(NoRoom, KosBarPlaceX(Box(0, 0, 48, 1080), Box(0, 900, 48, 1080), Box(0, 0, 48, 400), [], 0, 40, 0, 0, 4));

    [Theory]
    [InlineData(-1, -1, -1, -1, -1, 1 | 2 | 4 | 32, 1, 0, 0, 0)] // nothing written: the defaults
    [InlineData(63, 0, 1, 1, 1, 63, 0, 1, 1, 1)]
    [InlineData(-1, -1, -1, -1, 0, 1 | 2 | 4 | 32, 1, 0, 0, 0)]
    [InlineData(64, 2, 2, -5, 2, 1 | 2 | 4 | 32, 1, 0, 0, 0)] // out of range: the defaults again
    public void SettingsOutOfRangeFallBack(long parts, long all, long where, long backdrop, long cpuDrawing, int show, int allMonitors, int leftEdge, int withBackdrop, int byCpu)
    {
        var output = new int[5];
        KosBarSettings(parts, all, where, backdrop, cpuDrawing, output);
        Assert.Equal(new[] { show, allMonitors, leftEdge, withBackdrop, byCpu }, output);
        Assert.Equal(byCpu == 1, BarHost.Enabled(cpuDrawing < 0 ? null : (int)cpuDrawing)); // the engine starts it again on the same reading
        Assert.Equal((uint)show, BarHost.Parts(parts < 0 ? null : (int)parts)); // the engine reads the parts the same way
    }

    // ---- the order of the parts and their side (the user drags a part on the taskbar; KosBar keeps it under "Layout") ----
    const uint Music = 1, Cpu = 2, Memory = 4, Gpu = 8, Temps = 16, Devices = 32;

    [Theory] // one hex digit per part in the order shown (1 = music ... 6 = devices), plus 8 when on the left
    [InlineData(-1L, 0, 0x654321u)]            // nothing written: the default order, everything on the right
    [InlineData(-1L, 1, 0xEDCBA9u)]            // nothing written and the older "Place" asked for the left edge: everything on the left
    [InlineData(0x123456L, 0, 0x123456u)]      // a written order is kept
    [InlineData(0x1A3C5EL, 1, 0x1A3C5Eu)]      // with its sides, whatever the older value says
    [InlineData(0x654322L, 0, 0x654321u)]      // a part twice: the default
    [InlineData(0x65432AL, 1, 0xEDCBA9u)]      // a part twice, once on each side
    [InlineData(0x654320L, 0, 0x654321u)]      // a part that doesn't exist: 0
    [InlineData(0x654327L, 0, 0x654321u)]      // 7
    [InlineData(0x65432FL, 0, 0x654321u)]      // 7 on the left
    [InlineData(0x54321L, 0, 0x654321u)]       // five parts
    [InlineData(0x1123456L, 0, 0x654321u)]     // a seventh digit over a good order
    [InlineData(0x100123456L, 0, 0x654321u)]   // more than the value holds
    [InlineData(long.MinValue, 0, 0x654321u)]
    public void ALayoutIsEveryPartOnceOrTheDefault(long written, int placeLeft, uint layout) => Assert.Equal(layout, KosBarLayout(written, placeLeft));

    [Theory]
    [InlineData(0x654321u, Cpu, 0, Music, 0x654312u)]    // before another part of the same side
    [InlineData(0x654321u, Music, 0, 0u, 0x165432u)]     // after the side's last part
    [InlineData(0x654321u, Music, 1, 0u, 0x965432u)]     // to the other side, which had nothing
    [InlineData(0x965432u, Cpu, 1, Music, 0x9A6543u)]    // to the other side, before the part there
    [InlineData(0x9A6543u, Memory, 1, 0u, 0xB9A654u)]    // to the other side, after its last part
    [InlineData(0x9A6543u, Gpu, 0, 0u, 0x9A4653u)]       // after its own side's last part, which isn't the last of all
    [InlineData(0x965432u, Music, 0, Cpu, 0x654321u)]    // and back
    [InlineData(0x654321u, Memory, 0, Gpu, 0x654321u)]   // dropped where it was: nothing changes
    [InlineData(0x654321u, Memory, 0, Memory, 0x654321u)]
    [InlineData(0x654321u, Devices, 0, 0u, 0x654321u)]
    [InlineData(0x654321u, 64u, 1, 0u, 0x654321u)]       // not a part
    public void ADroppedPartGoesBeforeTheOneNamedOrAfterItsSidesLast(uint layout, uint part, int left, uint before, uint after)
    {
        Assert.Equal(after, KosBarMovePart(layout, part, left, before));
        Assert.Equal(after, KosBarLayout(after, 0)); // what KosBar writes reads back as the same order
    }

    [Theory]
    // left side: CPU 10..60, memory 70..120; right side: music 500..700, devices 710..800; the sides split at 300
    [InlineData(5, 0u, 0x100 | 2)]      // left of everything: before the CPU
    [InlineData(20, 0u, 0x100 | 2)]     // on the CPU, left of its middle: still before it
    [InlineData(40, 0u, 0x100 | 4)]     // past the CPU's middle: before memory
    [InlineData(200, 0u, 0x100)]        // past the left side's last part: after it
    [InlineData(299, 0u, 0x100)]
    [InlineData(300, 0u, 1)]            // the other side of the split: the right side, before music
    [InlineData(650, 0u, 32)]
    [InlineData(900, 0u, 0)]            // past the last part: after it
    [InlineData(550, Music, 32)]        // the dragged part never counts: music dropped on itself goes before devices
    [InlineData(5, Cpu, 0x100 | 4)]
    [InlineData(100, Memory, 0x100)]
    public void ADragDropsOnTheSideOfTheSplitBeforeTheFirstPartPastTheMouse(int x, uint dragged, int drop)
    {
        int[] shown = [(int)Music, 0, 500, 700, (int)Devices, 0, 710, 800, (int)Cpu, 1, 10, 60, (int)Memory, 1, 70, 120];
        Assert.Equal(drop, KosBarDropAt(x, 300, shown, 4, dragged));
    }

    [Fact]
    public void ADragOverASideWithoutPartsDropsThere()
    {
        int[] shown = [(int)Music, 0, 500, 700];
        Assert.Equal(0x100, KosBarDropAt(20, 300, shown, 1, Music));
        Assert.Equal(0x100, KosBarDropAt(20, 300, [], 0, Cpu));
    }

    [Theory]
    // bar 0..1024, tray from 846; the left side 100 wide, gap 4; rightX = where the right side begins (NoRoom = it isn't shown)
    [InlineData(418, 605, 1, NoRoom, 0, 0, 4)]        // centred icons: against the left edge
    [InlineData(418, 605, 1, 742, 0, 0, 4)]
    [InlineData(60, 605, 1, NoRoom, 0, 0, NoRoom)]    // the centred icons start too far left
    [InlineData(55, 187, 0, NoRoom, 0, 0, 191)]       // left-aligned icons: right after the apps' buttons
    [InlineData(55, 187, 0, 742, 0, 0, 191)]          // with the right side by the tray
    [InlineData(55, 187, 0, 295, 0, 0, 191)]          // it just fits before the right side
    [InlineData(55, 187, 0, 294, 0, 0, NoRoom)]       // it would touch the right side: the left one gives way
    [InlineData(55, 738, 0, NoRoom, 0, 0, 742)]       // it just fits before the tray
    [InlineData(55, 739, 0, NoRoom, 0, 0, NoRoom)]
    [InlineData(55, 187, 0, NoRoom, 180, 250, 254)]   // another program's window after the buttons: beside it
    public void TheLeftSideGoesAtTheLeftEdgeOrAfterTheButtonsAndGivesWayToTheRightSide(int tasksLeft, int tasksRight, int centred, int rightX, int takenLeft, int takenRight, int x)
    {
        int[] taken = takenRight > 0 ? Box(takenLeft, 720, takenRight, 768) : [];
        Assert.Equal(x, KosBarPlaceLeft(Box(0, 720, 1024, 768), Box(846, 720, 1024, 768), Box(tasksLeft, 720, tasksRight, 768), taken, taken.Length / 4, 100, centred, 4, rightX));
    }

    // ---- every part where the user left it (the user's feedback on main 5666847: "drag each widget to any spot and have it stay exactly there") ----
    const uint OnTheLeft = 0x10000, NoSpot = 0xFFFFFFFF;

    static int[] Arranged(int lo, int hi, int[][] blocked, int gap, int between, params (int X, int Width, bool Left)[] parts)
    {
        var placed = new int[parts.Length];
        KosBarArrange(lo, hi, blocked.SelectMany(b => b).ToArray(), blocked.Length, parts.SelectMany(p => new[] { p.X, p.Width, p.Left ? 1 : 0 }).ToArray(), parts.Length, gap, between, placed);
        return placed;
    }

    /// <summary>Persist: where a part is dropped is kept as a spot, and the spot gives the same pixel back, at every scale and for every pixel of the run.</summary>
    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(168)]
    [InlineData(192)]
    [InlineData(240)]
    [InlineData(480)]
    public void APartComesBackOnThePixelItWasDroppedOnAtEveryScale(int dpi)
    {
        int lo = 6 * dpi / 96, hi = 1682 * dpi / 96 - lo;
        foreach (var width in new[] { 41, 171, 334 })
            for (var x = lo; x + width <= hi; x++)
            {
                var spot = KosBarSpotAt(x, lo, hi, width, dpi);
                Assert.Equal(spot, KosBarReadSpot(spot)); // what is written is read back as it is
                Assert.True(x == KosBarSpotX(spot, lo, hi, width, dpi), $"{dpi} dpi, width {width}: dropped at {x}, back at {KosBarSpotX(spot, lo, hi, width, dpi)}");
            }
    }

    [Fact]
    public void ASpotIsTheDistanceFromTheNearerEndInEighthsOfADip()
    {
        // the run 6..1676; a part 100 wide
        Assert.Equal(OnTheLeft | 800, KosBarSpotAt(106, 6, 1676, 100, 96));   // 100 px from the left edge
        Assert.Equal(800u, KosBarSpotAt(1476, 6, 1676, 100, 96));             // its right edge 100 px from the notification area
        Assert.Equal(6280u, KosBarSpotAt(791, 6, 1676, 100, 96));             // as near to both: the notification area's
        Assert.Equal(OnTheLeft | 6272, KosBarSpotAt(790, 6, 1676, 100, 96));
        Assert.Equal(OnTheLeft | 400, KosBarSpotAt(106, 6, 3352, 200, 192));  // 100 px at 200 % are 50 DIPs
    }

    [Fact]
    public void APartThatGrowsKeepsTheEdgeNearestItsEnd()
    {
        Assert.Equal(1576, KosBarSpotX(0, 6, 1676, 100, 96));                 // against the notification area
        Assert.Equal(1526, KosBarSpotX(0, 6, 1676, 150, 96));                 // a longer title: it grows to the left
        Assert.Equal(106, KosBarSpotX(OnTheLeft | 800, 6, 1676, 100, 96));
        Assert.Equal(106, KosBarSpotX(OnTheLeft | 800, 6, 1676, 150, 96));    // and to the right on the left
    }

    [Fact]
    public void ASpotHoldsWhenTheNotificationAreaTheResolutionOrTheScaleChanges()
    {
        const uint right = 800, left = OnTheLeft | 800; // 100 DIPs from each end
        Assert.Equal(1476, KosBarSpotX(right, 6, 1676, 100, 96));
        Assert.Equal(1444, KosBarSpotX(right, 6, 1644, 100, 96));             // a tray icon came: it stays 100 px from the tray
        Assert.Equal(2116, KosBarSpotX(right, 6, 2316, 100, 96));             // a wider screen
        Assert.Equal(3052, KosBarSpotX(right, 12, 3352, 100, 192));           // 200 %: its right edge 200 px from the tray
        Assert.Equal(106, KosBarSpotX(left, 6, 2316, 100, 96));
        Assert.Equal(159, KosBarSpotX(left, 9, 2514, 150, 144));              // 150 %: 150 px from the left edge's gap
    }

    [Theory] // "Spot1" ... "Spot6": any program of this user can write them
    [InlineData(-1L, NoSpot)]            // missing
    [InlineData(0L, 0u)]
    [InlineData(0xFFFFL, 0xFFFFu)]
    [InlineData(0x10000L, 0x10000u)]
    [InlineData(0x1FFFFL, 0x1FFFFu)]
    [InlineData(0x20000L, NoSpot)]
    [InlineData(0x80010000L, NoSpot)]
    [InlineData(0xFFFFFFFFL, NoSpot)]
    [InlineData(0x100000000L, NoSpot)]
    [InlineData(long.MaxValue, NoSpot)]
    [InlineData(long.MinValue, NoSpot)]
    public void ASpotOutOfRangeIsNoSpot(long value, uint spot) => Assert.Equal(spot, KosBarReadSpot(value));

    // The run 6..1676 of a 1920 taskbar, the Start button and the apps' buttons at 762..1159 as on the user's PC, 6 px kept from them.
    static readonly int[][] Buttons = [[762, 0, 1159, 48]];

    [Theory]
    [InlineData(300, 300)]      // free: exactly where it is wanted
    [InlineData(6, 6)]
    [InlineData(1476, 1476)]    // against the notification area (1676 - 200)
    [InlineData(-50, 6)]        // clamp: never past the taskbar's left edge
    [InlineData(5000, 1476)]    // nor into the notification area
    [InlineData(556, 556)]      // its right edge 6 px before the Start button: free
    [InlineData(557, 556)]      // push: one pixel nearer and it goes back beside the buttons
    [InlineData(700, 556)]      // over the buttons: to the nearer side
    [InlineData(860, 556)]
    [InlineData(861, 1165)]     // nearer the right side now
    [InlineData(1164, 1165)]
    [InlineData(1165, 1165)]
    public void APartIsNeverOverTheButtonsNorOutsideTheRun(int wanted, int shown) =>
        Assert.Equal(shown, Arranged(6, 1676, Buttons, 6, 2, (wanted, 200, true))[0]);

    [Fact]
    public void AsNearOnBothSidesAPartGoesTowardsItsEnd()
    {
        int[][] blocked = [[800, 0, 1000, 48]];
        Assert.Equal(700, Arranged(0, 2000, blocked, 0, 0, (850, 100, true))[0]);
        Assert.Equal(1000, Arranged(0, 2000, blocked, 0, 0, (850, 100, false))[0]);
    }

    /// <summary>Restore: a part pushed aside is back on its place when the place is free again; where it is wanted is never changed by a push.</summary>
    [Fact]
    public void APartPushedAsideIsBackWhenItsPlaceIsFree()
    {
        const uint spot = OnTheLeft | (600 * 8);
        var wanted = KosBarSpotX(spot, 6, 1676, 200, 96);
        Assert.Equal(606, wanted);
        Assert.Equal(606, Arranged(6, 1676, [[850, 0, 1070, 48]], 6, 2, (wanted, 200, true))[0]);   // five buttons: free
        Assert.Equal(556, Arranged(6, 1676, Buttons, 6, 2, (wanted, 200, true))[0]);                // nine: pushed to their left
        Assert.Equal(606, Arranged(6, 1676, [[850, 0, 1070, 48]], 6, 2, (KosBarSpotX(spot, 6, 1676, 200, 96), 200, true))[0]); // five again: back
    }

    [Fact]
    public void PartsNeverOverlapEachOtherTheFirstPlacedKeepsItsPlace()
    {
        // three parts wanted against the notification area (never dragged): side by side, 2 px between them
        Assert.Equal(new[] { 1626, 1564, 1462 }, Arranged(6, 1676, Buttons, 6, 2, (1626, 50, false), (1616, 60, false), (1576, 100, false)));
        // a title grew over its neighbour: the neighbour gives way, the title stays
        Assert.Equal(new[] { 300, 502 }, Arranged(6, 1676, Buttons, 6, 2, (300, 200, true), (450, 50, true)));
        Assert.Equal(new[] { 300, 248 }, Arranged(6, 1676, Buttons, 6, 2, (300, 200, true), (320, 50, true)));
    }

    [Fact]
    public void APartWithNoRoomIsNotShownAndTheOthersStillAre()
    {
        Assert.Equal(new[] { NoRoom, 6 }, Arranged(6, 1676, Buttons, 6, 2, (300, 2000, true), (0, 50, true)));
        // no free span is wide enough: 6..756 and 1165..1676
        Assert.Equal(new[] { NoRoom }, Arranged(6, 1676, Buttons, 6, 2, (300, 751, true)));
        Assert.Equal(new[] { 6 }, Arranged(6, 1676, Buttons, 6, 2, (300, 750, true)));
        Assert.Equal(new[] { NoRoom }, Arranged(6, 1676, Buttons, 6, 2, (300, 0, true)));
        // a vertical taskbar has no run
        Assert.Equal(new[] { NoRoom }, Arranged(6, 6, [], 6, 2, (0, 40, false)));
    }

    /// <summary>Against every place a part could have: what Arrange gives is inside the run, over nothing, and no free place is nearer to where the part is wanted.</summary>
    [Fact]
    public void EveryPartGetsTheNearestFreePlaceInAThousandTaskbars()
    {
        var random = new Random(19);
        for (var round = 0; round < 1000; round++)
        {
            int lo = random.Next(0, 40), hi = lo + random.Next(50, 900), gap = random.Next(0, 9), between = random.Next(0, 5);
            var blocked = Enumerable.Range(0, random.Next(0, 4)).Select(_ => { var l = random.Next(lo - 30, hi); return new[] { l, 0, l + random.Next(0, 200), 48 }; }).ToArray();
            var parts = Enumerable.Range(0, random.Next(1, 7)).Select(_ => (X: random.Next(lo - 60, hi + 60), Width: random.Next(1, 220), Left: random.Next(2) == 0)).ToArray();
            var placed = Arranged(lo, hi, blocked, gap, between, parts);
            for (var i = 0; i < parts.Length; i++)
            {
                bool Free(int x) => x >= lo && x + parts[i].Width <= hi
                    && blocked.All(b => x >= b[2] + gap || x + parts[i].Width <= b[0] - gap)
                    && Enumerable.Range(0, i).All(j => placed[j] == NoRoom || x >= placed[j] + parts[j].Width + between || x + parts[i].Width <= placed[j] - between);
                var wanted = Math.Clamp(parts[i].X, lo, Math.Max(lo, hi - parts[i].Width));
                var free = Enumerable.Range(lo, Math.Max(0, hi - lo)).Where(Free).ToList();
                var what = $"round {round}, part {i}";
                if (free.Count == 0) { Assert.True(placed[i] == NoRoom, what); continue; }
                Assert.True(Free(placed[i]), what);
                var nearest = free.Min(x => Math.Abs(x - wanted));
                Assert.True(Math.Abs(placed[i] - wanted) == nearest, what);
                var asNear = free.Where(x => Math.Abs(x - wanted) == nearest);
                Assert.True(placed[i] == (parts[i].Left ? asNear.Min() : asNear.Max()), what);
            }
        }
    }

    [Fact]
    public void PartsArePlacedFromTheirEndsInwardsTheOneHeldFirst()
    {
        static int[] Order(int held, params uint[] spots) { var o = new int[spots.Length]; KosBarPlaceOrder(spots, spots.Length, held, o); return o; }
        // never dragged, in Layout's order: the right end's parts first, the last of Layout nearest the notification area; then the left end's, the first nearest the edge
        Assert.Equal(new[] { 5, 3, 1, 0, 2, 4 }, Order(-1, 0, 0, OnTheLeft, 0, OnTheLeft, 0));
        // the nearest to its end first, whichever end
        Assert.Equal(new[] { 1, 2, 3, 0 }, Order(-1, 640, 0, OnTheLeft, OnTheLeft | 320));
        // the part under the mouse goes where the mouse is: the others make room
        Assert.Equal(new[] { 0, 1, 2, 3 }, Order(0, 640, 0, OnTheLeft, OnTheLeft | 320));
        Assert.Equal(new[] { 4, 5, 3, 1, 0, 2 }, Order(4, 0, 0, OnTheLeft, 0, OnTheLeft, 0));
    }

    [Fact]
    public void OnAClassicTaskbarASidesPartsAreSideBySideFromItsEnd()
    {
        static int[] Packed(int end, bool left, int between, params int[] widths) { var o = new int[widths.Length]; KosBarPackEnd(end, left ? 1 : 0, widths, widths.Length, between, o); return o; }
        Assert.Equal(new[] { 54, 156, 208 }, Packed(54, true, 2, 100, 50, 30));
        Assert.Equal(new[] { 1594, 1542, 1510 }, Packed(1694, false, 2, 100, 50, 30));
        Assert.Empty(Packed(54, true, 2));
    }

    /// <summary>A classic taskbar, 0..1000, three parts 100 wide at the right end, never dragged: shown from the notification area as C, B, A.</summary>
    static readonly int[] ClassicBefore = [696, 798, 900]; // A, B, C in Layout's order

    static int[] ClassicOrder(int held, int heldX)
    {
        var turns = new uint[3];
        for (var i = 0; i < 3; i++) turns[i] = KosBarClassicTurn(i == held ? heldX : ClassicBefore[i], 100, 0, 1000, 0, i == held ? 1 : 0);
        var order = new int[3];
        KosBarPlaceOrder(turns, 3, -1, order);
        return order;
    }

    [Fact]
    public void OnAClassicTaskbarTheHeldPartGoesBeforeAnotherWhenItsMiddlePassesThatOnes()
    {
        Assert.Equal(new[] { 2, 1, 0 }, ClassicOrder(2, 900)); // C held where it is: nothing changes
        Assert.Equal(new[] { 2, 1, 0 }, ClassicOrder(2, 800)); // its middle (850) not yet past B's (848)
        Assert.Equal(new[] { 1, 2, 0 }, ClassicOrder(2, 790)); // past B's: B, C, A
        Assert.Equal(new[] { 1, 0, 2 }, ClassicOrder(2, 600)); // past A's too
        Assert.Equal(new[] { 0, 2, 1 }, ClassicOrder(0, 905)); // A dragged past the part at the end takes the end
        // held, it belongs to the end its middle is nearer to (the notification area when as near); the others keep their end
        Assert.Equal(OnTheLeft | 150u, KosBarClassicTurn(100, 100, 0, 1000, 0, 1));
        Assert.Equal(500u, KosBarClassicTurn(450, 100, 0, 1000, 1, 1));
        Assert.Equal(850u, KosBarClassicTurn(100, 100, 0, 1000, 0, 0));
        Assert.Equal(new[] { 0, 2, 1 }, ClassicOrder(0, 990)); // dragged past the end: still the first there
    }

    // ---- the classic taskbar (the user on main 4ef208b: on ExplorerPatcher's taskbar a part only went to the two ends) ----
    /// <summary>The parts' left edges in the order given ("-" = not shown), then the stretch the buttons get.</summary>
    static string ArrangedClassic(int[][] blocked, params (int X, int Width, bool Left)[] parts)
    {
        // the user's taskbar: the buttons' run 48..1700, a gap of 6 inside each end, 2 between two parts
        int[] placed = new int[parts.Length], buttons = new int[2];
        Assert.Equal(1, KosBarArrangeClassic(54, 1694, blocked.SelectMany(b => b).ToArray(), blocked.Length, parts.SelectMany(p => new[] { p.X, p.Width, p.Left ? 1 : 0 }).ToArray(), parts.Length, 6, 2, placed, buttons));
        return $"{string.Join(' ', placed.Select(x => x == NoRoom ? "-" : $"{x}"))} | {buttons[0]}..{buttons[1]}";
    }

    [Fact]
    public void OnAClassicTaskbarAPartStaysAnywhereAndTheButtonsGetTheWidestStretchLeft()
    {
        // As it was on the user's PC (now playing at the left end, three parts at the right one, their spots as kept there):
        // nothing moves, and the buttons keep what they had (400..1522).
        int music = KosBarSpotX(OnTheLeft, 54, 1694, 340, 96), cpu = KosBarSpotX(0x378, 54, 1694, 55, 96), ram = KosBarSpotX(0x198, 54, 1694, 58, 96), last = KosBarSpotX(0, 54, 1694, 49, 96);
        Assert.Equal("1645 54 1585 1528 | 400..1522", ArrangedClassic([], (last, 49, false), (music, 340, true), (ram, 58, false), (cpu, 55, false)));
        // now playing dropped in the middle stays there; the buttons are one window, so they end at it: the wider side is theirs
        Assert.Equal("600 1645 1585 1528 | 946..1522", ArrangedClassic([], (600, 340, true), (last, 49, false), (ram, 58, false), (cpu, 55, false)));
        Assert.Equal("700 1645 1585 1528 | 48..694", ArrangedClassic([], (700, 340, true), (last, 49, false), (ram, 58, false), (cpu, 55, false)));
        Assert.Equal("615 1645 1585 1528 | 48..609", ArrangedClassic([], (615, 340, true), (last, 49, false), (ram, 58, false), (cpu, 55, false))); // as wide on both sides: the left one, after the Start button
        // no part: all of the run; a part at each end: what is between them
        Assert.Equal(" | 48..1700", ArrangedClassic([]));
        Assert.Equal("54 1594 | 160..1588", ArrangedClassic([], (54, 100, true), (1594, 100, false)));
        // another program's window on the taskbar: the buttons aren't under it either, and a part is pushed off it as on Windows 11's
        Assert.Equal(" | 906..1700", ArrangedClassic([Box(800, 0, 900, 40)]));
        Assert.Equal("906 | 48..794", ArrangedClassic([Box(800, 0, 900, 40)], (850, 100, false))); // 1012..1700 is narrower now
    }

    /// <summary>What the classic taskbar's list said of its entries in the VM (ExplorerPatcher, four buttons): which of them are buttons to keep off.</summary>
    [Theory]
    [InlineData(0x40100000, 43, 865, 1040, 49, 40, true)]   // a running app's button
    [InlineData(0x00100000, 43, 914, 1040, 49, 40, true)]   // a pinned one
    [InlineData(0x40108000, 43, 0, 0, 0, 0, false)]         // a group's own entry: invisible, no place
    [InlineData(0x40108000, 43, 865, 1040, 49, 40, false)]  // invisible, whatever place it gives
    [InlineData(0, 59, 1061, 1040, 49, 40, false)]          // the empty slot the list ends with
    [InlineData(0x40100000, 43, 865, 1040, 0, 40, false)]   // no width
    [InlineData(0x40100000, 43, 865, 1040, -5, 40, false)]
    public void AClassicTaskbarsListEntryIsAButtonOnlyWhenItIsShown(int state, int role, int left, int top, int width, int height, bool shown)
    {
        var box = new int[4];
        Assert.Equal(shown ? 1 : 0, KosBarShownButton(state, role, left, top, width, height, box));
        if (shown) Assert.Equal([left, top, left + width, top + height], box);
    }

    [Fact]
    public void AButtonsBoxFromAnotherProcessNeverOverflows()
    {
        var box = new int[4];
        Assert.Equal(1, KosBarShownButton(0, 43, int.MaxValue, int.MinValue, int.MaxValue, int.MaxValue, box));
        Assert.Equal([1 << 20, -(1 << 20), 2 << 20, 0], box);
        Assert.Equal(1, KosBarShownButton(0, 43, int.MinValue, 5, 10, -3, box));
        Assert.Equal([-(1 << 20), 5, -(1 << 20) + 10, 5], box);
    }

    /// <summary>ExplorerPatcher's centred icons stay in the middle of the taskbar however wide their window is (a narrowed window
    /// cut them off in the VM), so there the parts keep off the buttons' box through Arrange, as on Windows 11's taskbar. This is
    /// Arrange with that box only: reading the box from the list and choosing this path are the widget's own (checked in the VM).</summary>
    [Fact]
    public void OnAClassicTaskbarWithCentredIconsThePartsKeepOffTheButtonsBox()
    {
        int[][] buttons = [Box(865, 0, 1061, 40)]; // four buttons in the middle of 1920
        // the user's PC, as it was: nothing moves
        int music = KosBarSpotX(OnTheLeft, 54, 1694, 340, 96), cpu = KosBarSpotX(0x378, 54, 1694, 55, 96), ram = KosBarSpotX(0x198, 54, 1694, 58, 96), last = KosBarSpotX(0, 54, 1694, 49, 96);
        Assert.Equal([1645, 54, 1585, 1528], Arranged(54, 1694, buttons, 6, 2, (last, 49, false), (music, 340, true), (ram, 58, false), (cpu, 55, false)));
        // a part stays anywhere that is free, also right beside the buttons; dropped onto them it goes to the nearer side of them
        Assert.Equal([600], Arranged(54, 1694, buttons, 6, 2, (600, 55, true)));
        Assert.Equal([1067], Arranged(54, 1694, buttons, 6, 2, (1067, 55, false)));
        Assert.Equal([1067], Arranged(54, 1694, buttons, 6, 2, (960, 55, false)));
        Assert.Equal([804], Arranged(54, 1694, buttons, 6, 2, (900, 55, true)));
    }

    [Fact]
    public void OnAClassicTaskbarThePartsTakeHalfOfTheButtonsRunAtMost()
    {
        // the run is 1640 wide: 820 for the parts, the 2 between them counted
        Assert.Equal("54 - 1394 | 560..1388", ArrangedClassic([], (54, 500, true), (700, 400, true), (1394, 300, false))); // 500 + 400 is over; 500 + 300 is not
        Assert.Equal("54 | 880..1700", ArrangedClassic([], (54, 820, true)));
        Assert.Equal("- | 48..1700", ArrangedClassic([], (54, 821, true))); // a part not shown takes nothing from the buttons
        Assert.Equal("54 1285 | 469..1279", ArrangedClassic([], (54, 409, true), (1285, 409, false))); // 409 + 2 + 409
        Assert.Equal("54 - | 469..1700", ArrangedClassic([], (54, 409, true), (1284, 410, false)));
        // a count that is no count
        Assert.Equal(0, KosBarArrangeClassic(54, 1694, [], 0, [], -1, 6, 2, [], new int[2]));
        Assert.Equal(0, KosBarArrangeClassic(54, 1694, [], 0, new int[195], 65, 6, 2, new int[65], new int[2]));
        Assert.Equal(0, KosBarArrangeClassic(54, 1694, [], -1, [], 0, 6, 2, [], new int[2]));
    }

    [Fact]
    public void ADropKeepsTheHeldPartsPlaceAndThePlacesOfThePartsItPushed()
    {
        static uint Keeps(int held, bool classic, int[] before, int[] now) => KosBarDropKeeps(before, now, now.Length, held, classic ? 1 : 0);
        // Windows 11's taskbar: part 1 dropped where part 2 was, which it pushed; part 0 never moved (the buttons may hold it aside)
        Assert.Equal(0b110u, Keeps(1, false, [300, 900, 1200], [300, 1200, 1302]));
        Assert.Equal(0b010u, Keeps(1, false, [300, 900, 1200], [300, 950, 1200]));
        Assert.Equal(0b010u, Keeps(1, false, [300, 900, 1200], [300, 900, 1200])); // let go where it was: its place all the same
        // a part that came or went during the drag was not pushed by it
        Assert.Equal(0b010u, Keeps(1, false, [NoRoom, 900, 1200], [300, 950, NoRoom]));
        // no room where it was let go: nothing is kept, everything returns
        Assert.Equal(0u, Keeps(1, false, [300, 900, 1200], [310, NoRoom, 1200]));
        Assert.Equal(0u, Keeps(1, true, [300, 900, 1200], [310, NoRoom, 1200]));
        Assert.Equal(0u, Keeps(-1, false, [300], [310]));
        // the answer is 32 bits: a count it cannot hold (or under 0) keeps nothing
        Assert.Equal(0u, KosBarDropKeeps(new int[33], new int[33], 33, 32, 0));
        Assert.Equal(0u, KosBarDropKeeps([300], [310], -1, 0, 0));
        // a classic taskbar: every part shown, or two never dragged would still both be "at the end" and trade places
        Assert.Equal(0b111u, Keeps(2, true, ClassicBefore, [696, 900, 798]));
        Assert.Equal(0b101u, Keeps(2, true, [696, NoRoom, 900], [696, NoRoom, 798]));
    }

    // ---- a dragged part meets another (the user's video, 2026-12-18: CPU jumped across a neighbour on touching it and pushed the rest apart) ----

    const int Slow = 100, Fast = 2000, FastAt = 800; // pixels a second; FastAt as KosBar gives it at 100 %

    /// <summary>others: left, right, keep, part (1) or blocked (0). Returns x, the part that traded places (-1 none), its new left edge.</summary>
    static int[] Step(int wanted, int last, int width, int speed, params int[][] others)
    {
        var output = new int[3];
        Assert.Equal(1, KosBarDragStep(wanted, last, width, 6, 1676, others.SelectMany(o => o).ToArray(), others.Length, speed, FastAt, output));
        return output;
    }

    // The default row against the notification area (1676): A (100) | B (70) | C (102), 2 px between them.
    static readonly int[] RowB = [1502, 1572, 2, 1], RowC = [1574, 1676, 2, 1];

    [Fact]
    public void MeetingAPartSlowlyTheDraggedOneStopsAgainstItOnItsOwnSide()
    {
        Assert.Equal(new[] { 1100, -1, 0 }, Step(1100, 1000, 100, Slow, RowB, RowC));   // nothing in the way: under the mouse
        Assert.Equal(new[] { 1400, -1, 0 }, Step(1450, 1200, 100, Slow, RowB, RowC));   // touching B: against it, B stays
        Assert.Equal(new[] { 1400, -1, 0 }, Step(1560, 1400, 100, Slow, RowB, RowC));   // pushed on slowly: still against it, nobody moves
        Assert.Equal(new[] { 1400, -1, 0 }, Step(1450, 1400, 100, Fast - 1201, RowB, RowC)); // just under the speed: still slow
        // leftwards the same: C held against B from the right
        Assert.Equal(new[] { 1574, -1, 0 }, Step(1520, 1600, 70, Slow, [1400, 1500, 2, 1], RowB));
    }

    [Fact]
    public void PassingAPartFastTheDraggedOneGoesToItsOtherSide()
    {
        int[] b = [1300, 1370, 2, 1];
        Assert.Equal(new[] { 1372, -1, 0 }, Step(1290, 1000, 100, Fast, b, RowC));      // over B fast: right past it, B stays
        Assert.Equal(new[] { 1372, -1, 0 }, Step(1290, 1000, 100, -Fast, b, RowC));     // the speed's sign doesn't count
        Assert.Equal(new[] { 1198, -1, 0 }, Step(1290, 1000, 100, Slow, b, RowC));      // the same move slowly: against it
        Assert.Equal(new[] { 1380, -1, 0 }, Step(1380, 1198, 100, Slow, b, RowC));      // slowly, once the mouse took it wholly past B
        Assert.Equal(new[] { 1198, -1, 0 }, Step(1371, 1198, 100, Slow, b, RowC));      // one pixel short of that: still against it
    }

    [Fact]
    public void WithNoRoomPastItThePassedPartTradesPlacesAndNothingElseMoves()
    {
        // A flicked over B in the packed row: B slides into A's place, A ends where B ended, C never moves
        Assert.Equal(new[] { 1472, 0, 1400 }, Step(1450, 1400, 100, Fast, RowB, RowC));
        // C flicked left over B: B takes C's place at the notification area, C ends where B began, A never moves
        Assert.Equal(new[] { 1502, 1, 1606 }, Step(1500, 1574, 102, Fast, [1400, 1500, 2, 1], RowB));
        // the apps' buttons (blocked) are never traded: with no room past them the part stops against them
        Assert.Equal(new[] { 556, -1, 0 }, Step(700, 500, 200, Fast, [762, 1159, 6, 0], [1167, 1300, 2, 1]));
        Assert.Equal(new[] { 1165, -1, 0 }, Step(700, 500, 200, Fast, [762, 1159, 6, 0]));                 // with room: past them
        // a count that is no count
        Assert.Equal(0, KosBarDragStep(0, 0, 10, 0, 100, [], -1, 0, FastAt, new int[3]));
        Assert.Equal(0, KosBarDragStep(0, 0, 10, 0, 100, new int[260], 65, 0, FastAt, new int[3]));
    }

    /// <summary>Against random rows: the dragged part is never over anything nor outside the run, only a part it passed moves (to a free
    /// place), and a slow move that doesn't take it wholly past a neighbour never changes its side of anything.</summary>
    [Fact]
    public void ADraggedPartNeverCoversAnythingAndOnlyThePartItPassesMovesInAThousandRows()
    {
        var random = new Random(26);
        for (var round = 0; round < 1000; round++)
        {
            int lo = 6, hi = 1676, width = random.Next(30, 160);
            var others = new List<int[]>();
            for (var x = lo + random.Next(0, 200); others.Count < 6; x += random.Next(0, 120))
            {
                var w = random.Next(20, 200);
                var part = random.Next(4) > 0;
                var keep = part ? 2 : 6;
                if (others.Count > 0) x = Math.Max(x, others[^1][1] + Math.Max(keep, others[^1][2]));
                if (x + w > hi) break;
                others.Add([x, x + w, keep, part ? 1 : 0]);
                x += w;
            }
            bool Free(int x, int w, int skip, IList<int[]> all) => x >= lo && x + w <= hi && all.Where((_, j) => j != skip).All(o => x >= o[1] + o[2] || x + w <= o[0] - o[2]);
            var room = Enumerable.Range(lo, hi - lo).Where(x => Free(x, width, -1, others)).ToList();
            if (room.Count == 0) continue;
            var last = room[random.Next(room.Count)];
            var wanted = random.Next(lo - 50, hi + 50);
            var speed = random.Next(2) == 0 ? Slow : Fast;
            var step = Step(wanted, last, width, speed, others.ToArray());
            var what = $"round {round}: last {last}, wanted {wanted}, speed {speed}, width {width}, others {string.Join(" ", others.Select(o => $"[{string.Join(",", o)}]"))}";
            var after = others.Select(o => o.ToArray()).ToList();
            if (step[1] >= 0)
            {
                Assert.True(others[step[1]][3] == 1, what);                                   // only a part trades places
                var w = others[step[1]][1] - others[step[1]][0];
                Assert.True(Free(step[2], w, step[1], others), what);                         // to a free place
                after[step[1]] = [step[2], step[2] + w, others[step[1]][2], 1];
            }
            Assert.True(Free(step[0], width, -1, after), what);
            var clamped = Math.Clamp(wanted, lo, hi - width);
            if (speed == Slow)
                for (var j = 0; j < others.Count; j++)
                {
                    var wasLeft = others[j][0] + others[j][1] < 2 * last + width;
                    var passed = wasLeft ? clamped + width <= others[j][0] - others[j][2] : clamped >= others[j][1] + others[j][2];
                    if (!passed) Assert.True(wasLeft == after[j][0] + after[j][1] < 2 * step[0] + width, what);
                }
        }
    }

    /// <summary>The drop keeps every shown part's place as its spot: the look after it gives what the last frame of the drag showed.</summary>
    [Fact]
    public void AfterATradeTheDropStaysAsItWasShown()
    {
        // A traded places with B in the packed row: B 1400..1470, A 1472..1572, C 1574..1676
        int[] now = [1472, 1400, 1574], widths = [100, 70, 102];
        Assert.Equal(0b111u, KosBarDropKeeps([1400, 1502, 1574], now, 3, 0, 1));
        var spots = Enumerable.Range(0, 3).Select(i => KosBarSpotAt(now[i], 6, 1676, widths[i], 96)).ToArray();
        var order = new int[3];
        KosBarPlaceOrder(spots, 3, -1, order);
        var placed = Arranged(6, 1676, Buttons, 6, 2, order.Select(i => (KosBarSpotX(spots[i], 6, 1676, widths[i], 96), widths[i], (spots[i] & OnTheLeft) != 0)).ToArray());
        var next = new int[3];
        for (var k = 0; k < 3; k++) next[order[k]] = placed[k];
        Assert.Equal(now, next);
    }

    [Fact]
    public void OnAClassicTaskbarADropStaysAsItWasShown()
    {
        // C dragged inwards past B: shown as B, C, A, and let go. With the places kept as spots, the next look gives the same.
        var order = ClassicOrder(2, 790);
        var widths = new[] { 100, 100, 100 };
        var lefts = new int[3];
        KosBarPackEnd(1000, 0, widths, 3, 2, lefts);
        var now = new int[3];
        for (var k = 0; k < 3; k++) now[order[k]] = lefts[k];
        Assert.Equal(new[] { 696, 798, 900 }, new[] { now[0], now[2], now[1] }); // A, C, B from the left
        var keeps = KosBarDropKeeps(ClassicBefore, now, 3, 2, 1);
        var spots = new uint[3]; // never dragged: at its end
        for (var i = 0; i < 3; i++) if ((keeps & 1u << i) != 0) spots[i] = KosBarSpotAt(now[i], 0, 1000, 100, 96);
        var next = new int[3];
        KosBarPlaceOrder(spots, 3, -1, next);
        Assert.Equal(order, next);
    }

    [Theory] // Windows 11's taskbar, 1920 wide: where its windows say the Start button and the apps' buttons are, and where they are
    [InlineData(761, 806, 806, 1070, 1, 761, 1159)]   // the user's PC: eight buttons shown, the buttons' window six wide (UI Automation: 762..1159)
    [InlineData(783, 828, 828, 1048, 1, 783, 1137)]   // the same PC with seven
    [InlineData(761, 806, 806, 1200, 1, 761, 1200)]   // the buttons' window reaches further than the mirror image: taken
    [InlineData(0, 45, 45, 400, 0, 0, 400)]           // left-aligned icons: the windows as they are
    [InlineData(0, 45, 45, 400, 1, 0, 400)]           // a Start button at the edge is no centred run, whatever the setting says
    [InlineData(45, 90, 90, 400, 1, 45, 1875)]        // one button's width from the edge: a centred run already
    [InlineData(44, 89, 89, 400, 1, 44, 400)]         // nearer than that: at the edge
    [InlineData(761, 806, 806, 1070, 0, 761, 1070)]
    [InlineData(0, 0, 806, 1070, 1, 806, 1070)]       // no Start button window: the buttons' window alone
    [InlineData(761, 806, 0, 0, 1, 761, 1159)]
    [InlineData(0, 0, 0, 0, 1, 960, 960)]             // neither: an empty box in the middle
    [InlineData(0, 0, 0, 0, 0, 0, 0)]                 // or at the left edge
    public void TheButtonsRunOnWindows11sTaskbar(int startLeft, int startRight, int buttonsLeft, int buttonsRight, int centred, int left, int right)
    {
        var run = new int[4];
        KosBarTasksRun(Box(0, 0, 1920, 48), Box(startLeft, 0, startRight, 48), Box(buttonsLeft, 0, buttonsRight, 48), centred, run);
        Assert.Equal(new[] { left, 0, right, 48 }, run);
    }

    [Theory] // the classic taskbar: the apps' buttons (1000 wide here) give each side its room, half of their width at most
    [InlineData(200, 300, 200, 300)]
    [InlineData(0, 500, 0, 500)]      // exactly half
    [InlineData(200, 301, 0, 301)]    // over half together: the left side gets none
    [InlineData(600, 100, 0, 100)]
    [InlineData(100, 501, 0, 0)]      // the right side alone is over half: none either
    [InlineData(0, 0, 0, 0)]
    public void OnAClassicTaskbarTheSidesTakeHalfOfTheButtonsWidthAtMost(int left, int right, int leftRoom, int rightRoom) =>
        Assert.Equal(leftRoom << 16 | rightRoom, KosBarClassicRoom(1000, left, right));

    [Fact]
    public void AVerticalTaskbarHasNoLeftSideEither()
    {
        Assert.Equal(NoRoom, KosBarPlaceLeft(Box(0, 0, 48, 1080), Box(0, 900, 48, 1080), Box(0, 0, 48, 400), [], 0, 40, 0, 4, NoRoom));
        // nothing read on it (no buttons, the tray taken as its right edge): there would be room across it
        Assert.Equal(NoRoom, KosBarPlaceLeft(Box(0, 0, 48, 1080), Box(48, 0, 48, 1080), Box(0, 0, 0, 1080), [], 0, 30, 0, 4, NoRoom));
    }

    /// <summary>
    /// The toolbox's switch for a part (the catalog's kos-bar-* entries, BarPartSetting) writes the bit KosBar draws that part on and the
    /// engine opens its sensors on, and all three read a value of Parts alike.
    /// </summary>
    [Theory]
    [InlineData("kos-bar-now-playing", Music)]
    [InlineData("kos-bar-cpu", Cpu)]
    [InlineData("kos-bar-memory", Memory)]
    [InlineData("kos-bar-gpu", Gpu)]
    [InlineData("kos-bar-temperatures", Temps)]
    [InlineData("kos-bar-batteries", Devices)]
    public void TheToolboxsSwitchForAPartIsThatPartsBit(string entry, uint part)
    {
        var setting = KosToolbox.Core.Catalog.KosCatalog.Tweaks.Single(t => t.Id == entry).Specs.Single().Setting;
        Assert.Equal("kosbar:part:" + part, setting.Key);
        // what the engine reads the GPU and the temperatures for, and counts a device as shown on the bar by
        Assert.Equal((BarHost.PartGpu, BarHost.PartTemperatures, BarHost.PartBatteries), (Gpu, Temps, Devices));
    }

    /// <summary>The option the toolbox shows for a value never written is what KosBar does then (every monitor: on; the background and drawing with the processor: off).</summary>
    [Theory]
    [InlineData("kos-bar-all-monitors", 1)]
    [InlineData("kos-bar-backdrop", 3)]
    [InlineData("kos-bar-cpu-drawing", 4)]
    public void TheToolboxShowsANeverWrittenValueAsKosBarReadsIt(string entry, int index)
    {
        var output = new int[5];
        KosBarSettings(-1, -1, -1, -1, -1, output);
        var targets = KosToolbox.Core.Catalog.KosCatalog.Tweaks.Single(t => t.Id == entry).Specs.Single().Targets;
        Assert.Equal(output[index] == 1 ? "on" : "off", targets.Single(t => t.Value.AbsentAlsoMatches).Key);
        Assert.Equal(("1", "0"), (targets["on"].Value, targets["off"].Value)); // and the values KosBar takes for on and off
    }

    [Fact]
    public void TheToolboxTheEngineAndKosBarReadEveryValueOfPartsAlike()
    {
        var output = new int[5];
        for (var value = -2; value <= 70; value++)
        {
            KosBarSettings(value, -1, -1, -1, -1, output); // KosBar's own reader; below 0 is how it is told "not written"
            var written = value < 0 ? null : (object)value;
            Assert.Equal(output[0], KosToolbox.Core.Settings.BarPartSetting.Parts(written));
            Assert.Equal((uint)output[0], BarHost.Parts(written));
        }
    }

    [Fact]
    public void TheWidgetIsOffUnlessTurnedOn()
    {
        Assert.False(BarHost.Enabled(null));
        Assert.False(BarHost.Enabled(0));
        Assert.False(BarHost.Enabled("1"));
        Assert.True(BarHost.Enabled(1));
    }

    [Fact]
    public void KosBarIsStartedAgainAfterAGrowingWait()
    {
        Assert.Equal(new[] { 1, 2, 4, 8, 16, 32, 32, 32 }, new[] { -1, 1, 2, 3, 4, 5, 6, 99 }.Select(n => (int)BarRestarts.Backoff(n).TotalSeconds));
        var r = new BarRestarts();
        var t = new DateTime(2026, 12, 12, 4, 0, 0, DateTimeKind.Utc);
        Assert.Equal(BarRestarts.Next.Now, r.Start(t));
        r.Ended(t.AddSeconds(5));
        Assert.Equal(BarRestarts.Next.Wait, r.Start(t.AddSeconds(6)));     // 2 s after the first end
        Assert.Equal(BarRestarts.Next.Now, r.Start(t.AddSeconds(7)));
        r.Ended(t.AddSeconds(8));
        Assert.Equal(BarRestarts.Next.Wait, r.Start(t.AddSeconds(11)));    // 4 s after the second
        Assert.Equal(BarRestarts.Next.Now, r.Start(t.AddSeconds(12)));
    }

    [Fact]
    public void KosBarIsGivenUpAfterThreeStartsUntilTurnedOffAndOn()
    {
        var r = new BarRestarts();
        var t = new DateTime(2026, 12, 12, 4, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 3; i++) { Assert.Equal(BarRestarts.Next.Now, r.Start(t)); r.Ended(t); t = t.AddMinutes(1); }
        Assert.Equal(BarRestarts.Next.GiveUp, r.Start(t));
        Assert.Equal(BarRestarts.Next.Now, r.Start(t.AddMinutes(8)));  // the first start left KOS Start's 10-minute window
        r.Ended(t.AddMinutes(8));
        r.Off();                                                        // turned off and on: at once, a fresh count (seen missing in the VM)
        for (var i = 0; i < 3; i++) Assert.Equal(BarRestarts.Next.Now, r.Start(t.AddMinutes(8)));
        Assert.Equal(BarRestarts.Next.GiveUp, r.Start(t.AddMinutes(8)));
    }

    [Fact]
    public void ChangingHowItDrawsStartsItAgainAndIsNeverGivenUp()
    {
        var r = new BarRestarts();
        var t = new DateTime(2026, 12, 28, 18, 0, 0, DateTimeKind.Utc);
        Assert.Equal(BarRestarts.Next.Now, r.Start(t));
        Assert.False(BarHost.Redraws(false, false, r)); // the same choice: nothing happens
        for (var i = 0; i < 4; i++) // four changes within seconds, more than the limit of starts
        {
            Assert.True(BarHost.Redraws(i % 2 == 1, i % 2 == 0, r));
            Assert.Equal(BarRestarts.Next.Now, r.Start(t.AddSeconds(i)));
        }
    }

    /// <summary>Gamemode's "turn off the KOS Bar during the game": closed while gamemode is on with it, back after only if turned on.</summary>
    [Fact]
    public void KosBarIsClosedDuringAGameWhenGamemodeSaysSoAndComesBackOnlyIfTurnedOn()
    {
        Assert.Equal(BarHost.Want.Run, BarHost.Wanted(enabled: true, gameOff: false));
        Assert.Equal(BarHost.Want.Game, BarHost.Wanted(enabled: true, gameOff: true));
        Assert.Equal(BarHost.Want.Off, BarHost.Wanted(enabled: false, gameOff: true));  // turned off: off, whatever gamemode says
        Assert.Equal(BarHost.Want.Off, BarHost.Wanted(enabled: false, gameOff: false));
        Assert.False(new GamemodeSystemSettings().BarOff);                               // off by default
        Assert.False(new GamemodeSystemSettings { BackgroundEfficiency = false, BarOff = true }.Any); // nothing on Windows to journal

        // Kept in the profile: the engine reads it from the saved config.
        var config = new GovernorConfig();
        config.Active.System.BarOff = true;
        var read = System.Text.Json.JsonSerializer.Deserialize(System.Text.Json.JsonSerializer.Serialize(config, GovernorJson.Default.GovernorConfig), GovernorJson.Default.GovernorConfig)!;
        Assert.True(read.Active.System.BarOff);

        // A game every few minutes closes it each time on purpose (BarHost.Stopped, as Tick calls it): it is never given up.
        var r = new BarRestarts();
        var t = new DateTime(2026, 12, 18, 20, 0, 0, DateTimeKind.Utc);
        for (var game = 0; game < 10; game++, t = t.AddMinutes(1))
        {
            Assert.Equal(BarRestarts.Next.Now, r.Start(t));
            Assert.Equal((null, Txt.BarOffInGame), BarHost.Stopped(BarHost.Want.Game, null, r));
        }
        // a game keeps "gave up" (only off and on tries again); turned off forgets it
        Assert.Equal(("kept closing", "kept closing"), BarHost.Stopped(BarHost.Want.Game, "kept closing", r));
        Assert.Equal((null, Txt.Off), BarHost.Stopped(BarHost.Want.Off, "kept closing", r));
    }

    [Fact]
    public void KosBarIsEndedAsHungOnlyAtTheSecondMissInARow()
    {
        var r = new BarRestarts();
        Assert.False(r.Hung(true));
        Assert.False(r.Hung(false));
        Assert.False(r.Hung(true));
        Assert.True(r.Hung(true));
        r.Start(DateTime.UtcNow);                                       // a new KosBar starts with a clean count
        Assert.False(r.Hung(true));
        Assert.True(BarChannel.NotAnswering(IntPtr.Zero, 1460));        // timed out
        Assert.True(BarChannel.NotAnswering(IntPtr.Zero, 0));           // aborted: Windows already counts it hung
        Assert.False(BarChannel.NotAnswering(IntPtr.Zero, 1400));       // its window just closed
        Assert.False(BarChannel.NotAnswering(1, 0));                    // answered
    }

    [Fact]
    public void ATrayBatteryIsLowAtTheTrayLevelUnlessItCharges()
    {
        var low = BarHost.From(new PeripheralBatteryMonitor.TrayDevice("k", 7, "Mouse", TrayGlyph.Mouse, 15, false));
        Assert.True(low.Low);
        Assert.Equal(15, low.WarnAt);
        Assert.False(BarHost.From(new PeripheralBatteryMonitor.TrayDevice("k", 7, "Mouse", TrayGlyph.Mouse, 15, true)).Low);
        Assert.False(BarHost.From(new PeripheralBatteryMonitor.TrayDevice("k", 7, "Mouse", TrayGlyph.Mouse, 16, false)).Low);
        // BarCore's glyph order puts Other first
        Assert.Equal(new byte[] { 1, 2, 3, 4, 0 }, new[] { TrayGlyph.Mouse, TrayGlyph.Headset, TrayGlyph.Keyboard, TrayGlyph.Controller, TrayGlyph.Other }.Select(BarChannel.Glyph));
    }

    [Theory] // a media session's app id, opened through shell:AppsFolder on a click: a packaged app's id only
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", true)]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", true)]
    [InlineData("Spotify.exe", false)]
    [InlineData("!App", false)]
    [InlineData("Pkg_x!", false)]
    [InlineData("Pkg_x!A!B", false)]
    [InlineData("Pkg_x!..", false)]
    [InlineData(@"..\..\Windows\System32\cmd.exe!x", false)]
    [InlineData("C:/Temp/x!y", false)]
    [InlineData("Pkg_x!App x", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyAPackagedAppIdIsOpened(string? id, bool opened) => Assert.Equal(opened ? 1 : 0, KosBarPackagedAppId(id));

    /// <summary>
    /// A click on the title brings the playing program's window forward: the media session's app id against a window's own app id,
    /// its process's packaged app id and its program file. A browser's id is not a file name (the click did nothing there).
    /// </summary>
    [Theory]
    [InlineData("Spotify.exe", "", "", "Spotify.exe", 2)]                        // a program without an app id: its file's name
    [InlineData("spotify.EXE", "", "", "Spotify.exe", 2)]
    [InlineData("Chrome", "", "", "chrome.exe", 2)]                           // a browser: its name without ".exe"
    [InlineData("MSEdge", "MSEdge", "", "msedge.exe", 2)]                            // its process is the app's: by that
    [InlineData("MSEdge", "MSEdge", "", "other.exe", 1)]                             // only the window says so: when no process matches
    [InlineData("Helium.PMC4JU7I635EHG3UNVE4PGETEA", "Helium.PMC4JU7I635EHG3UNVE4PGETEA", "", "chrome.exe", 1)] // the window's own id, whatever the file
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify.exe", 2)] // a packaged app
    [InlineData("Chrome", "", "", "chromedriver.exe", 0)]
    [InlineData("Chrome", "Chrome.Other", "", "other.exe", 0)]
    [InlineData("308046B0AF4A39CB", "", "", "firefox.exe", 0)]               // a number names no window (a known limit)
    [InlineData("Spotify.exe", "", "", "", 0)]                               // a process that can't be read
    [InlineData("", "", "", "", 0)]
    [InlineData("", "", "", ".exe", 0)]
    [InlineData(null, null, null, null, 0)]
    public void TheTitlesClickFindsThePlayingProgramsWindow(string? app, string? windowId, string? processId, string? image, int how) =>
        Assert.Equal(how, KosBarPlayerWindow(app, windowId, processId, image));

    /// <summary>The mouse sees one rectangle over a device's icon and its level, and over the cover and the title (the user saw two); each music button and each device stays its own.</summary>
    [Fact]
    public void PiecesThatDoTheSameOnAClickAreOneHoverRectangle()
    {
        // what, id per piece: cover, title, previous, play, next, two devices (icon and level each), two pieces that do nothing
        uint[] targets = [4, 0, 4, 0, 1, 0, 2, 0, 3, 0, 6, 7, 6, 7, 6, 9, 6, 9, 0, 0, 0, 0];
        var runs = new int[targets.Length];
        var count = KosBarRuns(targets, targets.Length / 2, runs);
        Assert.Equal(new[] { 0, 1, 2, 2, 3, 3, 4, 4, 5, 6, 7, 8, 9, 9, 10, 10 }, runs[..(count * 2)]);
    }

    [Fact]
    public void LongAppIdsAreNotOpened()
    {
        Assert.Equal(1, KosBarPackagedAppId("P_x!" + new string('a', 252)));
        Assert.Equal(0, KosBarPackagedAppId("P_x!" + new string('a', 253)));
    }

    // ---- a device's icon beside its level, measured in the pixels KOS Bar draws (BarDraw.h, through the test DLL's KosBarRenderDevices) ----

    [DllImport(D, CharSet = CharSet.Unicode)]
    static extern int KosBarRenderDevices(string textFont, string iconFont, int dpi, int barHeight, int kindA, int kindB, string level, int cpu, byte[] pixels, int capacity, int[] size, int[] marks);

    /// <summary>A piece's ink in pixels. Before: from where the piece begins to its ink. Middle: the row the ink's weight is on (the mean
    /// of its rows, each counted by the ink it holds), which is where the eye puts an icon and isn't the middle of its box.</summary>
    readonly record struct PieceInk(int Before, int Left, int Right, double Middle);

    /// <summary>[icon A][level][icon B][level] as KOS Bar draws two devices on a taskbar barDips high: the ink of the four pieces.</summary>
    static PieceInk[] DrawnDevices(string textFont, string iconFont, int dpi, int barDips, int kindA, int kindB, string level, bool cpu)
    {
        var pixels = new byte[4000 * 200];
        var size = new int[2];
        var marks = new int[5];
        Assert.Equal(1, KosBarRenderDevices(textFont, iconFont, dpi, barDips * dpi / 96, kindA, kindB, level, cpu ? 1 : 0, pixels, pixels.Length, size, marks));
        var pieces = new PieceInk[4];
        for (var piece = 0; piece < 4; piece++)
        {
            int left = int.MaxValue, right = -1;
            double all = 0, byRow = 0;
            for (var y = 0; y < size[1]; y++)
                for (var x = marks[piece]; x < marks[piece + 1]; x++)
                {
                    var ink = pixels[y * size[0] + x];
                    if (ink <= 12) continue; // of 255: fainter isn't seen
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    all += ink; byRow += ink * (y + 0.5);
                }
            Assert.True(right >= 0, $"piece {piece} has no ink");
            pieces[piece] = new(left - marks[piece], left, right, byRow / all);
        }
        return pieces;
    }

    /// <summary>Text font, icon font (KOS Bar's first choice and its fallback; where the first isn't installed the test DLL falls back as
    /// KOS Bar does, and the row tests the fallback again), dpi, the taskbar's height in DIPs (Windows 11's, the classic one), two
    /// devices (BarCore.h's Glyph: 0 other, 1 mouse, 2 headset, 3 keyboard, 4 controller), and drawn with the GPU or the processor.</summary>
    public static TheoryData<string, string, int, int, int, int, bool> DevicePairs()
    {
        var rows = new TheoryData<string, string, int, int, int, int, bool>();
        foreach (var text in new[] { "Segoe UI Variable Text", "Segoe UI" })
            foreach (var icons in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
                foreach (var dpi in new[] { 96, 120, 144, 168, 192 })
                    foreach (var bar in new[] { 48, 40 })
                        foreach (var (a, b) in new[] { (2, 1), (3, 4), (0, 2) })
                            foreach (var cpu in new[] { false, true })
                                rows.Add(text, icons, dpi, bar, a, b, cpu);
        return rows;
    }

    [Theory] // what the user saw wrong twice: the mouse higher than the headset and than its level, and further from its level
    [MemberData(nameof(DevicePairs))]
    public void TwoDevicesIconsSitOnTheSameRowsAsTheirLevelsAndAsCloseToThem(string textFont, string iconFont, int dpi, int barDips, int kindA, int kindB, bool cpu)
    {
        var p = DrawnDevices(textFont, iconFont, dpi, barDips, kindA, kindB, "78%", cpu);
        Assert.Equal(p[1].Middle, p[3].Middle, 3); // the same text twice is on the same rows
        Assert.True(Math.Abs(p[0].Middle - p[1].Middle) <= 1, $"the first icon's weight is {p[0].Middle - p[1].Middle:+0.00;-0.00} px from its level's");
        Assert.True(Math.Abs(p[2].Middle - p[3].Middle) <= 1, $"the second icon's weight is {p[2].Middle - p[3].Middle:+0.00;-0.00} px from its level's");
        Assert.True(Math.Abs(p[0].Middle - p[2].Middle) <= 1, $"the icons' weights are {p[0].Middle - p[2].Middle:+0.00;-0.00} px apart");
        Assert.Equal(p[0].Before, p[2].Before);                                   // each ink begins as far into its piece
        Assert.Equal(p[1].Left - p[0].Right - 1, p[3].Left - p[2].Right - 1);     // and ends as far before its level
    }

    [Theory] // the rows: the lowest that leave the icon's weight on the middle of a digit's ink or above it (an eighth of a pixel is forgiven)
    [MemberData(nameof(DevicePairs))]
    public void ADevicesIconIsNeverUnderTheDigitsMiddleNorAPixelOverIt(string textFont, string iconFont, int dpi, int barDips, int kindA, int kindB, bool cpu)
    {
        var p = DrawnDevices(textFont, iconFont, dpi, barDips, kindA, kindB, "0", cpu);
        Assert.InRange(p[0].Middle - p[1].Middle, -0.876, 0.126);
        Assert.InRange(p[2].Middle - p[3].Middle, -0.876, 0.126);
    }

    [Fact]
    public void TheSectionIsForSystemAndAdministratorsAndKosBarsCopyIsReadOnly()
    {
        using var channel = new BarChannel();
        Assert.Equal(0u, GetSecurityInfo(channel.Section, 6, 1 | 4, IntPtr.Zero, IntPtr.Zero, out var dacl, IntPtr.Zero, out var sd)); // SE_KERNEL_OBJECT, owner and DACL
        try
        {
            Assert.True(ConvertSecurityDescriptorToStringSecurityDescriptorW(sd, 1, 1 | 4, out var text, IntPtr.Zero));
            var sddl = Marshal.PtrToStringUni(text)!;
            LocalFree(text);
            Assert.StartsWith("O:BAD:P", sddl); // owned by Administrators (never the user, who could rewrite it), protected: nothing inherited
            Assert.Equal(new[] { "BA", "SY" }, System.Text.RegularExpressions.Regex.Matches(sddl, @"\(A;;[^;]*;;;([A-Z]+)\)").Select(m => m.Groups[1].Value).Order());
            Assert.Equal(2, sddl.Count(c => c == '('));
        }
        finally { LocalFree(sd); }

        // What KosBar gets: a FILE_MAP_READ duplicate. It maps for reading only, and sees the last whole block.
        channel.Write(99, 30, 60, 55, [Viper]);
        Assert.True(BarChannel.DuplicateHandle(BarChannel.GetCurrentProcess(), channel.Section, BarChannel.GetCurrentProcess(), out var copy, 0x0004, false, 0));
        try
        {
            Assert.Equal(IntPtr.Zero, BarChannel.MapViewOfFile(copy, 0x0002, 0, 0, BarChannel.SectionBytes)); // FILE_MAP_WRITE: refused
            var view = BarChannel.MapViewOfFile(copy, 0x0004, 0, 0, BarChannel.SectionBytes);
            Assert.NotEqual(IntPtr.Zero, view);
            try
            {
                var bytes = new byte[BarChannel.BlockBytes];
                Marshal.Copy(view, bytes, 0, bytes.Length);
                Assert.Equal(0, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12)) & 1); // even: not being written
                Assert.StartsWith("gpu=30;gpuTemp=60;cpuTemp=55;written=99;n=1|", Parse(bytes).Text);
                channel.Write(100, 31, 60, 55, []);
                Marshal.Copy(view, bytes, 0, bytes.Length);
                Assert.Equal("gpu=31;gpuTemp=60;cpuTemp=55;written=100;n=0", Parse(bytes).Text);
            }
            finally { BarChannel.UnmapViewOfFile(view); }
        }
        finally { BarChannel.CloseHandle(copy); }
    }

    [DllImport("advapi32.dll")]
    static extern uint GetSecurityInfo(IntPtr handle, int type, uint info, IntPtr owner, IntPtr group, out IntPtr dacl, IntPtr sacl, out IntPtr sd);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern bool ConvertSecurityDescriptorToStringSecurityDescriptorW(IntPtr sd, uint revision, uint info, out IntPtr text, IntPtr length);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
}
