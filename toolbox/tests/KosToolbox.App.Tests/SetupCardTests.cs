using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using KosToolbox.Views;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>The setup card drawn for real (WPF, off screen): its size, what text it holds, long names and two GPUs inside the card, Copy and Save.</summary>
public sealed class SetupCardTests : IDisposable
{
    readonly List<(string Message, ToastKind Kind)> _toasts = new();
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-setupcard-" + Guid.NewGuid().ToString("N"));

    public SetupCardTests()
    {
        Directory.CreateDirectory(_dir);
        Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder: left to the OS */ }
    }

    const string BoardSerial = "MB-SERIAL-7731", PcName = "RIG-OF-ANA";
    static readonly string Long = string.Concat(Enumerable.Repeat("Extremely Long Hardware Name ", 12));

    static SmbiosStructure Board(string product)
    {
        var d = new byte[0x0F];
        (d[0], d[1], d[4], d[5], d[7]) = (2, 0x0F, 1, 2, 3);
        return new SmbiosStructure(2, d, ["ASUSTeK COMPUTER INC.", product, BoardSerial]);
    }

    static SmbiosStructure Dimm()
    {
        var d = new byte[0x28];
        (d[0], d[1], d[0x10], d[0x12], d[0x18]) = (17, 0x28, 1, 0x22, 2);
        BitConverter.GetBytes((ushort)16384).CopyTo(d, 0x0C);
        BitConverter.GetBytes((ushort)6000).CopyTo(d, 0x20);
        return new SmbiosStructure(17, d, ["DIMM_A2", "RAM-SER-1234"]);
    }

    static SetupCardModel Model(string cpu = "AMD Ryzen 7 7800X3D 8-Core Processor", string board = "ROG STRIX B650-A GAMING WIFI", params string[] gpus) =>
        SetupCard.Build(new SetupReadings(cpu, gpus.Length > 0 ? gpus : ["NVIDIA GeForce RTX 4080 SUPER"], [Board(board), Dimm(), Dimm()],
            new WinDisplay(@"\\.\DISPLAY1", "Monitor", 1, true, 0, 0, 2560, 1440, 165, 0),
            "Windows 10 Pro", "25H2", "26200", "9974", "4.0.0", KosProfile.Advanced, 1234, [PcName]));

    static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) yield return t;
            foreach (var d in Descendants<T>(child)) yield return d;
        }
    }

    static int[] Pixels(BitmapSource b)
    {
        var px = new int[b.PixelWidth * b.PixelHeight];
        new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0).CopyPixels(px, b.PixelWidth * 4, 0);
        return px;
    }

    [Fact]
    public void TheCardIsAPngOf1200By630OpaqueToTheEdge() => LayoutSystemTests.OnSta(() =>
    {
        var png = SetupCardView.Png(SetupCardView.Render(Model()));
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png[..4]);
        var frame = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal((1200, 630), (frame.PixelWidth, frame.PixelHeight));
        var px = Pixels(frame);
        Assert.All(new[] { 0, 1199, 629 * 1200, 630 * 1200 - 1 }, i => Assert.Equal(unchecked((int)0xFF08080A), px[i])); // the theme's background, opaque

        // KOS_CARD_PNG=<folder> writes sample cards to look at (English, Portuguese, long names with two GPUs).
        if (Environment.GetEnvironmentVariable("KOS_CARD_PNG") is { Length: > 0 } dir)
            foreach (var (name, pt, model) in new[] { ("card-en", false, (Func<SetupCardModel>)(() => Model())), ("card-pt", true, () => Model()),
                ("card-long", false, () => Model(cpu: "CPU " + Long, board: Long, gpus: ["AMD Radeon(TM) Graphics " + Long, "NVIDIA GeForce RTX 4090 " + Long])) })
            {
                using var _ = UiLanguage.Use(pt);
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), SetupCardView.Png(SetupCardView.Render(model())));
            }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LongNamesAndTwoGpusStayInsideTheCard(bool portuguese) => LayoutSystemTests.OnSta(() =>
    {
        using var _ = UiLanguage.Use(portuguese);
        var model = Model(cpu: "CPU " + Long, board: Long, gpus: ["iGPU " + Long, "dGPU " + Long]);
        Assert.Equal(2, model.Lines.First(l => l.Label == Txt.CardGpu).Values.Count);
        var view = SetupCardView.LaidOut(model);
        var card = (Border)view.FindName("Card");
        var inner = new Rect(card.BorderThickness.Left + card.Padding.Left, card.BorderThickness.Top + card.Padding.Top,
            card.ActualWidth - card.BorderThickness.Left - card.BorderThickness.Right - card.Padding.Left - card.Padding.Right,
            card.ActualHeight - card.BorderThickness.Top - card.BorderThickness.Bottom - card.Padding.Top - card.Padding.Bottom);
        var blocks = Descendants<TextBlock>(view).ToList();
        foreach (var t in model.Texts) Assert.Contains(blocks, b => b.Text == t); // every line is drawn (none pushed out)
        foreach (var b in blocks)
        {
            var bounds = b.TransformToAncestor(card).TransformBounds(new Rect(b.RenderSize));
            Assert.True(inner.Contains(bounds), $"\"{b.Text[..Math.Min(30, b.Text.Length)]}\" at {bounds} is outside {inner}");
        }

        // The band outside the card is only the background: nothing drawn spills over the edge.
        var px = Pixels(SetupCardView.Render(model));
        for (var y = 0; y < 630; y++)
            for (var x = 0; x < 1200; x++)
                if (x < 30 || x >= 1170 || y < 30 || y >= 600)
                    Assert.True(px[y * 1200 + x] == unchecked((int)0xFF08080A), $"pixel ({x},{y}) is {px[y * 1200 + x]:X8}");
    });

    [Fact]
    public void TheImageHoldsOnlyTheModelsTextsAndNothingPrivate() => LayoutSystemTests.OnSta(() =>
    {
        var model = Model(gpus: ["NVIDIA GeForce RTX 4080", "rig-of-ana virtual GPU"]);
        var drawn = Descendants<TextBlock>(SetupCardView.LaidOut(model)).Select(b => b.Text).Where(t => t.Length > 0).ToList();
        Assert.All(drawn, t => Assert.Contains(t, model.Texts));
        Assert.DoesNotContain(drawn, t => t.Contains(BoardSerial) || t.Contains("RAM-SER") || t.Contains("DIMM_A2") || t.Contains(PcName, StringComparison.OrdinalIgnoreCase));
    });

    SetupCardViewModel Vm(Action<BitmapSource, byte[]>? copy = null, string? folder = null) =>
        new(Model(), BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4), [1, 2, 3], copy, () => folder ?? _dir, () => new DateTime(2026, 12, 17, 9, 5, 7));

    [Fact]
    public void SaveWritesTheSamePngInPicturesWithTheDateAndNeverOverwrites()
    {
        var vm = Vm();
        var first = vm.Save();
        var second = vm.Save();
        Assert.Equal(Path.Combine(_dir, "KOS setup 2026-12-17 09-05-07.png"), first);
        Assert.Equal(Path.Combine(_dir, "KOS setup 2026-12-17 09-05-07 (2).png"), second);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(first!));
        Assert.Contains(_toasts, t => t.Kind == ToastKind.Success && t.Message.Contains("KOS setup 2026-12-17 09-05-07.png") && !t.Message.Contains(_dir));
    }

    [Fact]
    public void SaveToAFolderThatIsGoneSaysSoAndWritesNothing()
    {
        Assert.Null(Vm(folder: Path.Combine(_dir, "gone")).Save());
        Assert.Contains(_toasts, t => t.Kind == ToastKind.Error);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void CopyHandsOverTheSamePictureAndABusyClipboardIsAToast()
    {
        byte[]? copied = null;
        Vm(copy: (_, png) => copied = png).CopyCommand.Execute(null);
        Assert.Equal(new byte[] { 1, 2, 3 }, copied);
        Assert.Contains(_toasts, t => t.Kind == ToastKind.Success);

        Vm(copy: (_, _) => throw new COMException("clipboard held", unchecked((int)0x800401D0))).CopyCommand.Execute(null);
        Assert.Contains(_toasts, t => t.Kind == ToastKind.Error && t.Message == Txt.CardCopyFailed);
    }

    [Fact]
    public async Task HomeReadsDrawsAndOpensThePreview()
    {
        SetupCardViewModel? shown = null;
        await StaTask(async () =>
        {
            var readings = new SetupReadings("CPU X", ["GPU Y"], [], null, "Windows 10 Pro", "25H2", "26200", null, null, null, null, []);
            var home = new HomeViewModel { ReadSetup = () => readings };
            home.ShowSetup = vm => shown = vm;
            await home.ShareSetupAsync();
            Assert.NotNull(shown);
            Assert.Contains("CPU X", shown!.Model.Texts);
            Assert.Equal((1200, 630), (shown.Image.PixelWidth, shown.Image.PixelHeight));
            Assert.Equal(SetupCardView.Png(shown.Image), shown.Png); // Copy and Save hand over the picture the preview shows

            shown = null;
            home.ReadSetup = () => throw new InvalidOperationException("no SMBIOS");
            await home.ShareSetupAsync();
            Assert.Null(shown);
            Assert.Contains(_toasts, t => t.Kind == ToastKind.Error && t.Message.Contains("no SMBIOS"));
        });
    }

    /// <summary>Runs on an STA thread with a dispatcher, awaiting as the UI thread would.</summary>
    static Task StaTask(Func<Task> body)
    {
        var done = new TaskCompletionSource();
        var t = new Thread(() =>
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            body().ContinueWith(r => { if (r.Exception is { } e) done.SetException(e.InnerExceptions); else done.SetResult(); frame.Continue = false; }, TaskScheduler.FromCurrentSynchronizationContext());
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return done.Task;
    }
}
