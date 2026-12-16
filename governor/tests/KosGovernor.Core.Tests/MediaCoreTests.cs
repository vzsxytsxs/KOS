using System.Runtime.InteropServices;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// How KOS Photos and KOS Video save (shell\media\Save.cpp), through shell\bin\KosMediaCore.dll, built by shell\build.cmd from the
/// same source the apps link (CI builds it before the tests). A missing DLL fails: it is never skipped. The copy never takes a name
/// that exists; the replace leaves the original whole whenever anything fails; what is written has no alternate data streams.
/// </summary>
public sealed class MediaCoreTests : IDisposable
{
    static readonly string Dll = FindDll();
    readonly string _dir = Directory.CreateTempSubdirectory("kos-media-").FullName;

    static string FindDll([System.Runtime.CompilerServices.CallerFilePath] string self = "")
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(self) ?? "" })
            for (var dir = start.Length == 0 ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "shell", "media", "Save.cpp"))) return Path.Combine(dir.FullName, "shell", "bin", "KosMediaCore.dll");
        throw new Xunit.Sdk.XunitException("shell\\ was not found above " + AppContext.BaseDirectory + " or " + self);
    }

    static MediaCoreTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); }
        catch (IOException) { } // a file still open: the temp folder is left
    }

    const string D = "KosMediaCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosMediaCopyName(string original, string suffix, string extension, int attempt, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosMediaSave(string original, string suffix, string extension, int replace, byte[] data, int size, int failAt, char[] output, int length);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosMediaExtraStreams(string path);

    const int Ok = 0, WriteFailed = 1, VerifyFailed = 2, MoveFailed = 3;
    static readonly byte[] Old = [1, 2, 3, 4, 5, 6, 7, 8], New = [9, 9, 9, 9, 9, 9, 9, 9, 9, 9];

    static string CopyName(string original, string suffix, string extension, int attempt)
    {
        var buffer = new char[1024];
        var n = KosMediaCopyName(original, suffix, extension, attempt, buffer, buffer.Length);
        Assert.True(n >= 0);
        return new string(buffer, 0, n);
    }

    (int Error, string Path) Save(string original, bool replace, int failAt = 0, string extension = "")
    {
        var buffer = new char[1024];
        var error = KosMediaSave(original, "edited", extension, replace ? 1 : 0, New, New.Length, failAt, buffer, buffer.Length);
        return (error, new string(buffer, 0, Array.IndexOf(buffer, '\0')));
    }

    string Original(string name = "photo.jpg")
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, Old);
        return path;
    }

    string[] Names() => Directory.GetFiles(_dir).Select(f => Path.GetFileName(f)!).Order().ToArray();

    [Theory]
    [InlineData(@"C:\a\photo.jpg", "", 1, @"C:\a\photo (edited).jpg")]
    [InlineData(@"C:\a\photo.jpg", "", 2, @"C:\a\photo (edited 2).jpg")]
    [InlineData(@"C:\a\photo.webp", ".png", 1, @"C:\a\photo (edited).png")]   // a format the app can't write is saved as another
    [InlineData(@"C:\a.b\photo", "", 1, @"C:\a.b\photo (edited)")]            // a dot in a folder's name isn't the extension
    [InlineData(@"C:\a\.hidden", "", 1, @"C:\a\.hidden (edited)")]            // nor is the dot a name starts with
    [InlineData(@"C:\a\holiday.2026.JPG", "", 3, @"C:\a\holiday.2026 (edited 3).JPG")]
    public void TheCopysName(string original, string extension, int attempt, string expected) =>
        Assert.Equal(expected, CopyName(original, "edited", extension, attempt));

    [Fact]
    public void TheCopyNeverTakesANameThatExists()
    {
        var original = Original();
        File.WriteAllBytes(Path.Combine(_dir, "photo (edited).jpg"), [7]);
        File.WriteAllBytes(Path.Combine(_dir, "photo (edited 2).jpg"), [8]);

        var (error, path) = Save(original, replace: false);

        Assert.Equal(Ok, error);
        Assert.Equal(Path.Combine(_dir, "photo (edited 3).jpg"), path);
        Assert.Equal(New, File.ReadAllBytes(path));
        Assert.Equal(Old, File.ReadAllBytes(original));
        Assert.Equal([7], File.ReadAllBytes(Path.Combine(_dir, "photo (edited).jpg")));
        Assert.Equal([8], File.ReadAllBytes(Path.Combine(_dir, "photo (edited 2).jpg")));
        Assert.Equal(["photo (edited 2).jpg", "photo (edited 3).jpg", "photo (edited).jpg", "photo.jpg"], Names()); // and no temporary file
    }

    [Fact]
    public void TheCopyCanHaveAnotherExtension()
    {
        var (error, path) = Save(Original("photo.webp"), replace: false, extension: ".png");
        Assert.Equal(Ok, error);
        Assert.Equal(Path.Combine(_dir, "photo (edited).png"), path);
        Assert.Equal(["photo (edited).png", "photo.webp"], Names());
    }

    [Theory]
    [InlineData(1, WriteFailed)]   // the writer stops halfway
    [InlineData(2, VerifyFailed)]  // what was written doesn't open
    public void ACopyThatFailsLeavesNothingBehind(int failAt, int expected)
    {
        var original = Original();
        var (error, path) = Save(original, replace: false, failAt);
        Assert.Equal(expected, error);
        Assert.Equal("", path);
        Assert.Equal(["photo.jpg"], Names());
        Assert.Equal(Old, File.ReadAllBytes(original));
    }

    [Fact]
    public void ReplaceSwapsTheOriginal_AndTheNewFileHasNoOtherStream()
    {
        var original = Original();
        File.WriteAllText(original + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=https://example.test/photo.jpg\r\n");
        Assert.Equal(1, KosMediaExtraStreams(original)); // the check sees the stream a download leaves

        var (error, path) = Save(original, replace: true);

        Assert.Equal(Ok, error);
        Assert.Equal(original, path);
        Assert.Equal(New, File.ReadAllBytes(original));
        Assert.Equal(0, KosMediaExtraStreams(original));
        Assert.False(File.Exists(original + ":Zone.Identifier"));
        Assert.Equal(["photo.jpg"], Names());
    }

    [Fact]
    public void ACopyOfADownloadedFileHasNoOtherStream()
    {
        var original = Original();
        File.WriteAllText(original + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        var (error, path) = Save(original, replace: false);
        Assert.Equal(Ok, error);
        Assert.Equal(0, KosMediaExtraStreams(path));
        Assert.Equal(1, KosMediaExtraStreams(original)); // the original is left as it was
    }

    [Theory]
    [InlineData(1, WriteFailed)]
    [InlineData(2, VerifyFailed)]
    public void AReplaceThatFailsLeavesTheOriginalWhole(int failAt, int expected)
    {
        var original = Original();
        var (error, _) = Save(original, replace: true, failAt);
        Assert.Equal(expected, error);
        Assert.Equal(Old, File.ReadAllBytes(original));
        Assert.Equal(["photo.jpg"], Names());
    }

    [Fact]
    public void AReplaceThatCannotRenameLeavesTheOriginalWhole()
    {
        var original = Original();
        // another program has the original open and doesn't share it for deletion: the rename over it is refused
        using (new FileStream(original, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var (error, _) = Save(original, replace: true);
            Assert.Equal(MoveFailed, error);
        }
        Assert.Equal(Old, File.ReadAllBytes(original));
        Assert.Equal(["photo.jpg"], Names());
    }

    [Fact]
    public void AReadOnlyOriginalIsNotReplaced()
    {
        var original = Original();
        File.SetAttributes(original, FileAttributes.ReadOnly);
        try
        {
            var (error, _) = Save(original, replace: true);
            Assert.Equal(MoveFailed, error);
            Assert.Equal(Old, File.ReadAllBytes(original));
            Assert.Equal(["photo.jpg"], Names());
        }
        finally { File.SetAttributes(original, FileAttributes.Normal); }
    }

    [Fact]
    public void ASmallOutputBufferIsRefused()
    {
        var tiny = new char[4];
        Assert.Equal(-1, KosMediaCopyName(@"C:\a\photo.jpg", "edited", "", 1, tiny, tiny.Length));
    }
}
