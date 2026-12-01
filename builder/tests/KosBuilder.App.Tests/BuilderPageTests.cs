using System.IO;
using System.Net.Http;
using KosBuilder.Core;
using KosBuilderApp;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Text;

namespace KosBuilder.App.Tests;

public class BuilderPageTests
{
    sealed class FakeRunner(string? json) : IScriptRunner
    {
        public IReadOnlyList<string>? Args { get; private set; }
        public Task<ProcessResult> RunAsync(string script, IReadOnlyList<string> arguments, Action<string>? onLine, TimeSpan timeout, CancellationToken ct)
        {
            Args = arguments;
            if (json is not null) File.WriteAllText(arguments[arguments.ToList().IndexOf("-ResultFile") + 1], json);
            return Task.FromResult(new ProcessResult(json is null ? 1 : 0, "boom", false));
        }
    }

    const string Ok = """{ "checks": [ { "id": "admin", "status": "ok", "detail": "" } ], "build": "26300.1", "edition": "Professional", "languages": "en-US" }""";
    const string Bad = """{ "checks": [ { "id": "oscdimg", "status": "fail", "detail": "missing" } ], "build": null, "edition": null }""";

    [Fact]
    public async Task APassingPreflightListsTheChecksWithTheVersionGate()
    {
        var runner = new FakeRunner(Ok);
        var page = new BuilderPageViewModel(new Engine(@"C:\eng"), runner) { IsoDir = @"  D:\base  " };
        await page.RunPreflightAsync();
        Assert.Equal(@"D:\base", runner.Args![1]); // trimmed
        Assert.Equal(["admin", "windows", "edition", "language"], page.Report!.Checks.Select(c => c.Id));
        Assert.Equal([Txt.BuilderCheckAdmin, Txt.BuilderCheckWindows, Txt.BuilderCheckEdition, Txt.BuilderCheckLanguage], page.Checks.Select(c => c.Label));
        Assert.False(page.Failed);
        Assert.Equal(Txt.BuilderPreflightOk, page.Summary);
        Assert.False(page.Running);
    }

    [Fact]
    public async Task AFailedCheckMarksThePageFailed()
    {
        var page = new BuilderPageViewModel(new Engine(@"C:\eng"), new FakeRunner(Bad));
        await page.RunPreflightAsync();
        var row = Assert.Single(page.Checks);
        Assert.True(row.IsFail);
        Assert.Equal(Txt.BuilderCheckOscdimg, row.Label);
        Assert.True(page.Failed);
        Assert.Equal(Txt.BuilderPreflightFailed, page.Summary);
    }

    [Fact]
    public async Task AScriptThatWritesNothingIsAFailureNotAPass()
    {
        var page = new BuilderPageViewModel(new Engine(@"C:\eng"), new FakeRunner(null));
        await page.RunPreflightAsync();
        Assert.True(page.Failed);
        Assert.Contains("boom", Assert.Single(page.Checks).Detail);
    }

    [Fact]
    public async Task APathWithAQuoteIsRefusedBeforeAnythingRuns()
    {
        var runner = new FakeRunner(Ok);
        var page = new BuilderPageViewModel(new Engine(@"C:\eng"), runner) { OutIso = "D:\\a\"b.iso" };
        await page.RunPreflightAsync();
        Assert.True(page.Failed);
        Assert.Null(runner.Args); // the engine never ran
        Assert.Equal(Txt.BuilderCheckPaths, Assert.Single(page.Checks).Label);
    }

    /// <summary>The preflight writes its result; a build prints these lines and returns this code.</summary>
    sealed class BuildRunner(string preflight, string[] buildLines, int buildCode) : IScriptRunner
    {
        public List<IReadOnlyList<string>> Builds { get; } = [];
        public Task<ProcessResult> RunAsync(string script, IReadOnlyList<string> arguments, Action<string>? onLine, TimeSpan timeout, CancellationToken ct)
        {
            if (script.EndsWith("esd-to-base.ps1"))
            {
                var dest = arguments[arguments.ToList().IndexOf("-Destination") + 1];
                File.WriteAllText(arguments[arguments.ToList().IndexOf("-ResultFile") + 1],
                    $$"""{ "destination": {{System.Text.Json.JsonSerializer.Serialize(dest)}}, "build": "26200.6584", "error": null }""");
                return Task.FromResult(new ProcessResult(0, "", false));
            }
            if (script.EndsWith("prepare-base.ps1"))
            {
                var dest = arguments[arguments.ToList().IndexOf("-Destination") + 1];
                File.WriteAllText(arguments[arguments.ToList().IndexOf("-ResultFile") + 1],
                    $$"""{ "sha256": "{{new string('a', 64)}}", "destination": {{System.Text.Json.JsonSerializer.Serialize(dest)}}, "files": 12, "error": null }""");
                return Task.FromResult(new ProcessResult(0, "", false));
            }
            if (script.EndsWith("preflight.ps1"))
            {
                File.WriteAllText(arguments[arguments.ToList().IndexOf("-ResultFile") + 1], preflight);
                return Task.FromResult(new ProcessResult(0, "", false));
            }
            Builds.Add(arguments);
            foreach (var l in buildLines) onLine?.Invoke(l);
            return Task.FromResult(new ProcessResult(buildCode, "", false));
        }
    }

    static BuilderPageViewModel Page(IScriptRunner runner, string root) =>
        new(new Engine(@"C:\eng"), runner, () => new DateTime(2026, 12, 1), a => a())
        { IsoDir = Path.Combine(root, "base"), MountDir = Path.Combine(root, "mount"), OutIso = Path.Combine(root, "k.iso") };

    [Fact]
    public async Task ABuildStartsOnlyAfterAPassingCheckOfAVerifiedBuildAndShowsItsStages()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var runner = new BuildRunner(Ok, ["##kos stage mount start", "x", "##kos stage mount done", "##kos stage iso start", "##kos stage iso done"], 0);
            var page = Page(runner, root);
            Assert.False(page.CanStart); // no checks yet
            await page.RunPreflightAsync();
            Assert.True(page.CanStart);
            await page.BuildAsync(resume: false);
            var args = Assert.Single(runner.Builds);
            Assert.Equal(["-Run", "t", "-StateFile", BuildRun.StateFile(new BuildPaths(page.IsoDir, page.MountDir, page.OutIso)), "-Extras", "", "-Options", "profile=ask,anticheat=default,defender=removed,utilman=off"], args.Skip(6));
            Assert.Equal([("mount", StageStatus.Done), ("iso", StageStatus.Done)], page.Stages.Select(s => (s.Id, s.Status)));
            Assert.Equal(Txt.BuilderBuildDone, page.BuildSummary);
            Assert.False(page.BuildFailed);
            Assert.Equal(Path.Combine(root, "kos-build-logs", "20261201-000000"), page.LogFolder);
            Assert.True(File.Exists(Path.Combine(page.LogFolder!, "01-mount.log")));
            Assert.False(page.CanStart); // the checks were for before the build
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task TheChosenOptionsGoToTheEngine()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var runner = new BuildRunner(Ok, [], 0);
            var page = Page(runner, root);
            page.SelectedProfile = page.ProfileChoices.Single(c => c.Value == "advanced");
            page.SelectedAntiCheat = page.AntiCheatChoices.Single(c => c.Value == "on");
            await page.RunPreflightAsync();
            await page.BuildAsync(resume: false);
            Assert.Equal(["-Options", "profile=advanced,anticheat=on,defender=removed,utilman=off"], Assert.Single(runner.Builds).Skip(12));
        }
        finally { Directory.Delete(root, true); }
    }

    sealed class FakeConfirm(bool answer) : KosToolbox.ViewModels.IRiskConfirmer
    {
        public List<string> Asked { get; } = [];
        public bool Confirm(string title, string consequence, string applyText) { Asked.Add(consequence); return answer; }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UtilmanOnAsksOnceAndBuildsOnlyWhenConfirmed(bool confirmed)
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var runner = new BuildRunner(Ok, [], 0);
            var confirm = new FakeConfirm(confirmed);
            var page = new BuilderPageViewModel(new Engine(@"C:\eng"), runner, () => new DateTime(2026, 12, 1), a => a(), confirm)
                { IsoDir = Path.Combine(root, "base"), MountDir = Path.Combine(root, "mount"), OutIso = Path.Combine(root, "k.iso") };
            page.SelectedUtilman = page.UtilmanChoices.Single(c => c.Value == "on");
            page.SelectedDefender = page.DefenderChoices.Single(c => c.Value == "disabled");
            await page.RunPreflightAsync();
            await page.BuildAsync(resume: false);
            Assert.Equal([Txt.BuilderUtilmanRisk], confirm.Asked);
            if (confirmed) Assert.Equal(["-Options", "profile=ask,anticheat=default,defender=disabled,utilman=on"], Assert.Single(runner.Builds).Skip(12));
            else { Assert.Empty(runner.Builds); Assert.Equal(Txt.BuilderNotConfirmed, page.BuildSummary); }
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task AResumeWithUtilmanOnAsksTooAndPassesTheOptionsForTheEngineToCompare()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var runner = new BuildRunner(Ok, [], 0);
            var confirm = new FakeConfirm(false);
            var page = new BuilderPageViewModel(new Engine(@"C:\eng"), runner, () => new DateTime(2026, 12, 1), a => a(), confirm)
                { IsoDir = Path.Combine(root, "base"), MountDir = Path.Combine(root, "mount"), OutIso = Path.Combine(root, "k.iso") };
            File.WriteAllText(BuildRun.StateFile(new BuildPaths(page.IsoDir, page.MountDir, page.OutIso)), "{}");
            page.SelectedUtilman = page.UtilmanChoices.Single(c => c.Value == "on");
            await page.BuildAsync(resume: true);
            Assert.Single(confirm.Asked);
            Assert.Empty(runner.Builds); // declined: nothing ran
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task TheCheckedExtrasGoToTheEngine()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var runner = new BuildRunner(Ok, [], 0);
            var page = Page(runner, root);
            Assert.Equal("esd", Assert.Single(page.Extras).Key); // a fake engine folder has no steps: only ESD
            page.Extras[0].IsChecked = true;
            await page.RunPreflightAsync();
            await page.BuildAsync(resume: false);
            var args = Assert.Single(runner.Builds).ToList();
            Assert.Equal("esd", args[args.IndexOf("-Extras") + 1]);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task WithoutHighRiskOptionsNothingIsAsked()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var confirm = new FakeConfirm(false);
            var runner = new BuildRunner(Ok, [], 0);
            var page = new BuilderPageViewModel(new Engine(@"C:\eng"), runner, () => new DateTime(2026, 12, 1), a => a(), confirm)
                { IsoDir = Path.Combine(root, "base"), MountDir = Path.Combine(root, "mount"), OutIso = Path.Combine(root, "k.iso") };
            await page.RunPreflightAsync();
            await page.BuildAsync(resume: false);
            Assert.Empty(confirm.Asked);
            Assert.Single(runner.Builds);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task AFailedOrUnverifiedPreflightKeepsTheBuildClosed()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var bad = Page(new BuildRunner(Bad, [], 0), root);
            await bad.RunPreflightAsync();
            Assert.False(bad.CanStart);
            var other = Page(new BuildRunner(Ok.Replace("26300.1", "26100.1"), [], 0), root);
            await other.RunPreflightAsync();
            Assert.False(other.Failed);
            Assert.False(other.CanStart);
            Assert.True(other.NeedsConfirmation);
            Assert.Contains("26100.1", other.ConfirmationPrompt);
            other.TypedConfirmation = "26100";
            Assert.False(other.CanStart);
            other.TypedConfirmation = "26100.1";
            Assert.True(other.CanStart);
            other.IsoDir = Path.Combine(root, "another base"); // a new path: the check and the typed number are gone
            Assert.Equal("", other.TypedConfirmation);
            Assert.False(other.CanStart);
            await other.BuildAsync(resume: false); // refused, not started
            Assert.Empty(other.Stages);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task AVerifiedBuildInAnotherLanguageAsksAboutTheLanguage()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var page = Page(new BuildRunner(Ok.Replace("\"en-US\"", "\"de-DE\""), [], 0), root);
            await page.RunPreflightAsync();
            Assert.True(page.NeedsConfirmation);
            Assert.Equal(Txt.BuilderConfirmLanguage("26300.1"), page.ConfirmationPrompt);
            Assert.False(page.CanStart);
            page.TypedConfirmation = "26300.1";
            Assert.True(page.CanStart);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task ChangingAPathAfterTheCheckNeedsTheCheckAgain()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var page = Page(new BuildRunner(Ok, [], 0), root);
            await page.RunPreflightAsync();
            Assert.True(page.CanStart);
            page.OutIso = Path.Combine(root, "other.iso");
            Assert.False(page.CanStart);
            Assert.Empty(page.Checks);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task AStoppedBuildCanBeResumedAndAFailureSaysSo()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var runner = new BuildRunner(Ok, ["##kos stage mount skip", "##kos stage boot start", "##kos stage boot fail"], 1);
            var page = Page(runner, root);
            Assert.False(page.CanResume);
            File.WriteAllText(BuildRun.StateFile(new BuildPaths(page.IsoDir, page.MountDir, page.OutIso)), "{}"); // what build.ps1 leaves when it stops
            Assert.True(page.CanResume);
            await page.BuildAsync(resume: true);
            Assert.Equal(["-Run", "t", "-StateFile", BuildRun.StateFile(new BuildPaths(page.IsoDir, page.MountDir, page.OutIso)), "-Resume", "-Options", "profile=ask,anticheat=default,defender=removed,utilman=off"], Assert.Single(runner.Builds).Skip(6));
            Assert.Equal([("mount", StageStatus.Skipped), ("boot", StageStatus.Failed)], page.Stages.Select(s => (s.Id, s.Status)));
            Assert.True(page.BuildFailed);
            Assert.Equal(Txt.BuilderBuildFailed(1), page.BuildSummary);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task ALogFolderThatCantBeWrittenFailsTheBuildOnThePage()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var page = Page(new BuildRunner(Ok, ["##kos stage mount start"], 0), root);
            await page.RunPreflightAsync();
            File.WriteAllText(Path.Combine(root, "kos-build-logs"), "a file where the log folder goes");
            await page.BuildAsync(resume: false);
            Assert.True(page.BuildFailed);
            Assert.StartsWith("The build could not start", page.BuildSummary);
            Assert.False(page.Building);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task AnExtractedIsoBecomesTheBaseAndThePresetGapIsShownUntilThePathChanges()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var page = Page(new BuildRunner(Ok, [], 0), root);
            page.IsoFile = @"D:\Win11_26H2_English_x64.iso";
            page.BaseDestination = Path.Combine(root, "fresh base");
            await page.PrepareAsync();
            Assert.False(page.PrepareFailed);
            Assert.Equal(Path.Combine(root, "fresh base"), page.IsoDir);
            Assert.True(page.FromIso);
            Assert.Contains(new string('a', 64), page.PrepareSummary);
            page.IsoDir = Path.Combine(root, "another base");
            Assert.False(page.FromIso);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task AnExtractThatIsRefusedLeavesTheBaseAlone()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var page = Page(new BuildRunner(Ok, [], 0), root);
            var before = page.IsoDir;
            page.IsoFile = @"D:\Win11.img";
            page.BaseDestination = Path.Combine(root, "x");
            await page.PrepareAsync();
            Assert.True(page.PrepareFailed);
            Assert.Equal(before, page.IsoDir);
            Assert.False(page.FromIso);
        }
        finally { Directory.Delete(root, true); }
    }

    sealed class FakeHttp(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) { var a = answer(r); a.RequestMessage ??= r; return Task.FromResult(a); }
    }

    [Fact]
    public async Task DownloadingFromMicrosoftMakesTheBaseOrSaysWhyNot()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        var oldHttp = KosToolbox.Core.Setup.Downloader.Http;
        var oldPin = WindowsMedia.Catalog25H2Sha256;
        try
        {
            var esdBody = System.Text.Encoding.UTF8.GetBytes("pretend ESD");
            var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(esdBody)).ToLowerInvariant();
            var xml = System.Text.Encoding.UTF8.GetBytes($"<?xml version=\"1.0\"?><PublishedMedia><Files><File><FileName>26200.6584.x_en-us.esd</FileName><LanguageCode>en-us</LanguageCode><Edition>Professional</Edition><Architecture>x64</Architecture><Size>{esdBody.Length}</Size><Sha256>{sha}</Sha256><FilePath>http://dl.delivery.mp.microsoft.com/f/26200.6584.x_en-us.esd</FilePath></File></Files></PublishedMedia>");
            WindowsMedia.Catalog25H2Sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(xml)).ToLowerInvariant();
            KosToolbox.Core.Setup.Downloader.Http = new HttpClient(new FakeHttp(r => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                { Content = new ByteArrayContent(r.RequestUri!.AbsoluteUri == WindowsMedia.Catalog25H2 ? xml : esdBody) }));
            var page = Page(new BuildRunner(Ok, [], 0), root);
            page.SelectedRelease = page.Releases.Single(x => x.Release == MediaRelease.Release25H2);
            page.MediaLanguage = "en-us";
            page.BaseDestination = Path.Combine(root, "from microsoft");
            await page.DownloadMediaAsync();
            Assert.False(page.PrepareFailed, page.PrepareSummary);
            Assert.Equal(Path.Combine(root, "from microsoft"), page.IsoDir);
            Assert.True(page.FromIso);
            Assert.Contains("26200.6584", page.PrepareSummary);

            // Microsoft unreachable or refusing: said on the page, the base stays as it was, the app goes on.
            KosToolbox.Core.Setup.Downloader.Http = new HttpClient(new FakeHttp(_ => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable)));
            var before = page.IsoDir;
            page.BaseDestination = Path.Combine(root, "another");
            await page.DownloadMediaAsync();
            Assert.True(page.PrepareFailed);
            Assert.False(string.IsNullOrEmpty(page.PrepareSummary));
            Assert.Equal(before, page.IsoDir);
            Assert.False(page.Preparing);
        }
        finally
        {
            KosToolbox.Core.Setup.Downloader.Http = oldHttp;
            WindowsMedia.Catalog25H2Sha256 = oldPin;
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void WithoutAnEngineTheCheckCannotRunAndSaysWhy()
    {
        var page = new BuilderPageViewModel(null, new FakeRunner(Ok));
        Assert.False(page.RunPreflightCommand.CanExecute(null));
        Assert.True(page.Failed);
        Assert.Equal(Txt.BuilderNoEngine, page.Summary);
    }
}
