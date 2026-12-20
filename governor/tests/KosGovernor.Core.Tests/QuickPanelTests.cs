using Xunit;
using static KosGovernor.Core.NativeUi;

namespace KosGovernor.Core.Tests;

/// <summary>The quick panel's logic (Panel\QuickPanelModel.cs, QuickPanelPaint.cs): rows, keys, the full-screen layout in blocks, clicks,
/// moves, what fits a small screen, the alpha over the game, the exclusive full-screen refusal, its settings, and the frame limit changed
/// while gamemode is on.</summary>
public sealed class QuickPanelTests
{
    static readonly PanelData Data = new()
    {
        Gamemode = true, Profiles = ["Basic", "Competitive"], Profile = 0, FpsLimit = 144, Rtss = true, Volume = 40, Muted = false,
        Apps = [.. Enumerable.Range(1, 7).Select(i => new PanelApp($"a{i}", $"App {i}", 50, false))],
        Outputs = [new("o1", "Speakers", false), new("o2", "Headset", true)],
        Fps = 141, Cpu = 23, CpuTemp = 61, Gpu = -1, GpuTemp = 70, Recording = true, ReplayState = "Recording",
        Deck = [.. Enumerable.Range(1, 8).Select(i => new PanelButton($"d{i}", $"Button {i}"))], GpuOn = "Silent", GpuOff = null, GpuApplied = true,
    };

    static List<PanelRow> All(PanelData d) => QuickPanelModel.Rows(d, QuickPanelSettings.AllItems);
    static PanelLayout Layout(List<PanelRow> rows, PanelData? d = null, int w = 1920, int h = 1080) => QuickPanelModel.Layout(rows, d ?? Data, w, h);
    static int R(List<PanelRow> rows, string item, string? id = null) => rows.FindIndex(r => r.Item == item && (id is null || r.Id == id));
    static PanelCell Cell(PanelLayout l, List<PanelRow> rows, string item, string? id = null) => l.Cells.Single(c => c.Row == R(rows, item, id));
    static (int X, int Y) Mid(PanelBox b) => (b.X + b.W / 2, b.Y + b.H / 2);

    [Fact]
    public void TheSelectionFindsItsRowInFreshData()
    {
        var rows = All(Data);
        // another output chosen: the output row has the new device's id and is still the selected row (it was lost and the selection
        // went to the top in real use, so Left could not choose the first output again)
        var output = rows[R(rows, "output")];
        var after = All(Data with { Outputs = [new("o1", "Speakers", true), new("o2", "Headset", false)] });
        Assert.Equal(R(after, "output"), QuickPanelModel.Find(after, output));
        // a program's row is found by its own id when two share a name; a row that is gone is -1
        var app = rows[R(rows, "apps", "a3")];
        var renamed = All(Data with { Apps = [.. Data.Apps.Select(a => a with { Name = "Same" })] });
        Assert.Equal(-1, QuickPanelModel.Find(renamed, app));
        var same = All(Data with { Apps = [new("a9", "App 3", 50, false), .. Data.Apps] });
        Assert.Equal(R(same, "apps", "a3"), QuickPanelModel.Find(same, app));
        Assert.Equal(-1, QuickPanelModel.Find(All(Data with { Deck = [] }), rows[R(rows, "deck", "d2")]));
    }

    [Fact]
    public void TheRowsFollowTheChosenPartsInTheirOrderWithAtMost5ProgramsAnd6Buttons()
    {
        var rows = All(Data);
        Assert.Equal(["readings", "gamemode", "gpu", "profile", "fps-limit", "volume", "apps", "output", "clip", "screenshot", "deck"], rows.Select(r => r.Item).Distinct());
        Assert.Equal(QuickPanelModel.MaxApps, rows.Count(r => r.Item == "apps"));
        Assert.Equal(QuickPanelModel.MaxDeck, rows.Count(r => r.Item == "deck"));
        Assert.Equal(["readings", "volume"], QuickPanelModel.Rows(Data, ["readings", "volume"]).Select(r => r.Item));
        Assert.Equal("Headset", rows.Single(r => r.Item == "output").Value);
        Assert.Equal("FPS 141 · CPU 23 % 61 °C · GPU 70 °C", rows.Single(r => r.Item == "readings").Value);
        Assert.Equal("No readings", QuickPanelModel.Readings(new PanelData()));
    }

    [Fact]
    public void TheReadingsAreBigNumbersWithWhatIsKnown()
    {
        Assert.Equal([("FPS", "141", ""), ("CPU", "23 %", "61 °C"), ("GPU", "70 °C", "")], QuickPanelModel.Stats(Data));
        Assert.Equal([("No readings", "", "")], QuickPanelModel.Stats(new PanelData()));
        var l = Layout(All(Data));
        Assert.Equal(["FPS", "CPU", "GPU"], l.Stats.Select(s => s.Name));
        Assert.True(l.Stats.Zip(l.Stats.Skip(1)).All(p => p.First.Box.Right < p.Second.Box.X && p.First.Box.Y == p.Second.Box.Y)); // side by side
        Assert.InRange(l.Stats[0].Box.X - (1920 - l.Stats[^1].Box.Right), -1, 1); // centered
        Assert.Empty(Layout(QuickPanelModel.Rows(Data, ["volume"])).Stats); // not chosen: no cards
    }

    [Fact]
    public void TheBlocksHoldTheirPartsAndNeighboursShareALine()
    {
        var rows = All(Data);
        var l = Layout(rows);
        Assert.Equal([0, 1, 2], l.Blocks.Select(b => b.Index));
        Assert.Equal(["gamemode", "gpu", "profile", "fps-limit"], l.Blocks[0].Cells.Select(c => rows[c.Row].Item));
        Assert.Equal(["volume", "apps", "apps", "apps", "apps", "apps", "output"], l.Blocks[1].Cells.Select(c => rows[c.Row].Item));
        Assert.Equal(["clip", "screenshot", "deck", "deck", "deck", "deck", "deck", "deck"], l.Blocks[2].Cells.Select(c => rows[c.Row].Item));
        Assert.True(l.Blocks.Zip(l.Blocks.Skip(1)).All(p => p.First.Box.Right < p.Second.Box.X && p.First.Box.Y == p.Second.Box.Y)); // side by side, tops aligned
        Assert.True(l.Stats.Max(s => s.Box.Bottom) < l.Blocks.Min(b => b.Box.Y)); // the readings above
        // two switches side by side, the same size
        var (gm, gpu) = (Cell(l, rows, "gamemode"), Cell(l, rows, "gpu"));
        Assert.Equal((gm.Line, gm.Box.Y, gm.Box.W), (gpu.Line, gpu.Box.Y, gpu.Box.W));
        Assert.True(gpu.Box.X > gm.Box.Right);
        // sliders and choices one per line, all in one card
        var sound = l.Blocks[1];
        Assert.Equal(Enumerable.Range(0, 7), sound.Cells.Select(c => c.Line));
        Assert.Single(sound.Groups);
        Assert.True(sound.Groups[0].Lines && sound.Cells.All(c => sound.Groups[0].Box.Contains(c.Box.X, c.Box.Y) && c.Box.Bottom <= sound.Groups[0].Box.Bottom));
        // Stream Deck buttons three across
        var deck = l.Blocks[2].Cells.Where(c => rows[c.Row].Item == "deck").ToList();
        Assert.Equal([1, 1, 1, 2, 2, 2], deck.Select(c => c.Line));
        Assert.True(deck[0].Box.Right < deck[1].Box.X && deck[1].Box.Right < deck[2].Box.X);
        // a lone switch, and the last button of an odd run, take the whole line
        var few = QuickPanelModel.Rows(Data, ["gamemode", "profile", "screenshot"]);
        var lf = Layout(few);
        var inner = QuickPanelModel.BlockWidth - 2 * QuickPanelModel.BlockPad;
        Assert.Equal((inner, inner), (Cell(lf, few, "gamemode").Box.W, Cell(lf, few, "screenshot").Box.W));
        var tiles = QuickPanelModel.Rows(Data, ["clip", "screenshot", "deck"]);
        Assert.Equal((inner - QuickPanelModel.TileGap) / 2, Cell(Layout(tiles), tiles, "screenshot").Box.W); // an even run: halves
        // Save clip saying why it can't be used takes the whole line (its reason is read, not cut), and so does Screenshot after it
        var waiting = QuickPanelModel.Rows(Data with { Recording = false, ReplayState = "On: waits for gamemode" }, ["clip", "screenshot"]);
        var lw = Layout(waiting);
        Assert.Equal((inner, inner), (Cell(lw, waiting, "clip").Box.W, Cell(lw, waiting, "screenshot").Box.W));
        Assert.Equal((0, 1), (Cell(lw, waiting, "clip").Line, Cell(lw, waiting, "screenshot").Line));
        var one = QuickPanelModel.Rows(Data with { Deck = [new("d1", "Button 1")] }, ["deck"]);
        Assert.Equal((inner - 2 * QuickPanelModel.TileGap) / 3, Layout(one).Cells.Single().Box.W); // a Stream Deck button stays a third
    }

    [Fact]
    public void ABlockWithNothingChosenIsLeftOutAndTheUsersOrderHoldsInsideABlock()
    {
        var rows = QuickPanelModel.Rows(Data, ["fps-limit", "volume", "gamemode"]);
        var l = Layout(rows);
        Assert.Equal([0, 1], l.Blocks.Select(b => b.Index));
        Assert.Equal(["fps-limit", "gamemode"], l.Blocks[0].Cells.Select(c => rows[c.Row].Item));
        Assert.True(Cell(l, rows, "fps-limit").Box.Y < Cell(l, rows, "gamemode").Box.Y);
        Assert.InRange(l.Blocks[0].Box.X - (1920 - l.Blocks[^1].Box.Right), -1, 1); // the two left centered
        Assert.Empty(Layout(QuickPanelModel.Rows(Data, ["readings"])).Blocks);
    }

    [Fact]
    public void WhatCantBeUsedNowIsShownButSkipped()
    {
        var d = Data with { Rtss = false, Recording = false, ReplayState = "On: waits for gamemode", GpuOn = null, Profiles = ["Basic"], Volume = -1 };
        var rows = All(d);
        var l = Layout(rows, d);
        foreach (var item in new[] { "fps-limit", "clip", "gpu", "profile", "volume" }) Assert.False(rows.First(r => r.Item == item).Interactive, item);
        Assert.Equal("RTSS isn't installed", rows.Single(r => r.Item == "fps-limit").Value);
        Assert.Equal("On: waits for gamemode", rows.Single(r => r.Item == "clip").Value);
        Assert.False(All(Data with { FpsHeld = "Held off (anti-cheat mode)" }).Single(r => r.Item == "fps-limit").Interactive);
        Assert.False(rows.Single(r => r.Item == "readings").Interactive); // a reading is never selected
        Assert.DoesNotContain(l.Cells, c => c.Row == R(rows, "readings"));  // it is a card, not a tile
        // the moves skip them all
        var gamemode = R(rows, "gamemode");
        Assert.Equal(gamemode, QuickPanelModel.Move(l, rows, -1, PanelKey.Home));
        Assert.Equal(gamemode, QuickPanelModel.Move(l, rows, gamemode, PanelKey.Right)); // the GPU profile beside it can't be used
        Assert.Equal(gamemode, QuickPanelModel.Move(l, rows, gamemode, PanelKey.Down));  // nor the two choices under it
        Assert.Equal(gamemode, QuickPanelModel.Move(l, rows, gamemode, PanelKey.Up));    // nothing above: it stays
        Assert.Equal(R(rows, "apps", "a1"), QuickPanelModel.Move(l, rows, gamemode, PanelKey.Tab)); // Sound, past the volume
        Assert.Equal(R(rows, "screenshot"), QuickPanelModel.Move(l, rows, R(rows, "apps", "a1"), PanelKey.Tab)); // Capture, past Save clip
        Assert.Equal(R(rows, "deck", "d6"), QuickPanelModel.Move(l, rows, gamemode, PanelKey.End));
    }

    [Fact]
    public void TabGoesFromBlockToBlockAndTheArrowsWithinOne()
    {
        var rows = All(Data);
        var l = Layout(rows);
        int Move(string item, PanelKey key, string? id = null) => QuickPanelModel.Move(l, rows, R(rows, item, id), key);
        Assert.Equal(R(rows, "gamemode"), QuickPanelModel.Move(l, rows, -1, PanelKey.Down)); // nothing selected: the first
        Assert.Equal(R(rows, "volume"), Move("gamemode", PanelKey.Tab));
        Assert.Equal(R(rows, "volume"), Move("fps-limit", PanelKey.Tab));                    // from anywhere in the block: the next block's first
        Assert.Equal(R(rows, "clip"), Move("volume", PanelKey.Tab));
        Assert.Equal(R(rows, "gamemode"), Move("deck", PanelKey.Tab, "d4"));                 // wraps
        Assert.Equal(R(rows, "clip"), Move("gamemode", PanelKey.BackTab));
        Assert.Equal(R(rows, "gpu"), Move("gamemode", PanelKey.Right));
        Assert.Equal(R(rows, "gpu"), Move("gpu", PanelKey.Right));                           // the edge: it stays
        Assert.Equal(R(rows, "gamemode"), Move("gpu", PanelKey.Left));
        Assert.Equal(R(rows, "profile"), Move("gpu", PanelKey.Down));
        Assert.Equal(R(rows, "fps-limit"), Move("profile", PanelKey.Down));
        Assert.Equal(R(rows, "fps-limit"), Move("fps-limit", PanelKey.Down));                // the block's bottom: it stays, never into the next block
        Assert.Equal(R(rows, "gamemode"), Move("profile", PanelKey.Up));                     // the nearest tile above (a tie: the first)
        Assert.Equal(R(rows, "deck", "d3"), Move("screenshot", PanelKey.Down));              // the nearest of three under the right-hand tile
        Assert.Equal(R(rows, "deck", "d1"), Move("clip", PanelKey.Down));
        Assert.Equal(R(rows, "screenshot"), Move("deck", PanelKey.Up, "d3"));
        Assert.Equal(R(rows, "deck", "d5"), Move("deck", PanelKey.Right, "d4"));
        Assert.Equal(R(rows, "apps", "a1"), Move("volume", PanelKey.Down));
        Assert.Equal(R(rows, "gamemode"), Move("deck", PanelKey.Home, "d2"));
        Assert.Equal(R(rows, "deck", "d6"), Move("gamemode", PanelKey.End));
        Assert.Equal(-1, QuickPanelModel.Move(Layout([]), [], -1, PanelKey.Home));          // nothing to select
    }

    static PanelCommand? On(string item, PanelKey key, PanelData? d = null, string? id = null)
    {
        d ??= Data;
        var row = All(d).First(r => r.Item == item && (id is null || r.Id == id));
        return QuickPanelModel.Key(row, key, d);
    }

    [Fact]
    public void EachKeyAsksForWhatItsRowShows()
    {
        Assert.Equal(new PanelCommand(PanelAction.Gamemode, 0), On("gamemode", PanelKey.Enter));
        Assert.Equal(new PanelCommand(PanelAction.Gamemode, 1), On("gamemode", PanelKey.Enter, Data with { Gamemode = false }));
        Assert.Equal(new PanelCommand(PanelAction.Profile, 1), On("profile", PanelKey.Left)); // wraps around
        Assert.Equal(new PanelCommand(PanelAction.Profile, 1), On("profile", PanelKey.Right));
        Assert.Equal(new PanelCommand(PanelAction.FpsLimit, 165), On("fps-limit", PanelKey.Right));
        Assert.Equal(new PanelCommand(PanelAction.FpsLimit, 120), On("fps-limit", PanelKey.Left));
        Assert.Equal(new PanelCommand(PanelAction.Volume, 45), On("volume", PanelKey.Right));
        Assert.Equal(new PanelCommand(PanelAction.Volume, 0), On("volume", PanelKey.Left, Data with { Volume = 3 }));
        Assert.Equal(new PanelCommand(PanelAction.Volume, 100), On("volume", PanelKey.Right, Data with { Volume = 98 }));
        Assert.Equal(new PanelCommand(PanelAction.Mute, 1), On("volume", PanelKey.Enter));
        Assert.Equal(new PanelCommand(PanelAction.AppVolume, 45, "a2"), On("apps", PanelKey.Left, id: "a2"));
        Assert.Equal(new PanelCommand(PanelAction.AppMute, 1, "a2"), On("apps", PanelKey.Enter, id: "a2"));
        Assert.Equal(new PanelCommand(PanelAction.Output, 0, "o1"), On("output", PanelKey.Right)); // the one after the default, wrapping
        Assert.Equal(new PanelCommand(PanelAction.Clip), On("clip", PanelKey.Enter));
        Assert.Null(On("clip", PanelKey.Left));
        Assert.Equal(new PanelCommand(PanelAction.Deck, 0, "d3"), On("deck", PanelKey.Enter, id: "d3"));
        Assert.Equal(new PanelCommand(PanelAction.Gpu, 0), On("gpu", PanelKey.Enter)); // applied: back
        Assert.Null(On("clip", PanelKey.Enter, Data with { Recording = false })); // a row that can't be used does nothing
        // switches and buttons sit side by side: Left and Right there move, they never switch gamemode or the GPU profile
        foreach (var item in new[] { "gamemode", "gpu", "screenshot", "deck" })
            foreach (var key in new[] { PanelKey.Left, PanelKey.Right }) Assert.Null(On(item, key));
        foreach (var key in new[] { PanelKey.Tab, PanelKey.BackTab, PanelKey.Up, PanelKey.Down, PanelKey.Home, PanelKey.End }) Assert.Null(On("volume", key)); // moves only
    }

    [Theory]
    [InlineData(0, 1, 30)]
    [InlineData(144, 1, 165)]
    [InlineData(100, 1, 120)]  // a limit set elsewhere steps to its neighbour
    [InlineData(100, -1, 90)]
    [InlineData(30, -1, 0)]    // down from the lowest: no limit
    [InlineData(0, -1, 0)]
    [InlineData(360, 1, 360)]
    [InlineData(500, -1, 360)]
    public void TheFrameLimitStepsThroughItsList(int now, int step, int next) => Assert.Equal(next, QuickPanelModel.NextFps(now, step));

    [Fact]
    public void ClicksHitTheArrowsTheBarTheTileAndOffTheBlocks()
    {
        var rows = All(Data);
        var l = Layout(rows);
        var profile = Cell(l, rows, "profile");
        var (previous, next) = QuickPanelModel.Arrows(l, profile);
        Assert.Equal((R(rows, "profile"), PanelPart.Previous, -1), QuickPanelModel.Hit(l, rows, previous.X + 2, previous.Y + 2));
        Assert.Equal((R(rows, "profile"), PanelPart.Next, -1), QuickPanelModel.Hit(l, rows, next.Right - 2, next.Y + 2));
        Assert.Equal((R(rows, "profile"), PanelPart.Row, -1), QuickPanelModel.Hit(l, rows, profile.Box.X + 40, Mid(profile.Box).Y));
        Assert.True(next.Right <= profile.Box.Right && previous.X > profile.Box.X + QuickPanelModel.LabelLeft + QuickPanelModel.LabelWidth);
        var volume = Cell(l, rows, "volume");
        var (left, right) = QuickPanelModel.Bar(l, volume);
        Assert.Equal((R(rows, "volume"), PanelPart.Bar, 50), QuickPanelModel.Hit(l, rows, (left + right) / 2, Mid(volume.Box).Y));
        Assert.Equal((R(rows, "volume"), PanelPart.Bar, 0), QuickPanelModel.Hit(l, rows, left - 3, Mid(volume.Box).Y));   // just left of the bar: 0
        Assert.Equal((R(rows, "volume"), PanelPart.Bar, 100), QuickPanelModel.Hit(l, rows, right + 3, Mid(volume.Box).Y)); // past its end: 100
        Assert.Equal((R(rows, "volume"), PanelPart.Row, -1), QuickPanelModel.Hit(l, rows, volume.Box.X + 40, Mid(volume.Box).Y)); // its name
        var gpu = Cell(l, rows, "gpu");
        Assert.Equal((R(rows, "gpu"), PanelPart.Row, -1), QuickPanelModel.Hit(l, rows, Mid(gpu.Box).X, Mid(gpu.Box).Y));
        var (dx, dy) = Mid(Cell(l, rows, "deck", "d5").Box);
        Assert.Equal((R(rows, "deck", "d5"), PanelPart.Row, -1), QuickPanelModel.Hit(l, rows, dx, dy));
        // in a block but on no tile (its title): nothing; off every block (the title bar, a reading, between blocks, the foot): outside
        var game = l.Blocks[0];
        Assert.Equal((-1, PanelPart.None, -1), QuickPanelModel.Hit(l, rows, Mid(game.Title).X, Mid(game.Title).Y));
        foreach (var (x, y) in new[] { Mid(l.Top), Mid(l.Stats[1].Box), (game.Box.Right + 5, game.Box.Y + 40), Mid(l.Keys), (5, 1075) })
            Assert.Equal((-1, PanelPart.Outside, -1), QuickPanelModel.Hit(l, rows, x, y));
        // a tile that can't be used now takes the click, but it does nothing
        var off = Data with { Recording = false };
        var rowsOff = All(off);
        var lo = Layout(rowsOff, off);
        var (cx, cy) = Mid(Cell(lo, rowsOff, "clip").Box);
        Assert.Equal((R(rowsOff, "clip"), PanelPart.None, -1), QuickPanelModel.Hit(lo, rowsOff, cx, cy));
    }

    [Theory]
    [InlineData(1920, 1080, false)]
    [InlineData(2560, 1440, false)]
    [InlineData(1366, 768, false)] // the gap over the readings gives way, nothing shrinks
    [InlineData(1280, 720, true)]
    [InlineData(911, 512, true)]   // 1366×768 at 150 %
    [InlineData(1280, 800, true)]  // 1920×1200 at 150 %
    public void EverythingFitsTheScreenWithoutOverlapOrCut(int w, int h, bool shrinks)
    {
        var rows = All(Data);
        var l = Layout(rows, Data, w, h);
        var boxes = new[] { l.Top, l.Keys }.Concat(l.Stats.Select(s => s.Box)).Concat(l.Blocks.Select(b => b.Box)).Concat(l.Cells.Select(c => c.Box));
        Assert.All(boxes, b => Assert.True(b.X >= 0 && b.Y >= 0 && b.Right <= w && b.Bottom <= h && b.W > 0 && b.H > 0, $"{b} on {w}x{h}"));
        foreach (var b in l.Blocks)
        {
            Assert.All(b.Cells, c => Assert.True(c.Box.X >= b.Box.X && c.Box.Right <= b.Box.Right && c.Box.Y >= b.Title.Bottom && c.Box.Bottom <= b.Box.Bottom, $"{c}"));
            var cells = b.Cells.Select(c => c.Box).ToList();
            for (var i = 0; i < cells.Count; i++)
                for (var j = i + 1; j < cells.Count; j++)
                    Assert.False(cells[i].X < cells[j].Right && cells[j].X < cells[i].Right && cells[i].Y < cells[j].Bottom && cells[j].Y < cells[i].Bottom, $"{cells[i]} and {cells[j]}");
        }
        Assert.True(l.Top.Bottom <= l.Stats.Min(s => s.Box.Y) && l.Stats.Max(s => s.Box.Bottom) <= l.Blocks.Min(b => b.Box.Y) && l.Blocks.Max(b => b.Box.Bottom) <= l.Keys.Y);
        // 1080p and up: the mockup's sizes and the whole gap over the readings; smaller: the gap first, then everything alike
        if (w >= 1920) Assert.Equal((1.0, QuickPanelModel.TopPad + QuickPanelModel.TopHeight + QuickPanelModel.GapMax, QuickPanelModel.BlockWidth), (l.Scale, l.Stats[0].Box.Y, l.Blocks[0].Box.W));
        else if (!shrinks) Assert.Equal(1.0, l.Scale);
        else Assert.InRange(l.Scale, 0.65, 0.99);
        // a short screen: the gap over the readings gives way before anything shrinks
        var shortScreen = Layout(rows, Data, 1920, 700);
        Assert.Equal(1.0, shortScreen.Scale);
        Assert.InRange(shortScreen.Stats[0].Box.Y, QuickPanelModel.TopPad + QuickPanelModel.TopHeight + QuickPanelModel.GapMin + 1, QuickPanelModel.TopPad + QuickPanelModel.TopHeight + QuickPanelModel.GapMax - 1);
        Assert.Equal(700 - QuickPanelModel.KeysBottom, shortScreen.Keys.Bottom);
        Assert.InRange(l.Blocks[0].Box.W - l.S(QuickPanelModel.BlockWidth), -1, 1); // every size alike
    }

    [Fact]
    public void OverTheDimTheGameShowsTheCardsAreOpaqueAndTextReads()
    {
        // a 4×2 surface: the top line over the game, the bottom line a card
        uint[] px = [0, 0x00F2F2F2, 0x00101010, 0x00938C8C, 0x000B0A0A, 0, 0x00F2F2F2, 0x00262222];
        QuickPanelPaint.Alpha(px, 4, new Rect { Right = 4, Bottom = 2 }, [new Rect { Top = 1, Right = 4, Bottom = 2 }]);
        Assert.Equal(QuickPanelPaint.DimPixel, px[0]);  // the game, dimmed
        Assert.Equal(0xF2F2F2F2u, px[1]);               // bright text over it: as opaque as it is bright
        Assert.Equal(0xA6101010u, px[2]);               // faint text: never less than the dim itself
        Assert.Equal(0xA6938C8Cu, px[3]);
        Assert.Equal(0xFF0B0A0Au, px[4]);               // a card: opaque
        Assert.Equal(QuickPanelPaint.DimPixel, px[5]);  // a card's rounded corner: the game
        Assert.Equal([0xFFF2F2F2u, 0xFF262222u], px[6..]);
        Assert.All(px, p => Assert.True(Math.Max(p & 0xFF, Math.Max((p >> 8) & 0xFF, (p >> 16) & 0xFF)) <= p >> 24)); // premultiplied
        // only the area asked for changes
        uint[] part = [0, 0, 0, 0];
        QuickPanelPaint.Alpha(part, 2, new Rect { Left = 1, Right = 2, Bottom = 2 }, []);
        Assert.Equal([0u, QuickPanelPaint.DimPixel, 0u, QuickPanelPaint.DimPixel], part);
    }

    [Fact]
    public void ThePictureIsTheWindowsDrawing()
    {
        // the Governor's page shows this: the same layout and drawing at 96 DPI (GDI into memory, no window)
        const int w = 960, h = 540;
        var bytes = QuickPanelPaint.Picture(w, h, Data, QuickPanelSettings.AllItems, "Game");
        Assert.Equal(w * h * 4, bytes.Length);
        uint At(int x, int y) => BitConverter.ToUInt32(bytes, (y * w + x) * 4);
        var l = Layout(All(Data), Data, w, h);
        Assert.Equal(QuickPanelPaint.DimPixel, At(2, h / 2));                                   // the game's place, dimmed
        foreach (var b in l.Blocks) Assert.Equal(0xFFu, At(Mid(b.Box).X, b.Box.Y + 3) >> 24);  // each block opaque
        Assert.Equal(0xFFu, At(Mid(l.Stats[0].Box).X, l.Stats[0].Box.Y + 3) >> 24);            // and each reading
        Assert.Contains(Enumerable.Range(0, w * h), i => bytes[i * 4 + 3] is > 0xA6 and < 0xFF); // text over the dim (the title, the key hints)
    }

    // ---- the controller (couch mode's hold of the logo button opens the panel as the overlay) ----

    [Fact]
    public void TheControllersDirectionsWalkEveryBlock_AndReachEveryUsableRow()
    {
        var rows = All(Data);
        var l = Layout(rows);
        int Move(string item, PanelKey key, string? id = null) => QuickPanelModel.PadMove(l, rows, R(rows, item, id), key);
        // inside a block, as the arrow keys
        Assert.Equal(R(rows, "profile"), Move("gpu", PanelKey.Down));
        Assert.Equal(R(rows, "gamemode"), Move("profile", PanelKey.Up));
        Assert.Equal(R(rows, "gpu"), Move("gamemode", PanelKey.Right));
        // past a block's last line: the next block's first; past its first: the last of the block before
        Assert.Equal(R(rows, "volume"), Move("fps-limit", PanelKey.Down));
        Assert.Equal(R(rows, "fps-limit"), Move("volume", PanelKey.Up));
        Assert.Equal(R(rows, "clip"), Move("output", PanelKey.Down));
        Assert.Equal(R(rows, "output"), Move("clip", PanelKey.Up));
        Assert.Equal(R(rows, "output"), Move("screenshot", PanelKey.Up));
        // the panel's two ends: it stays
        Assert.Equal(R(rows, "gamemode"), Move("gamemode", PanelKey.Up));
        Assert.Equal(R(rows, "gpu"), Move("gpu", PanelKey.Up));
        Assert.Equal(R(rows, "deck", "d5"), Move("deck", PanelKey.Down, "d5"));
        // Left and Right past a line's end: the block beside it (they are drawn side by side), at the row nearest the height it was
        // at; of two as near, the one at the side it is come from
        Assert.Equal(R(rows, "volume"), Move("gpu", PanelKey.Right));
        Assert.Equal(R(rows, "gpu"), Move("volume", PanelKey.Left));
        Assert.Equal(R(rows, "apps", "a1"), Move("profile", PanelKey.Right));
        Assert.Equal(R(rows, "apps", "a2"), Move("fps-limit", PanelKey.Right));
        Assert.Equal(R(rows, "clip"), Move("volume", PanelKey.Right));
        Assert.Equal(R(rows, "volume"), Move("clip", PanelKey.Left));
        Assert.Equal(R(rows, "deck", "d4"), Move("output", PanelKey.Right));
        Assert.Equal(R(rows, "apps", "a1"), Move("deck", PanelKey.Left, "d1"));
        // inside a line they still go to the tile beside; at the panel's two sides they stay
        Assert.Equal(R(rows, "deck", "d2"), Move("deck", PanelKey.Right, "d1"));
        Assert.Equal(R(rows, "gamemode"), Move("gamemode", PanelKey.Left));
        Assert.Equal(R(rows, "screenshot"), Move("screenshot", PanelKey.Right));
        Assert.Equal(R(rows, "deck", "d3"), Move("deck", PanelKey.Right, "d3"));
        // nothing selected: the first; nothing usable: none
        Assert.Equal(R(rows, "gamemode"), QuickPanelModel.PadMove(l, rows, -1, PanelKey.Down));
        Assert.Equal(-1, QuickPanelModel.PadMove(Layout([]), [], -1, PanelKey.Down));

        // a block with nothing usable is passed over
        var quiet = Data with { Volume = -1, Apps = [], Outputs = [] };
        var some = All(quiet);
        var sl = Layout(some, quiet);
        Assert.Equal(R(some, "clip"), QuickPanelModel.PadMove(sl, some, R(some, "fps-limit"), PanelKey.Down));
        Assert.Equal(R(some, "fps-limit"), QuickPanelModel.PadMove(sl, some, R(some, "clip"), PanelKey.Up));
        Assert.Equal(R(some, "clip"), QuickPanelModel.PadMove(sl, some, R(some, "gpu"), PanelKey.Right));
        Assert.Equal(R(some, "gpu"), QuickPanelModel.PadMove(sl, some, R(some, "clip"), PanelKey.Left));

        // every usable row is reached with the controller alone, from the first one
        var reached = new HashSet<int>();
        var todo = new Queue<int>([QuickPanelModel.Pad(l, rows, -1, PadKey.Down, Data).Selected]);
        while (todo.TryDequeue(out var at))
            if (reached.Add(at))
                foreach (var key in new[] { PadKey.Up, PadKey.Down, PadKey.Left, PadKey.Right }) todo.Enqueue(QuickPanelModel.Pad(l, rows, at, key, Data).Selected);
        Assert.Equal(Enumerable.Range(0, rows.Count).Where(i => rows[i].Interactive), reached.Order());
    }

    /// <summary>The slider and choice rows of <see cref="Data"/>: the ones Left and Right change, so the ones the controller takes.</summary>
    static readonly (string Item, string? Id)[] Taken = [("profile", null), ("fps-limit", null), ("volume", null), ("apps", "a2"), ("output", null)];

    [Fact]
    public void EachButtonOfTheControllerDoesInThePanelWhatItsKeyDoes()
    {
        var rows = All(Data);
        var l = Layout(rows);
        PadStep On(string item, PadKey key, string? id = null) => QuickPanelModel.Pad(l, rows, R(rows, item, id), key, Data);
        // A is Enter on a switch and on a button
        foreach (var (item, id) in new (string, string?)[] { ("gamemode", null), ("gpu", null), ("clip", null), ("screenshot", null), ("deck", "d3") })
        {
            var row = R(rows, item, id);
            var command = QuickPanelModel.Key(rows[row], PanelKey.Enter, Data);
            Assert.NotNull(command);
            Assert.Equal(new PadStep(row, command), On(item, PadKey.A, id));
        }
        Assert.Equal(new PanelCommand(PanelAction.Gamemode, 0), On("gamemode", PadKey.A).Command);
        Assert.Equal(new PanelCommand(PanelAction.Screenshot), On("screenshot", PadKey.A).Command);
        // on a slider or a choice A takes the row and asks nothing (TakenByA_ASliderOrAChoiceChangesWithLeftAndRight)
        foreach (var (item, id) in Taken) Assert.Equal(new PadStep(R(rows, item, id), null, Held: true), On(item, PadKey.A, id));
        // the four directions always move and ask nothing: Left and Right never change a row that isn't taken
        Assert.Equal(new PadStep(R(rows, "gpu")), On("volume", PadKey.Left));
        Assert.Equal(new PadStep(R(rows, "clip")), On("volume", PadKey.Right));
        Assert.Equal(new PadStep(R(rows, "apps", "a1")), On("profile", PadKey.Right));
        Assert.Equal(new PadStep(R(rows, "deck", "d4")), On("output", PadKey.Right));
        Assert.Equal(new PadStep(R(rows, "gpu")), On("gamemode", PadKey.Right));
        Assert.Equal(new PadStep(R(rows, "gamemode")), On("gpu", PadKey.Left));
        Assert.Equal(new PadStep(R(rows, "screenshot")), On("clip", PadKey.Right));
        Assert.Equal(new PadStep(R(rows, "volume")), On("fps-limit", PadKey.Down));
        Assert.Equal(new PadStep(R(rows, "fps-limit")), On("volume", PadKey.Up));
        Assert.Equal(new PadStep(R(rows, "profile")), On("fps-limit", PadKey.Up));
        foreach (var (item, id) in Taken)
            foreach (var key in new[] { PadKey.Up, PadKey.Down, PadKey.Left, PadKey.Right }) Assert.Null(On(item, key, id).Command);
        // Y mutes a slider (A did, before it took the row) and nothing else
        Assert.Equal(new PadStep(R(rows, "volume"), new PanelCommand(PanelAction.Mute, 1)), On("volume", PadKey.Y));
        Assert.Equal(new PadStep(R(rows, "apps", "a2"), new PanelCommand(PanelAction.AppMute, 1, "a2")), On("apps", PadKey.Y, "a2"));
        foreach (var item in new[] { "gamemode", "profile", "fps-limit", "output", "clip", "screenshot" }) Assert.Equal(new PadStep(R(rows, item)), On(item, PadKey.Y));
        // B closes from anywhere; no other button does
        Assert.Equal(new PadStep(R(rows, "volume"), null, Close: true), On("volume", PadKey.B));
        Assert.Equal(new PadStep(-1, null, Close: true), QuickPanelModel.Pad(l, rows, -1, PadKey.B, Data));
        foreach (var key in Enum.GetValues<PadKey>().Where(k => k != PadKey.B)) Assert.False(On("clip", key).Close);
        // X is the one button the panel has no use for
        foreach (var item in new[] { "clip", "volume", "profile" }) Assert.Equal(new PadStep(R(rows, item)), On(item, PadKey.X));
        // nothing to select: A asks nothing
        Assert.Equal(new PadStep(-1), QuickPanelModel.Pad(Layout([]), [], -1, PadKey.A, Data));
        // a row that can't be used asks nothing, and isn't taken
        var off = Data with { Recording = false, Outputs = [new("o1", "Speakers", true)] };
        var offRows = All(off);
        Assert.Equal(new PadStep(R(offRows, "clip")), QuickPanelModel.Pad(Layout(offRows, off), offRows, R(offRows, "clip"), PadKey.A, off));
        Assert.Equal(new PadStep(R(offRows, "output")), QuickPanelModel.Pad(Layout(offRows, off), offRows, R(offRows, "output"), PadKey.A, off));
    }

    /// <summary>Phase 26d: the directions always move, so a slider or a choice is changed in two steps: A takes its row, then Left
    /// and Right change it as the arrow keys do, until A, B or a move lets it go.</summary>
    [Fact]
    public void TakenByA_ASliderOrAChoiceChangesWithLeftAndRight_UntilItIsLetGo()
    {
        var rows = All(Data);
        var l = Layout(rows);
        PadStep Held(string item, PadKey key, string? id = null) => QuickPanelModel.Pad(l, rows, R(rows, item, id), key, Data, held: true);
        // Left and Right ask what the arrow keys ask, and the row stays taken
        foreach (var (item, id) in Taken)
            foreach (var (pad, arrow) in new[] { (PadKey.Left, PanelKey.Left), (PadKey.Right, PanelKey.Right) })
            {
                var row = R(rows, item, id);
                var command = QuickPanelModel.Key(rows[row], arrow, Data);
                Assert.NotNull(command);
                Assert.Equal(new PadStep(row, command, Held: true), Held(item, pad, id));
            }
        Assert.Equal(new PanelCommand(PanelAction.Volume, 35), Held("volume", PadKey.Left).Command);
        Assert.Equal(new PanelCommand(PanelAction.Volume, 45), Held("volume", PadKey.Right).Command);
        Assert.Equal(new PanelCommand(PanelAction.AppVolume, 45, "a2"), Held("apps", PadKey.Left, "a2").Command);
        Assert.Equal(new PanelCommand(PanelAction.Profile, 1), Held("profile", PadKey.Right).Command);
        Assert.Equal(new PanelCommand(PanelAction.Output, 0, "o1"), Held("output", PadKey.Right).Command);
        // A lets it go; so does B, which then closes nothing
        foreach (var (item, id) in Taken)
            foreach (var key in new[] { PadKey.A, PadKey.B }) Assert.Equal(new PadStep(R(rows, item, id)), Held(item, key, id));
        // a move lets it go and moves: Up and Down, and the shoulder buttons
        Assert.Equal(new PadStep(R(rows, "apps", "a1")), Held("volume", PadKey.Down));
        Assert.Equal(new PadStep(R(rows, "fps-limit")), Held("volume", PadKey.Up));
        Assert.Equal(new PadStep(R(rows, "clip")), Held("volume", PadKey.RB));
        Assert.Equal(new PadStep(R(rows, "gpu")), Held("volume", PadKey.LB));
        // Y still mutes a taken slider, which stays taken; X changes nothing
        Assert.Equal(new PadStep(R(rows, "volume"), new PanelCommand(PanelAction.Mute, 1), Held: true), Held("volume", PadKey.Y));
        Assert.Equal(new PadStep(R(rows, "profile"), null, Held: true), Held("profile", PadKey.Y));
        Assert.Equal(new PadStep(R(rows, "volume"), null, Held: true), Held("volume", PadKey.X));
        // only a slider or a choice is ever taken: on any other row "taken" is nothing, so the buttons do what they do there
        Assert.Equal(new PadStep(R(rows, "gpu")), Held("gamemode", PadKey.Right));
        Assert.Equal(new PadStep(R(rows, "clip"), null, Close: true), Held("clip", PadKey.B));
        Assert.Equal(new PadStep(R(rows, "screenshot"), new PanelCommand(PanelAction.Screenshot)), Held("screenshot", PadKey.A));
        Assert.Equal(new PadStep(-1, null, Close: true), QuickPanelModel.Pad(l, rows, -1, PadKey.B, Data, held: true));
    }

    /// <summary>Phase 26d: the shoulder buttons go from block to block, round and round, to the row nearest the height the selection
    /// was at, so no block has to be walked to reach the next.</summary>
    [Fact]
    public void TheShoulderButtons_GoToTheBlockBeforeAndAfter_AtTheSameHeight()
    {
        var rows = All(Data);
        var l = Layout(rows);
        int Next(string item, string? id = null) => QuickPanelModel.PadBlock(l, rows, R(rows, item, id), next: true);
        int Before(string item, string? id = null) => QuickPanelModel.PadBlock(l, rows, R(rows, item, id), next: false);
        Assert.Equal(R(rows, "volume"), Next("gamemode"));
        Assert.Equal(R(rows, "clip"), Next("volume"));
        Assert.Equal(R(rows, "gamemode"), Next("clip"));      // past the last block: the first
        Assert.Equal(R(rows, "screenshot"), Before("gamemode")); // before the first: the last, at the side it is come from
        Assert.Equal(R(rows, "gpu"), Before("volume"));
        Assert.Equal(R(rows, "volume"), Before("screenshot"));
        // the height is kept: from low in a block to the lowest row of a shorter one
        Assert.Equal(R(rows, "deck", "d4"), Next("output"));
        Assert.Equal(R(rows, "fps-limit"), Before("output"));
        Assert.Equal(R(rows, "apps", "a2"), Next("fps-limit"));
        // the controller's buttons are those moves, and ask nothing
        Assert.Equal(new PadStep(R(rows, "volume")), QuickPanelModel.Pad(l, rows, R(rows, "gamemode"), PadKey.RB, Data));
        Assert.Equal(new PadStep(R(rows, "screenshot")), QuickPanelModel.Pad(l, rows, R(rows, "gamemode"), PadKey.LB, Data));
        // nothing selected: the first usable row; nothing usable: none
        Assert.Equal(R(rows, "gamemode"), QuickPanelModel.PadBlock(l, rows, -1, next: true));
        Assert.Equal(-1, QuickPanelModel.PadBlock(Layout([]), [], -1, next: true));
        // a block with nothing usable is passed over, and with one block left there is nowhere to go
        var quiet = Data with { Volume = -1, Apps = [], Outputs = [] };
        var some = All(quiet);
        var sl = Layout(some, quiet);
        Assert.Equal(R(some, "clip"), QuickPanelModel.PadBlock(sl, some, R(some, "gamemode"), next: true));
        Assert.Equal(R(some, "gamemode"), QuickPanelModel.PadBlock(sl, some, R(some, "clip"), next: true));
        var one = QuickPanelModel.Rows(Data, ["volume", "apps", "output"]);
        var ol = Layout(one);
        Assert.Equal(R(one, "output"), QuickPanelModel.PadBlock(ol, one, R(one, "output"), next: true));
        Assert.Equal(R(one, "output"), QuickPanelModel.PadBlock(ol, one, R(one, "output"), next: false));
        var tiles = QuickPanelModel.Rows(Data, ["gamemode", "gpu"]); // two tiles at one height: neither button goes to the other
        Assert.Equal(R(tiles, "gpu"), QuickPanelModel.PadBlock(Layout(tiles), tiles, R(tiles, "gpu"), next: true));
        Assert.Equal(R(tiles, "gamemode"), QuickPanelModel.PadBlock(Layout(tiles), tiles, R(tiles, "gamemode"), next: false));
    }

    [Fact]
    public void TheHintBesideA_SaysWhatItDoesOnTheSelectedRow()
    {
        var rows = All(Data);
        var l = Layout(rows);
        PadHint Hint(string item) => QuickPanelModel.Hint(rows[R(rows, item)]);
        foreach (var item in new[] { "clip", "screenshot", "deck" }) Assert.Equal(PadHint.Do, Hint(item));
        foreach (var item in new[] { "gamemode", "gpu" }) Assert.Equal(PadHint.Change, Hint(item));
        // a slider or a choice is taken to be adjusted, and let go once it is
        foreach (var (item, _) in Taken)
        {
            Assert.Equal(PadHint.Adjust, Hint(item));
            Assert.Equal(PadHint.Done, QuickPanelModel.Hint(rows[R(rows, item)], held: true));
        }
        foreach (var item in new[] { "gamemode", "clip" }) Assert.Equal(Hint(item), QuickPanelModel.Hint(rows[R(rows, item)], held: true)); // never taken
        // no row, the readings, a row that can't be used: no hint for A
        Assert.Equal(PadHint.None, QuickPanelModel.Hint(null));
        Assert.Equal(PadHint.None, Hint("readings"));
        Assert.Equal(PadHint.None, QuickPanelModel.Hint(rows[R(rows, "clip")] with { Enabled = false }));
        Assert.Equal(("Do", "Change", "Adjust", "Done", null), (QuickPanelPaint.HintText(PadHint.Do), QuickPanelPaint.HintText(PadHint.Change),
            QuickPanelPaint.HintText(PadHint.Adjust), QuickPanelPaint.HintText(PadHint.Done), QuickPanelPaint.HintText(PadHint.None)));

        // the foot, left to right: A, B, Y on a slider only, the shoulder buttons while there is another block to go to
        List<(QuickPanelPaint.PadSign, string)> Foot(List<PanelRow> of, PanelLayout at, string item, bool held = false) =>
            QuickPanelPaint.LeftHints(QuickPanelModel.Foot(at, of, R(of, item), held));
        var (a, b, y, lr) = (QuickPanelPaint.PadSign.A, QuickPanelPaint.PadSign.B, QuickPanelPaint.PadSign.Y, QuickPanelPaint.PadSign.Shoulders);
        Assert.Equal([(a, "Change"), (b, "Close"), (lr, "Blocks")], Foot(rows, l, "gamemode"));
        Assert.Equal([(a, "Do"), (b, "Close"), (lr, "Blocks")], Foot(rows, l, "clip"));
        Assert.Equal([(a, "Adjust"), (b, "Close"), (lr, "Blocks")], Foot(rows, l, "profile"));
        Assert.Equal([(a, "Adjust"), (b, "Close"), (y, "Mute"), (lr, "Blocks")], Foot(rows, l, "volume"));
        // a taken row: A is done with it, and B goes back from it in place of closing
        Assert.Equal([(a, "Done"), (b, "Back"), (y, "Mute"), (lr, "Blocks")], Foot(rows, l, "volume", held: true));
        Assert.Equal([(a, "Done"), (b, "Back"), (lr, "Blocks")], Foot(rows, l, "output", held: true));
        // one block: the shoulder buttons have nowhere to go; no row to act on: B alone
        var one = QuickPanelModel.Rows(Data, ["volume"]);
        Assert.Equal([(a, "Adjust"), (b, "Close"), (y, "Mute")], Foot(one, Layout(one), "volume"));
        var none = QuickPanelModel.Rows(Data, ["readings"]);
        Assert.Equal([(b, "Close")], QuickPanelPaint.LeftHints(QuickPanelModel.Foot(Layout(none), none, -1)));
        // Y's hint is for a slider that can be used, and the shoulder buttons' for another block with a row that can be
        Assert.False(QuickPanelModel.Mutes(rows[R(rows, "volume")] with { Enabled = false }));
        var off = Data with { Recording = false };
        var lone = QuickPanelModel.Rows(off, ["gamemode", "clip"]);
        Assert.Equal(2, Layout(lone, off).Blocks.Count);
        Assert.False(lone[R(lone, "clip")].Interactive);
        Assert.Equal([(a, "Change"), (b, "Close")], Foot(lone, Layout(lone, off), "gamemode"));
    }

    /// <summary>Phase 26d: the foot holds more hints now. On a screen too narrow for them, the last ones are left out whole (the
    /// shoulder buttons' first, then Y's), never drawn over the logo button's.</summary>
    [Fact]
    public void TheFootsHintsThatDontFitAreLeftOutFromTheLast()
    {
        Assert.Equal(3, QuickPanelModel.HintsThatFit([100, 80, 60], 10, 1000));
        Assert.Equal(3, QuickPanelModel.HintsThatFit([100, 80, 60], 10, 260)); // 100 + 10 + 80 + 10 + 60
        Assert.Equal(2, QuickPanelModel.HintsThatFit([100, 80, 60], 10, 259));
        Assert.Equal(2, QuickPanelModel.HintsThatFit([100, 80, 60], 10, 190));
        Assert.Equal(1, QuickPanelModel.HintsThatFit([100, 80, 60], 10, 189));
        Assert.Equal(1, QuickPanelModel.HintsThatFit([100, 80, 60], 10, 100));
        Assert.Equal(0, QuickPanelModel.HintsThatFit([100, 80, 60], 10, 99));
        Assert.Equal(0, QuickPanelModel.HintsThatFit([100, 80, 60], 10, -5));
        Assert.Equal(0, QuickPanelModel.HintsThatFit([], 10, 500));

        // drawn so: a panel of one block is narrow, and on a narrow screen its foot has no room for A's, B's and Y's hints before
        // the logo button's. The hints are counted as in ThePictureByTheController_DiffersFromTheKeysOnlyInTheHintsAndTheEscKey.
        const int h = 600;
        var volume = QuickPanelModel.Rows(Data, ["volume"]);
        (int Count, int LastWidth) Hints(int w)
        {
            var picture = QuickPanelPaint.Picture(w, h, Data, ["volume"], "Game", byPad: true);
            var l = QuickPanelModel.Layout(volume, Data, w, h);
            Assert.Equal(1, l.Scale);
            int mid = l.Keys.Y + l.Keys.H / 2, count = 0, empty = int.MaxValue / 2, start = 0, last = 0;
            for (var x = 0; x < w; x++)
            {
                if (!Enumerable.Range(mid - 20, 40).Any(y => BitConverter.ToUInt32(picture, (y * w + x) * 4) != QuickPanelPaint.DimPixel)) { empty++; continue; }
                if (empty > 20) { count++; start = x; }
                (empty, last) = (0, x - start);
            }
            return (count, last);
        }
        var (wide, logo) = Hints(1200);
        var (narrow, logoNarrow) = Hints(640);
        Assert.Equal(4, wide); // A, B, Y and the logo button
        Assert.InRange(narrow, 2, 3);
        Assert.Equal(logo, logoNarrow); // the logo button's hint is whole: nothing is drawn over it, or within 20 px of it
    }

    [Fact]
    public void OpenedByItsKey_ItClosesForAnyWindowButTheGames_AndByTheControllerItStaysWhileItHasTheFocus()
    {
        IntPtr game = 10, panel = 20, other = 30;
        // by its key (as before the controller): it never has the focus, so only the game in front keeps it
        Assert.False(QuickPanelModel.ClosesFor(game, game, panel, byPad: false));
        Assert.True(QuickPanelModel.ClosesFor(other, game, panel, byPad: false));
        Assert.True(QuickPanelModel.ClosesFor(panel, game, panel, byPad: false));
        Assert.True(QuickPanelModel.ClosesFor(IntPtr.Zero, game, panel, byPad: false));
        // by the controller: it took the focus; the game still in front (Windows refused it the focus) keeps it too
        Assert.False(QuickPanelModel.ClosesFor(panel, game, panel, byPad: true));
        Assert.False(QuickPanelModel.ClosesFor(game, game, panel, byPad: true));
        Assert.True(QuickPanelModel.ClosesFor(other, game, panel, byPad: true));
        Assert.True(QuickPanelModel.ClosesFor(IntPtr.Zero, game, panel, byPad: true));
    }

    [Fact]
    public void AskedForAgainItCloses_AndOnlyTheControllersHoldOverOneOpenedByItsKeyOpensItAgain()
    {
        Assert.True(QuickPanelModel.OpensAgain(byPad: true, openByPad: false)); // the hold is always the overlay
        Assert.False(QuickPanelModel.OpensAgain(byPad: true, openByPad: true)); // holding again closes the overlay
        Assert.False(QuickPanelModel.OpensAgain(byPad: false, openByPad: false)); // the key again closes it, as before the controller
        Assert.False(QuickPanelModel.OpensAgain(byPad: false, openByPad: true)); // the key closes the overlay too
    }

    [Fact]
    public void ClosingItGivesTheFocusBack_OnlyByTheController_WithTheFocus_ToTheSameProgramsWindow()
    {
        Assert.True(QuickPanelModel.GivesFocusBack(byPad: true, hasFocus: true, openedOverPid: 40, pidNow: 40));
        Assert.False(QuickPanelModel.GivesFocusBack(byPad: false, hasFocus: true, openedOverPid: 40, pidNow: 40)); // by its key it never took the focus
        Assert.False(QuickPanelModel.GivesFocusBack(byPad: true, hasFocus: false, openedOverPid: 40, pidNow: 40)); // the user went elsewhere: left there
        Assert.False(QuickPanelModel.GivesFocusBack(byPad: true, hasFocus: true, openedOverPid: 40, pidNow: 52)); // the handle is another program's window now
        Assert.False(QuickPanelModel.GivesFocusBack(byPad: true, hasFocus: true, openedOverPid: 40, pidNow: 0)); // the game's window is gone
        Assert.False(QuickPanelModel.GivesFocusBack(byPad: true, hasFocus: true, openedOverPid: 0, pidNow: 0)); // it never knew whose window it was
    }

    /// <summary>The real window, made hidden as the engine makes it and never shown.</summary>
    [Fact]
    public void AskedToCloseByWindows_ItsWindowIsKept()
    {
        using var window = new QuickPanelWindow(_ => { }, () => { }, () => { });
        SendMessage(window.Handle, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE, what Alt+F4 sends the window with the focus
        Assert.True(IsWindow(window.Handle)); // left to Windows it is destroyed, and the panel is gone until the engine starts again
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);

    [Fact]
    public void ThePictureByTheController_DiffersFromTheKeysOnlyInTheHintsAndTheEscKey()
    {
        const int w = 1920, h = 1080;
        var keys = QuickPanelPaint.Picture(w, h, Data, QuickPanelSettings.AllItems, "Game");
        var pad = QuickPanelPaint.Picture(w, h, Data, QuickPanelSettings.AllItems, "Game", byPad: true);
        Assert.Equal(keys, QuickPanelPaint.Picture(w, h, Data, QuickPanelSettings.AllItems, "Game", byPad: false)); // the keys' picture is the default
        var l = Layout(All(Data));
        Assert.Equal(1, l.Scale);
        static uint At(byte[] b, int x, int y) => BitConverter.ToUInt32(b, (y * w + x) * 4);
        // the hints' line: the controller's 34 px signs are centered on the keys' 20 px line
        int mid = l.Keys.Y + l.Keys.H / 2, bandTop = mid - 20, bandBottom = mid + 20;
        bool InBand(int y) => y >= bandTop && y < bandBottom;
        bool InTop(int y) => y >= l.Top.Y && y < l.Top.Bottom;
        var differ = new List<(int X, int Y)>();
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (At(keys, x, y) != At(pad, x, y)) differ.Add((x, y));
        // the readings, the blocks and the title are the same picture; only the hints' line and the Esc key at the top right differ
        Assert.DoesNotContain(differ, p => !(InBand(p.Y) || InTop(p.Y) && p.X > w / 2));
        Assert.Contains(differ, p => InTop(p.Y));
        bool Drawn(byte[] b, int x0, int x1, Func<int, bool> rows) =>
            Enumerable.Range(0, h).Where(rows).Any(y => Enumerable.Range(x0, x1 - x0).Any(x => At(b, x, y) != QuickPanelPaint.DimPixel));
        // by the key, as it always was: the Esc key at the top right, the keys' hints centered at the foot and nothing at its two ends
        Assert.True(Drawn(keys, w - QuickPanelModel.Side - 60, w - QuickPanelModel.Side, InTop));
        Assert.True(Drawn(keys, w / 2 - 100, w / 2 + 100, InBand));
        Assert.False(Drawn(keys, 0, 400, InBand));
        Assert.False(Drawn(keys, w - 400, w, InBand));
        // by the controller: no Esc key; A and B from the left (A's ring starts 72 px in), the logo button at the right end, nothing between
        Assert.False(Drawn(pad, w - QuickPanelModel.Side - 60, w - QuickPanelModel.Side, InTop));
        Assert.True(Drawn(pad, 70, 110, InBand));
        Assert.False(Drawn(pad, 0, 68, InBand));
        Assert.True(Drawn(pad, w - 300, w - 72, InBand));
        Assert.False(Drawn(pad, w - 70, w, InBand));
        Assert.False(Drawn(pad, w / 2 - 100, w / 2 + 100, InBand));
        // A's hint comes first and B's after it; with no row to act on (only the readings chosen) B's is alone, where A's was
        var alone = QuickPanelPaint.Picture(w, h, Data, ["readings"], "Game", byPad: true);
        Assert.True(Drawn(pad, 215, 330, InBand));
        Assert.True(Drawn(alone, 70, 110, InBand));
        Assert.False(Drawn(alone, 215, 330, InBand));
        Assert.True(Drawn(alone, w - 300, w - 72, InBand));
        // the hints, counted (a hint's sign and words lie within 20 px of each other, two hints 34 px apart). On a switch: A, B, the
        // shoulder buttons and the logo button; on a slider Y too (phase 26d); with no row to act on, B and the logo button
        int Hints(byte[] b)
        {
            int count = 0, empty = int.MaxValue / 2;
            for (var x = 0; x < w; x++)
                if (!Drawn(b, x, x + 1, InBand)) empty++;
                else { if (empty > 20) count++; empty = 0; }
            return count;
        }
        var rows = All(Data);
        Assert.Equal(4, Hints(pad));
        Assert.Equal(5, Hints(QuickPanelPaint.Picture(w, h, Data, QuickPanelSettings.AllItems, "Game", byPad: true, select: R(rows, "volume"))));
        Assert.Equal(4, Hints(QuickPanelPaint.Picture(w, h, Data, QuickPanelSettings.AllItems, "Game", byPad: true, select: R(rows, "profile"))));
        Assert.Equal(2, Hints(alone));
    }

    /// <summary>Phase 26d: a row the controller took looks taken (its outline, and a slider's knob or a choice's arrows), and the foot
    /// says how to let it go. Nothing else of the picture changes, and a row that can't be taken never looks so.</summary>
    [Fact]
    public void TheRowTheControllerTookLooksTaken_AndNothingElseChangesButTheFoot()
    {
        const int w = 1920, h = 1080;
        var items = QuickPanelSettings.AllItems;
        var rows = All(Data);
        var l = Layout(rows);
        Assert.Equal(1, l.Scale);
        static uint At(byte[] b, int x, int y) => BitConverter.ToUInt32(b, (y * w + x) * 4);
        int mid = l.Keys.Y + l.Keys.H / 2;
        foreach (var (item, id) in Taken)
        {
            var row = R(rows, item, id);
            var free = QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true, select: row);
            var held = QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true, select: row, held: true);
            var box = l.Cells.Single(c => c.Row == row).Box;
            // on the row's outline (its 3 px edge), inside it (the slider's knob, the choice's two arrows), at the foot, anywhere else
            int onEdge = 0, inside = 0, inFoot = 0, elsewhere = 0;
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                    if (At(free, x, y) != At(held, x, y))
                    {
                        if (x >= box.X + 3 && x < box.Right - 3 && y >= box.Y + 3 && y < box.Bottom - 3) inside++;
                        else if (x >= box.X && x < box.Right && y >= box.Y && y < box.Bottom) onEdge++;
                        else if (y >= mid - 20 && y < mid + 20 && x < w / 2) inFoot++; // "Adjust" and "Close" became "Done" and "Back"
                        else elsewhere++;
                    }
            Assert.True(onEdge > 200, $"{item}: the taken row's outline is as it was ({onEdge} px differ)");
            Assert.True(inside > 40, $"{item}: the taken row's {(rows[row].Kind == PanelRowKind.Slider ? "knob is" : "arrows are")} as before ({inside} px differ)");
            Assert.True(inFoot > 40, $"{item}: the foot says the same ({inFoot} px differ)");
            Assert.Equal(0, elsewhere);
            // and what changed inside is lit: the bigger knob, the arrows' two light cards (arrows that only went dark would differ too)
            int Lit(byte[] picture)
            {
                var lit = 0;
                for (var y = box.Y + 3; y < box.Bottom - 3; y++)
                    for (var x = box.X + 3; x < box.Right - 3; x++)
                        if (At(picture, x, y) is var p && (p & 0xFF) >= 0xC0 && (p >> 8 & 0xFF) >= 0xC0 && (p >> 16 & 0xFF) >= 0xC0) lit++;
                return lit;
            }
            Assert.True(Lit(held) >= Lit(free) + 60, $"{item}: taken, its {(rows[row].Kind == PanelRowKind.Slider ? "knob" : "arrows")} aren't lit ({Lit(free)} light px free, {Lit(held)} taken)");
            // opened by its key nothing is ever taken: the keys change a row from anywhere
            Assert.Equal(QuickPanelPaint.Picture(w, h, Data, items, "Game", select: row), QuickPanelPaint.Picture(w, h, Data, items, "Game", select: row, held: true));
        }
        // a switch or a button is never taken, whatever is asked
        foreach (var item in new[] { "gamemode", "clip" })
            Assert.Equal(QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true, select: R(rows, item)),
                QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true, select: R(rows, item), held: true));
        // the row selected is the one asked for, and one that can't be used isn't: the first usable one, as with none asked for
        var first = QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true);
        Assert.NotEqual(first, QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true, select: R(rows, "volume")));
        Assert.Equal(first, QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true, select: R(rows, "readings")));
        Assert.Equal(first, QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true, select: rows.Count));
    }

    /// <summary>Phase 26c: with a PlayStation controller in use the overlay's hints show its signs as couch mode draws them, Cross for
    /// A, Circle for B and "PS" for the logo button. Nothing else of the picture changes, and the keys' hints never do.</summary>
    [Fact]
    public void WithAPlayStationController_TheHintsSignsAreCrossCircleAndPS()
    {
        const int w = 1920, h = 1080;
        var items = QuickPanelSettings.AllItems;
        var xbox = QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true);
        var ps = QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true, playStation: true);
        Assert.Equal(xbox, QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true, playStation: false)); // Xbox's are the default
        Assert.Equal(QuickPanelPaint.Picture(w, h, Data, items, "Game"), QuickPanelPaint.Picture(w, h, Data, items, "Game", playStation: true)); // opened by its key: the keys
        static uint At(byte[] b, int x, int y) => BitConverter.ToUInt32(b, (y * w + x) * 4);
        var l = Layout(All(Data));
        Assert.Equal(1, l.Scale);
        int mid = l.Keys.Y + l.Keys.H / 2;
        var differ = new List<(int X, int Y)>();
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (At(xbox, x, y) != At(ps, x, y)) differ.Add((x, y));
        Assert.All(differ, p => Assert.InRange(p.Y, mid - 12, mid + 12)); // inside the 34 px rings, on the hints' line
        // the signs, left to right: A's, B's, the two shoulder buttons' names (phase 26d: "L1" and "R1" for "LB" and "RB") and the
        // logo button's; each one's pixels lie within a ring's or a box's inside
        List<List<(int X, int Y)>> Signs(List<(int X, int Y)> pixels)
        {
            var found = new List<List<(int X, int Y)>>();
            foreach (var p in pixels.OrderBy(p => p.X))
                if (found.Count > 0 && p.X - found[^1].Max(q => q.X) <= 12) found[^1].Add(p);
                else found.Add([p]);
            return found;
        }
        var signs = Signs(differ);
        Assert.Equal(5, signs.Count);
        Assert.All(signs, s => Assert.InRange(s.Max(p => p.X) - s.Min(p => p.X), 6, 26));
        Assert.InRange(signs[0].Min(p => p.X), 72 + 4, 72 + 16); // A's ring starts 72 px in
        // the shoulder buttons' two boxes are 44 px wide and 8 px apart, so their names are 52 px from each other
        Assert.InRange(signs[3].Min(p => p.X) - signs[2].Min(p => p.X), 52 - 6, 52 + 6);
        // and each box has its own name: the second isn't the first drawn again, with either controller
        // (compared over the first name alone, its first letter included: 12 px left of where the two controllers' names differ)
        int nameLeft = signs[2].Min(p => p.X) - 12, nameWidth = signs[2].Max(p => p.X) - nameLeft + 1;
        foreach (var picture in new[] { xbox, ps })
            Assert.Contains(Enumerable.Range(nameLeft, nameWidth), x => Enumerable.Range(mid - 12, 25).Any(y => At(picture, x, y) != At(picture, x + 52, y)));
        signs.RemoveRange(2, 2);
        // what the PlayStation picture has drawn in each sign's place (the box of what differs: well inside the ring)
        (int Left, int Top, int Right, int Bottom, Func<int, int, int, int, bool> Ink) Drawn(List<(int X, int Y)> sign)
        {
            var mine = new HashSet<(int X, int Y)>();
            for (var y = sign.Min(p => p.Y); y <= sign.Max(p => p.Y); y++)
                for (var x = sign.Min(p => p.X); x <= sign.Max(p => p.X); x++)
                    if (At(ps, x, y) != QuickPanelPaint.DimPixel) mine.Add((x, y));
            Assert.NotEmpty(mine);
            return (mine.Min(p => p.X), mine.Min(p => p.Y), mine.Max(p => p.X), mine.Max(p => p.Y),
                (x0, y0, x1, y1) => mine.Any(p => p.X >= x0 && p.X <= x1 && p.Y >= y0 && p.Y <= y1));
        }
        // Cross: two diagonals of 5 px arms, so its middle and its corners are drawn and the middles of its sides aren't
        var cross = Drawn(signs[0]);
        int cx = (cross.Left + cross.Right) / 2, cy = (cross.Top + cross.Bottom) / 2;
        Assert.InRange(cross.Right - cross.Left, 9, 13);
        Assert.InRange(cross.Bottom - cross.Top, 9, 13);
        Assert.InRange(cy, mid - 2, mid + 2);
        Assert.True(cross.Ink(cx - 1, cy - 1, cx + 1, cy + 1));
        Assert.True(cross.Ink(cross.Left, cross.Top, cross.Left + 2, cross.Top + 2) && cross.Ink(cross.Right - 2, cross.Top, cross.Right, cross.Top + 2));
        Assert.True(cross.Ink(cross.Left, cross.Bottom - 2, cross.Left + 2, cross.Bottom) && cross.Ink(cross.Right - 2, cross.Bottom - 2, cross.Right, cross.Bottom));
        Assert.False(cross.Ink(cx - 1, cross.Top, cx + 1, cross.Top + 2) || cross.Ink(cross.Left, cy - 1, cross.Left + 2, cy + 1));
        // Circle: a ring of 6 px radius, so the middles of its sides are drawn and its middle and its corners aren't
        var circle = Drawn(signs[1]);
        (cx, cy) = ((circle.Left + circle.Right) / 2, (circle.Top + circle.Bottom) / 2);
        Assert.InRange(circle.Right - circle.Left, 11, 15);
        Assert.InRange(circle.Bottom - circle.Top, 11, 15);
        Assert.InRange(cy, mid - 2, mid + 2);
        Assert.True(circle.Ink(circle.Left, cy - 1, circle.Left + 2, cy + 1) && circle.Ink(circle.Right - 2, cy - 1, circle.Right, cy + 1));
        Assert.True(circle.Ink(cx - 1, circle.Top, cx + 1, circle.Top + 2) && circle.Ink(cx - 1, circle.Bottom - 2, cx + 1, circle.Bottom));
        Assert.False(circle.Ink(cx - 2, cy - 2, cx + 2, cy + 2));
        Assert.False(circle.Ink(circle.Left, circle.Top, circle.Left + 1, circle.Top + 1) || circle.Ink(circle.Right - 1, circle.Bottom - 1, circle.Right, circle.Bottom));
        // "PS": two letters side by side, wider than tall, at the right end; an Xbox controller's picture has one glyph there, the logo
        var logo = Drawn(signs[2]);
        Assert.True(logo.Right - logo.Left > logo.Bottom - logo.Top, "PS is two letters");
        Assert.InRange(logo.Left, w - 400, w - 72);
        int left = signs[2].Min(p => p.X), right = signs[2].Max(p => p.X), top = signs[2].Min(p => p.Y), bottom = signs[2].Max(p => p.Y);
        int Glyphs(byte[] picture) // the runs of columns with something drawn in the sign's place
        {
            var drawn = Enumerable.Range(left, right - left + 1).Select(x => Enumerable.Range(top, bottom - top + 1).Any(y => At(picture, x, y) != QuickPanelPaint.DimPixel)).ToList();
            return drawn.Where((d, i) => d && (i == 0 || !drawn[i - 1])).Count();
        }
        Assert.Equal(2, Glyphs(ps));
        Assert.Equal(1, Glyphs(xbox));

        // on a slider Y mutes (phase 26d), and a PlayStation controller's Y is Triangle: one more sign, the third from the left. Its
        // top is a point in the middle and its foot a line from side to side, so its top corners and its middle aren't drawn
        var volume = R(All(Data), "volume");
        var xboxY = QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true, select: volume);
        var psY = QuickPanelPaint.Picture(w, h, Data, items, "Game", byPad: true, playStation: true, select: volume);
        var differY = new List<(int X, int Y)>();
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (At(xboxY, x, y) != At(psY, x, y)) differY.Add((x, y));
        Assert.All(differY, p => Assert.InRange(p.Y, mid - 12, mid + 12));
        var signsY = Signs(differY);
        Assert.Equal(6, signsY.Count);
        var triangle = new HashSet<(int X, int Y)>();
        for (var y = signsY[2].Min(p => p.Y); y <= signsY[2].Max(p => p.Y); y++)
            for (var x = signsY[2].Min(p => p.X); x <= signsY[2].Max(p => p.X); x++)
                if (At(psY, x, y) != QuickPanelPaint.DimPixel) triangle.Add((x, y));
        int tl = triangle.Min(p => p.X), tt = triangle.Min(p => p.Y), tr = triangle.Max(p => p.X), tb = triangle.Max(p => p.Y);
        bool Ink(int x0, int y0, int x1, int y1) => triangle.Any(p => p.X >= x0 && p.X <= x1 && p.Y >= y0 && p.Y <= y1);
        (cx, cy) = ((tl + tr) / 2, (tt + tb) / 2);
        Assert.InRange(tr - tl, 11, 16);
        Assert.InRange(tb - tt, 9, 14);
        Assert.InRange(cy, mid - 3, mid + 3);
        Assert.True(Ink(cx - 1, tt, cx + 1, tt + 1), "Triangle's point");
        Assert.True(Ink(tl, tb - 1, tl + 2, tb) && Ink(tr - 2, tb - 1, tr, tb) && Ink(cx - 1, tb - 1, cx + 1, tb), "Triangle's foot");
        Assert.False(Ink(tl, tt, tl + 2, tt + 2) || Ink(tr - 2, tt, tr, tt + 2), "Triangle's top corners");
        Assert.False(Ink(cx, cy + 1, cx, cy + 1), "Triangle's middle");
    }

    [Fact]
    public void ASavedListInTheOldDefaultOrderTakesTheNewOneAndTheUsersOwnStays()
    {
        var c = new GovernorConfig();
        c.Panel.Items = ["gamemode", "profile", "fps-limit", "volume", "apps", "output", "readings", "clip", "screenshot", "deck", "gpu"];
        QuickPanelSettings.Migrate(c);
        Assert.Equal(QuickPanelSettings.AllItems, c.Panel.Items);
        c.Panel.Items = ["volume", "readings", "gpu"]; // what the Governor's page wrote with three parts on
        QuickPanelSettings.Migrate(c);
        Assert.Equal(["readings", "gpu", "volume"], c.Panel.Items);
        QuickPanelSettings.Migrate(c);
        Assert.Equal(["readings", "gpu", "volume"], c.Panel.Items); // again: no change
        c.Panel.Items = ["gpu", "gamemode", "volume"]; // an order the user wrote: kept
        QuickPanelSettings.Migrate(c);
        Assert.Equal(["gpu", "gamemode", "volume"], c.Panel.Items);
    }

    [Theory]
    [InlineData(3, true, "fullscreen optimizations are off for it")]
    [InlineData(3, false, "Play it borderless or windowed")]
    public void InExclusiveFullScreenItDoesntOpenAndSaysWhyAndHowBack(int state, bool fsoOff, string says)
    {
        var text = QuickPanelModel.Blocked(state, "Old Game", fsoOff);
        Assert.NotNull(text);
        Assert.Contains("Old Game", text);
        Assert.Contains(says, text);
        if (fsoOff) Assert.Contains("untick \"Fullscreen opt. off\"", text);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)] // not present
    [InlineData(2)] // busy (a full-screen window that isn't exclusive)
    [InlineData(4)] // presentation mode
    [InlineData(5)] // accepts notifications
    public void AnyOtherStateOpensIt(int state) => Assert.Null(QuickPanelModel.Blocked(state, "Game", true));

    [Theory]
    [InlineData(@"C:\Program Files\KOS\engine\KosReplay.exe", true)]
    [InlineData(@"C:\Program Files\KOS\engine\kosreplay.EXE", true)]
    [InlineData(@"C:\Games\KosReplayer.exe", false)]
    [InlineData(@"C:\Games\MyKosReplay.exe", false)]
    [InlineData(@"C:\Games\Replay\Game.exe", false)]
    public void TheReplaysOwnCaptureIsNotAProgramPlayingSound(string path, bool own) => Assert.Equal(own, EngineAudio.IsOwnCapture(path));

    [Fact]
    public void ItsSettingsAreCheckedAndAnOlderConfigGetsThemWithAFreeKey()
    {
        var c = new GovernorConfig();
        Assert.Empty(QuickPanelSettings.Problems(c));
        Assert.True(c.Panel.Enabled);
        Assert.Equal(QuickPanelSettings.AllItems, c.Panel.Items);
        c.Panel.Items = ["volume", "volume"];
        Assert.Contains(QuickPanelSettings.Problems(c), p => p.Contains("each once"));
        c.Panel.Items = ["volume", "weather"];
        Assert.Contains(QuickPanelSettings.Problems(c), p => p.Contains("from its list"));
        c.Panel = null!;
        c.Hotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x7B }; // the user's gamemode key is Ctrl+Shift+F12
        QuickPanelSettings.Migrate(c);
        Assert.NotNull(c.Panel);
        Assert.False(Hotkeys.TakenElsewhere(c, c.Panel.Hotkey, "panel"));
        Assert.Equal((Hotkey.Ctrl | Hotkey.Shift, 0x7Au), (c.Panel.Hotkey.Modifiers, c.Panel.Hotkey.Key)); // the next candidate, Ctrl+Shift+F11
        c.Panel.Hotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x79 }; // the save-clip key
        Assert.Contains(Hotkeys.Problems(c), p => p == "The quick panel hotkey is the same as the save clip hotkey.");
    }

    [Fact]
    public void NoNewDefaultKeyIsCtrlAltOrWinAndASavedKeyStaysTheUsers()
    {
        // Ctrl+Alt is AltGr on many layouts (US-International: AltGr+P is ö), so a Ctrl+Alt+letter hotkey eats a character in every
        // program; gaming keyboards often turn the Win key off. The gamemode, killswitch, replay and panel keys, and the keys the
        // replay's and the panel's move to, avoid both.
        var c = new GovernorConfig();
        var fresh = Hotkeys.All(c).Where(h => h.Id.StartsWith("replay", StringComparison.Ordinal) || h.Id is "panel" or "gamemode" or "killswitch").ToList();
        Assert.Equal(5, fresh.Count);
        var moved = new GovernorConfig { Replay = null!, Panel = null! };
        moved.Hotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x7B };        // taken: the panel moves
        moved.KillswitchHotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Shift, Key = 0x79 }; // taken: save clip moves
        ReplaySettings.Migrate(moved);
        QuickPanelSettings.Migrate(moved);
        foreach (var (id, _, key) in fresh.Concat(Hotkeys.All(moved).Where(h => h.Id.StartsWith("replay", StringComparison.Ordinal) || h.Id == "panel")))
        {
            Assert.NotNull(key);
            Assert.False((key!.Modifiers & (Hotkey.Ctrl | Hotkey.Alt)) == (Hotkey.Ctrl | Hotkey.Alt), $"{id}: Ctrl+Alt");
            Assert.False((key.Modifiers & Hotkey.Win) != 0, $"{id}: Win");
            Assert.Null(ScreenshotSettings.HotkeyProblem(key));
        }
        Assert.Empty(Hotkeys.Problems(moved));
        // A configuration saved with Ctrl+Alt+P and Ctrl+Alt+R keeps them: only missing keys get the defaults.
        var json = System.Text.Json.JsonSerializer.Serialize(new GovernorConfig
        {
            Panel = new QuickPanelSettings { Hotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Alt, Key = 0x50 } },
            Replay = new ReplaySettings { SaveHotkey = new Hotkey { Modifiers = Hotkey.Ctrl | Hotkey.Alt, Key = 0x52 } },
        }, GovernorJson.Default.GovernorConfig);
        var saved = System.Text.Json.JsonSerializer.Deserialize(json, GovernorJson.Default.GovernorConfig)!;
        ReplaySettings.Migrate(saved);
        QuickPanelSettings.Migrate(saved);
        Assert.Equal((Hotkey.Ctrl | Hotkey.Alt, 0x50u), (saved.Panel.Hotkey.Modifiers, saved.Panel.Hotkey.Key));
        Assert.Equal((Hotkey.Ctrl | Hotkey.Alt, 0x52u), (saved.Replay.SaveHotkey.Modifiers, saved.Replay.SaveHotkey.Key));
    }

    sealed class Rtss
    {
        public KosGovernor.Core.Rtss.FrameLimit Now = new(0, 1);
        public readonly List<string> Order = [];
        public KosGovernor.Core.Rtss.FrameLimit Read() => Now;
        public void Write(KosGovernor.Core.Rtss.FrameLimit l) { Order.Add($"write {l.Limit}/{l.Denominator}"); Now = l; }
        public void Save(GamemodeSystemState s) => Order.Add($"save {s.RtssLimitSet?.ToString() ?? "-"} before {s.RtssLimitBefore?.ToString() ?? "-"}");
    }

    [Fact]
    public void AFrameLimitChangedDuringGamemodeIsJournaledFirstAndPutBackAtTheEnd()
    {
        var rtss = new Rtss { Now = new(75, 1) };   // RTSS's own limit before gamemode
        var state = new GamemodeSystemState();      // gamemode set no limit
        GamemodeSystem.ChangeFrameLimit(state, 120, rtss.Read, rtss.Write, rtss.Save);
        Assert.Equal(["save 120 before 75", "write 120/1"], rtss.Order); // journaled before RTSS changes
        GamemodeSystem.ChangeFrameLimit(state, 144, rtss.Read, rtss.Write, rtss.Save);
        Assert.Equal((144u, 75u), (state.RtssLimitSet, state.RtssLimitBefore)); // what came before gamemode is kept
        GamemodeSystem.ChangeFrameLimit(state, 0, rtss.Read, rtss.Write, rtss.Save);
        Assert.Equal(new KosGovernor.Core.Rtss.FrameLimit(75, 1), rtss.Now); // no limit: RTSS's own again
        Assert.Null(state.RtssLimitSet);              // gamemode off has nothing left to put back
        rtss.Order.Clear();
        GamemodeSystem.ChangeFrameLimit(state, 0, rtss.Read, rtss.Write, rtss.Save);
        Assert.Empty(rtss.Order);                     // nothing to do
        GamemodeSystem.ChangeFrameLimit(state, 60, rtss.Read, rtss.Write, rtss.Save);
        rtss.Now = new(90, 1);                        // the user changed it in RTSS meanwhile
        rtss.Order.Clear();
        GamemodeSystem.ChangeFrameLimit(state, 30, rtss.Read, rtss.Write, rtss.Save);
        Assert.Empty(rtss.Order);                     // left alone
        Assert.Equal(60u, state.RtssLimitSet);
    }
}
