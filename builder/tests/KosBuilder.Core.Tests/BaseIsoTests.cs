using KosBuilder.Core;

namespace KosBuilder.Core.Tests;

/// <summary>
/// L2: image\building\prepare-base.ps1 on a small ISO made here with Windows' own IMAPI2 (no ADK needed): it is attached read-only,
/// copied into an empty folder and detached. Plus the builder's checks before anything runs.
/// </summary>
public class BaseIsoTests : IDisposable
{
    static readonly Engine Engine = Engine.Find(AppContext.BaseDirectory, _ => "the test checkout") ?? throw new InvalidOperationException("image\\building not found.");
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

    /// <summary>A stand-in engine that writes <paramref name="json"/> as the result and exits with <paramref name="code"/>.</summary>
    sealed class Fake(string? json, int code) : IScriptRunner
    {
        public IReadOnlyList<string>? Args { get; private set; }
        public Task<KosToolbox.Core.Execution.ProcessResult> RunAsync(string script, IReadOnlyList<string> arguments, Action<string>? onLine, TimeSpan timeout, CancellationToken ct)
        {
            Args = arguments;
            if (json is not null) File.WriteAllText(arguments[arguments.ToList().IndexOf("-ResultFile") + 1], json);
            return Task.FromResult(new KosToolbox.Core.Execution.ProcessResult(code, "", false));
        }
    }

    [Fact]
    public async Task AnIsoResultWithoutItsSha256IsNotBelieved()
    {
        var r = await BaseIso.PrepareAsync(Engine, @"D:\w.iso", Path.Combine(_root, "b"), new Fake("""{ "sha256": null, "destination": "D:\\b", "files": 3, "error": null }""", 0));
        Assert.False(r.Succeeded);
        Assert.Contains(KosToolbox.Core.Text.Txt.BuilderResultNoHash, r.Error);
    }

    [Fact]
    public async Task AnEsdResultGivesTheFolderAndBuildAndPassesTheHashToTheEngine()
    {
        var sha = new string('b', 64);
        var fake = new Fake("""{ "destination": "D:\\kosbuild\\new", "build": "26300.9974", "error": null }""", 0);
        var r = await BaseIso.FromEsdAsync(Engine, @"C:\m\w.esd", sha, Path.Combine(_root, "b"), fake);
        Assert.True(r.Succeeded, r.Error);
        Assert.Equal((@"D:\kosbuild\new", "26300.9974"), (r.Destination, r.Build));
        Assert.Equal(["-Esd", @"C:\m\w.esd", "-Sha256", sha], fake.Args!.Take(4));
        // The result file is in the builder's admin-only work folder, never in TEMP.
        Assert.StartsWith(Path.Combine(TestFolders.Root, "work"), fake.Args![fake.Args.ToList().IndexOf("-ResultFile") + 1]);
    }

    [Theory]
    [InlineData("""{ "destination": null, "build": null, "error": null }""", 0, "names no folder")]   // exit 0 but no folder
    [InlineData("""{ "destination": null, "build": null, "error": "DISM exited with code 2." }""", 1, "DISM exited")]
    [InlineData("""{ "destination": "D:\\b", "build": "1", "error": null }""", 1, "exit code 1")]   // says it worked, exit code says not
    [InlineData(null, 1, "no result")]
    public async Task AnEsdResultThatIsNotASuccessIsAFailure(string? json, int code, string reason)
    {
        var r = await BaseIso.FromEsdAsync(Engine, @"C:\m\w.esd", new string('b', 64), Path.Combine(_root, "b"), new Fake(json, code));
        Assert.False(r.Succeeded);
        Assert.Contains(reason, r.Error);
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
