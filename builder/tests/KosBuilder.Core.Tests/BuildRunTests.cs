using KosBuilder.Core;
using KosToolbox.Core.Execution;

namespace KosBuilder.Core.Tests;

/// <summary>L1: the build's log split by stage and the arguments build.ps1 gets; L2: a fake engine script run through Windows PowerShell.</summary>
public class BuildRunTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("kos-run-").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void SplitsTheOutputByStageAndKeepsEverythingInBuildLog()
    {
        var changes = new List<StageState>();
        using (var log = new BuildLog(Path.Combine(_root, "logs")))
        {
            log.StageChanged += changes.Add;
            foreach (var line in new[] { "before", "##kos stage preflight skip", "##kos stage mount start", "mounting", "##kos stage mount done",
                         "between", "##kos stage install:10-copy-src.ps1 start", "copying", "##kos stage install:10-copy-src.ps1 fail", "after" })
                log.Feed(line);
            Assert.Equal([("preflight", StageStatus.Skipped), ("mount", StageStatus.Done), ("install:10-copy-src.ps1", StageStatus.Failed)],
                log.Stages.Select(s => (s.Id, s.Status)));
        }
        var dir = Path.Combine(_root, "logs");
        var all = File.ReadAllText(Path.Combine(dir, "build.log"));
        foreach (var l in new[] { "before", "mounting", "between", "copying", "after" }) Assert.Contains(l, all);
        Assert.Equal("mounting", File.ReadAllText(Path.Combine(dir, "02-mount.log")).Trim());
        Assert.Equal("copying", File.ReadAllText(Path.Combine(dir, "03-install-10-copy-src.ps1.log")).Trim());
        Assert.Equal(["preflight", "mount", "mount", "install:10-copy-src.ps1", "install:10-copy-src.ps1"], changes.Select(c => c.Id));
        Assert.Equal(StageStatus.Running, changes[1].Status);
    }

    [Theory]
    [InlineData("##kos stage a begin")]   // not one of the four words
    [InlineData("x ##kos stage a start")] // not at the start of the line
    [InlineData("##kos stage  start")]
    public void OnlyExactMarksAreMarks(string line)
    {
        using var log = new BuildLog(Path.Combine(_root, "l"));
        log.Feed(line);
        Assert.Empty(log.Stages);
    }

    [Theory]
    [InlineData(1, "mount", "01-mount.log")]
    [InlineData(12, @"extra:10-edge\..\x", "12-extra-10-edge-..-x.log")] // no folder separators survive
    public void StageFileNamesAreSafe(int n, string id, string expected) => Assert.Equal(expected, BuildLog.FileName(n, id));

    static readonly BuildPaths P = new(@"D:\base", @"D:\m", @"D:\o.iso");

    [Fact]
    public void ANewBuildPassesItsExtrasAndAResumeLetsTheEngineTakeTheStoppedOnes()
    {
        Assert.Equal(["-IsoDir", @"D:\base", "-MountDir", @"D:\m", "-OutIso", @"D:\o.iso", "-Run", "t", "-StateFile", BuildRun.StateFile(P), "-Extras", "winre,lockapp", "-Options", "profile=ask,anticheat=default,defender=removed,utilman=off"],
            BuildRun.Arguments(new BuildRequest(P, false, ["winre", "lockapp"], false)));
        Assert.Equal(["-IsoDir", @"D:\base", "-MountDir", @"D:\m", "-OutIso", @"D:\o.iso", "-Run", "r", "-StateFile", BuildRun.StateFile(P), "-Extras", "", "-Options", "profile=ask,anticheat=default,defender=removed,utilman=off"],
            BuildRun.Arguments(new BuildRequest(P, true, [], false)));
        Assert.Equal(["-IsoDir", @"D:\base", "-MountDir", @"D:\m", "-OutIso", @"D:\o.iso", "-Run", "t", "-StateFile", BuildRun.StateFile(P), "-Resume", "-Options", "profile=ask,anticheat=default,defender=removed,utilman=off"],
            BuildRun.Arguments(new BuildRequest(P, false, ["winre"], true)));
    }

    [Theory]
    [InlineData("WinRE")]
    [InlineData("a,b")]
    [InlineData("")]
    [InlineData("x -Run r")]
    public void AnExtraThatIsNotAKeyIsRefused(string extra) =>
        Assert.Throws<ArgumentException>(() => BuildRun.Arguments(new BuildRequest(P, false, [extra], false)));

    [Fact]
    public void OptionsArePassedAndValuesOutsideTheListsAreRefused()
    {
        Assert.Equal(["-Options", "profile=basic,anticheat=off,defender=disabled,utilman=on"], BuildRun.Arguments(new BuildRequest(P, false, [], false, new BuildOptions("basic", "off", "disabled", "on"))).Skip(12));
        Assert.Throws<ArgumentException>(() => BuildRun.Arguments(new BuildRequest(P, false, [], false, new BuildOptions(Defender: "off"))));
        Assert.Throws<ArgumentException>(() => BuildRun.Arguments(new BuildRequest(P, false, [], false, new BuildOptions(Utilman: "yes"))));
        Assert.Throws<ArgumentException>(() => BuildRun.Arguments(new BuildRequest(P, false, [], false, new BuildOptions("extreme"))));
        Assert.Throws<ArgumentException>(() => BuildRun.Arguments(new BuildRequest(P, false, [], false, new BuildOptions(AntiCheat: "on,profile=advanced"))));
        // A resume passes them too: the engine refuses options that differ from the stopped build's (a state file edited since is refused).
        Assert.Contains("profile=basic,anticheat=default,defender=removed,utilman=off", BuildRun.Arguments(new BuildRequest(P, false, [], true, new BuildOptions("basic"))));
    }

    [Fact]
    public void TheStateFileIsInTheAdminOnlyWorkFolderOnePerSetOfPaths()
    {
        var s = BuildRun.StateFile(P);
        Assert.Equal(Path.Combine(TestFolders.Root, "work"), Path.GetDirectoryName(s));
        Assert.Equal(s, BuildRun.StateFile(new BuildPaths(@"d:\BASE\", @"D:\m", @"D:\o.iso"))); // the same paths written differently
        Assert.NotEqual(s, BuildRun.StateFile(P with { OutIso = @"D:\other.iso" }));
    }

    [Fact]
    public async Task ARealProcessIsLoggedByStageAndItsExitCodeComesBack()
    {
        // A stand-in build.ps1 in its own engine folder: the marks and a failure, as the real one prints them.
        var engine = Directory.CreateDirectory(Path.Combine(_root, "engine")).FullName;
        File.WriteAllText(Path.Combine(engine, "preflight.ps1"), "");
        File.WriteAllText(Path.Combine(engine, "build.ps1"), """
            param($IsoDir, $MountDir, $OutIso, $Run, $Extras, [switch]$Resume)
            Write-Host "##kos stage mount start"; Write-Host "args: $Run $Extras $Resume"; Write-Host "##kos stage mount done"
            Write-Host "##kos stage boot start"; Write-Host 'boot broke'; Write-Host "##kos stage boot fail"
            [Console]::Error.WriteLine('on stderr')
            exit 1
            """);
        var paths = new BuildPaths(Path.Combine(_root, "base"), Path.Combine(_root, "mount"), Path.Combine(_root, "out", "k.iso"));
        var folder = BuildRun.NewLogFolder(paths, new DateTime(2026, 12, 1, 9, 5, 7));
        Assert.Equal(Path.Combine(_root, "out", "kos-build-logs", "20261201-090507"), folder);
        BuildResult result;
        using (var log = new BuildLog(folder))
        {
            result = await BuildRun.RunAsync(new Engine(engine), new BuildRequest(paths, false, ["lockapp"], false), new PowerShellRunner(), log);
            Assert.Equal([("mount", StageStatus.Done), ("boot", StageStatus.Failed)], log.Stages.Select(s => (s.Id, s.Status)));
        }
        Assert.False(result.Succeeded);
        Assert.Equal(1, result.ExitCode);
        Assert.Contains("args: t lockapp False", File.ReadAllText(Path.Combine(folder, "01-mount.log")));
        Assert.Contains("boot broke", File.ReadAllText(Path.Combine(folder, "02-boot.log")));
        // stderr comes on its own pipe, so its order against the marks isn't kept; it always reaches build.log. (The engine sends native
        // output through Invoke-Native, onto stdout, so a stage's own lines stay in its file.)
        var all = File.ReadAllText(Path.Combine(folder, "build.log"));
        Assert.Contains("on stderr", all);
        Assert.Contains("exited with code 1", all);
    }
}
