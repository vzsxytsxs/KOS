using System.Windows;
using System.Windows.Media;
using KosToolbox.Core.Text;

namespace KosToolbox.Views;

/// <summary>What a picture of the KOS page shows. Equal scenes look the same, so a change that alters nothing draws nothing again.</summary>
public abstract record KosScene(double Width, double Height)
{
    internal abstract void Draw(KosInk ink);
}

/// <summary>
/// The pictures of the KOS page: drawn here from what the options read as, at the scene's own size and scaled to the width there is. Never a capture
/// of the screen, no timer and no bitmap: it costs one pass when its scene changes, and exists only while its tab is open.
/// </summary>
public sealed class KosDrawing : FrameworkElement
{
    public static readonly DependencyProperty SceneProperty = DependencyProperty.Register(nameof(Scene), typeof(KosScene), typeof(KosDrawing),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public KosScene? Scene { get => (KosScene?)GetValue(SceneProperty); set => SetValue(SceneProperty, value); }

    /// <summary>The corners' radius, as shown (not scaled); FlatBottom keeps the lower two square, for a picture on top of a card.</summary>
    public double Corner { get; set; }
    public bool FlatBottom { get; set; }

    /// <summary>Windows' accent color.</summary>
    internal static Brush Accent
    {
        get
        {
            var c = SystemParameters.WindowGlassColor;
            return KosInk.Solid(Color.FromRgb(c.R, c.G, c.B));
        }
    }

    protected override Size MeasureOverride(Size available)
    {
        if (Scene is not { } s) return default;
        var width = double.IsInfinity(available.Width) ? s.Width : available.Width;
        return new(width, width * s.Height / s.Width);
    }

    protected override void OnRender(DrawingContext d)
    {
        if (Scene is not { } s || ActualWidth <= 0) return;
        d.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight + (FlatBottom ? Corner : 0)), Corner, Corner));
        d.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight))); // what a scene lets run off its lower edge
        d.PushTransform(new ScaleTransform(ActualWidth / s.Width, ActualWidth / s.Width));
        s.Draw(new KosInk(d, VisualTreeHelper.GetDpi(this).PixelsPerDip));
        d.Pop();
        d.Pop();
        d.Pop();
    }
}

/// <summary>The few shapes the scenes are made of.</summary>
internal sealed class KosInk(DrawingContext d, double dpi)
{
    static readonly FontFamily Ui = new("Segoe UI Variable Text, Segoe UI"), Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    static readonly Typeface Regular = new(Ui, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Bold = new(Ui, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
        Icon = new(Icons, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    // KOS Start's own surfaces.
    public static readonly Brush Dark = Solid("#0A0A0B"), Light = Solid("#F2F2F2"), Surface = Solid("#151517"), Raised = Solid("#222226"), Dim = Solid("#94949B"), Black = Solid("#000000"), White = Solid("#FFFFFF");

    public static Brush Solid(string hex) => Solid((Color)ColorConverter.ConvertFromString(hex));
    /// <summary>Text on a color: black or white, whichever reads better.</summary>
    public static Brush On(Color c) => (c.ScR * 0.2126 + c.ScG * 0.7152 + c.ScB * 0.0722) > 0.179 ? Black : White;
    public static Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    public static Brush Slope(string from, string to, double angle = 45) { var b = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(from), (Color)ColorConverter.ConvertFromString(to), angle); b.Freeze(); return b; }

    public void Box(double x, double y, double w, double h, Brush fill, double radius = 0, Brush? line = null) =>
        d.DrawRoundedRectangle(fill, line is null ? null : new Pen(line, 1), new Rect(x, y, w, h), radius, radius);
    public void Circle(double x, double y, double r, Brush fill) => d.DrawEllipse(fill, null, new Point(x, y), r, r);
    public void Faded(double opacity, Action draw) { d.PushOpacity(opacity); draw(); d.Pop(); }

    /// <summary>A line of text whose middle is at <paramref name="y"/>. align: 0 starts at x, 0.5 is centered on it, 1 ends at it. Returns its width.</summary>
    public double Text(string text, double x, double y, double size, Brush brush, double align = 0, bool bold = false, double maxWidth = 0) => Put(text, x, y, size, brush, align, bold ? Bold : Regular, maxWidth);
    public double Glyph(string glyph, double x, double y, double size, Brush brush, double align = 0.5) => Put(glyph, x, y, size, brush, align, Icon, 0);

    double Put(string text, double x, double y, double size, Brush brush, double align, Typeface face, double maxWidth)
    {
        var t = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush, dpi);
        if (maxWidth > 0) (t.MaxTextWidth, t.MaxLineCount, t.Trimming) = (maxWidth, 1, TextTrimming.CharacterEllipsis);
        d.DrawText(t, new Point(x - t.Width * align, y - t.Height / 2));
        return t.Width;
    }

    // ---------- what more than one scene has ----------
    public static readonly (string Glyph, Brush Fill, Func<string> Name)[] Apps =
    [
        ("\uE8B7", Solid("#C99A2E"), () => Txt.KosDrawFiles), ("\uE774", Solid("#2F7FD6"), () => Txt.KosDrawBrowser), ("\uE8BD", Solid("#5865F2"), () => Txt.KosDrawChat),
        ("\uE8D6", Solid("#1FA851"), () => Txt.KosDrawMusic), ("\uE7FC", Solid("#274A6B"), () => Txt.KosDrawGames), ("\uE90F", Solid("#3A3A42"), () => "Toolbox"),
    ];

    public void App(int i, double x, double y, double size)
    {
        Box(x, y, size, size, Apps[i].Fill, size / 4);
        Glyph(Apps[i].Glyph, x + size / 2, y + size / 2, size * 0.56, White);
    }

    static readonly Brush Sky = Slope("#24365F", "#74506F", 30), Warm = Glow("#E2764B", 0.18, 1.0), Cool = Glow("#2A8F9A", 0.85, 0.9);
    static Brush Glow(string color, double x, double y)
    {
        var c = (Color)ColorConverter.ConvertFromString(color);
        var b = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B)) { Center = new(x, y), GradientOrigin = new(x, y), RadiusX = 0.6, RadiusY = 1.1 };
        b.Freeze();
        return b;
    }
    /// <summary>A colored wallpaper: what makes a see-through taskbar look different from another.</summary>
    public void Wallpaper(double w, double h)
    {
        foreach (var b in new[] { Sky, Warm, Cool }) Box(0, 0, w, h, b);
        for (var x = -h; x < w; x += 60) d.DrawLine(Stripe, new Point(x, h), new Point(x + h * 0.47, 0));
    }
    static readonly Pen Stripe = Frozen(new Pen(Solid("#1CFFFFFF"), 2));
    static Pen Frozen(Pen p) { p.Freeze(); return p; }

    /// <summary>The taskbar's surface in a style and a tint: what KOS Shell makes of it, close enough to choose by.</summary>
    public void Taskbar(double y, double w, double h, string style, string tint)
    {
        if (style == "off") { Box(0, y, w, h, Solid("#1C1C1E")); return; }
        var c = tint == "accent" ? ((SolidColorBrush)KosDrawing.Accent).Color : Colors.Black;
        var over = tint switch { "light" => 0.25, "medium" or "accent" => 0.5, "dark" => 0.75, _ => 0 };
        // Blur smooths the stripes away (the same picture without them); acrylic leaves almost only the color.
        if (style is "blur" or "acrylic")
        {
            d.PushClip(new RectangleGeometry(new Rect(0, y, w, h)));
            foreach (var b in new[] { Sky, Warm, Cool }) Box(0, 0, w, y + h, b);
            d.Pop();
        }
        if (style == "acrylic") Box(0, y, w, h, Solid(Color.FromArgb(0xE0, 0x2C, 0x2C, 0x2E)));
        Box(0, y, w, h, Solid(Color.FromArgb((byte)(over * 255), c.R, c.G, c.B)));
    }

    public void StartButton(double x, double y)
    {
        var blue = Solid("#5FC3F7");
        foreach (var (dx, dy) in new[] { (-11, -11), (1, -11), (-11, 1), (1, 1) }) Box(x + dx, y + dy, 10, 10, blue, 1);
    }

    public void Clock(double right, double y)
    {
        Text("21:47", right, y - 8, 12, White, 1);
        Text("01/01", right, y + 8, 12, White, 1);
    }
}

/// <summary>The Start menu over a taskbar (<paramref name="Stage"/>), or KOS Start in one layout alone.</summary>
public sealed record StartScene(string? Menu, string Layout, bool Stage) : KosScene(Stage ? 1200 : 680, Stage ? 590 : 540)
{
    internal override void Draw(KosInk k)
    {
        double w = Layout == "B5c" ? 460 : 600, h = Layout switch { "B5c" => 126, "B1" => 460, _ => 498 };
        if (!Stage)
        {
            k.Box(0, 0, Width, Height, KosInk.Solid("#111112"));
            KosStart(k, (Width - w) / 2, Height - 21 - h, w, h);
            return;
        }
        k.Wallpaper(Width, Height);
        k.Box(0, Height - 48, Width, 48, KosInk.Solid("#1C1C1E"));
        k.StartButton(30, Height - 24);
        for (var i = 0; i < 5; i++) k.App(i, 60 + i * 44, Height - 36, 24);
        k.Clock(Width - 14, Height - 24);
        if (Menu is null or "kosstart") { KosStart(k, 12, Height - 60 - h, w, h); return; }
        k.Box(12, Height - 60 - 170, 460, 170, KosInk.Dark, 12);
        k.Text(Menu == "windows" ? "Windows" : "Open-Shell", 242, Height - 158, 16, KosInk.Light, 0.5, bold: true);
        k.Text(Menu == "windows" ? Txt.KosDrawWindowsMenu : Txt.KosDrawOpenShell, 242, Height - 132, 13, KosInk.Dim, 0.5, maxWidth: 430);
    }

    void KosStart(KosInk k, double x, double y, double w, double h)
    {
        k.Box(x, y, w, h, KosInk.Dark, 12);
        void Search(double top, string text)
        {
            k.Box(x + Pad, top, w - 2 * Pad, 44, KosInk.Surface, 8);
            k.Glyph("\uE721", x + Pad + 22, top + 22, 16, KosInk.White);
            k.Text(text, x + Pad + 44, top + 22, 14, KosInk.Dim);
        }
        if (Layout == "B5c")
        {
            for (var i = 0; i < 6; i++) k.App(i, x + 10 + i * 55 + 12, y + 22, 32);
            Search(y + 72, Txt.KosDrawSearch);
            string[] quick = ["\uE701", "\uE702", "\uE767", "\uE73E", "\uE7E8"];
            for (var i = 0; i < quick.Length; i++) k.Glyph(quick[i], x + w - 170 + i * 36, y + 94, 16, i == 2 ? KosInk.White : KosInk.Dim);
            return;
        }
        var at = y + 16;
        if (Layout == "B3")
        {
            (string, string)[] round = [("\uE701", "Wi-Fi"), ("\uE702", "Bluetooth"), ("\uE767", "Volume"), ("\uE73E", "KOS")];
            for (var i = 0; i < 4; i++)
            {
                var cx = x + w / 2 + (i - 1.5) * 76;
                k.Circle(cx, at + 22, 22, i < 2 ? KosInk.Surface : KosInk.Light);
                k.Glyph(round[i].Item1, cx, at + 22, 16, i < 2 ? KosInk.White : KosInk.Dark);
                k.Text(round[i].Item2, cx, at + 58, 12, KosInk.Light, 0.5);
            }
            at += 82;
        }
        Search(at, Txt.KosDrawSearchAll);
        at += 44;
        void Title(string text, string? right = null)
        {
            k.Text(text, x + 20, at + 24, 12, KosInk.Dim, bold: true);
            if (right is not null) k.Text(right, x + w - 20, at + 24, 12, KosInk.Dim, 1);
            at += 40;
        }
        Title(Txt.KosDrawPinned, Txt.KosDrawAllApps);
        for (var i = 0; i < 6; i++)
        {
            var cx = x + 16 + (w - 32) / 6 * (i + 0.5);
            k.App(i, cx - 16, at + 14, 32);
            k.Text(KosInk.Apps[i].Name(), cx, at + 62, 12, KosInk.Light, 0.5);
        }
        at += 84;
        if (Layout == "B1")
        {
            Title(Txt.KosDrawQuick);
            (string, string, string)[] tiles = [("\uE701", "Wi-Fi", Txt.KosDrawHome), ("\uE702", "Bluetooth", Txt.Disabled), ("\uE767", "Volume", "53%"), ("\uE73E", "KOS", "OK")];
            for (var i = 0; i < 4; i++)
            {
                double tw = (w - 40) / 2, tx = x + 16 + i % 2 * (tw + 8), ty = at + i / 2 * 56;
                var on = i > 1;
                k.Box(tx, ty, tw, 48, on ? KosInk.Light : KosInk.Surface, 8);
                k.Glyph(tiles[i].Item1, tx + 24, ty + 24, 16, on ? KosInk.Dark : KosInk.White);
                k.Text(tiles[i].Item2, tx + 44, ty + 24, 14, on ? KosInk.Dark : KosInk.Light, bold: true);
                k.Text(tiles[i].Item3, tx + tw - 14, ty + 24, 12, on ? KosInk.Solid("#333333") : KosInk.Dim, 1);
            }
            at += 104;
            Title(Txt.KosDrawFolders);
            var fx = x + 20;
            foreach (var f in Txt.KosDrawFolderNames.Split('|'))
            {
                k.Glyph("\uE8B7", fx + 8, at + 10, 16, KosInk.Dim);
                fx += 24 + k.Text(f, fx + 24, at + 10, 13, KosInk.Dim) + 18;
            }
        }
        else
        {
            Title(Txt.KosDrawRecent);
            foreach (var f in Txt.KosDrawFileNames.Split('|'))
            {
                k.Glyph("\uE8A5", x + 36, at + 20, 16, KosInk.Dim);
                k.Text(f, x + 58, at + 20, 14, KosInk.Light);
                at += 40;
            }
        }
        k.Box(x, y + h - 56, w, 44, KosInk.Surface);
        k.Box(x, y + h - 24, w, 24, KosInk.Surface, 12);
        k.Circle(x + 32, y + h - 28, 16, KosInk.Raised);
        k.Text("K", x + 32, y + h - 28, 14, KosInk.Light, 0.5, bold: true);
        k.Text("KOS", x + 60, y + h - 28, 14, KosInk.Light);
        k.Glyph("\uE7E8", x + w - 28, y + h - 28, 16, KosInk.Light);
    }

    double Pad => Layout == "B5c" ? 10 : 16;
}

/// <summary>The taskbar with its style, tint, buttons and KOS Bar's parts.</summary>
public sealed record TaskbarScene(string Style, string Tint, string Buttons, bool Bar, bool Playing, bool Cpu, bool Memory, bool Gpu, bool Temperatures, bool Batteries, bool Backdrop) : KosScene(1100, 200)
{
    internal override void Draw(KosInk k)
    {
        double top = Height - 48, mid = Height - 24;
        k.Wallpaper(Width, Height);
        k.Taskbar(top, Width, 48, Style, Tint);
        // The buttons' color works with a style on; Windows' own look keeps Windows' own.
        var own = Style == "off" || Buttons == "windows";
        Brush line = own ? KosInk.Solid("#9A9AA0") : Buttons == "white" ? KosInk.White : KosDrawing.Accent, active = own ? KosDrawing.Accent : line;
        k.StartButton(30, mid);
        for (var i = 0; i < 5; i++)
        {
            var x = 52 + i * 44;
            if (i == 1) k.Faded(own ? 0.08 : 0.2, () => k.Box(x, top + 4, 40, 40, own ? KosInk.White : line, 5));
            k.App(i, x + 8, top + 12, 24);
            if (i == 1) k.Box(x + 12, top + 41, 16, 3, active, 1.5);
            if (i == 3) k.Box(x + 17, top + 41, 6, 3, line, 1.5);
        }
        k.Clock(Width - 14, mid);
        k.Glyph("\uE767", Width - 72, mid, 15, KosInk.White);
        k.Glyph("\uE701", Width - 100, mid, 15, KosInk.White);
        if (!Bar) return;

        // KOS Bar's parts, from the right: each measured by what it says.
        double right = Width - 122;
        void Part(double width, Action<double> draw)
        {
            if (Backdrop) { width += 18; k.Box(right - width, top + 10, width, 28, KosInk.Solid("#DD1B1B1F"), 6); draw(right - width + 9); right -= width + 6; }
            else { draw(right - width); right -= width + 14; }
        }
        if (Temperatures) Part(62, x => k.Text("58° / 61°", x, mid, 12, KosInk.White));
        if (Gpu) Part(54, x => k.Text("GPU 34%", x, mid, 12, KosInk.White));
        if (Memory) Part(56, x => k.Text("RAM 42%", x, mid, 12, KosInk.White));
        if (Cpu) Part(54, x => k.Text("CPU 18%", x, mid, 12, KosInk.White));
        if (Batteries)
        {
            Part(44, x => { k.Glyph("\uE962", x + 7, mid, 13, KosInk.White); k.Text("71%", x + 20, mid, 12, KosInk.White); });
            Part(50, x => { k.Glyph("\uE7FC", x + 7, mid, 13, KosInk.White); k.Text("100%", x + 20, mid, 12, KosInk.White); });
        }
        if (Playing)
            Part(154, x =>
            {
                k.Box(x, mid - 11, 22, 22, Cover, 4);
                k.Text(Txt.KosDrawSong, x + 30, mid, 12, KosInk.White, maxWidth: 66);
                for (var i = 0; i < 3; i++) k.Glyph(new[] { "\uE892", "\uE769", "\uE893" }[i], x + 106 + i * 20, mid, 13, KosInk.White);
            });
    }
    internal static readonly Brush Cover = KosInk.Slope("#D0557D", "#3F3AA6");
}

/// <summary>A taskbar style alone, for its card.</summary>
public sealed record TaskbarStyleScene(string Style, string Tint) : KosScene(300, 96)
{
    internal override void Draw(KosInk k)
    {
        k.Wallpaper(Width, Height);
        k.Taskbar(Height - 44, Width, 44, Style, Tint);
        for (var i = 0; i < 3; i++) k.App(i, Width / 2 - 52 + i * 40, Height - 34, 24);
    }
}

/// <summary>The quick panel in one of its looks.</summary>
public sealed record PanelScene(string Look) : KosScene(420, 440)
{
    internal override void Draw(KosInk k)
    {
        k.Box(0, 0, Width, Height, KosInk.Solid("#111112"));
        const double x = 26, w = 368;
        k.Box(x, 16, w, Height - 32, KosInk.Dark, 12);
        k.Box(x + 16, 32, w - 32, 80, KosInk.Surface, 8);
        k.Box(x + 28, 44, 56, 56, TaskbarScene.Cover, 6);
        k.Text(Txt.KosDrawSong, x + 96, 62, 14, KosInk.Light, bold: true);
        k.Text(Txt.KosDrawArtist, x + 96, 82, 12, KosInk.Dim);
        for (var i = 0; i < 3; i++) k.Glyph(new[] { "\uE892", "\uE769", "\uE893" }[i], x + 276 + i * 28, 72, 16, KosInk.Light);
        for (var i = 0; i < 2; i++)
        {
            double y = 120 + i * 52, full = w - 32, level = full * (i == 0 ? 0.53 : 0.8);
            k.Box(x + 16, y, full, 44, KosInk.Raised, 8);
            k.Box(x + 16, y, level, 44, KosInk.Light, 8);
            k.Glyph(i == 0 ? "\uE767" : "\uE706", x + 38, y + 22, 16, KosInk.Black);
            k.Text(i == 0 ? "53" : "80", x + w - 32, y + 22, 14, KosInk.Light, 1, bold: true);
        }
        (string Name, string Glyph)[] items = [("Wi-Fi", "\uE701"), ("Bluetooth", "\uE702"), ("Gamemode", "\uE7FC"), (Txt.KosDrawMicrophone, "\uE720"), ("HDR", "\uE7F4"), (Txt.KosDrawNightLight, "\uE708")];
        for (var i = 0; i < 6; i++)
        {
            var (name, glyph) = items[i];
            var on = i is 1 or 3;
            switch (Look)
            {
                case "columns":
                    double cw = (w - 40) / 2, cx = x + 16 + i % 2 * (cw + 8), cy = 238 + i / 2 * 52;
                    k.Box(cx, cy, cw, 44, on ? KosInk.Light : KosInk.Surface, 8);
                    k.Glyph(glyph, cx + 22, cy + 22, 16, on ? KosInk.Dark : KosInk.Light);
                    k.Text(name, cx + 42, cy + 22, 14, on ? KosInk.Dark : KosInk.Light, maxWidth: cw - 48);
                    break;
                case "plain":
                    double px = x + 16 + (w - 32) / 3 * (i % 3 + 0.5), py = 246 + i / 3 * 78;
                    k.Glyph(glyph, px, py + 12, 22, on ? KosInk.White : KosInk.Dim);
                    k.Text(name, px, py + 42, 12, on ? KosInk.White : KosInk.Dim, 0.5, bold: on);
                    if (on) k.Box(px - 24, py + 54, 48, 3, KosInk.White);
                    break;
                default:
                    var ly = 234 + i * 27 + 13;
                    k.Glyph(glyph, x + 38, ly, 16, KosInk.Light);
                    k.Text(name, x + 62, ly, 14, KosInk.Light);
                    k.Box(x + w - 62, ly - 9, 32, 18, on ? KosInk.Light : KosInk.Solid("#333339"), 9);
                    k.Circle(x + w - (on ? 39 : 53), ly, 6, on ? KosInk.Black : KosInk.Solid("#BDBDC4"));
                    break;
            }
        }
    }
}

/// <summary>What the clock and Win+N open: the calendar and the notifications apart, or one over the other.</summary>
public sealed record ClockScene(bool Together) : KosScene(420, 300)
{
    internal override void Draw(KosInk k)
    {
        k.Box(0, 0, Width, Height, KosInk.Solid("#111112"));
        double w = Together ? 240 : 186, x = Together ? 90 : 16;
        void Notices(double left, double top, double h)
        {
            k.Box(left, top, w, h, KosInk.Dark, 12);
            k.Text(Txt.KosDrawNotices, left + 14, top + 20, 12, KosInk.Dim, bold: true);
            for (var y = top + 36; y + 34 < top + h; y += 40)
            {
                k.Box(left + 10, y, w - 20, 34, KosInk.Surface, 8);
                k.Box(left + 44, y + 10, w - 90, 4, KosInk.Light, 2);
                k.Box(left + 44, y + 20, w - 120, 4, KosInk.Dim, 2);
                k.Circle(left + 27, y + 17, 7, KosInk.Raised);
            }
        }
        void Calendar(double left, double top)
        {
            k.Box(left, top, w, 168, KosInk.Dark, 12);
            k.Text(Txt.KosDrawMonth, left + 14, top + 20, 12, KosInk.Light, bold: true);
            for (var i = 0; i < 35; i++)
            {
                double cx = left + 14 + (w - 28) / 7 * (i % 7 + 0.5), cy = top + 46 + i / 7 * 25;
                if (i == 12) k.Circle(cx, cy, 11, KosInk.Light);
                k.Text((i % 31 + 1).ToString(), cx, cy, 11, i == 12 ? KosInk.Dark : KosInk.Light, 0.5);
            }
        }
        if (Together) { Notices(x, 12, 84); Calendar(x, 104); }
        else { Notices(x, 104, 168); Calendar(x + w + 16, 104); }
        k.Text(Together ? Txt.KosDrawClockAndKeys : "Win+N", Together ? Width / 2 : x + w / 2, Height - 13, 12, KosInk.Dim, 0.5);
        if (!Together) k.Text(Txt.KosDrawClock, x + w * 1.5 + 16, Height - 13, 12, KosInk.Dim, 0.5);
    }
}

/// <summary>One of Windows' old windows (the registry editor), or a program's Open dialog: light, dark, or dark in the Modern style.</summary>
public sealed record DarkScene(bool On, bool Dialog, bool Modern = false) : KosScene(560, 250)
{
    internal override void Draw(KosInk k)
    {
        // KosDark.cpp's colors.
        Brush body = KosInk.Solid(On ? "#202020" : "#FFFFFF"), bar = KosInk.Solid(On ? "#2D2D2D" : "#F0F0F0"), text = KosInk.Solid(On ? "#F0F0F0" : "#111111"), dim = KosInk.Solid(On ? "#969696" : "#666666"),
            line = KosInk.Solid(On ? "#454545" : "#D4D4D4"), chosen = KosInk.Solid(On ? "#414141" : "#CCE8FF"), folder = KosInk.Solid("#DCB24A");
        k.Box(0, 0, Width, Height, KosInk.Solid("#26262B"));
        k.Box(18, 18, Width - 36, Height + 20, body, 8);
        k.Box(18, 18, Width - 36, 30, bar, 8);
        k.Box(18, 38, Width - 36, 10, bar);
        k.Text(Dialog ? Txt.KosDrawOpen : Txt.KosDrawRegistry, 30, 33, 12, text);
        for (var i = 0; i < 3; i++) k.Glyph(new[] { "\uE921", "\uE922", "\uE8BB" }[i], Width - 94 + i * 30, 33, 10, text);
        var names = Dialog ? Txt.KosDrawFolderNames.Split('|') : ["HKEY_CLASSES_ROOT", "HKEY_CURRENT_USER", "Control Panel", "Software", "HKEY_LOCAL_MACHINE", "HKEY_USERS"];
        double split = Dialog ? 170 : 236;
        k.Box(18, 74, Width - 36, 1, line);
        k.Text(Dialog ? Txt.KosDrawThisPc : Txt.KosDrawMenus, 30, 61, 12, text);
        k.Box(split, 75, 1, Height, line);
        for (var i = 0; i < names.Length; i++)
        {
            double y = 92 + i * 22, x = !Dialog && i is 2 or 3 ? 46 : 30;
            if (i == (Dialog ? 0 : 3)) k.Box(x - 4, y - 10, split - x, 20, chosen);
            k.Glyph("\uE8B7", x + 6, y, 12, folder);
            k.Text(names[i], x + 20, y, 12, text, maxWidth: split - x - 22);
        }
        if (Dialog)
        {
            var files = Txt.KosDrawFileNames.Split('|');
            for (var i = 0; i < files.Length; i++) { k.Glyph("\uE8A5", split + 22, 92 + i * 22, 12, dim); k.Text(files[i], split + 36, 92 + i * 22, 12, text); }
            Entry();
            return;
        }
        (string, string, string)[] rows = [(Txt.KosDrawName, Txt.KosDrawType, Txt.KosDrawData), ("Enabled", "REG_DWORD", "0x00000001"), ("Layout", "REG_SZ", "B5c"), ("Style", "REG_SZ", "plain")];
        for (var i = 0; i < rows.Length; i++)
        {
            var y = 92 + i * 22;
            if (i == 1) k.Box(split + 1, y - 10, Width - 19 - split, 20, chosen);
            k.Text(rows[i].Item1, split + 12, y, 12, i == 0 ? dim : text);
            k.Text(rows[i].Item2, split + 92, y, 12, i == 0 ? dim : text);
            k.Text(rows[i].Item3, split + 190, y, 12, i == 0 ? dim : text);
        }
        Entry();

        // A text field and the button Enter presses: where the two dark styles differ (DarkModern.h).
        void Entry()
        {
            var modern = On && Modern;
            k.Box(split + 14, 196, 160, 24, body, modern ? 4 : 0, line);
            k.Box(Width - 130, 196, 90, 24, modern ? KosDrawing.Accent : bar, modern ? 5 : 0, modern ? null : line);
            k.Text(Dialog ? Txt.KosDrawOpen : "OK", Width - 85, 208, 12, modern ? KosInk.On(((SolidColorBrush)KosDrawing.Accent).Color) : text, 0.5);
        }
    }
}

/// <summary>File Explorer on the way to another folder: the one being left stays, or an empty view says it is working.</summary>
public sealed record FolderScene(bool On) : KosScene(560, 250)
{
    internal override void Draw(KosInk k)
    {
        k.Box(0, 0, Width, Height, KosInk.Solid("#141418"));
        k.Box(16, 16, Width - 32, Height - 32, KosInk.Solid("#191919"), 8, KosInk.Solid("#333333"));
        k.Box(17, 17, Width - 34, 34, KosInk.Solid("#262626"), 7);
        k.Text(Txt.KosDrawThisPc, 32, 34, 12, KosInk.Light);
        if (!On) { k.Text(Txt.KosDrawWorking, Width / 2, 84, 12, KosInk.Dim, 0.5); return; }
        var names = Txt.KosDrawFolderNames.Split('|');
        for (var i = 0; i < 4; i++)
        {
            var x = 16 + (Width - 32) / 4 * (i + 0.5);
            k.Glyph("\uE8B7", x, 112, 40, KosInk.Solid("#DCB24A"));
            k.Text(names[i], x, 150, 12, KosInk.Light, 0.5);
        }
    }
}

/// <summary>File Explorer's classic context menu, with or without the icons.</summary>
public sealed record ContextMenuScene(bool Icons) : KosScene(560, 250)
{
    // The commands' English names on purpose: the icons only work with those.
    static readonly (string? Glyph, string Name)[] Commands = [("\uE8C6", "Cut"), ("\uE8C8", "Copy"), ("\uE77F", "Paste"), (null, ""), ("\uE74D", "Delete"), ("\uE8AC", "Rename"), (null, ""), ("\uE72C", "Refresh"), ("\uE946", "Properties")];

    internal override void Draw(KosInk k)
    {
        k.Box(0, 0, Width, Height, KosInk.Solid("#141418"));
        double x = Width / 2 - 125, y = 20;
        k.Box(x, y, 250, 210, KosInk.Solid("#2B2B2B"), 0, KosInk.Solid("#454545"));
        y += 8;
        foreach (var (glyph, name) in Commands)
        {
            if (glyph is null) { k.Box(x + 1, y + 4, 248, 1, KosInk.Solid("#454545")); y += 9; continue; }
            if (Icons) k.Glyph(glyph, x + 20, y + 12, 14, KosInk.Light);
            k.Text(name, x + 42, y + 12, 13, KosInk.Light);
            y += 25;
        }
    }
}

/// <summary>Couch mode's first screen; faded while it is off.</summary>
public sealed record CouchScene(bool On) : KosScene(1200, 420)
{
    static readonly Brush Back = KosInk.Slope("#171B10", "#0A0A0B", 90);
    static readonly Brush[] Covers = [KosInk.Slope("#C98A3C", "#4A2C16"), KosInk.Slope("#5B7896", "#17202C"), KosInk.Slope("#6FA054", "#2C4423"), KosInk.Slope("#D0557D", "#4B1E44"), KosInk.Slope("#B49A55", "#2D2716")];

    internal override void Draw(KosInk k) => k.Faded(On ? 1 : 0.4, () =>
    {
        k.Box(0, 0, Width, Height, Back);
        var x = 48 + k.Text("KOS", 48, 46, 20, KosInk.White, bold: true) + 34;
        var games = k.Text(Txt.KosDrawGames, x, 46, 17, KosInk.White, bold: true);
        k.Box(x, 62, games, 2, KosInk.White);
        x += games + 34;
        x += k.Text(Txt.KosDrawControls, x, 46, 17, KosInk.Dim) + 34;
        k.Text(Txt.KosDrawCaptures, x, 46, 17, KosInk.Dim);
        k.Text("21:47", Width - 48, 46, 14, KosInk.Light, 1);
        k.Box(42, 92, 212, 262, KosInk.White, 14);
        k.Box(45, 95, 206, 256, Back, 12);
        for (var i = 0; i < 5; i++) k.Box(48 + i * 218, 98, 200, 250, Covers[i], 10);
        for (var i = 0; i < 2; i++)
        {
            k.Circle(60 + i * 110, 388, 11, KosInk.Raised);
            k.Text(i == 0 ? "A" : "B", 60 + i * 110, 388, 11, KosInk.White, 0.5, bold: true);
            k.Text(i == 0 ? Txt.KosDrawPlay : Txt.KosDrawBack, 78 + i * 110, 388, 13, KosInk.White);
        }
    });
}
