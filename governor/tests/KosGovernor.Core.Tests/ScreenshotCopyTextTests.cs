using System.Text;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Copy text on the screenshot bar, on the windowless overlay: what is read, what reaches the clipboard (a stand-in: the user's own is
/// never touched) and what stays when there is no text. The reader itself is <see cref="ScreenTextReaderTests"/>'s.</summary>
public sealed class ScreenshotCopyTextTests : IDisposable
{
    static readonly ShotRect Sel = new(100, 100, 300, 200);
    readonly List<(string Title, string Text, bool Warning)> _notes = [];
    readonly List<(string Title, string Text)> _private = [];
    readonly List<(uint Format, byte[] Data)> _clipboard = [];
    readonly ScreenshotOverlay _o;
    (int[] Pixels, int Width, int Height)? _asked;

    public ScreenshotCopyTextTests()
    {
        _o = new ScreenshotOverlay(() => new ScreenshotSettings(), (t, x, w) => _notes.Add((t, x, w)), window: false)
        {
            NotifyPrivate = (t, x) => _private.Add((t, x)),
            PutOnClipboard = (f, d, _, _) => { _clipboard.Add((f, d)); return true; },
        };
        Load(1000, 600, Sel);
    }

    public void Dispose() => _o.Dispose();

    static int At(int x, int y) => x << 12 | y; // each pixel says where it is

    void Load(int w, int h, ShotRect selection)
    {
        _o.Load(Enumerable.Range(0, w * h).Select(i => At(i % w, i / w)).ToArray(), new ShotRect(0, 0, w, h));
        _o.Select(selection);
    }

    void Answer(Func<CancellationToken, string> how) => _o.Read = (px, w, h, stop) => { _asked = (px, w, h); return how(stop); };

    ShotRect Button(ShotLayout.Button b, int dpi = 96, ShotRect? monitor = null)
    {
        int size = 34 * dpi / 96, pad = 4 * dpi / 96;
        var (x, y) = ShotLayout.BarPosition(_o.Selection, monitor ?? new ShotRect(0, 0, 1000, 600), ShotLayout.BarWidth(size, pad), ShotLayout.BarHeight(size, pad), 8 * dpi / 96);
        return ShotLayout.ButtonRects(x, y, size, pad).Single(r => r.Button == b).Rect;
    }

    void Click(ShotLayout.Button b, int dpi = 96) { var r = Button(b, dpi); _o.Down(r.Left + r.Width / 2, r.Top + r.Height / 2); }

    void Finish()
    {
        var reading = _o.Reading;
        Assert.NotNull(reading);
        ((IAsyncResult)reading).AsyncWaitHandle.WaitOne(10_000);
        _o.TextRead();
    }

    string Pasted() => Encoding.Unicode.GetString(Assert.Single(_clipboard).Data);

    [Fact]
    public void TheTextIsCopied_TheScreenshotCloses_AndTheNoticeStartsWithIt()
    {
        Answer(_ => "Às vezes\nRestart required");
        Click(ShotLayout.Button.CopyText);
        Finish();
        Assert.Equal(13u, Assert.Single(_clipboard).Format); // CF_UNICODETEXT
        Assert.Equal("Às vezes\r\nRestart required\0", Pasted());
        Assert.Equal((Txt.EngShotTextCopied, "Às vezes Restart required"), Assert.Single(_private));
        Assert.Empty(_notes); // the ordinary notices may be logged
        Assert.Null(_o.Reading);
    }

    [Fact]
    public void ItReadsTheFrozenScreen_WithoutTheDrawings()
    {
        _o.Add(new ShotMark(ShotTool.Rectangle, 0xFF0000, [(110, 110), (290, 190)]));
        Answer(_ => "x");
        _o.Key(0x43, ctrl: true, shift: true);
        Finish();
        var (px, w, h) = _asked!.Value;
        Assert.Equal((Sel.Width, Sel.Height), (w, h));
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++) Assert.Equal(At(Sel.Left + x, Sel.Top + y), px[y * w + x]);
    }

    [Fact]
    public void CtrlCAndEnterStillCopyTheImage()
    {
        Answer(_ => "x");
        _o.Key(0x43, ctrl: true, shift: false);
        _o.Key(0x0D, ctrl: false, shift: false);
        Click(ShotLayout.Button.Copy);
        Assert.Null(_asked);
        Assert.Equal([8u, 8u, 8u], _clipboard.Select(c => c.Format)); // CF_DIB
        Assert.All(_clipboard, c => Assert.Equal(40 + Sel.Width * Sel.Height * 4, c.Data.Length));
    }

    public static TheoryData<string> Problems => ["none", "failed", "late"];

    [Theory]
    [MemberData(nameof(Problems))]
    public void WithoutAText_TheClipboardIsLeftAlone_AndTheScreenshotStays(string what)
    {
        Answer(_ => what switch { "failed" => throw new InvalidOperationException("secret"), "late" => throw new TimeoutException(), _ => "" });
        Click(ShotLayout.Button.CopyText);
        Finish();
        Assert.Empty(_clipboard);
        Assert.Empty(_private);
        Assert.Equal((Txt.EngShotTextNotCopied, what switch { "failed" => Txt.EngShotTextFailed, "late" => Txt.EngShotTextTooLong, _ => Txt.EngShotNoText }, true), Assert.Single(_notes));
        Assert.Equal(Sel, _o.Selection);
        Answer(_ => "now"); // and it can be tried again
        Click(ShotLayout.Button.CopyText);
        Finish();
        Assert.Equal("now\0", Pasted());
    }

    [Fact]
    public void AClipboardThatDoesNotTakeIt_ShowsNoTextCopied()
    {
        _o.PutOnClipboard = (_, _, title, _) => { _notes.Add((title, "", true)); return false; };
        Answer(_ => "x");
        Click(ShotLayout.Button.CopyText);
        Finish();
        Assert.Empty(_private);
        Assert.Equal(Txt.EngShotTextNotCopied, Assert.Single(_notes).Title);
    }

    [Theory]
    [InlineData("esc")]
    [InlineData("close")]
    [InlineData("another screenshot")]
    public void EscClosingOrAnotherScreenshot_StopsTheReading_AndItsAnswerIsDropped(string how)
    {
        using var ended = new ManualResetEventSlim();
        var stopped = false;
        Answer(stop => { stopped = stop.WaitHandle.WaitOne(10_000); ended.Set(); return "late answer"; });
        Click(ShotLayout.Button.CopyText);
        var reading = _o.Reading!;
        if (how == "esc") _o.Key(0x1B, ctrl: false, shift: false);
        else if (how == "close") Click(ShotLayout.Button.Close);
        else Load(1000, 600, Sel);
        Assert.Null(_o.Reading);
        Assert.True(ended.Wait(10_000));
        Assert.True(stopped);
        ((IAsyncResult)reading).AsyncWaitHandle.WaitOne(10_000);
        _o.TextRead(); // the message it had sent
        Assert.Empty(_clipboard);
        Assert.Empty(_private);
        Assert.Empty(_notes);
        Assert.Equal(Sel, _o.Selection);
    }

    [Fact]
    public void WhileReading_NothingElseHappens()
    {
        using var go = new ManualResetEventSlim();
        var times = 0;
        Answer(_ => { Interlocked.Increment(ref times); go.Wait(10_000); return "x"; });
        Click(ShotLayout.Button.CopyText);
        Click(ShotLayout.Button.CopyText);
        Click(ShotLayout.Button.Copy);
        _o.Key(0x43, ctrl: true, shift: false);
        _o.Key(0x53, ctrl: true, shift: false);
        _o.Down(10, 10); _o.Move(60, 60); _o.Up(60, 60); // would start another selection
        Assert.Equal(Sel, _o.Selection);
        Assert.Empty(_clipboard);
        go.Set();
        Finish();
        Assert.Equal(1, times);
        Assert.Equal("x\0", Pasted());
    }

    [Fact]
    public void ADragUnderWay_WaitsForTheReading()
    {
        using var go = new ManualResetEventSlim();
        Answer(_ => { go.Wait(10_000); return "x"; });
        _o.Down(200, 150); _o.Move(210, 150); // moving the selection, the button still held
        var at = _o.Selection;
        Assert.NotEqual(Sel, at);
        _o.Key(0x43, ctrl: true, shift: true);
        _o.Move(260, 180);
        Assert.Equal(at, _o.Selection);
        go.Set();
        Finish();
        Assert.Equal("x\0", Pasted());
    }

    [Fact]
    public void WhileReading_TheButtonShowsIt()
    {
        using var go = new ManualResetEventSlim();
        Answer(_ => { go.Wait(10_000); return ""; });
        var r = Button(ShotLayout.Button.CopyText);
        int Corner() => _o.RenderFrame(96)[(r.Top + 1) * 1000 + r.Left + 1] & 0xFFFFFF;
        Assert.Equal(0x202020, Corner());
        _o.Key(0x43, ctrl: true, shift: true);
        Assert.Equal(0x3A5A8A, Corner());
        go.Set();
        Finish();
        Assert.Equal(0x202020, Corner());
    }

    [Fact]
    public void TheSmallestArea_IsRead()
    {
        _o.Select(new ShotRect(5, 7, 6, 8));
        Answer(_ => "");
        _o.Key(0x43, ctrl: true, shift: true);
        Finish();
        Assert.Equal((1, 1), (_asked!.Value.Width, _asked.Value.Height));
        Assert.Equal(At(5, 7), Assert.Single(_asked.Value.Pixels));
    }

    [Fact]
    public void ATooLargeArea_IsSaid_AndNothingIsRead()
    {
        const int w = 65536, h = 10; // one pixel over the longest side: the reader's own tests have the 40 megapixels
        _o.Load(new int[w * h], new ShotRect(0, 0, w, h));
        _o.Select(new ShotRect(0, 0, w, h));
        Answer(_ => "x");
        _o.Key(0x43, ctrl: true, shift: true);
        Assert.Null(_o.Reading);
        Assert.Null(_asked);
        Assert.Equal((Txt.EngShotTextNotCopied, Txt.EngShotTextTooLarge, true), Assert.Single(_notes));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    public void OnASecondMonitorLeftOfTheMain_AtAnyScale_ItReadsThatArea(int dpi)
    {
        // The virtual screen starts at -1920: the image's (0, 0) is the left monitor's corner.
        _o.Load(Enumerable.Range(0, 3000 * 700).Select(i => At(i % 3000, i / 3000)).ToArray(), new ShotRect(-1920, 0, 1080, 700));
        _o.Select(new ShotRect(1900, 50, 1950, 80)); // across the two
        _o.RenderFrame(dpi);
        Answer(_ => "x");
        var r = Button(ShotLayout.Button.CopyText, dpi, new ShotRect(0, 0, 3000, 700));
        _o.Down(r.Left + 1, r.Bottom - 1);
        Finish();
        var (px, w, _) = _asked!.Value;
        Assert.Equal((At(1900, 50), At(1949, 79)), (px[0], px[^1]));
        Assert.Equal(50, w);
    }

    [Fact]
    public void TheNotice_HasOneShortLine()
    {
        Assert.Equal("a b", ScreenshotOverlay.Start("a\nb"));
        Assert.Equal(new string('x', 80), ScreenshotOverlay.Start(new string('x', 80)));
        Assert.Equal(new string('x', 80) + "…", ScreenshotOverlay.Start(new string('x', 81)));
        Assert.Equal(new string('x', 79) + "…", ScreenshotOverlay.Start(new string('x', 79) + "😀y")); // never half a character
    }
}
