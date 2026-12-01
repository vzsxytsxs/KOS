using KosBuilder.Core;

namespace KosBuilder.Core.Tests;

/// <summary>
/// L2: image\building\prepare-base.ps1 on a small ISO made here with Windows' own IMAPI2 (no ADK needed): it is attached read-only,
/// copied into an empty folder and detached. Plus the builder's checks before anything runs.
/// </summary>
public class BaseIsoTests : IDisposable
{
    static readonly Engine Engine = Engine.Find(AppContext.BaseDirectory) ?? throw new InvalidOperationException("image\\building not found.");
    readonly string _root = Directory.CreateTempSubdirectory("kos-iso-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { /* a file still held by the image service is removed with the temp folder later */ }
    }

    /// <summary>An ISO with the given files (relative path → content), written with IMAPI2FS.</summary>
    async Task<string> MakeIso(params (string Path, string Content)[] files)
    {
        var src = Path.Combine(_root, "iso-src");
        foreach (var (p, c) in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(src, p))!);
            File.WriteAllText(Path.Combine(src, p), c);
        }
        var iso = Path.Combine(_root, "test.iso");
        var script = Path.Combine(_root, "make-iso.ps1");
        File.WriteAllText(script, $$"""
            $ErrorActionPreference = 'Stop'
            $fs = New-Object -ComObject IMAPI2FS.MsftFileSystemImage
            $fs.FileSystemsToCreate = 4   # UDF
            $fs.VolumeName = 'KOSTEST'
            $fs.Root.AddTree('{{src}}', $false)
            $stream = $fs.CreateResultImage().ImageStream
            Add-Type -TypeDefinition @'
            using System; using System.IO; using System.Runtime.InteropServices; using System.Runtime.InteropServices.ComTypes;
            public static class IsoWriter {
                public static void Write(object s, string path) {
                    var cs = (IStream)s; var buf = new byte[65536]; var read = Marshal.AllocHGlobal(4);
                    using (var f = File.Create(path)) {
                        while (true) { cs.Read(buf, buf.Length, read); int n = Marshal.ReadInt32(read); if (n == 0) break; f.Write(buf, 0, n); }
                    }
                    Marshal.FreeHGlobal(read);
                }
            }
            '@
            [IsoWriter]::Write($stream, '{{iso}}')
            """);
        var r = await new PowerShellRunner().RunAsync(script, [], null, TimeSpan.FromMinutes(2), default);
        Assert.True(File.Exists(iso), $"no test ISO (exit {r.ExitCode}): {r.Output}");
        return iso;
    }

    [Fact]
    public async Task AnIsoIsCopiedIntoAnEmptyFolderWithItsHashAndNothingReadOnly()
    {
        var iso = await MakeIso((@"sources\install.wim", "wim"), (@"boot\etfsboot.com", "boot"), ("setup.exe", "x"));
        var dest = Path.Combine(_root, "new base");
        var r = await BaseIso.PrepareAsync(Engine, iso, dest, new PowerShellRunner());
        Assert.True(r.Succeeded, r.Error);
        Assert.Equal(3, r.Files);
        Assert.Equal("wim", File.ReadAllText(Path.Combine(dest, @"sources\install.wim")));
        Assert.All(Directory.GetFiles(dest, "*", SearchOption.AllDirectories), f => Assert.False(new FileInfo(f).IsReadOnly, f));
        using var sha = System.Security.Cryptography.SHA256.Create();
        using (var s = File.OpenRead(iso)) Assert.Equal(Convert.ToHexString(sha.ComputeHash(s)).ToLowerInvariant(), r.Sha256);
        // Detached again: the file can be deleted.
        File.Delete(iso);
    }

    [Fact]
    public async Task AFolderThatIsNotEmptyIsNeverWrittenTo()
    {
        var iso = await MakeIso((@"sources\install.wim", "wim"));
        var dest = Directory.CreateDirectory(Path.Combine(_root, "old base")).FullName;
        File.WriteAllText(Path.Combine(dest, "keep.txt"), "built");
        // Refused by the builder before anything runs, and by the engine on its own.
        Assert.Contains("already exists", BaseIso.Problem(iso, dest));
        // Even an empty folder that already exists: someone may hold a handle to it; the base is created admin-only by KOS Builder.
        Assert.Contains("already exists", BaseIso.Problem(iso, Directory.CreateDirectory(Path.Combine(_root, "empty")).FullName));
        var file = Path.Combine(_root, "r.json");
        var run = await new PowerShellRunner().RunAsync(Engine.PrepareBaseScript, ["-Iso", iso, "-Destination", dest, "-ResultFile", file], null, TimeSpan.FromMinutes(2), default);
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("already exists", BaseIso.Parse(File.ReadAllText(file)).Error);
        Assert.Equal(["keep.txt"], Directory.GetFileSystemEntries(dest).Select(Path.GetFileName));
    }

    [Fact]
    public async Task AnIsoWithoutWindowsSetupIsRefused()
    {
        var iso = await MakeIso(("readme.txt", "not windows"));
        var r = await BaseIso.PrepareAsync(Engine, iso, Path.Combine(_root, "b"), new PowerShellRunner());
        Assert.False(r.Succeeded);
        Assert.Contains("not a Windows setup ISO", r.Error);
        File.Delete(iso); // detached even when refused
    }

    [Fact]
    public async Task AnIsoWithOnlyInstallEsdIsRefusedAtExtractNotLater()
    {
        var iso = await MakeIso((@"sources\install.esd", "esd"));
        var r = await BaseIso.PrepareAsync(Engine, iso, Path.Combine(_root, "b"), new PowerShellRunner());
        Assert.False(r.Succeeded);
        Assert.Contains("install.esd", r.Error);
        Assert.False(Directory.Exists(Path.Combine(_root, "b")));
        File.Delete(iso);
    }

    [Fact]
    public async Task EsdToBaseRefusesAFolderThatIsNotEmptyAndAMissingEsd()
    {
        var dest = Directory.CreateDirectory(Path.Combine(_root, "old base")).FullName;
        File.WriteAllText(Path.Combine(dest, "keep.txt"), "built");
        Assert.Contains("already exists", (await BaseIso.FromEsdAsync(Engine, Path.Combine(_root, "w.esd"), new string('a', 64), dest, new PowerShellRunner())).Error);
        // The engine refuses on its own too (called directly, past the builder's check).
        var file = Path.Combine(_root, "r.json");
        var run = await new PowerShellRunner().RunAsync(Engine.EsdToBaseScript, ["-Esd", Path.Combine(_root, "w.esd"), "-Sha256", new string('a', 64), "-Destination", dest, "-ResultFile", file], null, TimeSpan.FromMinutes(2), default);
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("does not exist", File.ReadAllText(file));
        File.WriteAllText(Path.Combine(_root, "w.esd"), "not an esd");
        run = await new PowerShellRunner().RunAsync(Engine.EsdToBaseScript, ["-Esd", Path.Combine(_root, "w.esd"), "-Sha256", new string('a', 64), "-Destination", dest, "-ResultFile", file], null, TimeSpan.FromMinutes(2), default);
        Assert.Contains("already exists", File.ReadAllText(file));
        Assert.Equal(["keep.txt"], Directory.GetFileSystemEntries(dest).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(@"D:\w.iso", @"D:\new", null)]
    [InlineData(@"D:\w.img", @"D:\new", "Not an .iso")]
    [InlineData("w.iso", @"D:\new", "full path")]
    [InlineData(@"D:\w.iso", "", "empty")]
    public void TheIsoAndFolderAreCheckedFirst(string iso, string dest, string? problem)
    {
        var p = BaseIso.Problem(iso, dest);
        if (problem is null) Assert.Null(p); else Assert.Contains(problem, p);
    }
}
