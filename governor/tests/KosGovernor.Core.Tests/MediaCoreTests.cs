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
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)] delegate void Hook(int stage, string path);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosMediaSave(string original, string suffix, string extension, int replace, byte[] data, int size, int failAt, Hook? hook, char[] output, int length);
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

    (int Error, string Path) Save(string original, bool replace, int failAt = 0, string extension = "", Hook? hook = null)
    {
        var buffer = new char[1024];
        var error = KosMediaSave(original, "edited", extension, replace ? 1 : 0, New, New.Length, failAt, hook, buffer, buffer.Length);
        GC.KeepAlive(hook);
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

    /// <summary>
    /// With UAC off the apps save as an administrator, perhaps in a folder another account can change (security review of phase 23b,
    /// round 1). That account sees the temporary file appear and points the junction the save went through somewhere else, where
    /// files have the same names. Nothing the save does from then on reaches that place: the writer had the real paths, the rename
    /// is relative to the folder's handle, the delete is by the file's handle. The copy, the replace and a failed check each.
    /// </summary>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 2)]
    public void AJunctionPointedElsewhereDuringTheSaveIsNotFollowed(bool replace, int failAt)
    {
        var real = Directory.CreateDirectory(Path.Combine(_dir, "real")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(_dir, "other")).FullName;
        var link = Path.Combine(_dir, "link");
        Junction(link, real);
        var original = Path.Combine(link, "photo.jpg");
        File.WriteAllBytes(original, Old);
        File.WriteAllBytes(Path.Combine(other, "photo.jpg"), Victim);
        string temp = "", writerOriginal = "";

        var (error, path) = Save(original, replace, failAt, hook: (stage, p) =>
        {
            if (stage == 1)
            {
                temp = Path.GetFileName(p);
                Directory.Delete(link); // the junction itself, not what it points to
                Junction(link, other);
                File.WriteAllBytes(Path.Combine(other, temp), Victim);
            }
            if (stage == 2) writerOriginal = p;
        });

        Assert.Equal(failAt == 2 ? VerifyFailed : Ok, error);
        Assert.EndsWith(@"\real\photo.jpg", writerOriginal); // the writer had the original where it was, not the path through the link
        Assert.Equal(new[] { "photo.jpg", temp }.Order(), Names(other)); // the other place is as it was
        Assert.All(Directory.GetFiles(other), f => Assert.Equal(Victim, File.ReadAllBytes(f)));
        var copy = Path.Combine(real, "photo (edited).jpg");
        if (failAt == 2) Assert.Equal(["photo.jpg"], Names(real));
        else if (replace) { Assert.Equal(original, path); Assert.Equal(["photo.jpg"], Names(real)); }
        else { Assert.Equal(Path.Combine(link, "photo (edited).jpg"), path); Assert.Equal(["photo (edited).jpg", "photo.jpg"], Names(real)); Assert.Equal(New, File.ReadAllBytes(copy)); }
        Assert.Equal(replace && failAt == 0 ? New : Old, File.ReadAllBytes(Path.Combine(real, "photo.jpg"))); // no temporary file, no guard left
    }

    /// <summary>
    /// The other way to send a save elsewhere: empty the folder it works in and make that folder itself a junction (it is held open,
    /// but an empty folder can still take one). The save's own file (".guard") stays in the folder until the save ends, and a folder
    /// with a file in it can't be made a junction.
    /// </summary>
    [Fact]
    public void TheFolderCantBeMadeAJunctionWhileASaveRuns()
    {
        var real = Directory.CreateDirectory(Path.Combine(_dir, "real")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(_dir, "other")).FullName;
        var original = Path.Combine(real, "photo.jpg");
        File.WriteAllBytes(original, Old);
        var made = -1;
        var guards = 0;

        var (error, _) = Save(original, replace: true, hook: (stage, p) =>
        {
            if (stage != 1) return;
            File.Delete(p); // the temporary file
            File.Delete(original);
            foreach (var guard in Directory.GetFiles(real, "*.guard"))
            {
                guards++;
                try { File.Delete(guard); }
                catch (IOException) { /* a sharing violation: the save holds it open without sharing it, as it must */ }
            }
            made = MakeJunction(real, other);
        });

        Assert.Equal(1, guards);
        Assert.Equal(145, made); // ERROR_DIR_NOT_EMPTY: the guard is in it, and the other account couldn't delete it
        Assert.Equal(MoveFailed, error); // the temporary file is gone: there is nothing to rename
        Assert.False(new DirectoryInfo(real).Attributes.HasFlag(FileAttributes.ReparsePoint));
        Assert.Empty(Names(real)); // and the guard went with the save
        Assert.Empty(Names(other));
    }

    /// <summary>
    /// The guard must be where the folder really is. A folder emptied and made a junction between its opening and the guard's (the
    /// save's first moments) puts the guard at the other end: the save is refused there and writes nothing anywhere.
    /// </summary>
    [Fact]
    public void AFolderMadeAJunctionBeforeTheGuardIsRefused()
    {
        var real = Directory.CreateDirectory(Path.Combine(_dir, "real")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(_dir, "other")).FullName;
        var original = Path.Combine(real, "photo.jpg");
        File.WriteAllBytes(original, Old);
        var made = -1;

        var (error, path) = Save(original, replace: false, hook: (stage, p) =>
        {
            if (stage != 0) return;
            File.Delete(p); // the original, where the save found it
            made = MakeJunction(real, other);
        });

        Assert.Equal(0, made);
        Assert.Equal(WriteFailed, error);
        Assert.Equal("", path);
        Assert.Empty(Names(other)); // the guard was made there, and went when the save ended
    }

    static readonly byte[] Victim = [6, 6, 6];

    static string[] Names(string dir) => Directory.GetFiles(dir).Select(f => Path.GetFileName(f)!).Order().ToArray();

    static void Junction(string link, string target)
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        p.WaitForExit();
        Assert.True(new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint), "mklink /J failed");
    }

    /// <summary>Makes the folder at dir, which exists, a junction to target through a handle that may only write its attributes: what
    /// another account that owns the folder can do. 0, or Windows' error (145: the folder isn't empty).</summary>
    static int MakeJunction(string dir, string target)
    {
        using var h = CreateFileW(dir, 0x100 /* FILE_WRITE_ATTRIBUTES */, 7, IntPtr.Zero, 3 /* OPEN_EXISTING */, 0x02000000 | 0x00200000 /* folder, the link itself */, IntPtr.Zero);
        if (h.IsInvalid) return Marshal.GetLastWin32Error();
        var nt = System.Text.Encoding.Unicode.GetBytes(@"\??\" + target);
        var print = System.Text.Encoding.Unicode.GetBytes(target);
        var buffer = new byte[16 + nt.Length + 2 + print.Length + 2];
        BitConverter.GetBytes(0xA0000003u).CopyTo(buffer, 0);              // IO_REPARSE_TAG_MOUNT_POINT
        BitConverter.GetBytes((ushort)(buffer.Length - 8)).CopyTo(buffer, 4);
        BitConverter.GetBytes((ushort)nt.Length).CopyTo(buffer, 10);       // the name Windows follows: at 0
        BitConverter.GetBytes((ushort)(nt.Length + 2)).CopyTo(buffer, 12); // the name shown: after it
        BitConverter.GetBytes((ushort)print.Length).CopyTo(buffer, 14);
        nt.CopyTo(buffer, 16);
        print.CopyTo(buffer, 16 + nt.Length + 2);
        return DeviceIoControl(h, 0x000900A4 /* FSCTL_SET_REPARSE_POINT */, buffer, buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero) ? 0 : Marshal.GetLastWin32Error();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle device, uint code, byte[] input, int inputLength, IntPtr output, int outputLength, out int returned, IntPtr overlapped);

    [Fact]
    public void ASmallOutputBufferIsRefused()
    {
        var tiny = new char[4];
        Assert.Equal(-1, KosMediaCopyName(@"C:\a\photo.jpg", "edited", "", 1, tiny, tiny.Length));
    }
}
