using KosBuilder.Core;

namespace KosBuilder.Core.Tests;

/// <summary>
/// L2: the real image\building\preflight.ps1 against folders laid out in a temp folder. It only reads; the image checks
/// (boot.wim, install.wim) need administrator and real images, so here they are only required not to pass on fake files.
/// </summary>
public class PreflightScriptTests
{
    static readonly Engine Engine = Engine.Find(AppContext.BaseDirectory, _ => "the test checkout") ?? throw new InvalidOperationException("image\\building not found above the test folder.");

    static async Task<PreflightReport> Run(BuildPaths paths, params string[] extra)
    {
        var file = Path.Combine(Path.GetTempPath(), $"kos-preflight-test-{Guid.NewGuid():N}.json");
        try
        {
            var r = await new PowerShellRunner().RunAsync(Engine.PreflightScript,
                ["-IsoDir", paths.IsoDir, "-MountDir", paths.MountDir, "-OutIso", paths.OutIso, "-ResultFile", file, .. extra],
                null, TimeSpan.FromMinutes(5), default);
            Assert.True(File.Exists(file), $"preflight.ps1 wrote no result (exit {r.ExitCode}): {r.Output}");
            return PreflightReport.Parse(File.ReadAllText(file));
        }
        finally { File.Delete(file); }
    }

    static bool Elevated => new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

    static CheckStatus StatusOf(PreflightReport r, string id) => Assert.Single(r.Checks, c => c.Id == id).Status;

    static string FakeBase(string root, bool complete)
    {
        var dir = Path.Combine(root, "base");
        foreach (var f in complete ? new[] { @"sources\install.wim", @"sources\boot.wim", @"boot\etfsboot.com", @"efi\microsoft\boot\efisys.bin" } : [@"sources\boot.wim"])
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, f))!);
            File.WriteAllBytes(Path.Combine(dir, f), new byte[16]);
        }
        return dir;
    }

    [Fact]
    public async Task AMissingBaseFolderFailsAndSaysWhich()
    {
        var root = Directory.CreateTempSubdirectory("kos-pre-").FullName;
        try
        {
            var missing = Path.Combine(root, "nothing here");
            var r = await Run(new BuildPaths(missing, Path.Combine(root, "mount"), Path.Combine(root, "out.iso")));
            Assert.Equal(CheckStatus.Fail, StatusOf(r, "base"));
            Assert.Contains(missing, Assert.Single(r.Checks, c => c.Id == "base").Detail);
            Assert.Equal(CheckStatus.Skip, StatusOf(r, "image"));
            Assert.True(r.Failed);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task AnIncompleteBaseFolderListsWhatIsMissing()
    {
        var root = Directory.CreateTempSubdirectory("kos-pre-").FullName;
        try
        {
            var r = await Run(new BuildPaths(FakeBase(root, complete: false), Path.Combine(root, "mount"), Path.Combine(root, "out.iso")));
            var detail = Assert.Single(r.Checks, c => c.Id == "base" && c.Status == CheckStatus.Fail).Detail;
            Assert.Contains(@"sources\install.wim", detail);
            Assert.Contains(@"boot\etfsboot.com", detail);
            Assert.Contains(@"efi\microsoft\boot\efisys.bin", detail);
            Assert.DoesNotContain(@"sources\boot.wim", detail);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task ACompleteBaseFolderPassesButFakeImagesNeverDo()
    {
        var root = Directory.CreateTempSubdirectory("kos-pre-").FullName;
        try
        {
            var r = await Run(new BuildPaths(FakeBase(root, complete: true), Path.Combine(root, "mount"), Path.Combine(root, "out.iso")));
            Assert.Equal(CheckStatus.Ok, StatusOf(r, "base"));
            Assert.Equal(CheckStatus.Ok, StatusOf(r, "dism"));
            // Administrator reads the 16-byte files and fails; a standard user skips (and fails on "admin").
            Assert.NotEqual(CheckStatus.Ok, StatusOf(r, "image"));
            Assert.NotEqual(CheckStatus.Ok, StatusOf(r, "boot-2023"));
            Assert.Null(r.Build);
            Assert.True(r.Failed);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task AWholeBuildStopsAtPreflightBeforeAnythingIsMounted()
    {
        var root = Directory.CreateTempSubdirectory("kos-pre-").FullName;
        try
        {
            var mount = Path.Combine(root, "mount");
            var r = await new PowerShellRunner().RunAsync(Engine.BuildScript,
                ["-IsoDir", Path.Combine(root, "no base"), "-MountDir", mount, "-OutIso", Path.Combine(root, "out.iso"), "-Run", "t", "-Extras", "lockapp"],
                null, TimeSpan.FromMinutes(5), default);
            Assert.Equal(1, r.ExitCode);
            // As administrator the build reaches preflight and stops there, with "base" among the failed checks (others, such as oscdimg on a
            // PC without the ADK, may fail too); a standard user is stopped even earlier (DISM needs administrator).
            var stoppedAtPreflight = System.Text.RegularExpressions.Regex.IsMatch(r.Output, @"Preflight failed: ([\w:\\ -]+, )*base[,.]");
            Assert.True(stoppedAtPreflight || (!Elevated && r.Output.Contains("DISM needs administrator")), r.Output);
            if (Elevated) Assert.True(stoppedAtPreflight, r.Output);
            Assert.False(Directory.Exists(mount));
            Assert.DoesNotContain("Mount-Wim", r.Output);
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(false, true, "Only sources\\install.esd")]  // DISM cannot mount an ESD for editing
    [InlineData(true, true, "Both sources\\install.wim and sources\\install.esd")] // the export at the end would refuse
    public async Task ABaseTheBuildCannotUseFails(bool wim, bool esd, string why)
    {
        var root = Directory.CreateTempSubdirectory("kos-pre-").FullName;
        try
        {
            var dir = FakeBase(root, complete: true);
            if (!wim) File.Delete(Path.Combine(dir, @"sources\install.wim"));
            if (esd) File.WriteAllBytes(Path.Combine(dir, @"sources\install.esd"), new byte[16]);
            var r = await Run(new BuildPaths(dir, Path.Combine(root, "mount"), Path.Combine(root, "out.iso")));
            var check = Assert.Single(r.Checks, c => c.Id == "base");
            Assert.Equal(CheckStatus.Fail, check.Status);
            Assert.Contains(why, check.Detail);
            Assert.Equal(CheckStatus.Skip, StatusOf(r, "image")); // the image is not read either
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task TheMountFolderIsCheckedForAnotherImageWhenElevated()
    {
        var root = Directory.CreateTempSubdirectory("kos-pre-").FullName;
        try
        {
            var r = await Run(new BuildPaths(FakeBase(root, true), Path.Combine(root, "mount"), Path.Combine(root, "out.iso")));
            // Nothing is ever mounted at a new temp folder: ok as administrator (the mounted images were read), skipped otherwise.
            Assert.Equal(Elevated ? CheckStatus.Ok : CheckStatus.Skip, StatusOf(r, "mount"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task AMissingOscdimgFails()
    {
        var root = Directory.CreateTempSubdirectory("kos-pre-").FullName;
        try
        {
            var r = await Run(new BuildPaths(FakeBase(root, true), Path.Combine(root, "mount"), Path.Combine(root, "out.iso")), "-Oscdimg", Path.Combine(root, "no-oscdimg.exe"));
            Assert.Equal(CheckStatus.Fail, StatusOf(r, "oscdimg"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task NotEnoughFreeSpaceFailsOnThatDrive()
    {
        var root = Directory.CreateTempSubdirectory("kos-pre-").FullName;
        try
        {
            var paths = new BuildPaths(FakeBase(root, true), Path.Combine(root, "mount"), Path.Combine(root, "out.iso"));
            var drive = Path.GetPathRoot(root)!;
            var plenty = await Run(paths, "-MountSpaceGB", "0.001");
            Assert.Equal(CheckStatus.Ok, StatusOf(plenty, "space " + drive));
            var tooMuch = await Run(paths, "-MountSpaceGB", "100000000");
            var space = Assert.Single(tooMuch.Checks, c => c.Id == "space " + drive);
            Assert.Equal(CheckStatus.Fail, space.Status);
            Assert.Contains("mount", space.Detail);
            Assert.Contains("ISO", space.Detail);
        }
        finally { Directory.Delete(root, true); }
    }
}
