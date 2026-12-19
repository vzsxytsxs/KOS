using System.Runtime.InteropServices;
using KosToolbox.Core.Text;
using static KosGovernor.Core.NativeUi;

namespace KosGovernor.Core;

/// <summary>
/// Draws the full-screen quick panel with GDI into a 32-bit surface (the window's, or a picture's for the Governor's page) and turns it into
/// per-pixel alpha: the game dimmed, the cards opaque, the text over the dim readable. The layout is <see cref="QuickPanelModel.Layout"/>'s.
/// </summary>
public static unsafe class QuickPanelPaint
{
    // KOS Start's two colors and its shades (BGR for GDI); none of the drawn ones is pure black, which the alpha pass reads as "the game"
    internal const uint Dark = 0x000B0A0A, S1 = 0x00171515, S2 = 0x00262222, S3 = 0x00938C8C, Light = 0x00F2F2F2, Line = 0x002E2929,
        Hover = 0x001E1B1B, KeyText = 0x00CFC9C9;
    /// <summary>The dim over the game: black at 65 % (premultiplied, alpha in the top byte).</summary>
    internal const uint DimPixel = 0xA6000000;
    const uint Single = 0x0020, VCenter = 0x0004, Center = 0x0001, Right = 0x0002, Ellipsis = 0x8000, NoPrefix = 0x0800, CalcRect = 0x0400;

    /// <summary>The fonts for one scale and DPI (made at open, freed at close: none is made per frame).</summary>
    internal sealed class Fonts : IDisposable
    {
        public readonly IntPtr Title, StatName, StatBig, StatSmall, BlockTitle, Label, Bold, Small, Deck, Key, Icon, IconSmall, Hint, Sign, SignIcon, SignSmall;
        public Fonts(double scale, int dpi)
        {
            IntPtr F(double size, int weight, uint quality, string face = "Segoe UI") =>
                CreateFont(-(int)Math.Round(size * scale * dpi / 96), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, quality, 0, face);
            // over the dim: grayscale smoothing (ClearType's colored edges would show on the game); on the cards ClearType
            (Title, Key) = (F(18, 600, 4), F(13, 400, 4));
            (StatName, StatBig, StatSmall, BlockTitle) = (F(13, 400, 5), F(40, 600, 5), F(14, 400, 5), F(13, 600, 5));
            (Label, Bold, Small, Deck) = (F(14, 400, 5), F(14, 600, 5), F(12, 400, 5), F(13, 400, 5));
            (Icon, IconSmall) = (F(16, 400, 5, "Segoe MDL2 Assets"), F(14, 400, 5, "Segoe MDL2 Assets"));
            // the controller's hints, in couch mode's sizes (over the dim); the small one writes "PS"
            (Hint, Sign, SignIcon, SignSmall) = (F(20, 400, 4), F(16, 700, 4), F(16, 400, 4, "Segoe MDL2 Assets"), F(12, 700, 4));
        }
        public void Dispose() { foreach (var f in new[] { Title, StatName, StatBig, StatSmall, BlockTitle, Label, Bold, Small, Deck, Key, Icon, IconSmall, Hint, Sign, SignIcon, SignSmall }) DeleteObject(f); }
    }

    /// <summary>Segoe MDL2 Assets glyphs, as the mockup's.</summary>
    static string Glyph(string item, bool muted = false) => item switch
    {
        "gamemode" => "", "gpu" => "", "profile" => "", "fps-limit" => "", "volume" => muted ? "" : "",
        "apps" => muted ? "" : "", "output" => "", "clip" => "", "screenshot" => "", "deck" => "", _ => "",
    };
    static readonly string[] BlockGlyph = ["", "", ""];
    static string BlockName(int i) => i switch { 0 => Txt.PanelBlockGame, 1 => Txt.PanelBlockSound, _ => Txt.PanelBlockCapture };

    /// <summary>
    /// Draws the panel. <paramref name="partsOnly"/>: only the reading cards and the blocks (what a selection, a hover or new data changes);
    /// the title and the key hints stay as drawn at open. Pixels are in the monitor's (logical × <paramref name="dpi"/> / 96).
    /// <paramref name="pad"/>: opened by the controller, with what A does on the selected row; the hints are then the controller's
    /// buttons (a PlayStation controller's own signs with <paramref name="playStation"/>) and the Esc key isn't shown.
    /// </summary>
    /// <summary><paramref name="pad"/>: opened by the controller. Its hints are at the foot in place of the keys' (never with
    /// <paramref name="partsOnly"/>), and the selected row is drawn as taken when A lets it go (<see cref="PadHint.Done"/>).</summary>
    internal static void Paint(IntPtr hdc, PanelLayout l, int dpi, string title, IReadOnlyList<PanelRow> rows, int selected, int hover, Fonts f, bool partsOnly, PadFoot? pad = null, bool playStation = false)
    {
        var held = pad is { A: PadHint.Done };
        int P(double v) => (int)Math.Round(v * dpi / 96);
        int D(double design) => P(design * l.Scale); // a size from the mockup
        Rect R(PanelBox b) => new() { Left = P(b.X), Top = P(b.Y), Right = P(b.Right), Bottom = P(b.Bottom) };
        SetBkMode(hdc, 1); // TRANSPARENT
        var old = SelectObject(hdc, f.Label);
        if (!partsOnly)
        {
            var top = R(l.Top);
            var icon = new Rect { Left = top.Left, Top = top.Top, Right = top.Left + D(30), Bottom = top.Top + D(30) };
            Card(hdc, icon, S2, S2, D(8));
            SelectObject(hdc, f.Icon); Text(hdc, "", icon, Light, Single | VCenter | Center);
            SelectObject(hdc, f.Key);
            var esc = pad is null ? Kbd(hdc, Txt.PanelEscHint, top.Right, top.Top + (top.Bottom - top.Top - D(24)) / 2, D(24), D(8), rightAligned: true) : top.Right + D(12);
            SelectObject(hdc, f.Title);
            Text(hdc, title.Length > 0 ? title : Txt.PanelHeader, top with { Left = icon.Right + D(12), Right = esc - D(12) }, Light, Single | VCenter | Ellipsis);
            if (pad is { } a) PadHints(hdc, R(l.Keys), f, D, a, playStation);
            else Keys(hdc, R(l.Keys), f, D);
        }
        foreach (var s in l.Stats)
        {
            var r = R(s.Box);
            Card(hdc, r, Dark, Line, D(14));
            var x = r.Left + D(18);
            SelectObject(hdc, f.StatName);
            Text(hdc, s.Name, new Rect { Left = x, Top = r.Top + D(14), Right = r.Right - D(18), Bottom = r.Top + D(31) }, S3, Single | Ellipsis);
            if (s.Big.Length == 0) continue;
            SelectObject(hdc, f.StatBig);
            var big = new Rect { Left = x, Top = r.Top + D(31), Right = r.Right - D(18), Bottom = r.Bottom - D(10) };
            Text(hdc, s.Big, big, Light, Single | VCenter);
            if (s.Small.Length == 0) continue;
            var w = Measure(hdc, s.Big);
            SelectObject(hdc, f.StatSmall);
            Text(hdc, s.Small, big with { Left = x + w + D(6), Top = big.Top + D(8) }, S3, Single | VCenter | Ellipsis);
        }
        var current = l.Blocks.FirstOrDefault(b => b.Cells.Any(c => c.Row == selected));
        foreach (var b in l.Blocks)
        {
            var box = R(b.Box);
            Card(hdc, box, Dark, b == current ? S3 : Line, D(14));
            var t = R(b.Title);
            SelectObject(hdc, f.IconSmall);
            Text(hdc, BlockGlyph[b.Index], t with { Left = t.Left + D(6), Right = t.Left + D(26), Bottom = t.Bottom - D(6) }, S3, Single | VCenter);
            SelectObject(hdc, f.BlockTitle);
            Text(hdc, BlockName(b.Index), t with { Left = t.Left + D(28), Bottom = t.Bottom - D(6) }, S3, Single | VCenter | Ellipsis);
            foreach (var g in b.Groups.Where(g => g.Lines)) Card(hdc, R(g.Box), S1, S1, D(10));
            foreach (var c in b.Cells) Cell(hdc, l, c, rows[c.Row], c.Row == selected, c.Row == hover, held && c.Row == selected, f, P, D, R);
        }
        SelectObject(hdc, old);
    }

    /// <summary><paramref name="held"/>: the controller took this line (Left and Right change it now). Its outline is light, a
    /// slider's knob is bigger and a choice's arrows are light with a dark sign.</summary>
    static void Cell(IntPtr hdc, PanelLayout l, PanelCell c, PanelRow r, bool selected, bool hover, bool held, Fonts f, Func<double, int> P, Func<double, int> D, Func<PanelBox, Rect> R)
    {
        var box = R(c.Box);
        var on = r.Interactive;
        var fore = on ? Light : S3;
        if (r.Steps)
        {
            // a line in its card: icon, name, then the bar and its percent, or the value between its arrows (or why it can't change, in gray)
            if (on && (selected || hover)) Card(hdc, box, selected ? S2 : Hover, held ? Light : selected ? S3 : Hover, D(7));
            SelectObject(hdc, f.IconSmall);
            Text(hdc, Glyph(r.Item, r.Value == Txt.PanelMuted), box with { Left = box.Left + D(QuickPanelModel.LinePad), Right = box.Left + D(QuickPanelModel.LabelLeft - 8) }, fore, Single | VCenter | Center);
            SelectObject(hdc, selected ? f.Bold : f.Label);
            Text(hdc, r.Label, box with { Left = box.Left + D(QuickPanelModel.LabelLeft), Right = box.Left + D(QuickPanelModel.LabelLeft + QuickPanelModel.LabelWidth) }, fore, Single | VCenter | Ellipsis);
            if (r.Kind == PanelRowKind.Slider)
            {
                var (bl, br) = QuickPanelModel.Bar(l, c);
                int left = P(bl), end = P(br), y = (box.Top + box.Bottom) / 2, th = Math.Max(2, D(4));
                Card(hdc, new Rect { Left = left, Top = y - th / 2, Right = end, Bottom = y - th / 2 + th }, selected ? S1 : S2, selected ? S1 : S2, th);
                var level = Math.Clamp(r.Level, 0, 100);
                var fill = left + (end - left) * level / 100;
                if (level > 0) Card(hdc, new Rect { Left = left, Top = y - th / 2, Right = fill, Bottom = y - th / 2 + th }, on ? Light : S3, on ? Light : S3, th);
                var knob = D(held ? 18 : 12);
                Card(hdc, new Rect { Left = fill - knob / 2, Top = y - knob / 2, Right = fill + knob / 2, Bottom = y + knob / 2 }, on ? Light : S3, on ? Light : S3, knob);
                SelectObject(hdc, f.Small);
                Text(hdc, r.Value, box with { Left = end + D(10), Right = box.Right - D(QuickPanelModel.LinePad) }, S3, Single | VCenter | Right);
            }
            else if (r.Enabled)
            {
                var (pa, na) = QuickPanelModel.Arrows(l, c);
                Rect a = R(pa), n = R(na);
                if (selected) { var back = held ? Light : Dark; Card(hdc, a, back, back, D(7)); Card(hdc, n, back, back, D(7)); }
                var sign = held ? Dark : selected ? Light : S3; // taken: light arrows with a dark sign
                SelectObject(hdc, f.IconSmall);
                Text(hdc, "", a, sign, Single | VCenter | Center);
                Text(hdc, "", n, sign, Single | VCenter | Center);
                SelectObject(hdc, f.Deck);
                Text(hdc, r.Value, box with { Left = a.Right + D(4), Right = n.Left - D(4) }, Light, Single | VCenter | Center | Ellipsis);
            }
            else
            {
                SelectObject(hdc, f.Small);
                Text(hdc, r.Value, box with { Left = box.Left + D(QuickPanelModel.LabelLeft + QuickPanelModel.LabelWidth + 10), Right = box.Right - D(QuickPanelModel.LinePad) }, S3, Single | VCenter | Right | Ellipsis);
            }
            return;
        }
        // a tile: a switch, a button, or a Stream Deck button (smaller, no icon)
        Card(hdc, box, selected ? S2 : hover && on ? Hover : S1, selected ? S3 : hover && on ? Hover : S1, D(10));
        var deck = r.Item == "deck";
        var x = box.Left + D(12);
        if (!deck)
        {
            SelectObject(hdc, f.Icon);
            Text(hdc, Glyph(r.Item), box with { Left = x, Right = x + D(18) }, fore, Single | VCenter | Center);
            x += D(28);
        }
        var right = box.Right - D(12);
        if (r.Kind == PanelRowKind.Toggle)
        {
            int pw = D(34), ph = D(18), px = right - pw, py = (box.Top + box.Bottom - ph) / 2;
            var isOn = r.Level == 1;
            Card(hdc, new Rect { Left = px, Top = py, Right = px + pw, Bottom = py + ph }, isOn ? (on ? Light : S3) : S2, isOn ? (on ? Light : S3) : S3, ph);
            var k = ph - D(6);
            var kx = isOn ? px + pw - D(3) - k : px + D(3);
            Card(hdc, new Rect { Left = kx, Top = py + D(3), Right = kx + k, Bottom = py + D(3) + k }, isOn ? Dark : S3, isOn ? Dark : S3, k);
            right = px - D(10);
        }
        var two = r.Value.Length > 0; // a name and, under it, its state (a switch's value, why a button can't be used)
        var mid = (box.Top + box.Bottom) / 2;
        SelectObject(hdc, deck ? f.Deck : f.Bold);
        Text(hdc, r.Label, new Rect { Left = x, Top = two ? mid - D(17) : box.Top, Right = right, Bottom = two ? mid + D(1) : box.Bottom }, fore, Single | VCenter | Ellipsis);
        if (two)
        {
            SelectObject(hdc, f.Small);
            Text(hdc, r.Value, new Rect { Left = x, Top = mid + D(1), Right = right, Bottom = mid + D(17) }, S3, Single | VCenter | Ellipsis);
        }
    }

    /// <summary>The key hints, centered: each key in its box, then what it does.</summary>
    static void Keys(IntPtr hdc, Rect r, Fonts f, Func<double, int> D)
    {
        SelectObject(hdc, f.Key);
        var hints = new (string[] Keys, string What)[]
        {
            (["Tab"], Txt.PanelKeyNextBlock), (["↑", "↓"], Txt.PanelKeyMove), (["←", "→"], Txt.PanelKeyChange), (["Enter"], Txt.PanelKeyPress), ([Txt.PanelEscHint], Txt.PanelKeyClose),
        };
        int pad = D(6), gap = D(22), h = r.Bottom - r.Top;
        int Width((string[] Keys, string What) k) => k.Keys.Sum(x => Measure(hdc, x) + 2 * pad + D(4)) + D(2) + Measure(hdc, k.What);
        var x = (r.Left + r.Right) / 2 - (hints.Sum(Width) + gap * (hints.Length - 1)) / 2;
        foreach (var k in hints)
        {
            foreach (var key in k.Keys) x = Kbd(hdc, key, x, r.Top, h, pad, rightAligned: false) + D(4);
            var w = Measure(hdc, k.What);
            Text(hdc, k.What, new Rect { Left = x + D(2), Top = r.Top, Right = x + D(2) + w + 1, Bottom = r.Bottom }, KeyText, Single | VCenter);
            x += D(2) + w + gap;
        }
    }

    /// <summary>The logo button's glyph (Segoe MDL2 Assets), as couch mode draws it.</summary>
    const string LogoGlyph = "";

    /// <summary>What the hint beside A says for each <see cref="PadHint"/> (None: no hint).</summary>
    internal static string? HintText(PadHint a) => a switch
    {
        PadHint.Do => Txt.PanelPadDo, PadHint.Change => Txt.PanelPadChange, PadHint.Adjust => Txt.PanelPadAdjust, PadHint.Done => Txt.PanelPadDone, _ => null,
    };

    internal enum PadSign { A, B, Y, Shoulders, Logo }

    /// <summary>The hints at the left of the foot, in order: A with what it does on the selected row (none when it does nothing), B
    /// (it closes; with a row taken it goes back from it), Y on a slider, the shoulder buttons when there is another block.</summary>
    internal static List<(PadSign Sign, string What)> LeftHints(PadFoot foot)
    {
        var hints = new List<(PadSign, string)>();
        if (HintText(foot.A) is { } does) hints.Add((PadSign.A, does));
        hints.Add((PadSign.B, foot.A == PadHint.Done ? Txt.PanelPadBack : Txt.PanelPadClose));
        if (foot.Mute) hints.Add((PadSign.Y, Txt.PanelPadMute));
        if (foot.Blocks) hints.Add((PadSign.Shoulders, Txt.PanelPadBlocks));
        return hints;
    }

    /// <summary>
    /// The controller's hints in couch mode's way, on the key hints' line: <see cref="LeftHints"/> from the left (the ones that fit
    /// before the logo button's, <see cref="QuickPanelModel.HintsThatFit"/>), the logo button at the right end; each button's sign,
    /// then its text. A round button's sign is a ring with its letter, the shoulder buttons' two boxes with their names. A PlayStation
    /// controller's signs are its own, as couch mode draws them: Cross for A, Circle for B and Triangle for Y (drawn: no font has to
    /// have them), "L1" and "R1", "PS" for the logo button.
    /// </summary>
    static void PadHints(IntPtr hdc, Rect r, Fonts f, Func<double, int> D, PadFoot foot, bool playStation)
    {
        int size = D(34), top = (r.Top + r.Bottom - size) / 2, line = Math.Max(1, D(2)), gap = D(34), shoulder = D(44), between = D(8);
        int SignWidth(PadSign sign) => sign == PadSign.Shoulders ? 2 * shoulder + between : size;
        int Width(PadSign sign, string what) { SelectObject(hdc, f.Hint); return SignWidth(sign) + D(10) + Measure(hdc, what); }
        void Hint(PadSign sign, string what, int at)
        {
            int cx = at + size / 2, cy = top + size / 2, arm = D(5), radius = D(6);
            if (sign == PadSign.Shoulders)
            {
                SelectObject(hdc, f.SignSmall);
                for (var i = 0; i < 2; i++)
                {
                    var box = new Rect { Left = at + i * (shoulder + between), Top = top + D(2), Right = at + i * (shoulder + between) + shoulder, Bottom = top + size - D(2) };
                    Stroke(hdc, S3, line, () => RoundRect(hdc, box.Left, box.Top, box.Right, box.Bottom, D(14), D(14)));
                    Text(hdc, (playStation ? "L1 R1" : "LB RB").Substring(i * 3, 2), box, Light, Single | VCenter | Center);
                }
            }
            else
            {
                var ring = new Rect { Left = at, Top = top, Right = at + size, Bottom = top + size };
                Stroke(hdc, S3, line, () => Ellipse(hdc, ring.Left, ring.Top, ring.Right, ring.Bottom));
                if (playStation && sign == PadSign.A)
                    Stroke(hdc, Light, line, () =>
                    {
                        MoveToEx(hdc, cx - arm, cy - arm, IntPtr.Zero); LineTo(hdc, cx + arm + 1, cy + arm + 1);
                        MoveToEx(hdc, cx + arm, cy - arm, IntPtr.Zero); LineTo(hdc, cx - arm - 1, cy + arm + 1);
                    });
                else if (playStation && sign == PadSign.B) Stroke(hdc, Light, line, () => Ellipse(hdc, cx - radius, cy - radius, cx + radius + 1, cy + radius + 1));
                else if (playStation && sign == PadSign.Y)
                    Stroke(hdc, Light, line, () =>
                    {
                        int half = D(6.5), up = D(6.5), down = D(4.5);
                        MoveToEx(hdc, cx, cy - up, IntPtr.Zero); LineTo(hdc, cx + half, cy + down); LineTo(hdc, cx - half, cy + down); LineTo(hdc, cx, cy - up);
                    });
                else
                {
                    SelectObject(hdc, sign != PadSign.Logo ? f.Sign : playStation ? f.SignSmall : f.SignIcon);
                    Text(hdc, sign == PadSign.A ? "A" : sign == PadSign.B ? "B" : sign == PadSign.Y ? "Y" : playStation ? "PS" : LogoGlyph, ring, Light, Single | VCenter | Center);
                }
            }
            SelectObject(hdc, f.Hint);
            var left = at + SignWidth(sign) + D(10);
            Text(hdc, what, new Rect { Left = left, Top = top, Right = left + Measure(hdc, what) + 1, Bottom = top + size }, KeyText, Single | VCenter);
        }
        var logoAt = r.Right - D(32) - Width(PadSign.Logo, Txt.PanelPadCloseOverlay);
        var hints = LeftHints(foot);
        var x = r.Left + D(32);
        var fit = QuickPanelModel.HintsThatFit([.. hints.Select(h => Width(h.Sign, h.What))], gap, logoAt - gap - x);
        foreach (var (sign, what) in hints.Take(fit))
        {
            Hint(sign, what, x);
            x += Width(sign, what) + gap;
        }
        Hint(PadSign.Logo, Txt.PanelPadCloseOverlay, logoAt);
    }

    /// <summary>An outline drawn with a pen of that color and width, nothing filled: the dim shows through.</summary>
    static void Stroke(IntPtr hdc, uint color, int width, Action draw)
    {
        var pen = CreatePen(0, width, color);
        var oldPen = SelectObject(hdc, pen);
        var oldBrush = SelectObject(hdc, GetStockObject(5)); // NULL_BRUSH
        draw();
        SelectObject(hdc, oldBrush);
        SelectObject(hdc, oldPen);
        DeleteObject(pen);
    }

    /// <summary>A key in its box at <paramref name="x"/> (its left, or its right when <paramref name="rightAligned"/>); returns the other edge.</summary>
    static int Kbd(IntPtr hdc, string key, int x, int top, int h, int pad, bool rightAligned)
    {
        var w = Measure(hdc, key) + 2 * pad;
        var r = rightAligned ? new Rect { Left = x - w, Top = top, Right = x, Bottom = top + h } : new Rect { Left = x, Top = top, Right = x + w, Bottom = top + h };
        Card(hdc, r, S2, Line, Math.Max(4, h / 4));
        Text(hdc, key, r, Light, Single | VCenter | Center);
        return rightAligned ? r.Left : r.Right;
    }

    static int Measure(IntPtr hdc, string text)
    {
        var r = new Rect();
        DrawText(hdc, text, text.Length, ref r, Single | CalcRect | NoPrefix);
        return r.Right - r.Left;
    }

    static void Card(IntPtr hdc, Rect r, uint fill, uint border, int radius)
    {
        var brush = CreateSolidBrush(fill);
        var pen = CreatePen(0, 1, border);
        var oldBrush = SelectObject(hdc, brush);
        var oldPen = SelectObject(hdc, pen);
        RoundRect(hdc, r.Left, r.Top, r.Right, r.Bottom, radius, radius);
        SelectObject(hdc, oldBrush);
        SelectObject(hdc, oldPen);
        DeleteObject(brush);
        DeleteObject(pen);
    }

    static void Text(IntPtr hdc, string text, Rect r, uint color, uint format)
    {
        SetTextColor(hdc, color);
        DrawText(hdc, text, text.Length, ref r, format | NoPrefix);
    }

    /// <summary>
    /// GDI leaves the alpha byte at 0: in <paramref name="area"/> a black pixel becomes the dim, a pixel on a card (<paramref name="cards"/>)
    /// opaque, any other (text over the dim) as opaque as it is bright and never under the dim's own 166, so it reads over any game.
    /// The colors stay at or under their alpha (premultiplied, as UpdateLayeredWindow wants them).
    /// </summary>
    internal static void Alpha(Span<uint> px, int width, Rect area, IEnumerable<Rect> cards)
    {
        for (var y = Math.Max(0, area.Top); y < area.Bottom && y * width < px.Length; y++)
            for (var x = Math.Max(0, area.Left); x < Math.Min(area.Right, width); x++)
            {
                ref var p = ref px[y * width + x];
                var rgb = p & 0x00FFFFFF;
                if (rgb == 0) { p = DimPixel; continue; }
                var a = Math.Max(166u, Math.Max(rgb & 0xFF, Math.Max((rgb >> 8) & 0xFF, rgb >> 16)));
                p = (a << 24) | rgb;
            }
        foreach (var c in cards)
            for (var y = Math.Max(c.Top, area.Top); y < Math.Min(c.Bottom, area.Bottom); y++)
                for (var x = Math.Max(c.Left, Math.Max(0, area.Left)); x < Math.Min(Math.Min(c.Right, area.Right), width); x++)
                {
                    ref var p = ref px[y * width + x];
                    if ((p & 0x00FFFFFF) != 0) p |= 0xFF000000;
                }
    }

    /// <summary>The cards in pixels: what <see cref="Alpha"/> makes opaque.</summary>
    internal static IEnumerable<Rect> Cards(PanelLayout l, int dpi)
    {
        int P(double v) => (int)Math.Round(v * dpi / 96);
        return l.Stats.Select(s => s.Box).Concat(l.Blocks.Select(b => b.Box)).Select(b => new Rect { Left = P(b.X), Top = P(b.Y), Right = P(b.Right), Bottom = P(b.Bottom) });
    }

    /// <summary>
    /// The panel as a picture (the Governor's Quick panel page shows it): <paramref name="width"/> × <paramref name="height"/> pixels at 96 DPI,
    /// premultiplied BGRA, the first usable part selected. The same layout and drawing as the window. <paramref name="byPad"/>: as opened
    /// by the controller, with a PlayStation controller's signs when <paramref name="playStation"/>. <paramref name="select"/>: the
    /// row selected in place of the first (one that can be used), and <paramref name="held"/>: taken by the controller.
    /// </summary>
    public static byte[] Picture(int width, int height, PanelData data, IReadOnlyList<string> items, string title, bool byPad = false, bool playStation = false,
        int select = -1, bool held = false)
    {
        var rows = QuickPanelModel.Rows(data, items);
        var l = QuickPanelModel.Layout(rows, data, width, height);
        var selected = select >= 0 && select < rows.Count && rows[select].Interactive ? select : QuickPanelModel.Move(l, rows, -1, PanelKey.Home);
        var info = new BitmapInfoHeader { biSize = 40, biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32 };
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var bitmap = CreateDIBSection(dc, ref info, 0, out var bits, IntPtr.Zero, 0);
        if (bitmap == IntPtr.Zero) { DeleteDC(dc); return new byte[width * height * 4]; }
        var oldBitmap = SelectObject(dc, bitmap);
        try
        {
            var px = new Span<uint>((void*)bits, width * height);
            px.Clear();
            using (var f = new Fonts(l.Scale, 96))
                Paint(dc, l, 96, title, rows, selected, -1, f, partsOnly: false, byPad ? QuickPanelModel.Foot(l, rows, selected, held) : null, playStation);
            Alpha(px, width, new Rect { Right = width, Bottom = height }, Cards(l, 96));
            return MemoryMarshal.AsBytes(px).ToArray();
        }
        finally
        {
            SelectObject(dc, oldBitmap);
            DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapInfoHeader
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        public int bmiColors;
    }
    [DllImport("gdi32.dll")] internal static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader info, uint usage, out IntPtr bits, IntPtr section, uint offset);
}
