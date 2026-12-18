using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

/// <summary>The preview of the setup card: the picture as it will be, Copy (clipboard) and Save (Pictures). Nothing is sent anywhere.</summary>
public sealed class SetupCardViewModel
{
    readonly Action<BitmapSource, byte[]> _copy;
    readonly Func<string> _folder;
    readonly Func<DateTime> _now;

    public SetupCardViewModel(SetupCardModel model, BitmapSource image, byte[] png,
        Action<BitmapSource, byte[]>? copy = null, Func<string>? folder = null, Func<DateTime>? now = null)
    {
        Model = model;
        Image = image;
        Png = png;
        _copy = copy ?? ToClipboard;
        _folder = folder ?? (() => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        _now = now ?? (() => DateTime.Now);
        CopyCommand = new RelayCommand(Copy);
        SaveCommand = new RelayCommand(() => Save());
    }

    public SetupCardModel Model { get; }
    public BitmapSource Image { get; }
    /// <summary>The same picture, encoded once: what Copy and Save hand over.</summary>
    public byte[] Png { get; }
    /// <summary>What a screen reader says for the picture: its lines.</summary>
    public string Description => string.Join(". ", Model.Texts);
    public ICommand CopyCommand { get; }
    public ICommand SaveCommand { get; }

    void Copy()
    {
        try
        {
            _copy(Image, Png);
            Toasts.Show(Txt.CardCopied, ToastKind.Success);
        }
        catch (ExternalException) { Toasts.Show(Txt.CardCopyFailed, ToastKind.Error); } // another program holds the clipboard
    }

    /// <summary>Writes "KOS setup &lt;date time&gt;.png" in Pictures, never over a file that is there; the full path, or null when it failed.</summary>
    internal string? Save()
    {
        try
        {
            var folder = _folder();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) throw new DirectoryNotFoundException(Txt.FolderNotFound(folder));
            var stem = $"KOS setup {_now():yyyy-MM-dd HH-mm-ss}";
            for (var n = 1; ; n++)
            {
                var name = n == 1 ? stem + ".png" : $"{stem} ({n}).png";
                var path = Path.Combine(folder, name);
                try
                {
                    using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) file.Write(Png);
                    Toasts.Show(Txt.CardSaved(name), ToastKind.Success); // the name only: the folder holds the user's name
                    return path;
                }
                catch (IOException) when (File.Exists(path) && n < 100) { /* saved twice in the same second: the next number */ }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toasts.Show(Txt.CardSaveFailed(ex.Message), ToastKind.Error);
            return null;
        }
    }

    /// <summary>A bitmap for any program, plus the PNG itself for those that read it.</summary>
    static void ToClipboard(BitmapSource image, byte[] png)
    {
        var data = new DataObject();
        data.SetImage(image);
        data.SetData("PNG", new MemoryStream(png));
        Clipboard.SetDataObject(data, copy: true);
    }
}
