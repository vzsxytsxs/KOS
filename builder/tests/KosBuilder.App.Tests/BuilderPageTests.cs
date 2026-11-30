using System.IO;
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

    const string Ok = """{ "checks": [ { "id": "admin", "status": "ok", "detail": "" } ], "build": "26300.1", "edition": "Professional" }""";
    const string Bad = """{ "checks": [ { "id": "oscdimg", "status": "fail", "detail": "missing" } ], "build": null, "edition": null }""";

    [Fact]
    public async Task APassingPreflightListsTheChecksWithTheVersionGate()
    {
        var runner = new FakeRunner(Ok);
        var page = new BuilderPageViewModel(new Engine(@"C:\eng"), runner) { IsoDir = @"  D:\base  " };
        await page.RunPreflightAsync();
        Assert.Equal(@"D:\base", runner.Args![1]); // trimmed
        Assert.Equal(["admin", "windows"], page.Report!.Checks.Select(c => c.Id));
        Assert.Equal([Txt.BuilderCheckAdmin, Txt.BuilderCheckWindows], page.Checks.Select(c => c.Label));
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

    [Fact]
    public void WithoutAnEngineTheCheckCannotRunAndSaysWhy()
    {
        var page = new BuilderPageViewModel(null, new FakeRunner(Ok));
        Assert.False(page.RunPreflightCommand.CanExecute(null));
        Assert.True(page.Failed);
        Assert.Equal(Txt.BuilderNoEngine, page.Summary);
    }
}
