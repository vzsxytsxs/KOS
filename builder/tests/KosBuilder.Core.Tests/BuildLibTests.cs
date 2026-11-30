using KosBuilder.Core;

namespace KosBuilder.Core.Tests;

/// <summary>
/// L2: image\building\build-lib.ps1 in a real Windows PowerShell, on files in a temp folder: native commands that can't end the build
/// through stderr, the stage marks, and the state a stopped build is resumed from. No image is mounted; the DISM mount id is faked.
/// </summary>
public class BuildLibTests : IDisposable
{
    static readonly Engine Engine = Engine.Find(AppContext.BaseDirectory) ?? throw new InvalidOperationException("image\\building not found.");
    readonly string _root = Directory.CreateTempSubdirectory("kos-lib-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    string Lib => Path.Combine(Engine.Folder, "build-lib.ps1");
    string StateFile => Path.Combine(_root, "state.json");
    string IsoDir => Path.Combine(_root, "base");

    /// <summary>Runs a script that has build-lib.ps1 loaded, a fake mount id ($env:FAKE_MOUNT) and the base folder's paths.</summary>
    async Task<string> Run(string body)
    {
        var file = Path.Combine(_root, $"t-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(file, $$"""
            $ErrorActionPreference = 'Stop'
            . '{{Lib}}'
            $script:MountIdReader = { param($d) $env:FAKE_MOUNT }
            $IsoDir = '{{IsoDir}}'; $MountDir = '{{_root}}\mount'; $OutIso = '{{_root}}\out.iso'; $script:StateFile = '{{StateFile}}'
            {{body}}
            """);
        var r = await new PowerShellRunner().RunAsync(file, [], null, TimeSpan.FromMinutes(2), default);
        return $"exit={r.ExitCode}\n{r.Output}";
    }

    void FakeBase()
    {
        Directory.CreateDirectory(Path.Combine(IsoDir, "sources"));
        File.WriteAllText(Path.Combine(IsoDir, @"sources\install.wim"), "wim");
        File.WriteAllText(Path.Combine(IsoDir, @"sources\boot.wim"), "boot");
    }

    [Fact]
    public async Task StderrOfANativeCommandDoesNotEndARedirectedBuild()
    {
        // As build.ps1 under "*> file": oscdimg's progress on stderr ended the build with an empty ERROR before this.
        var log = Path.Combine(_root, "out.txt");
        var o = await Run($$"""
            & { $c = Invoke-Native cmd.exe @('/c', 'echo progress 1>&2 & echo normal & exit 3'); "code=$c" } *> '{{log}}'
            'reached the end'
            """);
        Assert.Contains("reached the end", o);
        Assert.StartsWith("exit=0", o);
        var text = File.ReadAllText(log);
        Assert.Contains("progress", text);
        Assert.Contains("normal", text);
        Assert.Contains("code=3", text); // the exit code comes back; the caller decides
    }

    [Fact]
    public async Task StagesAreMarkedRecordedAndAFailureStopsTheRecord()
    {
        FakeBase();
        Environment.SetEnvironmentVariable("FAKE_MOUNT", null);
        var o = await Run("""
            $script:State = New-BuildState 't' $IsoDir $MountDir $OutIso @('lockapp')
            Invoke-Stage 'a' { 'running a' }
            try { Invoke-Stage 'b' { throw 'b broke' } } catch { "caught: $($_.Exception.Message)" }
            """);
        Assert.Contains("##kos stage a start", o);
        Assert.Contains("##kos stage a done", o);
        Assert.Contains("##kos stage b start", o);
        Assert.Contains("##kos stage b fail", o);
        Assert.DoesNotContain("##kos stage b done", o);
        Assert.Contains("caught: b broke", o);
        var state = File.ReadAllText(StateFile);
        Assert.Contains("\"a\"", state);
        Assert.DoesNotContain("\"b\"", state);
        Assert.Contains("lockapp", state);
    }

    async Task<string> StopAfterA(string mount = "M1")
    {
        FakeBase();
        Environment.SetEnvironmentVariable("FAKE_MOUNT", mount);
        return await Run("""
            $script:State = New-BuildState 't' $IsoDir $MountDir $OutIso @('lockapp')
            Invoke-Stage 'a' { }
            """);
    }

    [Fact]
    public async Task AResumedBuildSkipsTheFinishedStagesAndRunsTheRest()
    {
        await StopAfterA();
        var o = await Run("""
            $script:State = Resolve-Resume $script:StateFile 't' $IsoDir $MountDir $OutIso @() $false
            "extras: $($State.extras -join ',')"
            Invoke-Stage 'a' { 'ran a again' }
            Invoke-Stage 'b' { 'ran b' }
            """);
        Assert.Contains("##kos stage a skip", o);
        Assert.DoesNotContain("ran a again", o);
        Assert.Contains("ran b", o);
        Assert.Contains("##kos stage b done", o);
        Assert.Contains("extras: lockapp", o); // the stopped build's extras, not new ones
    }

    [Theory]
    [InlineData("$OutIso = $OutIso + '.other'", "outIso")]                                          // another output
    [InlineData("$k = 'r'", "kind")]                                                                  // T stopped, R resumed
    [InlineData("$given = @('winre'); $isGiven = $true", "other extras")]
    [InlineData("Set-Content (Join-Path $IsoDir 'sources\\install.wim') 'changed'", "changed since")] // a file changed by hand
    [InlineData("$env:FAKE_MOUNT = 'M2'", "changed since")]                                           // mounted again: steps never ran on it
    [InlineData("Remove-Item $script:StateFile", "no stopped build")]
    public async Task ResumeIsRefusedWhenTheBuildIsNotTheSame(string change, string reason)
    {
        await StopAfterA();
        var o = await Run($$"""
            $k = 't'; $given = @(); $isGiven = $false
            {{change}}
            try { $null = Resolve-Resume $script:StateFile $k $IsoDir $MountDir $OutIso $given $isGiven; 'RESUMED' } catch { "refused: $($_.Exception.Message)" }
            """);
        Assert.DoesNotContain("RESUMED", o);
        Assert.Contains(reason, o);
    }

    [Fact]
    public async Task TheSameExtrasGivenAgainInAnotherOrderStillResume()
    {
        FakeBase();
        Environment.SetEnvironmentVariable("FAKE_MOUNT", "M1");
        await Run("""
            $script:State = New-BuildState 't' $IsoDir $MountDir $OutIso @('winre', 'lockapp')
            Invoke-Stage 'a' { }
            """);
        var o = await Run("""
            try { $null = Resolve-Resume $script:StateFile 't' $IsoDir $MountDir $OutIso @('lockapp', 'winre') $true; 'RESUMED' } catch { "refused: $($_.Exception.Message)" }
            """);
        Assert.Contains("RESUMED", o);
    }
}
