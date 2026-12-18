using KosToolbox.Core.Execution;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

[CollectionDefinition(nameof(TrustedInstallerSuperUserTests), DisableParallelization = true)]
public sealed class TrustedInstallerCollection;

/// <summary>
/// The Toolbox's TrustedInstaller commands go through superUser: the command line superUser gets (/ws = wait in the same console and return the
/// command's exit code; the target by its full path in quotes, so it is never read as an option nor found through PATH), an exit code other than 0 is
/// an error that names the command (superUser's own failures and a timeout too), a missing superUser says to run KOS Setup and runs nothing, and the
/// read-back after the command only checks (no waiting for a value to appear). superUser itself is replaced by <see cref="TrustedInstaller.Runner"/>.
/// </summary>
[Collection(nameof(TrustedInstallerSuperUserTests))]
public sealed class TrustedInstallerSuperUserTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-ti-test-" + Guid.NewGuid().ToString("N"));
    readonly string _exe0 = TrustedInstaller.Exe;
    readonly Func<string, string, TimeSpan, ProcessResult> _runner0 = TrustedInstaller.Runner;
    readonly List<(string File, string Args, TimeSpan Timeout)> _calls = [];

    public TrustedInstallerSuperUserTests()
    {
        Directory.CreateDirectory(_dir);
        TrustedInstaller.Exe = Path.Combine(_dir, "superUser64.exe");
        File.WriteAllBytes(TrustedInstaller.Exe, []);
    }

    public void Dispose()
    {
        TrustedInstaller.Exe = _exe0;
        TrustedInstaller.Runner = _runner0;
        try { Directory.Delete(_dir, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // a test folder in %TEMP%: a leftover is harmless
    }

    void Answer(int exitCode, bool timedOut = false, string output = "", Action? effect = null) => TrustedInstaller.Runner = (file, args, timeout) =>
    {
        _calls.Add((file, args, timeout));
        effect?.Invoke();
        return new ProcessResult(exitCode, output, timedOut);
    };

    static string Sys(string exe) => Path.Combine(Environment.SystemDirectory, exe);

    [Fact]
    public void TheCommandLineWaitsSharesTheConsoleAndNamesTheTargetByItsQuotedFullPath()
    {
        Assert.Equal($"/ws {Sys("reg.exe")} add x", TrustedInstaller.Arguments(Sys("reg.exe"), "add x"));
        Assert.Equal(@"/ws ""C:\Program Files\x y\t.exe"" a ""b c""", TrustedInstaller.Arguments(@"C:\Program Files\x y\t.exe", @"a ""b c"""));
        Assert.Equal(@"/ws C:\t.exe", TrustedInstaller.Arguments(@"C:\t.exe", ""));
        // superUser reads a first token starting with / or - as its own option; a bare name would be looked up through PATH and the current folder.
        foreach (var bad in new[] { "/h", "-w", "reg.exe", @"system32\reg.exe", @"\reg.exe", @"C:reg.exe", @"C:\a""b.exe", "" })
            Assert.Throws<ArgumentException>(() => TrustedInstaller.Arguments(bad, "x"));
    }

    [Fact]
    public void EveryCommandRunsSuperUserWithTheWaitAndItsExitCodeIsChecked()
    {
        var file = Path.Combine(_dir, "victim.txt");
        File.WriteAllText(file, "x");
        Answer(0, effect: () => File.Delete(file));
        TrustedInstaller.DeletePath(file, folder: false);
        Assert.False(TrustedInstaller.SetServiceStart("no-such-service-kos", 4)); // ran (exit 0), read back: no such service
        Assert.False(TrustedInstaller.SetTaskEnabled(@"\Microsoft\Windows\WaaSMedic\X", true, () => false));
        Assert.Equal(3, _calls.Count);
        Assert.All(_calls, c => Assert.Equal(TrustedInstaller.Exe, c.File));
        Assert.All(_calls, c => Assert.StartsWith("/ws ", c.Args));
        Assert.Equal($@"/ws {Sys("cmd.exe")} /d /c del /f /q ""{file}""", _calls[0].Args);
        Assert.Equal($"/ws {Sys("sc.exe")} config no-such-service-kos start= disabled", _calls[1].Args);
        Assert.Equal($@"/ws {Sys("schtasks.exe")} /change /tn \Microsoft\Windows\WaaSMedic\X /enable", _calls[2].Args);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(-1)]
    public void ANonZeroExitCodeIsAnErrorThatNamesTheCommand(int code)
    {
        Answer(code, output: "ERROR: Access is denied.");
        var ex = Assert.Throws<TrustedInstallerException>(() => TrustedInstaller.SetServiceStart("DoSvc", 4));
        Assert.Equal(code, ex.ExitCode);
        Assert.Equal(Txt.TrustedInstallerFailed("sc.exe config DoSvc start= disabled", code), ex.Message);
        Assert.Contains("sc.exe config DoSvc start= disabled", ex.Message);
        Assert.Contains(code.ToString(), ex.Message);
        Assert.Single(_calls); // one run, no retry loop
    }

    [Fact]
    public void SuperUsersOwnFailuresAndATimeoutAreErrorsToo()
    {
        Answer(-1000004);
        var ex = Assert.Throws<TrustedInstallerException>(() => TrustedInstaller.RegDeleteKey(@"SOFTWARE\KosTestNoSuchKey"));
        Assert.Equal(Txt.SuperUserCouldNotRun(@"reg.exe delete HKLM\SOFTWARE\KosTestNoSuchKey /f", -1000004), ex.Message);
        Assert.True(TrustedInstaller.SuperUserFailed(-1000001) && TrustedInstaller.SuperUserFailed(-1000006));
        Assert.False(TrustedInstaller.SuperUserFailed(-1000000) || TrustedInstaller.SuperUserFailed(-1000007) || TrustedInstaller.SuperUserFailed(-1) || TrustedInstaller.SuperUserFailed(1));

        Answer(-1, timedOut: true);
        ex = Assert.Throws<TrustedInstallerException>(() => TrustedInstaller.DeletePath(Path.Combine(_dir, "big"), folder: true));
        Assert.Equal(Txt.TrustedInstallerTimedOut($@"cmd.exe /d /c rmdir /s /q ""{Path.Combine(_dir, "big")}""", 300), ex.Message);
        Assert.Equal(TimeSpan.FromMinutes(5), _calls[^1].Timeout); // a big folder (Edge) gets minutes, not the 20 s default
    }

    [Fact]
    public void WithoutSuperUserNothingRunsAndTheErrorSaysToRunKosSetup()
    {
        File.Delete(TrustedInstaller.Exe);
        Answer(0);
        Assert.Equal(Txt.SuperUserMissing(TrustedInstaller.Exe), TrustedInstaller.Problem);
        Assert.False(TrustedInstaller.Available);
        var ex = Assert.Throws<UnauthorizedAccessException>(() => TrustedInstaller.RegDeleteKey(@"SOFTWARE\KosTestNoSuchKey"));
        Assert.Equal(Txt.SuperUserMissing(TrustedInstaller.Exe), ex.Message);
        Assert.Throws<UnauthorizedAccessException>(() => TrustedInstaller.SetServiceStart("DoSvc", 4));
        Assert.Empty(_calls); // never another program in its place
        Assert.Contains("KOS Setup", ex.Message);
    }

    [Fact]
    public void TheReadBackOnlyChecks_ADeleteThatLeftTheFileIsAnError()
    {
        var file = Path.Combine(_dir, "in-use.txt");
        File.WriteAllText(file, "x");
        Answer(0); // del ends with 0 even when it couldn't delete
        var started = DateTime.UtcNow;
        Assert.Throws<IOException>(() => TrustedInstaller.DeletePath(file, folder: false));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(2), "the read-back waited instead of checking once");
        Assert.Single(_calls);
    }

    [Fact]
    public void TheSourceNoLongerWaitsForAValueToAppearNorNamesPowerRun()
    {
        var source = File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "..", "toolbox", "src", "KosToolbox.Core", "Settings", "TrustedInstaller.cs"));
        Assert.DoesNotContain("Thread.Sleep", source);
        Assert.DoesNotContain("PowerRun.exe", source);
        Assert.DoesNotContain("/SW:0", source);
    }
}
