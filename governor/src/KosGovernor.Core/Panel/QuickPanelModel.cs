using KosToolbox.Core.Text;

namespace KosGovernor.Core;

/// <summary>What the quick panel shows, read when it opens and once a second while it is open (unknown numbers are -1).</summary>
public sealed record PanelData
{
    public bool Gamemode { get; init; }
    public string[] Profiles { get; init; } = [];
    public int Profile { get; init; }
    /// <summary>The active profile's gamemode RTSS frame limit (0 = none); <see cref="Rtss"/> whether RTSS is installed.</summary>
    public int FpsLimit { get; init; }
    public bool Rtss { get; init; }
    /// <summary>Why the frame limit can't change from here now (anti-cheat mode, the game's own limit); null: it can.</summary>
    public string? FpsHeld { get; init; }
    public int Volume { get; init; } = -1;
    public bool Muted { get; init; }
    public PanelApp[] Apps { get; init; } = [];
    public PanelOutput[] Outputs { get; init; } = [];
    public int Fps { get; init; } = -1;
    public int Cpu { get; init; } = -1;
    public int CpuTemp { get; init; } = -1;
    public int Gpu { get; init; } = -1;
    public int GpuTemp { get; init; } = -1;
    /// <summary>The instant replay records now; otherwise <see cref="ReplayState"/> says why not.</summary>
    public bool Recording { get; init; }
    public string ReplayState { get; init; } = Txt.Off;
    public PanelButton[] Deck { get; init; } = [];
    /// <summary>The toolbox's gamemode GPU profile ("on"), null when none is chosen; <see cref="GpuOff"/> the "off" one (null: what the card had).</summary>
    public string? GpuOn { get; init; }
    public string? GpuOff { get; init; }
    /// <summary>The "on" profile is on the card now (gamemode wrote it and it wasn't put back).</summary>
    public bool GpuApplied { get; init; }
}

public sealed record PanelApp(string Id, string Name, int Volume, bool Muted);
public sealed record PanelOutput(string Id, string Name, bool Default);
public sealed record PanelButton(string Id, string Name);

public enum PanelRowKind { Toggle, Choice, Slider, Button, Info }
public enum PanelAction { Gamemode, Profile, FpsLimit, Volume, Mute, AppVolume, AppMute, Output, Clip, Screenshot, Deck, Gpu }
public enum PanelKey { Up, Down, Left, Right, Enter, Home, End, Tab, BackTab }
/// <summary>What the controller's A does on the selected row, as the hint beside its sign says it (None: no row to act on): a button
/// is done, a switch changes, a slider or a choice is taken to be adjusted, and a taken one is let go (Done).</summary>
public enum PadHint { None, Do, Change, Adjust, Done }
/// <summary>What a controller button does in the panel: the selection after it, what it asks the engine to do, closing, and whether
/// the selected row is taken (<see cref="Held"/>: Left and Right change its value until it is let go).</summary>
public readonly record struct PadStep(int Selected, PanelCommand? Command = null, bool Close = false, bool Held = false);
/// <summary>The controller's hints at the foot for the selected row: what A does (Done: the row is taken, and B only lets it go),
/// whether Y mutes it, and whether the shoulder buttons have another block to go to.</summary>
public readonly record struct PadFoot(PadHint A, bool Mute, bool Blocks);

/// <summary>One line of the panel. <see cref="Level"/> is a slider's 0–100; <see cref="Id"/> the program, output or button it acts on.</summary>
public sealed record PanelRow(string Item, PanelRowKind Kind, string Label, string Value, int Level = -1, string? Id = null, bool Enabled = true)
{
    public bool Interactive => Kind != PanelRowKind.Info && Enabled;
    /// <summary>Left and Right change its value (a slider or a choice); on the others they move to the tile beside it.</summary>
    public bool Steps => Kind is PanelRowKind.Slider or PanelRowKind.Choice;
}

/// <summary>What a key or click asks the engine to do.</summary>
public sealed record PanelCommand(PanelAction Action, int Value = 0, string? Id = null);

/// <summary>Where a point is on the panel: a row (or -1) and which part of it. <see cref="Outside"/>: off every block (a click there closes).</summary>
public enum PanelPart { None, Row, Previous, Next, Bar, Outside }

/// <summary>A rectangle in logical pixels (96 DPI) from the monitor's top left.</summary>
public readonly record struct PanelBox(int X, int Y, int W, int H)
{
    public int Right => X + W;
    public int Bottom => Y + H;
    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
}

/// <summary>A row's place: its block (0 Game, 1 Sound, 2 Capture), its line in the block, its tile or line.</summary>
public sealed record PanelCell(int Row, int Block, int Line, PanelBox Box);
/// <summary>Tiles side by side (<see cref="Lines"/> false) or a card of lines (sliders and choices), drawn as one.</summary>
public sealed record PanelGroup(PanelBox Box, bool Lines);
public sealed record PanelBlock(int Index, PanelBox Box, PanelBox Title, List<PanelGroup> Groups, List<PanelCell> Cells);
/// <summary>A reading card: its name, the big number and the smaller one beside it.</summary>
public sealed record PanelStat(string Name, string Big, string Small, PanelBox Box);
/// <summary>The whole panel on one monitor: <see cref="Scale"/> (1 at 1080p and up) shrinks every size alike so nothing is cut.</summary>
public sealed record PanelLayout(double Scale, PanelBox Top, List<PanelStat> Stats, List<PanelBlock> Blocks, PanelBox Keys)
{
    public IEnumerable<PanelCell> Cells => Blocks.SelectMany(b => b.Cells);
    public int S(double v) => (int)Math.Round(v * Scale);
}

/// <summary>
/// The quick panel's logic without a window (the tests drive it): its rows from the data and the chosen parts, the keys and clicks as
/// commands, the full-screen layout (the readings as big numbers, then the blocks Game, Sound and Capture) in logical pixels, the moves
/// between blocks and tiles, and whether it may open over the window in front.
/// </summary>
public static class QuickPanelModel
{
    public const int MaxApps = 5, MaxDeck = 6, VolumeStep = 5;
    /// <summary>The frame limits Left/Right step through (0 = no limit); a limit set elsewhere steps to the nearest one.</summary>
    public static readonly int[] FpsSteps = [0, 30, 60, 75, 90, 120, 144, 165, 240, 360];
    /// <summary>The three blocks and the parts each holds; inside a block the parts keep the user's order.</summary>
    public static readonly string[][] Blocks = [["gamemode", "gpu", "profile", "fps-limit"], ["volume", "apps", "output"], ["clip", "screenshot", "deck"]];

    public static List<PanelRow> Rows(PanelData d, IReadOnlyList<string> items)
    {
        var rows = new List<PanelRow>();
        foreach (var item in items)
            switch (item)
            {
                case "gamemode": rows.Add(new(item, PanelRowKind.Toggle, Txt.PanelGamemode, d.Gamemode ? Txt.PanelOn : Txt.PanelOff, d.Gamemode ? 1 : 0)); break;
                case "profile":
                    rows.Add(new(item, PanelRowKind.Choice, Txt.PanelProfile, d.Profiles.Length == 0 ? Txt.PanelNone : d.Profiles[Math.Clamp(d.Profile, 0, d.Profiles.Length - 1)], Enabled: d.Profiles.Length > 1));
                    break;
                case "fps-limit":
                    rows.Add(new(item, PanelRowKind.Choice, Txt.PanelFpsLimit, !d.Rtss ? Txt.PanelNoRtss : d.FpsHeld ?? (d.FpsLimit > 0 ? Txt.PanelFps(d.FpsLimit) : Txt.PanelOff),
                        Enabled: d.Rtss && d.FpsHeld is null));
                    break;
                case "volume":
                    rows.Add(new(item, PanelRowKind.Slider, Txt.PanelVolume, d.Volume < 0 ? Txt.PanelNone : d.Muted ? Txt.PanelMuted : Txt.PanelPercent(d.Volume), d.Muted ? 0 : d.Volume, Enabled: d.Volume >= 0));
                    break;
                case "apps":
                    foreach (var a in d.Apps.Take(MaxApps))
                        rows.Add(new(item, PanelRowKind.Slider, a.Name, a.Muted ? Txt.PanelMuted : Txt.PanelPercent(a.Volume), a.Muted ? 0 : a.Volume, a.Id));
                    break;
                case "output":
                    var current = d.Outputs.FirstOrDefault(o => o.Default);
                    rows.Add(new(item, PanelRowKind.Choice, Txt.PanelOutput, current?.Name ?? Txt.PanelNone, Id: current?.Id, Enabled: d.Outputs.Length > 1));
                    break;
                case "readings": rows.Add(new(item, PanelRowKind.Info, "", Readings(d))); break;
                case "clip":
                    rows.Add(new(item, PanelRowKind.Button, Txt.PanelSaveClip, d.Recording ? "" : d.ReplayState, Enabled: d.Recording));
                    break;
                case "screenshot": rows.Add(new(item, PanelRowKind.Button, Txt.PanelScreenshot, "")); break;
                case "deck":
                    foreach (var b in d.Deck.Take(MaxDeck)) rows.Add(new(item, PanelRowKind.Button, b.Name, "", Id: b.Id));
                    break;
                case "gpu":
                    rows.Add(new(item, PanelRowKind.Toggle, Txt.PanelGpuProfile, d.GpuOn is null ? Txt.PanelGpuNone : d.GpuApplied ? d.GpuOn : d.GpuOff ?? Txt.PanelGpuBefore,
                        d.GpuApplied ? 1 : 0, Enabled: d.GpuOn is not null));
                    break;
            }
        return rows;
    }

    /// <summary>"FPS 144 · CPU 23 % 61 °C · GPU 87 % 70 °C", leaving out what isn't known.</summary>
    public static string Readings(PanelData d)
    {
        static string Part(string name, int load, int temp) =>
            load < 0 && temp < 0 ? "" : $"{name}{(load >= 0 ? $" {load} %" : "")}{(temp >= 0 ? $" {temp} °C" : "")}";
        var parts = new[] { d.Fps >= 0 ? $"FPS {d.Fps}" : "", Part("CPU", d.Cpu, d.CpuTemp), Part("GPU", d.Gpu, d.GpuTemp) }.Where(p => p.Length > 0);
        var text = string.Join(" · ", parts);
        return text.Length == 0 ? Txt.PanelNoReadings : text;
    }

    /// <summary>The reading cards: FPS, CPU and GPU, each with what is known (the load big, the temperature beside it); none known: one card saying so.</summary>
    public static List<(string Name, string Big, string Small)> Stats(PanelData d)
    {
        var list = new List<(string, string, string)>();
        if (d.Fps >= 0) list.Add(("FPS", $"{d.Fps}", ""));
        foreach (var (name, load, temp) in new[] { ("CPU", d.Cpu, d.CpuTemp), ("GPU", d.Gpu, d.GpuTemp) })
        {
            if (load < 0 && temp < 0) continue;
            string l = load >= 0 ? $"{load} %" : "", t = temp >= 0 ? $"{temp} °C" : "";
            list.Add(l.Length > 0 ? (name, l, t) : (name, t, ""));
        }
        if (list.Count == 0) list.Add((Txt.PanelNoReadings, "", ""));
        return list;
    }

    /// <summary>The command for a key on a row, or null (nothing to do: the moves are <see cref="Move"/>'s; Left/Right on a switch or a button move too).</summary>
    public static PanelCommand? Key(PanelRow row, PanelKey key, PanelData d)
    {
        if (!row.Interactive) return null;
        var step = key switch { PanelKey.Left => -1, PanelKey.Right => 1, _ => 0 };
        var enter = key == PanelKey.Enter;
        if (step == 0 && !enter) return null;
        switch (row.Item)
        {
            // switches and buttons sit side by side: an arrow there moves (the window's), it never flips gamemode or the GPU profile
            case "gamemode": return enter ? new(PanelAction.Gamemode, d.Gamemode ? 0 : 1) : null;
            case "profile":
                if (enter || d.Profiles.Length < 2) return enter && d.Profiles.Length > 1 ? new(PanelAction.Profile, (d.Profile + 1) % d.Profiles.Length) : null;
                return new(PanelAction.Profile, (d.Profile + step + d.Profiles.Length) % d.Profiles.Length);
            case "fps-limit": return new(PanelAction.FpsLimit, NextFps(d.FpsLimit, enter ? 1 : step));
            case "volume":
                if (enter) return new(PanelAction.Mute, d.Muted ? 0 : 1);
                return new(PanelAction.Volume, Math.Clamp(d.Volume + step * VolumeStep, 0, 100));
            case "apps":
                var app = d.Apps.FirstOrDefault(a => a.Id == row.Id);
                if (app is null) return null;
                if (enter) return new(PanelAction.AppMute, app.Muted ? 0 : 1, app.Id);
                return new(PanelAction.AppVolume, Math.Clamp(app.Volume + step * VolumeStep, 0, 100), app.Id);
            case "output":
                if (d.Outputs.Length < 2) return null;
                var i = Array.FindIndex(d.Outputs, o => o.Default);
                var next = d.Outputs[((i < 0 ? 0 : i) + (enter ? 1 : step) + d.Outputs.Length) % d.Outputs.Length];
                return new(PanelAction.Output, 0, next.Id);
            case "clip": return enter ? new(PanelAction.Clip) : null;
            case "screenshot": return enter ? new(PanelAction.Screenshot) : null;
            case "deck": return enter ? new(PanelAction.Deck, 0, row.Id) : null;
            case "gpu": return enter ? new(PanelAction.Gpu, d.GpuApplied ? 0 : 1) : null;
        }
        return null;
    }

    /// <summary>The next frame limit from <paramref name="now"/>: the step above or below it (a custom limit goes to its neighbours).</summary>
    public static int NextFps(int now, int step)
    {
        if (step > 0) return FpsSteps.FirstOrDefault(f => f > now, FpsSteps[^1]);
        if (now <= 0) return 0;
        return FpsSteps.LastOrDefault(f => f < now, 0);
    }

    /// <summary>A slider's level for a click at <paramref name="x"/> on its bar (left edge to right edge, in the same pixels).</summary>
    public static int LevelAt(int x, int barLeft, int barRight) =>
        barRight <= barLeft ? 0 : (int)Math.Round(Math.Clamp((x - barLeft) * 100.0 / (barRight - barLeft), 0, 100));

    // ---------- the layout, in the mockup's pixels (variant B, quick-panel-mockup.html) at scale 1 ----------
    public const int Side = 40, TopPad = 28, TopHeight = 30, GapMax = 120, GapMin = 20, StatWidth = 240, StatGap = 14, StatHeight = 94, BlocksGap = 22,
        BlockWidth = 400, BlockSpace = 18, BlockPad = 12, TitleHeight = 27, GroupGap = 8, TileGap = 8, ToggleHeight = 52, ButtonHeight = 44,
        LineHeight = 42, BoxPad = 4, KeysHeight = 20, KeysBottom = 34, KeysGap = 24;
    // inside a line (slider or choice): icon, name, then the bar and its percent, or the arrows around the value
    public const int LinePad = 8, LabelLeft = 36, LabelWidth = 120, PctWidth = 44, ArrowWidth = 24;

    /// <summary>
    /// The panel laid out on a <paramref name="width"/> × <paramref name="height"/> monitor (logical pixels): the title bar, the reading cards
    /// when "readings" is chosen, the blocks that hold a chosen part side by side (a block with none is left out), the key hints at the foot.
    /// The space above the readings shrinks from 120 to 20 first; then everything shrinks alike, so a 1366×768 screen at 150 % still shows it all.
    /// </summary>
    public static PanelLayout Layout(IReadOnlyList<PanelRow> rows, PanelData d, int width, int height)
    {
        // the blocks at scale 1, from their top left
        var blocks = new List<(int Index, int Height, List<PanelGroup> Groups, List<PanelCell> Cells)>();
        for (var b = 0; b < Blocks.Length; b++)
        {
            var mine = Enumerable.Range(0, rows.Count).Where(i => Array.IndexOf(Blocks[b], rows[i].Item) >= 0).ToList();
            if (mine.Count == 0) continue;
            var (bh, groups, cells) = Pack(rows, mine, b);
            blocks.Add((b, bh, groups, cells));
        }
        var stats = rows.Any(r => r.Item == "readings") ? Stats(d) : null;
        var blocksWidth = blocks.Count * BlockWidth + Math.Max(0, blocks.Count - 1) * BlockSpace;
        var statsWidth = stats is null ? 0 : stats.Count * StatWidth + (stats.Count - 1) * StatGap;
        var tallest = blocks.Count == 0 ? 0 : blocks.Max(b => b.Height);
        var below = (stats is null ? 0 : StatHeight + BlocksGap) + tallest + KeysGap + KeysHeight + KeysBottom;
        int needW = Math.Max(blocksWidth, statsWidth) + 2 * Side, fixedH = TopPad + TopHeight + below;
        // the gap above the readings gives way first, then the scale
        var gap = Math.Clamp(height - fixedH, GapMin, GapMax);
        var scale = Math.Min(1.0, Math.Min(width / (double)needW, height / (double)(fixedH + gap)));
        // laid out at scale 1 on the screen shrunk by the scale, then every box scaled back
        double w = width / scale, h = height / scale;
        PanelBox Box(double x, double y, double bw, double bh) =>
            new((int)Math.Round(x * scale), (int)Math.Round(y * scale), (int)Math.Round((x + bw) * scale) - (int)Math.Round(x * scale), (int)Math.Round((y + bh) * scale) - (int)Math.Round(y * scale));
        var top = Box(Side, TopPad, w - 2 * Side, TopHeight);
        var y0 = TopPad + TopHeight + gap;
        var statBoxes = new List<PanelStat>();
        if (stats is not null)
        {
            var x = (w - statsWidth) / 2;
            foreach (var (name, big, small) in stats) { statBoxes.Add(new(name, big, small, Box(x, y0, StatWidth, StatHeight))); x += StatWidth + StatGap; }
            y0 += StatHeight + BlocksGap;
        }
        var placed = new List<PanelBlock>();
        var bx = (w - blocksWidth) / 2;
        foreach (var (index, bh, groups, cells) in blocks)
        {
            PanelBox Move(PanelBox r) => Box(bx + r.X, y0 + r.Y, r.W, r.H);
            placed.Add(new(index, Box(bx, y0, BlockWidth, bh), Box(bx + BlockPad, y0 + BlockPad, BlockWidth - 2 * BlockPad, TitleHeight),
                groups.Select(g => g with { Box = Move(g.Box) }).ToList(), cells.Select(c => c with { Box = Move(c.Box) }).ToList()));
            bx += BlockWidth + BlockSpace;
        }
        var keys = Box(Side, h - KeysBottom - KeysHeight, w - 2 * Side, KeysHeight);
        return new(scale, top, statBoxes, placed, keys);
    }

    /// <summary>
    /// A block's rows in the mockup's way, at scale 1 from the block's top left: neighbours of a kind share a line (switches and buttons
    /// two across, the last one alone the whole width; Stream Deck buttons three across), sliders and choices one per line in a card.
    /// </summary>
    static (int Height, List<PanelGroup> Groups, List<PanelCell> Cells) Pack(IReadOnlyList<PanelRow> rows, List<int> mine, int block)
    {
        var groups = new List<PanelGroup>();
        var cells = new List<PanelCell>();
        int y = BlockPad + TitleHeight, line = 0, inner = BlockWidth - 2 * BlockPad;
        // a button that says why it can't be used (Save clip with the replay off) has a run of its own, so the whole line: that reason is
        // longer than half a line holds ("Ligado: espera o Gamemode" was cut in real use)
        string Kind(int i) => rows[i].Item == "deck" ? "deck" : rows[i].Steps ? "line" : rows[i].Kind == PanelRowKind.Toggle ? "toggle" : rows[i].Value.Length > 0 ? "state" : "button";
        for (var i = 0; i < mine.Count;)
        {
            var kind = Kind(mine[i]);
            var j = i;
            while (j < mine.Count && Kind(mine[j]) == kind) j++;
            var run = mine.GetRange(i, j - i);
            if (groups.Count > 0) y += GroupGap;
            if (kind == "line")
            {
                var gh = 2 * BoxPad + run.Count * LineHeight;
                groups.Add(new(new(BlockPad, y, inner, gh), true));
                for (var k = 0; k < run.Count; k++) cells.Add(new(run[k], block, line++, new(BlockPad + BoxPad, y + BoxPad + k * LineHeight, inner - 2 * BoxPad, LineHeight)));
                y += gh;
            }
            else
            {
                int across = kind == "deck" ? 3 : 2, th = kind == "toggle" ? ToggleHeight : ButtonHeight, tw = (inner - (across - 1) * TileGap) / across, top = y;
                for (var k = 0; k < run.Count; k++)
                {
                    int col = k % across, row = k / across;
                    var alone = kind != "deck" && k == run.Count - 1 && run.Count % 2 == 1; // the last of an odd run takes the whole line
                    cells.Add(new(run[k], block, line + row, new(BlockPad + col * (tw + TileGap), top + row * (th + TileGap), alone ? inner : tw, th)));
                }
                var lines = (run.Count + across - 1) / across;
                var gh = lines * th + (lines - 1) * TileGap;
                groups.Add(new(new(BlockPad, top, inner, gh), false));
                line += lines;
                y += gh;
            }
            i = j;
        }
        return (y + BlockPad, groups, cells);
    }

    /// <summary>A line's slider bar (left and right edge) in the layout's pixels.</summary>
    public static (int Left, int Right) Bar(PanelLayout l, PanelCell c) =>
        (c.Box.X + l.S(LabelLeft + LabelWidth + 10), c.Box.Right - l.S(LinePad + PctWidth + 10));

    /// <summary>A choice's two arrows around its value.</summary>
    public static (PanelBox Previous, PanelBox Next) Arrows(PanelLayout l, PanelCell c)
    {
        int a = l.S(ArrowWidth), y = c.Box.Y + (c.Box.H - a) / 2;
        return (new(c.Box.X + l.S(LabelLeft + LabelWidth + 10), y, a, a), new(c.Box.Right - l.S(LinePad) - a, y, a, a));
    }

    /// <summary>The row and part at (x, y) in logical pixels: a tile or line, a choice's arrows, a slider's bar; off every block: <see cref="PanelPart.Outside"/>.</summary>
    public static (int Row, PanelPart Part, int Level) Hit(PanelLayout l, IReadOnlyList<PanelRow> rows, int x, int y)
    {
        var block = l.Blocks.FirstOrDefault(b => b.Box.Contains(x, y));
        if (block is null) return (-1, PanelPart.Outside, -1);
        var cell = block.Cells.FirstOrDefault(c => c.Box.Contains(x, y));
        if (cell is null) return (-1, PanelPart.None, -1);
        var r = rows[cell.Row];
        if (!r.Interactive) return (cell.Row, PanelPart.None, -1);
        if (r.Kind == PanelRowKind.Slider)
        {
            var (left, right) = Bar(l, cell);
            if (x >= left - l.S(6)) return (cell.Row, PanelPart.Bar, LevelAt(x, left, right));
        }
        if (r.Kind == PanelRowKind.Choice)
        {
            var (previous, next) = Arrows(l, cell);
            if (x >= previous.X && x < previous.Right) return (cell.Row, PanelPart.Previous, -1);
            if (x >= next.X && x < next.Right) return (cell.Row, PanelPart.Next, -1);
        }
        return (cell.Row, PanelPart.Row, -1);
    }

    /// <summary>Where a row is in fresh rows, or -1 when it is gone: the same part, id and name, else the same part and name (the output's
    /// id is the device playing, which choosing another one replaces).</summary>
    public static int Find(List<PanelRow> rows, PanelRow was)
    {
        var i = rows.FindIndex(r => r.Item == was.Item && r.Id == was.Id && r.Label == was.Label);
        return i >= 0 ? i : rows.FindIndex(r => r.Item == was.Item && r.Label == was.Label);
    }

    /// <summary>
    /// The selection after a key (a row index; nothing usable selected: the first usable one). Tab and Shift+Tab: the next or previous block
    /// with something usable, wrapping, at its first; Up and Down: the nearest usable tile on the next line up or down in the same block;
    /// Left and Right: the next usable tile on the same line; Home and End: the first and last of the panel. At an edge it stays.
    /// </summary>
    public static int Move(PanelLayout l, IReadOnlyList<PanelRow> rows, int from, PanelKey key)
    {
        var cells = l.Cells.Where(c => rows[c.Row].Interactive).ToList();
        if (cells.Count == 0) return -1;
        var at = cells.FindIndex(c => c.Row == from);
        if (at < 0) return cells[0].Row;
        var here = cells[at];
        int Center(PanelCell c) => c.Box.X + c.Box.W / 2;
        switch (key)
        {
            case PanelKey.Home: return cells[0].Row;
            case PanelKey.End: return cells[^1].Row;
            case PanelKey.Tab or PanelKey.BackTab:
                {
                    var blocks = cells.Select(c => c.Block).Distinct().ToList();
                    var b = blocks[(blocks.IndexOf(here.Block) + (key == PanelKey.Tab ? 1 : -1) + blocks.Count) % blocks.Count];
                    return cells.First(c => c.Block == b).Row;
                }
            case PanelKey.Up or PanelKey.Down:
                {
                    var down = key == PanelKey.Down;
                    var lines = cells.Where(c => c.Block == here.Block && (down ? c.Line > here.Line : c.Line < here.Line)).Select(c => c.Line).ToList();
                    if (lines.Count == 0) return here.Row;
                    var line = down ? lines.Min() : lines.Max();
                    return cells.Where(c => c.Block == here.Block && c.Line == line).MinBy(c => Math.Abs(Center(c) - Center(here)))!.Row;
                }
            case PanelKey.Left or PanelKey.Right:
                {
                    var right = key == PanelKey.Right;
                    var beside = cells.Where(c => c.Block == here.Block && c.Line == here.Line && (right ? c.Box.X > here.Box.X : c.Box.X < here.Box.X));
                    var next = right ? beside.MinBy(c => c.Box.X) : beside.MaxBy(c => c.Box.X);
                    return next?.Row ?? here.Row;
                }
        }
        return here.Row;
    }

    // ---------- the controller (the panel opened by couch mode's hold of the logo button) ----------

    /// <summary>
    /// The selection after a direction of the controller, which has no Tab: <see cref="Move"/>, and past a block's edge it goes on to
    /// the block beside it, as the blocks are drawn (side by side). Left and Right past a line's end: the row of the block at that
    /// side nearest the height it was at. Up and Down past a block's first and last line: the block before (its last usable row) and
    /// the block after (its first). At the panel's ends it stays.
    /// </summary>
    public static int PadMove(PanelLayout l, IReadOnlyList<PanelRow> rows, int from, PanelKey key)
    {
        var to = Move(l, rows, from, key);
        if (to != from || key is not (PanelKey.Up or PanelKey.Down or PanelKey.Left or PanelKey.Right)) return to;
        var cells = l.Cells.Where(c => rows[c.Row].Interactive).ToList();
        var here = cells.Find(c => c.Row == from);
        if (here is null) return to;
        var blocks = cells.Select(c => c.Block).Distinct().ToList();
        var b = blocks.IndexOf(here.Block) + (key is PanelKey.Down or PanelKey.Right ? 1 : -1);
        if (b < 0 || b >= blocks.Count) return to;
        var block = cells.Where(c => c.Block == blocks[b]);
        if (key is PanelKey.Left or PanelKey.Right) return Nearest(block, here, key == PanelKey.Left).Row;
        return (key == PanelKey.Down ? block.First() : block.Last()).Row;
    }

    /// <summary>The selection after LB or RB: the block before or after, round and round, at the row nearest the height it was at
    /// (with one block, it stays). Nothing usable selected: the first usable row.</summary>
    public static int PadBlock(PanelLayout l, IReadOnlyList<PanelRow> rows, int from, bool next)
    {
        var cells = l.Cells.Where(c => rows[c.Row].Interactive).ToList();
        if (cells.Count == 0) return -1;
        var here = cells.Find(c => c.Row == from);
        if (here is null) return cells[0].Row;
        var blocks = cells.Select(c => c.Block).Distinct().ToList();
        var b = blocks[(blocks.IndexOf(here.Block) + (next ? 1 : blocks.Count - 1)) % blocks.Count];
        return b == here.Block ? from : Nearest(cells.Where(c => c.Block == b), here, !next).Row;
    }

    /// <summary>The cell of a block whose middle is nearest the height of <paramref name="here"/>'s; of two as near, the one at the
    /// side it is come from (<paramref name="fromRight"/>: the rightmost).</summary>
    static PanelCell Nearest(IEnumerable<PanelCell> block, PanelCell here, bool fromRight)
    {
        static int Middle(PanelCell c) => c.Box.Y + c.Box.H / 2;
        return block.OrderBy(c => Math.Abs(Middle(c) - Middle(here))).ThenBy(c => fromRight ? -c.Box.X : c.Box.X).First();
    }

    /// <summary>
    /// A controller button in the panel. The four directions always move (<see cref="PadMove"/>). To change a slider or a choice, A
    /// takes its row (<paramref name="held"/>): Left and Right then change it as the arrow keys do, and A, B or a move lets it go.
    /// On a switch or a button A is Enter. Y mutes a slider. LB and RB go to the block before and after (<see cref="PadBlock"/>).
    /// B closes, unless a row is taken: then it only lets it go. X does nothing here.
    /// </summary>
    public static PadStep Pad(PanelLayout l, IReadOnlyList<PanelRow> rows, int selected, PadKey key, PanelData d, bool held = false)
    {
        var row = selected >= 0 && selected < rows.Count ? rows[selected] : null;
        var steps = row is { Steps: true, Interactive: true };
        held &= steps; // only a row that Left and Right change is ever taken
        switch (key)
        {
            case PadKey.B: return held ? new(selected) : new(selected, Close: true);
            case PadKey.A: return steps ? new(selected, Held: !held) : new(selected, row is null ? null : Key(row, PanelKey.Enter, d));
            case PadKey.Y: return new(selected, Mutes(row) ? Key(row!, PanelKey.Enter, d) : null, Held: held);
            case PadKey.Up: return new(PadMove(l, rows, selected, PanelKey.Up));
            case PadKey.Down: return new(PadMove(l, rows, selected, PanelKey.Down));
            case PadKey.Left or PadKey.Right:
                var arrow = key == PadKey.Left ? PanelKey.Left : PanelKey.Right;
                return held ? new(selected, Key(row!, arrow, d), Held: true) : new(PadMove(l, rows, selected, arrow));
            case PadKey.LB or PadKey.RB: return new(PadBlock(l, rows, selected, key == PadKey.RB));
        }
        return new(selected, Held: held);
    }

    /// <summary>What A does on a row: a button is done, a switch changes, a slider or a choice is taken to be adjusted with Left and
    /// Right, and one that is taken (<paramref name="held"/>) is let go.</summary>
    public static PadHint Hint(PanelRow? row, bool held = false) => row is not { Interactive: true } ? PadHint.None
        : row.Steps ? (held ? PadHint.Done : PadHint.Adjust) : row.Kind == PanelRowKind.Button ? PadHint.Do : PadHint.Change;

    /// <summary>Y mutes the selected row (a slider that can be used): the foot shows its hint only then.</summary>
    public static bool Mutes(PanelRow? row) => row is { Interactive: true, Kind: PanelRowKind.Slider };

    /// <summary>The controller's hints for the selected row: what A does, whether Y mutes it, and whether LB and RB have another
    /// block to go to (two or more hold a row that can be used).</summary>
    public static PadFoot Foot(PanelLayout l, IReadOnlyList<PanelRow> rows, int selected, bool held = false)
    {
        var row = selected >= 0 && selected < rows.Count ? rows[selected] : null;
        return new(Hint(row, held), Mutes(row), l.Blocks.Count(b => b.Cells.Any(c => rows[c.Row].Interactive)) > 1);
    }

    /// <summary>How many of the foot's hints fit, from the first: each takes its width, with <paramref name="gap"/> between two.
    /// The ones that don't fit are left out from the last (the block buttons first, then Y), never cut.</summary>
    public static int HintsThatFit(IReadOnlyList<int> widths, int gap, int room)
    {
        var used = 0;
        for (var i = 0; i < widths.Count; i++)
        {
            used += widths[i] + (i > 0 ? gap : 0);
            if (used > room) return i;
        }
        return widths.Count;
    }

    /// <summary>
    /// Whether the open panel closes for the window now in front. Opened by its key it never has the focus, so any window but the game's
    /// in front means the user went elsewhere. Opened by the controller it takes the focus itself: it stays while it is in front, or the
    /// game still is (Windows refused it the focus).
    /// </summary>
    public static bool ClosesFor(IntPtr front, IntPtr game, IntPtr panel, bool byPad) => front != game && !(byPad && front == panel);

    /// <summary>
    /// The open panel asked for again closes. It then opens again only when its key opened it and the controller's hold asks: the hold
    /// over a game is always the overlay, and a panel opened by its key has neither the focus nor the controller's hints.
    /// </summary>
    public static bool OpensAgain(bool byPad, bool openByPad) => byPad && !openByPad;

    /// <summary>
    /// Closing, the panel the controller opened hands the focus back to the game's window only while it has the focus itself and that
    /// window is still the program's it opened over: once a window is gone, its handle can be another program's window.
    /// </summary>
    public static bool GivesFocusBack(bool byPad, bool hasFocus, int openedOverPid, int pidNow) => byPad && hasFocus && openedOverPid != 0 && pidNow == openedOverPid;

    /// <summary>
    /// Whether the panel may open over the window in front: SHQueryUserNotificationState says 3 (QUNS_RUNNING_D3D_FULL_SCREEN) only for a
    /// game in exclusive full screen, where any window of ours would take it out of full screen (or not show). Null: it may.
    /// </summary>
    public static string? Blocked(int notificationState, string game, bool fullscreenOptimizationsOff)
    {
        if (notificationState != 3) return null;
        return Txt.PanelExclusiveFullScreen(game, fullscreenOptimizationsOff);
    }
}
