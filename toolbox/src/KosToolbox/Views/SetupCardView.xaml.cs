using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Views;

public partial class SetupCardView : UserControl
{
    public SetupCardView(SetupCardModel model)
    {
        InitializeComponent();
        DataContext = model;
    }

    /// <summary>The card laid out at its size, off screen (no window). Call on an STA thread.</summary>
    internal static SetupCardView LaidOut(SetupCardModel model)
    {
        var view = new SetupCardView(model);
        var size = new Size(SetupCard.Width, SetupCard.Height);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
        return view;
    }

    /// <summary>The card as a 96 dpi bitmap of exactly <see cref="SetupCard.Width"/> × <see cref="SetupCard.Height"/> pixels.</summary>
    public static BitmapSource Render(SetupCardModel model)
    {
        var bitmap = new RenderTargetBitmap(SetupCard.Width, SetupCard.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(LaidOut(model));
        bitmap.Freeze();
        return bitmap;
    }

    public static byte[] Png(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
