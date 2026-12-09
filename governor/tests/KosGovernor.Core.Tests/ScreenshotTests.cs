using System.Buffers.Binary;
using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Engine's screenshots without a screen: the files and the clipboard DIB, the drawing tools, the bar's place, the settings' checks,
/// the save (a new file every time, never one that exists) and the overlay's crop and undo on given pixels (no window).
/// </summary>
public sealed class ScreenshotTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-shots-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (DirectoryNotFoundException) { /* a test that saved nothing made no folder */ } }

    const int Gray = unchecked((int)0xFF808080);
    static int[] Fill(int w, int h, int color) => Enumerable.Repeat(color, w * h).ToArray();
    static int Rgb(int p) => p & 0xFFFFFF;

    // ---------- files ----------

    [Fact]
    public void BmpIsTopDown32BitWithThePixelsInOrder()
    {
        int[] px = [0x112233, 0x445566, 0x778899, unchecked((int)0xFFAABBCC), 0x010203, 0x0A0B0C];
        var bmp = ImageFiles.Bmp(3, 2, px);
        Assert.Equal((byte)'B', bmp[0]);
        Assert.Equal(bmp.Length, BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(2)));
        Assert.Equal(54, BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(10)));
        Assert.Equal(-2, BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(22)));   // negative height: the first row is the top
        Assert.Equal(32, BinaryPrimitives.ReadInt16LittleEndian(bmp.AsSpan(28)));
        for (var i = 0; i < px.Length; i++)
            Assert.Equal(px[i] | unchecked((int)0xFF000000), BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(54 + i * 4)));
    }

    [Fact]
    public void ClipboardDibIsBottomUpAndOpaque()
    {
        int[] px = [0x000001, 0x000002, 0x000003, 0x000004];
        var dib = ImageFiles.Dib(2, 2, px);
        Assert.Equal(2, BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(8))); // positive: bottom-up
        Assert.Equal(unchecked((int)0xFF000003), BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(40)));     // the bottom row comes first
        Assert.Equal(unchecked((int)0xFF000002), BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(40 + 12)));
    }

    [Fact]
    public void PngHasValidChunksAndTheRawRowsInflateBack()
    {
        int[] px = [0x102030, 0x405060, 0x708090, 0xA0B0C0];
        var png = ImageFiles.Png(2, 2, px);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        var chunks = new List<(string Type, byte[] Data)>();
        for (var o = 8; o < png.Length;)
        {
            var len = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(o));
            var typed = png.AsSpan(o + 4, 4 + len);
            Assert.Equal(KnownCrc(typed), BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(o + 8 + len)));
            chunks.Add((System.Text.Encoding.ASCII.GetString(typed[..4]), typed[4..].ToArray()));
            o += 12 + len;
        }
        Assert.Equal(new[] { "IHDR", "IDAT", "IEND" }, chunks.Select(c => c.Type));
        using var z = new System.IO.Compression.ZLibStream(new MemoryStream(chunks[1].Data), System.IO.Compression.CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        Assert.Equal(new byte[] { 0, 0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0, 0x70, 0x80, 0x90, 0xA0, 0xB0, 0xC0 }, raw.ToArray());
    }

    /// <summary>CRC-32 computed bit by bit (not the encoder's table), so a wrong table fails the test.</summary>
    static uint KnownCrc(ReadOnlySpan<byte> data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            c ^= b;
            for (var k = 0; k < 8; k++) c = (c >> 1) ^ (0xEDB88320u & (uint)-(int)(c & 1));
        }
        return ~c;
    }

    [Fact]
    public void ImageSizeMustMatchThePixels() =>
        Assert.Throws<ArgumentException>(() => ImageFiles.Png(3, 3, new int[8]));

    // ---------- drawing ----------

    [Fact]
    public void ALineColorsItsPixelsAndNothingOutsideTheClip()
    {
        var px = Fill(40, 20, Gray);
        ShotDrawing.Draw(px, 40, 20, new ShotMark(ShotTool.Line, 0xFF0000, [(0, 10), (39, 10)]), new ShotRect(10, 0, 30, 20));
        Assert.Equal(0xFF0000, Rgb(px[10 * 40 + 20]));   // on the line, inside the clip
        Assert.Equal(Gray, px[10 * 40 + 5]);              // on the line, left of the clip: untouched
        Assert.Equal(Gray, px[10 * 40 + 35]);
        Assert.Equal(Gray, px[2 * 40 + 20]);              // away from the line
    }

    [Fact]
    public void TheMarkerBlendsOncePerPixelWhereItsStrokeCrossesItself()
    {
        var once = Fill(60, 60, Gray);
        ShotDrawing.Draw(once, 60, 60, new ShotMark(ShotTool.Marker, 0xFFFF00, [(10, 30), (50, 30)]));
        var crossed = Fill(60, 60, Gray);
        ShotDrawing.Draw(crossed, 60, 60, new ShotMark(ShotTool.Marker, 0xFFFF00, [(10, 30), (50, 30), (30, 10), (30, 50)]));
        Assert.Equal(once[30 * 60 + 30], crossed[30 * 60 + 30]); // where it crosses: the same color as one pass
        Assert.NotEqual(Gray, once[30 * 60 + 30]);
        Assert.NotEqual(0xFFFF00, Rgb(once[30 * 60 + 30]));      // see-through, not solid
    }

    [Theory]
    [InlineData(ShotTool.Marker)]
    [InlineData(ShotTool.Pen)]
    public void AStrokeDrawnMoveByMoveEndsAsTheWholeStrokeDrawnOnce(ShotTool tool)
    {
        // the live stroke colors only each move's new segment; the result must be the same pixels as drawing the finished stroke,
        // the marker still blended once where its stroke crosses itself, over a mark committed before it
        (int X, int Y)[] points = [(10, 30), (50, 30), (52, 31), (30, 10), (30, 50), (12, 28), (10, 30), (58, 58)];
        var sel = new ShotRect(5, 5, 60, 60);
        var committed = new ShotMark(ShotTool.Marker, 0x1E88E5, [(5, 40), (59, 40)]);
        var whole = Fill(64, 64, Gray);
        ShotDrawing.Draw(whole, 64, 64, committed, sel);
        ShotDrawing.Draw(whole, 64, 64, new ShotMark(tool, 0xFFFF00, points), sel);

        var live = Fill(64, 64, Gray);
        ShotDrawing.Draw(live, 64, 64, committed, sel);
        var before = (int[])live.Clone();
        var stroke = new LiveStroke(64, sel, tool, 0xFFFF00);
        var changed = new List<ShotRect>();
        foreach (var p in points) changed.Add(stroke.Add(live, p));
        Assert.Equal(whole, live);
        // every pixel that changed is inside a rectangle a move returned (what the overlay repaints), and inside the selection
        for (var i = 0; i < live.Length; i++)
            if (live[i] != before[i]) Assert.Contains(changed, r => r.Contains(i % 64, i / 64) && sel.Contains(i % 64, i / 64));
    }

    [Fact]
    public void AClickWithoutMovingLeavesADot()
    {
        var whole = Fill(30, 30, Gray);
        ShotDrawing.Draw(whole, 30, 30, new ShotMark(ShotTool.Marker, 0xFFFF00, [(15, 15)]));
        var live = Fill(30, 30, Gray);
        new LiveStroke(30, new ShotRect(0, 0, 30, 30), ShotTool.Marker, 0xFFFF00).Add(live, (15, 15));
        Assert.NotEqual(Gray, live[15 * 30 + 15]);
        Assert.Equal(whole, live);
    }

    [Fact]
    public void AnArrowHeadOutsideItsPointsIsNotCutByTheMarksBounds()
    {
        // the mask covers the mark's points plus its width and the arrow head: a head that sticks out past the points still shows
        var px = Fill(80, 80, Gray);
        ShotDrawing.Draw(px, 80, 80, new ShotMark(ShotTool.Arrow, 0xFF0000, [(10, 40), (60, 40)]));
        var head = ShotDrawing.Head((10, 40), (60, 40), -1);
        Assert.Equal(0xFF0000, Rgb(px[head.Y * 80 + head.X]));
    }

    [Fact]
    public void ARectangleIsAnOutline()
    {
        var px = Fill(50, 50, Gray);
        ShotDrawing.Draw(px, 50, 50, new ShotMark(ShotTool.Rectangle, 0x00FF00, [(10, 10), (40, 40)]));
        Assert.Equal(0x00FF00, Rgb(px[10 * 50 + 25]));
        Assert.Equal(0x00FF00, Rgb(px[25 * 50 + 40]));
        Assert.Equal(Gray, px[25 * 50 + 25]);              // the inside stays
    }

    [Fact]
    public void AnArrowHasTwoHeadSidesBackFromTheTip()
    {
        var a = ShotDrawing.Head((0, 0), (100, 0), -1);
        var b = ShotDrawing.Head((0, 0), (100, 0), 1);
        Assert.True(a.X < 100 && b.X < 100);
        Assert.Equal(a.X, b.X);
        Assert.Equal(-a.Y, b.Y);
        Assert.NotEqual(0, a.Y);
    }

    // ---------- the bar ----------

    static readonly ShotRect Monitor = new(0, 0, 1920, 1080);

    [Fact]
    public void TheBarGoesBelowRightAligned_ElseAbove_ElseInside_AlwaysOnTheMonitor()
    {
        Assert.Equal((300 - 200, 208), ShotLayout.BarPosition(new ShotRect(100, 100, 300, 200), Monitor, 200, 40, 8));
        Assert.Equal((300 - 200, 1000 - 8 - 40), ShotLayout.BarPosition(new ShotRect(100, 1000, 300, 1070), Monitor, 200, 40, 8));
        Assert.Equal((1920 - 200, 1080 - 8 - 40), ShotLayout.BarPosition(Monitor, Monitor, 200, 40, 8));
        var (x, _) = ShotLayout.BarPosition(new ShotRect(0, 100, 50, 200), Monitor, 200, 40, 8);
        Assert.Equal(0, x); // a selection narrower than the bar at the left edge: the bar starts at the edge, not off it
        var second = new ShotRect(1920, 0, 3840, 1080);
        Assert.True(ShotLayout.BarPosition(new ShotRect(1930, 10, 1960, 30), second, 200, 40, 8).X >= 1920);
    }

    [Fact]
    public void ButtonsDoNotOverlapAndFitTheBar()
    {
        var rects = ShotLayout.ButtonRects(0, 0, 34, 4);
        Assert.Equal(ShotLayout.Buttons.Length, rects.Count);
        for (var i = 1; i < rects.Count; i++) Assert.True(rects[i].Rect.Left >= rects[i - 1].Rect.Right);
        Assert.True(rects[^1].Rect.Right + 4 <= ShotLayout.BarWidth(34, 4));
    }

    // ---------- settings ----------

    static GovernorConfig Config(Action<ScreenshotSettings> change)
    {
        var c = new GovernorConfig();
        change(c.Screenshots);
        return c;
    }

    [Fact]
    public void TheDefaultsHaveNoProblem() => Assert.Empty(ScreenshotSettings.Problems(new GovernorConfig()));

    [Theory]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\?\C:\shots")]
    [InlineData(@"\\.\PhysicalDrive0")]
    [InlineData(@"shots")]
    [InlineData(@"C:shots")]
    [InlineData(@"C:\shots\..\Windows")]
    [InlineData(@"C:\a:b")]
    [InlineData(@"C:\sh*ts")]
    [InlineData("")]
    public void AFolderThatIsNotAFullLocalPathIsRefused(string folder) =>
        Assert.Single(ScreenshotSettings.Problems(Config(s => s.Folder = folder)));

    [Fact]
    public void ATooLongFolderIsRefused_AndALocalOneIsFine()
    {
        Assert.Single(ScreenshotSettings.Problems(Config(s => s.Folder = @"D:\" + new string('a', ScreenshotSettings.MaxFolderLength))));
        Assert.Empty(ScreenshotSettings.Problems(Config(s => s.Folder = @"D:\Screenshots\Games")));
    }

    [Fact]
    public void HotkeysMustDifferFromEachOtherAndFromTheEngineKeys()
    {
        Assert.Contains(ScreenshotSettings.Problems(Config(s => s.FullHotkey = new Hotkey { Modifiers = s.RegionHotkey.Modifiers, Key = s.RegionHotkey.Key })),
            p => p.Contains("the same"));
        var c = new GovernorConfig();
        c.Screenshots.RegionHotkey = new Hotkey { Modifiers = c.Hotkey.Modifiers, Key = c.Hotkey.Key };
        Assert.Contains(ScreenshotSettings.Problems(c), p => p.Contains("gamemode"));
        Assert.Contains(ScreenshotSettings.Problems(Config(s => s.RegionHotkey = new Hotkey { Modifiers = 0x10, Key = 0x41 })), p => p.Contains("isn't valid"));
        Assert.Contains(ScreenshotSettings.Problems(Config(s => s.FullHotkey = null!)), p => p.Contains("missing"));
    }

    [Fact]
    public void OnlyPrintScreenWorksWithoutAModifier()
    {
        Assert.Null(ScreenshotSettings.HotkeyProblem(new Hotkey { Modifiers = 0, Key = ScreenshotSettings.PrintScreen }));
        Assert.NotNull(ScreenshotSettings.HotkeyProblem(new Hotkey { Modifiers = 0, Key = 0x41 }));   // a plain A would be taken from every program
        Assert.Null(ScreenshotSettings.HotkeyProblem(new Hotkey { Modifiers = Hotkey.Ctrl, Key = 0x41 }));
        Assert.Contains(ScreenshotSettings.Problems(Config(s => s.FullHotkey = new Hotkey { Modifiers = 0, Key = 0x41 })), p => p.Contains("needs Ctrl"));
    }

    // ---------- configurations from before the screenshots ----------

    [Fact]
    public void AConfigFromBeforeTheScreenshotsLoadsAndSaves()
    {
        var c = System.Text.Json.JsonSerializer.Deserialize("""{"Version":3,"Profiles":[{"Name":"Default"}]}""", GovernorJson.Default.GovernorConfig)!;
        ConfigStore.Migrate(c);
        Assert.Empty(ScreenshotSettings.Problems(c));
        var nulls = System.Text.Json.JsonSerializer.Deserialize("""{"Version":3,"Profiles":[{"Name":"Default"}],"Screenshots":null}""", GovernorJson.Default.GovernorConfig)!;
        ConfigStore.Migrate(nulls);
        Assert.NotNull(nulls.Screenshots);
        Assert.Empty(ScreenshotSettings.Problems(nulls));
    }

    [Fact]
    public void AGamemodeOrKillswitchHotkeyThatIsAScreenshotKeyKeepsIt_TheScreenshotKeyMoves()
    {
        var c = new GovernorConfig
        {
            Hotkey = new Hotkey { Modifiers = Hotkey.Win | Hotkey.Shift, Key = 0x53 },        // the user's gamemode key was Win+Shift+S
            KillswitchHotkey = new Hotkey { Modifiers = Hotkey.Win | Hotkey.Shift | Hotkey.Ctrl, Key = 0x53 },
        };
        c.Screenshots = new ScreenshotSettings();
        ConfigStore.Migrate(c);
        Assert.Equal((Hotkey.Win | Hotkey.Shift, 0x53u), (c.Hotkey.Modifiers, c.Hotkey.Key));
        Assert.Equal((Hotkey.Win | Hotkey.Alt, 0x53u), (c.Screenshots.RegionHotkey.Modifiers, c.Screenshots.RegionHotkey.Key)); // the next free one
        Assert.Empty(ScreenshotSettings.Problems(c));
    }

    [Theory]
    [InlineData("jpg")]
    [InlineData("PNG")]
    [InlineData(null)]
    public void OnlyPngOrBmp(string? format) =>
        Assert.Single(ScreenshotSettings.Problems(Config(s => s.Format = format!)));

    [Fact]
    public void TheConfigCheckIncludesTheScreenshotSettings() =>
        Assert.Contains(Validation.Problems(Config(s => s.Format = "gif"), CpuTopology.Current), p => p.Contains("png or bmp"));

    [Fact]
    public void ExplicitOnOrOffWinsOverTheImageDefault()
    {
        Assert.True(new ScreenshotSettings { Enabled = true }.IsOn);
        Assert.False(new ScreenshotSettings { Enabled = false }.IsOn);
        Assert.Equal(ScreenshotSettings.KosImage, new ScreenshotSettings().IsOn);
    }

    [Fact]
    public void OnlyTheKosSetupMarkerMeansAKosImage_TheBareKeyDoesNot()
    {
        Assert.False(ScreenshotSettings.IsKosImage(null, false));   // HKLM\SOFTWARE\TheKOS made by the Toolbox on a regular Windows: no Profile
        Assert.False(ScreenshotSettings.IsKosImage("", false));
        Assert.False(ScreenshotSettings.IsKosImage(1, false));      // not the string RunOnce writes
        Assert.True(ScreenshotSettings.IsKosImage("basic", false));
        Assert.True(ScreenshotSettings.IsKosImage(null, true));     // ProgramData\TheKOS\bin
    }

    [Fact]
    public void TheDefaultFollowsTheMarker_IndependentOfThisPc()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kos-shot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            // HKCU\Control Panel as the root (read only): it never has a SOFTWARE\TheKOS, so no Profile value on any PC
            using var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Control Panel")!;
            Assert.Null(root.OpenSubKey(@"SOFTWARE\TheKOS"));
            Assert.False(ScreenshotSettings.KosImageFrom(root, dir));
            Directory.CreateDirectory(Path.Combine(dir, "bin"));
            Assert.True(ScreenshotSettings.KosImageFrom(root, dir));
        }
        finally { Directory.Delete(dir, true); }
        Assert.False(new ScreenshotSettings().IsOnWith(kosImage: false));  // Enabled unset: off on a regular Windows
        Assert.True(new ScreenshotSettings().IsOnWith(kosImage: true));
        Assert.False(new ScreenshotSettings { Enabled = false }.IsOnWith(kosImage: true));
    }

    [Fact]
    public void WhenEveryEarlierCandidateIsTaken_MigrateStillFindsAFreeKey()
    {
        var c = new GovernorConfig
        {
            Hotkey = new Hotkey { Modifiers = Hotkey.Win | Hotkey.Shift, Key = 0x53 },
            KillswitchHotkey = new Hotkey { Modifiers = Hotkey.Win | Hotkey.Shift | Hotkey.Ctrl, Key = 0x53 },
            Screenshots = new ScreenshotSettings { FullHotkey = new Hotkey { Modifiers = Hotkey.Win | Hotkey.Alt, Key = 0x53 } },
        };
        ConfigStore.Migrate(c);
        Assert.Empty(ScreenshotSettings.Problems(c));

        var p = new GovernorConfig
        {
            Hotkey = new Hotkey { Modifiers = 0, Key = ScreenshotSettings.PrintScreen },
            KillswitchHotkey = new Hotkey { Modifiers = Hotkey.Ctrl, Key = ScreenshotSettings.PrintScreen },
            Screenshots = new ScreenshotSettings { RegionHotkey = new Hotkey { Modifiers = Hotkey.Alt, Key = ScreenshotSettings.PrintScreen } },
        };
        ConfigStore.Migrate(p);
        Assert.Equal((Hotkey.Shift, ScreenshotSettings.PrintScreen), (p.Screenshots.FullHotkey.Modifiers, p.Screenshots.FullHotkey.Key));
        Assert.Empty(ScreenshotSettings.Problems(p));
    }

    // ---------- saving ----------

    [Fact]
    public void SavingNeverOverwrites_ATakenNameGetsANumber()
    {
        var at = new DateTime(2026, 12, 4, 10, 20, 30);
        var first = ScreenshotOverlay.Write(_dir, "png", [1, 2, 3], at);
        var second = ScreenshotOverlay.Write(_dir, "png", [4, 5], at);
        Assert.Equal(Path.Combine(_dir, "Screenshot 2026-12-04 10-20-30.png"), first);
        Assert.Equal(Path.Combine(_dir, "Screenshot 2026-12-04 10-20-30 (2).png"), second);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(first)); // the first file is as it was
        Assert.Equal(new byte[] { 4, 5 }, File.ReadAllBytes(second));
    }

    [Fact]
    public void SavingRefusesAFolderTheSettingsWouldRefuse() =>
        Assert.Throws<InvalidOperationException>(() => ScreenshotOverlay.Write(@"\\server\share", "png", [1], DateTime.Now));

    // ---------- the overlay on given pixels ----------

    [Fact]
    public void TheResultIsTheSelectionWithItsMarks_AndUndoTakesTheLastOneBack()
    {
        using var o = new ScreenshotOverlay(() => new ScreenshotSettings(), (_, _, _) => { }, window: false);
        var px = Fill(100, 80, Gray);
        px[25 * 100 + 30] = 0x123456;
        o.Load(px, new ShotRect(0, 0, 100, 80));
        o.Select(new ShotRect(30, 25, 60, 45));
        var (w, h, plain) = o.Result();
        Assert.Equal((30, 20), (w, h));
        Assert.Equal(0x123456, Rgb(plain[0]));                 // the selection's top-left pixel

        o.Add(new ShotMark(ShotTool.Line, 0xFF0000, [(0, 35), (99, 35)]));
        var (_, _, marked) = o.Result();
        Assert.Equal(0xFF0000, Rgb(marked[10 * 30 + 15]));     // row 35 of the screen = row 10 of the result
        o.Undo();
        Assert.Equal(plain, o.Result().Pixels);
    }

    // ---------- the memory a screenshot leaves (Phase 17b, A6) ----------

    [Fact]
    public void SavingOrCopyingAsksForOneCollectionAfterTheLastScreenshot()
    {
        var count = 0;
        var (delay, collect) = (EngineMemory.Delay, EngineMemory.Collect);
        (EngineMemory.Delay, EngineMemory.Collect) = (TimeSpan.FromMilliseconds(400), () => Interlocked.Increment(ref count));
        try
        {
            using var o = new ScreenshotOverlay(() => new ScreenshotSettings(), (_, _, _) => { }, window: false);
            o.Load(Fill(100, 80, Gray), new ShotRect(0, 0, 100, 80));
            o.Select(new ShotRect(10, 10, 60, 50));
            for (var i = 0; i < 3; i++) Assert.Equal("x", o.Save(_ => "x")); // three in a row: one collection
            Thread.Sleep(1500);
            Assert.Equal(1, Volatile.Read(ref count));
            o.Save(_ => "x");
            Thread.Sleep(1500);
            Assert.Equal(2, Volatile.Read(ref count));
        }
        finally { (EngineMemory.Delay, EngineMemory.Collect) = (delay, collect); }
    }

    [Fact]
    public void TheCollectionCompactsTheLargeObjectHeap()
    {
        var kept = new List<byte[]>();
        for (var i = 1; i <= 8; i++) { var a = new byte[i * 1_000_000]; if (i % 2 == 1) kept.Add(a); } // garbage between live arrays
        EngineMemory.Compact();
        var gc = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        Assert.True(gc.Compacted);
        Assert.True(gc.GenerationInfo[3].FragmentationAfterBytes < 1_000_000, $"{gc.GenerationInfo[3].FragmentationAfterBytes:N0} bytes of holes left in the large object heap");
        GC.KeepAlive(kept);
    }

    [Fact]
    public void TheFrameDimsOutsideTheSelectionAndShowsItAsIs()
    {
        using var o = new ScreenshotOverlay(() => new ScreenshotSettings(), (_, _, _) => { }, window: false);
        o.Load(Fill(400, 300, unchecked((int)0xFFC8C8C8)), new ShotRect(0, 0, 400, 300));
        o.Select(new ShotRect(100, 100, 200, 150));
        var frame = o.RenderFrame(96);
        Assert.Equal(0xC8C8C8, Rgb(frame[120 * 400 + 150]));   // inside: the screen as it was
        Assert.Equal(0x5A5A5A, Rgb(frame[290 * 400 + 10]));    // outside, away from the bar: dimmed (200 × 9/20 = 90)
    }

    // ---------- the selection after it is made: handles, move, limits ----------

    static readonly ShotRect Sel = new(100, 100, 300, 200);

    [Theory]
    [InlineData(100, 100, ShotLayout.Handle.NW)]
    [InlineData(299, 100, ShotLayout.Handle.NE)]
    [InlineData(100, 199, ShotLayout.Handle.SW)]
    [InlineData(299, 199, ShotLayout.Handle.SE)]
    [InlineData(200, 100, ShotLayout.Handle.N)]
    [InlineData(200, 199, ShotLayout.Handle.S)]
    [InlineData(100, 150, ShotLayout.Handle.W)]
    [InlineData(299, 150, ShotLayout.Handle.E)]
    [InlineData(200, 94, ShotLayout.Handle.N)]       // 6 px outside: still the edge
    [InlineData(305, 205, ShotLayout.Handle.SE)]     // diagonally outside the corner (299, 199), within the grip
    [InlineData(306, 205, ShotLayout.Handle.None)]
    [InlineData(200, 93, ShotLayout.Handle.None)]    // 7 px outside: nothing
    [InlineData(93, 150, ShotLayout.Handle.None)]
    [InlineData(200, 150, ShotLayout.Handle.Move)]   // inside, no drawing tool
    [InlineData(50, 50, ShotLayout.Handle.None)]
    public void ThePressFindsTheCornerEdgeOrInside(int x, int y, ShotLayout.Handle expected) =>
        Assert.Equal(expected, ShotLayout.HandleAt(Sel, x, y, ShotLayout.Grip(96), moveInside: true));

    [Fact]
    public void WithADrawingToolTheInsideDrawsButTheBorderStillResizes()
    {
        Assert.Equal(ShotLayout.Handle.None, ShotLayout.HandleAt(Sel, 200, 150, 6, moveInside: false));
        Assert.Equal(ShotLayout.Handle.E, ShotLayout.HandleAt(Sel, 299, 150, 6, moveInside: false));
    }

    [Fact]
    public void TheGripAndTheMinimumFollowTheMonitorsDpi()
    {
        Assert.Equal((6, 9, 12), (ShotLayout.Grip(96), ShotLayout.Grip(144), ShotLayout.Grip(192)));
        Assert.Equal((16, 24, 32), (ShotLayout.MinSize(96), ShotLayout.MinSize(144), ShotLayout.MinSize(192)));
        Assert.Equal(ShotLayout.Handle.None, ShotLayout.HandleAt(Sel, 200, 92, ShotLayout.Grip(96), true));    // 8 px out at 100 %
        Assert.Equal(ShotLayout.Handle.N, ShotLayout.HandleAt(Sel, 200, 92, ShotLayout.Grip(144), true));     // within the 150 % grip
    }

    [Fact]
    public void ANarrowSelectionGivesTheNearerEdge()
    {
        var narrow = new ShotRect(100, 100, 106, 200);
        Assert.Equal(ShotLayout.Handle.W, ShotLayout.HandleAt(narrow, 101, 150, 6, true));
        Assert.Equal(ShotLayout.Handle.E, ShotLayout.HandleAt(narrow, 104, 150, 6, true));
    }

    static readonly ShotRect Screen = new(0, 0, 1000, 600);

    [Fact]
    public void AMoveKeepsTheSizeAndStaysOnTheScreen()
    {
        Assert.Equal(new ShotRect(150, 120, 350, 220), ShotLayout.Drag(Sel, ShotLayout.Handle.Move, 50, 20, Screen, 16));
        Assert.Equal(new ShotRect(0, 100, 200, 200), ShotLayout.Drag(Sel, ShotLayout.Handle.Move, -500, 0, Screen, 16));
        Assert.Equal(new ShotRect(800, 500, 1000, 600), ShotLayout.Drag(Sel, ShotLayout.Handle.Move, 5000, 5000, Screen, 16));
    }

    [Fact]
    public void AnEdgeMovesOnlyItsSide_StopsAtTheMinimumAndAtTheScreen()
    {
        Assert.Equal(new ShotRect(100, 100, 340, 200), ShotLayout.Drag(Sel, ShotLayout.Handle.E, 40, 99, Screen, 16));   // E ignores dy
        Assert.Equal(new ShotRect(100, 100, 116, 200), ShotLayout.Drag(Sel, ShotLayout.Handle.E, -500, 0, Screen, 16));  // not past W + min
        Assert.Equal(new ShotRect(0, 100, 300, 200), ShotLayout.Drag(Sel, ShotLayout.Handle.W, -1000, 0, Screen, 16));
        Assert.Equal(new ShotRect(100, 60, 300, 200), ShotLayout.Drag(Sel, ShotLayout.Handle.N, 77, -40, Screen, 16));
        Assert.Equal(new ShotRect(100, 100, 300, 600), ShotLayout.Drag(Sel, ShotLayout.Handle.S, 0, 900, Screen, 16));
        Assert.Equal(new ShotRect(284, 184, 300, 200), ShotLayout.Drag(Sel, ShotLayout.Handle.NW, 500, 500, Screen, 16)); // both, at the minimum
        Assert.Equal(new ShotRect(100, 100, 1000, 600), ShotLayout.Drag(Sel, ShotLayout.Handle.SE, 5000, 5000, Screen, 16));
        Assert.Equal(new ShotRect(268, 100, 300, 200), ShotLayout.Drag(Sel, ShotLayout.Handle.W, 500, 0, Screen, ShotLayout.MinSize(192))); // the 200 % minimum
    }

    [Theory]
    [InlineData(ShotLayout.Handle.E)]
    [InlineData(ShotLayout.Handle.S)]
    [InlineData(ShotLayout.Handle.SE)]
    [InlineData(ShotLayout.Handle.NE)]
    [InlineData(ShotLayout.Handle.SW)]
    [InlineData(ShotLayout.Handle.W)]
    [InlineData(ShotLayout.Handle.N)]
    [InlineData(ShotLayout.Handle.NW)]
    public void ASelectionSmallerThanTheMinimumAtTheScreensCornerStaysOnTheScreen(ShotLayout.Handle h)
    {
        // 5×5 in the bottom-right corner and in the top-left corner (both are allowed: a selection of 4 px and up is kept): a press
        // alone changes nothing, and no drag puts an edge off the screen
        foreach (var tiny in new[] { new ShotRect(995, 595, 1000, 600), new ShotRect(0, 0, 5, 5) })
        {
            Assert.Equal(tiny, ShotLayout.Drag(tiny, h, 0, 0, Screen, 16));
            foreach (var (dx, dy) in new[] { (30, 30), (-30, -30), (3, -3), (-3, 3), (5000, 5000), (-5000, -5000) })
            {
                var r = ShotLayout.Drag(tiny, h, dx, dy, Screen, 16);
                Assert.True(r.Left >= 0 && r.Top >= 0 && r.Right <= 1000 && r.Bottom <= 600 && !r.IsEmpty, $"{h} {tiny} by ({dx}, {dy}) -> {r}");
            }
        }
        Assert.Equal(new ShotRect(995, 595, 1000, 600), ShotLayout.Drag(new ShotRect(995, 595, 1000, 600), ShotLayout.Handle.W, 3, 0, Screen, 16)); // can't shrink below its own size
        Assert.Equal(new ShotRect(0, 0, 35, 35), ShotLayout.Drag(new ShotRect(0, 0, 5, 5), ShotLayout.Handle.SE, 30, 30, Screen, 16));             // but grows
    }

    [Fact]
    public void DraggingATinySelectionsCornerOnTheOverlayKeepsItOpen()
    {
        // the overlay case behind the rule above: an edge off the screen made the redraw throw and the overlay close
        using var o = Overlay();
        o.Select(new ShotRect(394, 294, 400, 300));
        o.Down(399, 299); o.Move(399, 299); o.Move(420, 330); o.Up(420, 330);
        Assert.Equal(new ShotRect(394, 294, 400, 300), o.Selection);
        Assert.Equal((6, 6), (o.Result().Width, o.Result().Height));
    }

    [Theory]
    [InlineData(ShotLayout.Handle.N, 32645)]
    [InlineData(ShotLayout.Handle.S, 32645)]
    [InlineData(ShotLayout.Handle.W, 32644)]
    [InlineData(ShotLayout.Handle.E, 32644)]
    [InlineData(ShotLayout.Handle.NW, 32642)]
    [InlineData(ShotLayout.Handle.SE, 32642)]
    [InlineData(ShotLayout.Handle.NE, 32643)]
    [InlineData(ShotLayout.Handle.SW, 32643)]
    [InlineData(ShotLayout.Handle.Move, 32646)]
    [InlineData(ShotLayout.Handle.None, 0)]
    public void EachHandleShowsItsResizeCursor(ShotLayout.Handle h, int cursor) => Assert.Equal(cursor, ShotLayout.CursorFor(h));

    [Fact]
    public void TheBarFollowsAMovedSelectionAndStaysInsideItsMonitor()
    {
        // a second monitor right of the first; the selection moved to its bottom-right corner and to its top edge
        var monitor = new ShotRect(1920, 0, 3840, 1080);
        var screen = new ShotRect(0, 0, 3840, 1080);
        var (bw, bh) = (ShotLayout.BarWidth(34, 4), ShotLayout.BarHeight(34, 4));
        foreach (var (dx, dy) in new[] { (9999, 9999), (9999, -9999), (-1500, 0) })
        {
            var moved = ShotLayout.Drag(new ShotRect(2400, 400, 2600, 500), ShotLayout.Handle.Move, dx, dy, screen, 16);
            var (x, y) = ShotLayout.BarPosition(moved, monitor, bw, bh, 8);
            Assert.True(x >= monitor.Left && x + bw <= monitor.Right && y >= monitor.Top && y + bh <= monitor.Bottom, $"{moved} -> bar ({x}, {y})");
        }
    }

    [Fact]
    public void EightHandleSquaresSitOnTheBorder()
    {
        var squares = ShotLayout.HandleSquares(Sel, 7).ToList();
        Assert.Equal(8, squares.Count);
        Assert.Contains(new ShotRect(97, 97, 104, 104), squares);     // top-left corner, centered on it
        Assert.Contains(new ShotRect(296, 196, 303, 203), squares);   // bottom-right
        Assert.DoesNotContain(squares, q => q.Contains(200, 150));    // none in the middle
    }

    static ScreenshotOverlay Overlay(int w = 400, int h = 300)
    {
        var o = new ScreenshotOverlay(() => new ScreenshotSettings(), (_, _, _) => { }, window: false);
        o.Load(Enumerable.Range(0, w * h).Select(i => unchecked((int)0xFF000000) | (i % w) << 8 | (i / w)).ToArray(), new ShotRect(0, 0, w, h)); // each pixel says where it is
        o.Select(Sel);
        return o;
    }

    [Fact]
    public void DraggingAnEdgeResizesTheSelection_TheDrawingsStayOnTheScreen()
    {
        using var o = Overlay();
        var line = new ShotMark(ShotTool.Line, 0xFF0000, [(150, 150), (250, 150)]);
        o.Add(line);
        o.Down(299, 150); o.Move(339, 150); o.Up(339, 150);
        Assert.Equal(new ShotRect(100, 100, 340, 200), o.Selection);
        o.Down(100, 150); o.Move(130, 150); o.Up(130, 150);   // the left edge in: the crop changes, the line stays where it was
        Assert.Equal(new ShotRect(130, 100, 340, 200), o.Selection);
        Assert.Equal(line.Points, o.Marks[0].Points);
        var (w, _, px) = o.Result();
        Assert.Equal(210, w);
        Assert.Equal(0xFF0000, Rgb(px[50 * w + (200 - 130)]));   // screen (200, 150) is now column 70 of the result
    }

    [Fact]
    public void DraggingInsideMovesTheAreaAndTheDrawingsWithIt()
    {
        using var o = Overlay();
        o.Add(new ShotMark(ShotTool.Line, 0xFF0000, [(150, 150), (250, 150)]));
        var before = o.Result().Pixels;
        o.Down(200, 150); o.Move(230, 170); o.Up(230, 170);
        Assert.Equal(new ShotRect(130, 120, 330, 220), o.Selection);
        Assert.Equal(new (int X, int Y)[] { (180, 170), (280, 170) }, o.Marks[0].Points);
        var (w, h, px) = o.Result();
        Assert.Equal((200, 100), (w, h));
        Assert.Equal(0xFF0000, Rgb(px[50 * w + 100]));          // the line, same place inside the area
        Assert.Equal((130 + 10) << 8 | (120 + 10), Rgb(px[10 * w + 10]));   // what's under it is the screen at its new place
        Assert.NotEqual(before[10 * w + 10], px[10 * w + 10]);
    }

    [Fact]
    public void WithAToolOnADragInsideDrawsAndTheAreaStays()
    {
        using var o = Overlay();
        o.SetTool(ShotTool.Pen);
        o.Down(200, 150); o.Move(230, 170); o.Up(230, 170);
        Assert.Equal(Sel, o.Selection);
        Assert.Equal(ShotTool.Pen, Assert.Single(o.Marks).Tool);
    }

    [Fact]
    public void APressWhileAStrokeIsStillOpenDropsItFromTheScreenToo()
    {
        // the button-up of the first stroke never came (capture lost): the next press drops it, on screen as in the result
        using var o = Overlay();
        o.SetTool(ShotTool.Marker);
        o.Down(150, 130); o.Move(250, 130);
        o.Down(150, 180); o.Move(250, 180);
        var screenAt = (200 << 8) | 130;   // the sample screen: each pixel says where it is
        Assert.Equal(screenAt, Rgb(o.RenderFrame(96)[130 * 400 + 200]));   // while the second stroke is drawn, the first is gone
        o.Up(250, 180);
        Assert.Equal(screenAt, Rgb(o.RenderFrame(96)[130 * 400 + 200]));
        Assert.Single(o.Marks);
    }

    [Fact]
    public void AMarkerStrokeShowsWhileTheMouseMoves_AsTheFinishedStrokeWould()
    {
        // the overlay draws each move's segment as it comes (no redraw of the whole stroke per move): the frame shown mid-stroke has
        // the stroke so far, exactly as drawing it whole would, crossing itself included
        var screen = Fill(200, 300, Gray);
        var sel = new ShotRect(10, 30, 190, 100);
        using var o = new ScreenshotOverlay(() => new ScreenshotSettings(), (_, _, _) => { }, window: false);
        o.Load(screen, new ShotRect(0, 0, 200, 300));
        o.Select(sel);
        o.SetTool(ShotTool.Marker);
        (int X, int Y)[] path = [(40, 60), (100, 60), (100, 80), (60, 40), (40, 60)];
        o.Down(path[0].X, path[0].Y);
        var redraws = o.FullRedraws;
        for (var i = 1; i < path.Length; i++)
        {
            var (p, from) = (path[i], path[i - 1]);
            o.Move(p.X, p.Y);
            Assert.Equal(redraws, o.FullRedraws);   // a move never rebuilds the selection (that made the marker lag)...
            var r = o.LastInvalidated;               // ...and repaints only its own segment and the stroke's width around it
            Assert.True(r.Contains(p.X, p.Y) && r.Contains(from.X, from.Y), $"move to {p}: repainted {r}");
            Assert.True(r.Width <= Math.Abs(p.X - from.X) + ShotDrawing.MarkerWidth + 3 && r.Height <= Math.Abs(p.Y - from.Y) + ShotDrawing.MarkerWidth + 3, $"move to {p}: repainted {r}");
        }
        var frame = o.RenderFrame(96);   // the button is still down

        var expected = Fill(200, 300, Gray);
        ShotDrawing.Draw(expected, 200, 300, new ShotMark(ShotTool.Marker, o.Color, path), sel);
        for (var y = 35; y < 95; y++)   // inside the selection, off its border
            for (var x = 15; x < 185; x++)
                Assert.True(Rgb(expected[y * 200 + x]) == Rgb(frame[y * 200 + x]), $"pixel ({x}, {y})");
        Assert.NotEqual(Rgb(Gray), Rgb(frame[60 * 200 + 70]));   // the stroke is there

        o.Up(40, 60);
        Assert.Equal(Rgb(expected[60 * 200 + 70]), Rgb(o.RenderFrame(96)[60 * 200 + 70]));   // and stays the same once committed
    }
}
