using KosBuilder.Core;
using KosToolbox.Core.Execution;

namespace KosBuilder.Core.Tests;

/// <summary>L1: the builder's side of the preflight (parsing, the version gate, running the script) with a fake runner.</summary>
public class PreflightTests
{
    const string AllOk = """
        { "checks": [ { "id": "admin", "status": "ok", "detail": "a" }, { "id": "space D:\\", "status": "ok", "detail": "b" } ],
          "build": "26300.9457", "edition": "Professional", "languages": [ "en-US" ] }
        """;

    static readonly IReadOnlyList<ValidatedBuild> List = [new(26300, "Windows 11 26H2", "2026-11-30", "test")];

    [Fact]
    public void ParsesChecksBuildAndEdition()
    {
        var r = PreflightReport.Parse(AllOk);
        Assert.Equal(2, r.Checks.Count);
        Assert.Equal(new PreflightCheck("space D:\\", CheckStatus.Ok, "b"), r.Checks[1]);
        Assert.Equal("26300.9457", r.Build);
        Assert.Equal("Professional", r.Edition);
        Assert.False(r.Failed);
    }

    [Theory]
    [InlineData("fail")]
    [InlineData("OK")] // statuses are exact: anything the builder doesn't know is a failure
    [InlineData("passed")]
    [InlineData("")]
    public void AnUnknownStatusIsAFailureNeverAPass(string status)
    {
        var r = PreflightReport.Parse($$"""{ "checks": [ { "id": "x", "status": "{{status}}", "detail": "" } ], "build": null, "edition": null }""");
        Assert.Equal(CheckStatus.Fail, r.Checks[0].Status);
        Assert.True(r.Failed);
        Assert.Null(r.Build);
    }

    [Fact]
    public void WarnAndSkipDoNotFailTheReport()
    {
        var r = PreflightReport.Parse("""{ "checks": [ { "id": "a", "status": "warn" }, { "id": "b", "status": "skip", "detail": "" } ] }""");
        Assert.False(r.Failed);
    }

    [Fact]
    public void AVerifiedBuildPassesTheGateOnItsBuildNumber()
    {
        var r = PreflightReport.Parse(AllOk).WithGate(List);
        var gate = Assert.Single(r.Checks, c => c.Id == "windows");
        Assert.Equal("windows", gate.Id);
        Assert.Equal(CheckStatus.Ok, gate.Status);
        Assert.Equal(26300, r.Validated?.Build);
    }

    [Theory]
    [InlineData("26100.1742")] // another build
    [InlineData("263000.1")]   // not a prefix match
    [InlineData("2630.1")]
    public void AnotherBuildIsAWarningThatAsksForConfirmation(string build)
    {
        var r = (PreflightReport.Parse(AllOk) with { Build = build }).WithGate(List);
        Assert.Equal(CheckStatus.Warn, Assert.Single(r.Checks, c => c.Id == "windows").Status);
        Assert.True(r.NeedsConfirmation);
        Assert.Null(r.Validated);
        Assert.False(r.Failed);
    }

    [Theory]
    [InlineData("""[ "pt-BR" ]""", true)]
    [InlineData("""[ "de-DE", "en-us" ]""", true)]  // one supported language is enough; case as DISM may write it
    [InlineData("\"en-US\"", true)]                 // Windows PowerShell writes a one-item list as a string
    [InlineData("""[ "de-DE" ]""", false)]
    [InlineData("[]", false)]
    public void LanguagesOutsideEnUsAndPtBrAskForConfirmation(string languages, bool supported)
    {
        var r = PreflightReport.Parse($$"""{ "checks": [], "build": "26300.1", "edition": "Professional", "languages": {{languages}} }""").WithGate(List);
        Assert.Equal(supported, r.LanguageSupported);
        Assert.Equal(supported ? CheckStatus.Ok : CheckStatus.Warn, Assert.Single(r.Checks, c => c.Id == "language").Status);
        Assert.Equal(!supported, r.NeedsConfirmation);
        Assert.False(r.Failed);
    }

    [Theory]
    [InlineData("Core")]
    [InlineData("Enterprise")]
    [InlineData(null)]
    public void AnEditionOtherThanProFails(string? edition)
    {
        var r = (PreflightReport.Parse(AllOk) with { Edition = edition }).WithGate(List);
        Assert.Equal(CheckStatus.Fail, Assert.Single(r.Checks, c => c.Id == "edition").Status);
        Assert.True(r.Failed);
        Assert.False(r.Allows("26300.9457"));
    }

    [Theory]
    [InlineData("26300.9457", true, null, true)]    // verified: nothing to type
    [InlineData("26100.1742", false, null, false)]   // not verified: closed until typed
    [InlineData("26100.1742", false, "26100", false)]
    [InlineData("26100.1742", false, "26100.17420", false)]
    [InlineData("26100.1742", false, " 26100.1742 ", true)] // spaces around are trimmed
    [InlineData("26100.1742", false, "26100.1742", true)]
    public void AnUnverifiedBuildStartsOnlyWithItsBuildNumberTyped(string build, bool verified, string? typed, bool allowed)
    {
        var r = (PreflightReport.Parse(AllOk) with { Build = build }).WithGate(List);
        Assert.Equal(verified, r.Validated is not null);
        Assert.Equal(allowed, r.Allows(typed));
    }

    [Fact]
    public void AFailedReportNeverAllowsABuildWhateverIsTyped()
    {
        var r = PreflightReport.Parse("""{ "checks": [ { "id": "base", "status": "fail" } ], "build": "26100.1", "edition": "Professional", "languages": [ "en-US" ] }""").WithGate(List);
        Assert.False(r.Allows("26100.1"));
        var unread = PreflightReport.Parse("""{ "checks": [], "build": null }""").WithGate(List);
        Assert.False(unread.Allows(null)); // the image wasn't read: never a build
    }

    [Fact]
    public void NoBuildMeansNoGateCheck()
    {
        var r = (PreflightReport.Parse(AllOk) with { Build = null }).WithGate(List);
        Assert.DoesNotContain(r.Checks, c => c.Id == "windows");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-26300.1")]
    [InlineData(" 26300.1")]
    public void AnUnreadableBuildIsNeverValidated(string? build) => Assert.Null(WindowsBuilds.Find(build, List));

    [Fact]
    public void TheEmbeddedListHasTheVerifiedBuild()
    {
        var v = WindowsBuilds.Validated;
        Assert.Contains(v, b => b.Build == 26300);
        Assert.All(v, b => Assert.False(string.IsNullOrWhiteSpace(b.Evidence)));
    }

    sealed class FakeRunner(Func<string, IReadOnlyList<string>, ProcessResult> run) : IScriptRunner
    {
        public List<(string Script, IReadOnlyList<string> Args)> Calls { get; } = [];
        public Task<ProcessResult> RunAsync(string script, IReadOnlyList<string> arguments, Action<string>? onLine, TimeSpan timeout, CancellationToken ct)
        {
            Calls.Add((script, arguments));
            return Task.FromResult(run(script, arguments));
        }
    }

    static string ResultFile(IReadOnlyList<string> args) => args[args.ToList().IndexOf("-ResultFile") + 1];

    [Fact]
    public async Task RunsThePreflightScriptWithThePathsAndReadsItsFile()
    {
        var engine = new Engine(@"C:\eng");
        var paths = new BuildPaths(@"D:\base dir", @"D:\mount", @"D:\out.iso");
        string? file = null;
        var runner = new FakeRunner((_, a) => { file = ResultFile(a); File.WriteAllText(file, AllOk); return new ProcessResult(0, "", false); });
        var r = await PreflightReport.RunAsync(engine, paths, runner);
        var (script, args) = Assert.Single(runner.Calls);
        Assert.Equal(@"C:\eng\preflight.ps1", script);
        Assert.Equal(["-IsoDir", @"D:\base dir", "-MountDir", @"D:\mount", "-OutIso", @"D:\out.iso"], args.Take(6));
        Assert.Equal(26300, r.Validated?.Build);
        Assert.False(File.Exists(file)); // the temp result is removed
    }

    [Fact]
    public async Task AScriptThatWritesNoResultIsAFailedCheckWithItsOutput()
    {
        var runner = new FakeRunner((_, _) => new ProcessResult(1, "line one\nParserError: bad\n", false));
        var r = await PreflightReport.RunAsync(new Engine(@"C:\eng"), BuildPaths.Default, runner);
        var c = Assert.Single(r.Checks);
        Assert.Equal(("preflight", CheckStatus.Fail), (c.Id, c.Status));
        Assert.Contains("ParserError: bad", c.Detail);
        Assert.Contains("1", c.Detail);
        Assert.True(r.Failed);
    }

    [Fact]
    public async Task ATimeoutOrAnUnreadableResultIsAFailure()
    {
        var timeout = await PreflightReport.RunAsync(new Engine(@"C:\eng"), BuildPaths.Default, new FakeRunner((_, _) => new ProcessResult(-1, "", true)));
        Assert.True(timeout.Failed);
        var garbage = await PreflightReport.RunAsync(new Engine(@"C:\eng"), BuildPaths.Default,
            new FakeRunner((_, a) => { File.WriteAllText(ResultFile(a), "{ not json"); return new ProcessResult(0, "", false); }));
        Assert.True(garbage.Failed);
        var noChecks = await PreflightReport.RunAsync(new Engine(@"C:\eng"), BuildPaths.Default,
            new FakeRunner((_, a) => { File.WriteAllText(ResultFile(a), "{ }"); return new ProcessResult(0, "", false); }));
        Assert.True(noChecks.Failed);
    }

    [Theory]
    [InlineData(@"C:\base", @"C:\base")]
    [InlineData(@"C:\base\", @"C:\base\")]
    [InlineData(@"C:\my base", "\"C:\\my base\"")]
    [InlineData(@"C:\my base\", "\"C:\\my base\\\\\"")] // the backslash before the closing quote is doubled
    [InlineData("", "\"\"")]
    public void QuotesArgumentsAsWindowsSplitsThem(string argument, string expected) => Assert.Equal(expected, PowerShellRunner.Quote(argument));

    [Fact]
    public void ARefusesAQuoteInsideAnArgument() => Assert.Throws<ArgumentException>(() => PowerShellRunner.Quote("a\"b"));

    [Fact]
    public void TheCommandLineRunsTheScriptWithoutProfileOrPrompts() =>
        Assert.Equal(@"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File C:\e\preflight.ps1 -IsoDir ""D:\a b""",
            PowerShellRunner.CommandLine(@"C:\e\preflight.ps1", ["-IsoDir", @"D:\a b"]));

    [Theory]
    [InlineData(@"D:\base", @"D:\m", @"D:\o.iso", null)]
    [InlineData(@"D:\base", @"D:\m", @"D:\o.ISO", null)]
    [InlineData("", @"D:\m", @"D:\o.iso", "empty")]
    [InlineData(@"base", @"D:\m", @"D:\o.iso", "full path")]       // relative
    [InlineData(@"D:base", @"D:\m", @"D:\o.iso", "full path")]     // drive-relative
    [InlineData(@"D:\base", "D:\\m\"x", @"D:\o.iso", "full path")] // a quote
    [InlineData(@"D:\base", @"D:\m*", @"D:\o.iso", "full path")]
    [InlineData(@"D:\base", @"D:\m", @"D:\o.img", ".iso")]
    public void PathsAreCheckedBeforeTheEngineRuns(string iso, string mount, string outIso, string? problem)
    {
        var p = new BuildPaths(iso, mount, outIso).Problem();
        if (problem is null) Assert.Null(p);
        else Assert.Contains(problem, p);
    }

    [Fact]
    public async Task BadPathsNeverReachTheRunner()
    {
        var runner = new FakeRunner((_, _) => throw new InvalidOperationException("ran"));
        var r = await PreflightReport.RunAsync(new Engine(@"C:\eng"), new BuildPaths("relative", @"D:\m", @"D:\o.iso"), runner);
        Assert.Empty(runner.Calls);
        Assert.Equal(("paths", CheckStatus.Fail), (r.Checks[0].Id, r.Checks[0].Status));
    }

    [Fact]
    public async Task WindowsPowerShellGetsOnlyItsOwnModulesEvenFromPowerShell7()
    {
        // As on CI: the parent's PSModulePath lists PowerShell 7's modules first. The runner must not pass that on.
        var old = Environment.GetEnvironmentVariable("PSModulePath");
        var script = Path.Combine(Path.GetTempPath(), $"kos-psmod-{Guid.NewGuid():N}.ps1");
        try
        {
            Environment.SetEnvironmentVariable("PSModulePath", @"C:\Program Files\PowerShell\7\Modules;" + old);
            File.WriteAllText(script, "$env:PSModulePath; (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.Length");
            var r = await new PowerShellRunner().RunAsync(script, [], null, TimeSpan.FromMinutes(1), default);
            Assert.DoesNotContain(@"PowerShell\7", r.Output);
            Assert.Contains("64", r.Output);
            Assert.Equal(0, r.ExitCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PSModulePath", old);
            File.Delete(script);
        }
    }

    [Fact]
    public void TheExtrasAreTheEnginesOwnStepsPlusEsd()
    {
        // The real engine: its extras folder, the key without the number, the first line as the text.
        var engine = Engine.Find(AppContext.BaseDirectory)!;
        var extras = engine.Extras();
        Assert.Equal(["edge-webview2", "winre", "lockapp", "winsxs", "esd"], extras.Select(e => e.Key));
        Assert.All(extras, e => Assert.False(e.Text.StartsWith('#') || e.Text.StartsWith('﻿') || e.Text.Length < 10, e.Text));
        Assert.StartsWith("Removes the lock screen", extras.Single(e => e.Key == "lockapp").Text);
        Assert.Equal(["esd"], new Engine(Path.Combine(Path.GetTempPath(), "no-engine-here")).Extras().Select(e => e.Key));
    }

    [Fact]
    public void FindsTheEngineInACheckoutFromAnyFolderBelowItsBuilderFolder()
    {
        var root = Directory.CreateTempSubdirectory("kos-engine-").FullName;
        try
        {
            var building = Directory.CreateDirectory(Path.Combine(root, "image", "building")).FullName;
            var deep = Directory.CreateDirectory(Path.Combine(root, "builder", "src", "KosBuilder", "bin")).FullName;
            Assert.Null(Engine.Find(deep));
            File.WriteAllText(Path.Combine(building, "build.ps1"), "");
            Assert.Null(Engine.Find(deep)); // both scripts are needed
            File.WriteAllText(Path.Combine(building, "preflight.ps1"), "");
            Assert.Equal(building, Engine.Find(deep)?.Folder);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void AnEngineNextToTheApp_IsUsedOnlyWhenTheAdministratorsOwnIt_WithNoFallback()
    {
        var root = Directory.CreateTempSubdirectory("kos-engine-").FullName;
        try
        {
            var building = Directory.CreateDirectory(Path.Combine(root, "image", "building")).FullName;
            File.WriteAllText(Path.Combine(building, "build.ps1"), "");
            File.WriteAllText(Path.Combine(building, "preflight.ps1"), "");
            var app = Directory.CreateDirectory(Path.Combine(root, "builder", "publish", "win-x64")).FullName;
            var near = Directory.CreateDirectory(Path.Combine(app, "engine")).FullName;
            File.WriteAllText(Path.Combine(near, "build.ps1"), "");
            File.WriteAllText(Path.Combine(near, "preflight.ps1"), "");
            Assert.Equal(near, Engine.Find(app, _ => null)?.Folder); // owned by the Administrators: it wins over the checkout above it
            foreach (var userOwned in new[] { near, Path.Combine(near, "build.ps1"), Path.Combine(near, "preflight.ps1") })
                Assert.Null(Engine.Find(app, p => p == userOwned ? "owned by a user" : null)); // refused, and the checkout isn't used instead
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void AnEnginePlantedAboveAnAppOutsideACheckout_IsNeverUsed()
    {
        var root = Directory.CreateTempSubdirectory("kos-engine-").FullName;
        try
        {
            // What a standard user can create at a drive root: engine\ and image\building with both scripts.
            foreach (var planted in new[] { Path.Combine(root, "engine"), Path.Combine(root, "image", "building") })
            {
                Directory.CreateDirectory(planted);
                File.WriteAllText(Path.Combine(planted, "build.ps1"), "");
                File.WriteAllText(Path.Combine(planted, "preflight.ps1"), "");
            }
            // An installed Builder: Program Files\KOS\builder (its own folder is named builder, but its parent has no image\building).
            var installed = Directory.CreateDirectory(Path.Combine(root, "Program Files", "KOS", "builder")).FullName;
            Assert.Null(Engine.Find(installed, _ => null));
            Assert.Null(Engine.Find(Directory.CreateDirectory(Path.Combine(root, "apps", "KosBuilder")).FullName, _ => null));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    static string Scripts(string dir, params string[] more)
    {
        Directory.CreateDirectory(dir);
        foreach (var f in new[] { "build.ps1", "preflight.ps1" }.Concat(more))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, f))!);
            File.WriteAllText(Path.Combine(dir, f), "");
        }
        return dir;
    }

    [Fact]
    public void AnEngineNextToTheApp_IsRefusedWhenAnyFileInItsTreeIsNotTrusted()
    {
        // build.ps1 dot-sources build-lib.ps1 and runs every step: one of those a user can change is as bad as build.ps1 itself.
        var root = Directory.CreateTempSubdirectory("kos-engine-").FullName;
        try
        {
            var app = Directory.CreateDirectory(Path.Combine(root, "app")).FullName;
            var near = Scripts(Path.Combine(app, "engine"), "build-lib.ps1", @"steps\install\01-a.ps1", @"steps\extras\02-b.ps1");
            Assert.Equal(near, Engine.Find(app, _ => null)?.Folder);
            foreach (var weak in new[] { "build-lib.ps1", @"steps\install\01-a.ps1", @"steps\extras\02-b.ps1", @"steps\install", "steps" })
                Assert.Null(Engine.Find(app, p => p == Path.Combine(near, weak) ? "a user can write it" : null));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void TheRealCheck_RefusesAUserOwnedEngineNextToTheApp_AndAcceptsWindowsOwnFiles()
    {
        // No injected check: the default AdminFolder.TrustProblem the app uses. The test runs as the user, who owns the temp folder.
        var root = Directory.CreateTempSubdirectory("kos-engine-").FullName;
        try
        {
            var app = Directory.CreateDirectory(Path.Combine(root, "app")).FullName;
            Scripts(Path.Combine(app, "engine"));
            Assert.Null(Engine.Find(app));
            Assert.NotNull(KosToolbox.Core.Persistence.AdminFolder.TrustProblem(Path.Combine(app, "engine", "build.ps1")));
            Assert.Null(KosToolbox.Core.Persistence.AdminFolder.TrustProblem(Path.Combine(Environment.SystemDirectory, "kernel32.dll")));
            Assert.Null(KosToolbox.Core.Persistence.AdminFolder.TrustProblem(Environment.SystemDirectory));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    static bool Elevated => new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

    [Fact]
    public void TheRealCheck_RefusesAnAdminOwnedFileThatUsersCanWrite()
    {
        // Owned by the Administrators is not enough: an ACL that lets Users write would let them change the script later.
        if (!Elevated) return; // a standard user can't give a file to the Administrators (CI and the elevated suite run it)
        var root = Directory.CreateTempSubdirectory("kos-engine-").FullName;
        try
        {
            var file = Path.Combine(root, "build.ps1");
            File.WriteAllText(file, "");
            var admins = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid, null);
            var users = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinUsersSid, null);
            var acl = new System.Security.AccessControl.FileSecurity();
            acl.SetOwner(admins);
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(admins, System.Security.AccessControl.FileSystemRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
            acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(users, System.Security.AccessControl.FileSystemRights.ReadAndExecute, System.Security.AccessControl.AccessControlType.Allow));
            new FileInfo(file).SetAccessControl(acl);
            Assert.Null(KosToolbox.Core.Persistence.AdminFolder.TrustProblem(file));
            acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(users, System.Security.AccessControl.FileSystemRights.Modify, System.Security.AccessControl.AccessControlType.Allow));
            new FileInfo(file).SetAccessControl(acl);
            Assert.Contains("can write", KosToolbox.Core.Persistence.AdminFolder.TrustProblem(file));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void ALinkInsideTheEngine_IsRefused()
    {
        var root = Directory.CreateTempSubdirectory("kos-engine-").FullName;
        var elsewhere = Directory.CreateTempSubdirectory("kos-elsewhere-").FullName;
        try
        {
            var app = Directory.CreateDirectory(Path.Combine(root, "app")).FullName;
            var near = Scripts(Path.Combine(app, "engine"));
            Directory.CreateDirectory(Path.Combine(near, "steps"));
            var link = Path.Combine(near, "steps", "install");
            var mk = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{elsewhere}\"") { UseShellExecute = false, CreateNoWindow = true })!;
            mk.WaitForExit();
            Assert.True(KosToolbox.Core.Persistence.AdminFolder.IsLink(link), "the junction was not made");
            // Everything else trusted: only the link check refuses it.
            Assert.Null(Engine.Find(app, p => KosToolbox.Core.Persistence.AdminFolder.IsLink(p) ? "a link" : null));
        }
        finally
        {
            var link = Path.Combine(root, "app", "engine", "steps", "install");
            if (Directory.Exists(link)) Directory.Delete(link); // the junction alone, not what it points to
            Directory.Delete(root, recursive: true);
            Directory.Delete(elsewhere, recursive: true);
        }
    }

    [Fact]
    public void OnlyTheNearestBuilderFolder_MarksTheCheckout()
    {
        var root = Directory.CreateTempSubdirectory("kos-engine-").FullName;
        try
        {
            Scripts(Path.Combine(root, "image", "building"));
            // An app in <root>\builder\tools\builder: its nearest builder folder's parent (<root>\builder\tools) has no engine.
            var app = Directory.CreateDirectory(Path.Combine(root, "builder", "tools", "builder", "bin")).FullName;
            Assert.Null(Engine.Find(app, _ => "not trusted"));
            Assert.Null(Engine.Find(app, _ => null));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void ACheckoutEngine_MustBeTrustedWhenTheAppIs()
    {
        // An admin locks D:\Tools\builder; a user creates D:\Tools\image\building next to it.
        var root = Directory.CreateTempSubdirectory("kos-engine-").FullName;
        try
        {
            var building = Scripts(Path.Combine(root, "image", "building"));
            var app = Directory.CreateDirectory(Path.Combine(root, "builder")).FullName;
            Assert.Null(Engine.Find(app, p => p.StartsWith(building) ? "owned by a user" : null)); // trusted app, untrusted engine
            Assert.Equal(building, Engine.Find(app, _ => null)?.Folder);                          // both trusted
            Assert.Equal(building, Engine.Find(app, p => p == app ? "owned by a user" : null)?.Folder); // a developer's checkout
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
