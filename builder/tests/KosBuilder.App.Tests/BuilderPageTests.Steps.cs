using System.IO;
using System.Text.RegularExpressions;
using KosBuilder.Core;
using KosBuilderApp;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;

namespace KosBuilder.App.Tests;

/// <summary>
/// The page as the mockup has it: the side bar's two entries, the four steps, the checks that show only what needs a look, the
/// options as segments, and the view read as source. The fakes are the other file's; the Partitions entry is never opened through
/// a window here (that reads the disks).
/// </summary>
public partial class BuilderPageTests
{
    /// <summary>A check that doesn't end until the test says so.</summary>
    sealed class HeldRunner : IScriptRunner
    {
        public TaskCompletionSource<ProcessResult> Gate { get; } = new();
        public Task<ProcessResult> RunAsync(string script, IReadOnlyList<string> arguments, Action<string>? onLine, TimeSpan timeout, CancellationToken ct) => Gate.Task;
    }

    static (bool Done, bool Current)[] Marks(BuilderPageViewModel page) => page.Steps.Select(s => (s.IsDone, s.IsCurrent)).ToArray();

    [Fact]
    public void TheSideBarHasBuildAndPartitions()
    {
        var page = new BuilderPageViewModel(new Engine(@"C:\eng"), new FakeRunner(Ok));

        Assert.Equal(["build", "partitions"], page.Entries.Select(e => e.Key));
        Assert.Equal([Txt.BuilderBuild, Txt.PagePartitions], page.Entries.Select(e => e.Title));
        Assert.Same(page, page.Entries[0].Page);
        Assert.Same(page.Partitions, page.Entries[1].Page);
        Assert.Same(page.Entries[0], page.Selected);

        var raised = new List<string>();
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName!);
        page.Selected = null!; // a list clearing its selection
        Assert.Same(page.Entries[0], page.Selected);
        page.Selected = page.Entries[1];
        Assert.Same(page.Entries[1], page.Selected);
        Assert.Equal([nameof(BuilderPageViewModel.Selected)], raised);

        // The window takes the entries from the page; Build is the page it starts on.
        var fresh = new BuilderPageViewModel(new Engine(@"C:\eng"), new FakeRunner(Ok));
        var window = new AppWindowViewModel("KOS Builder", fresh);
        Assert.Same(fresh.Entries, window.Entries);
        Assert.Same(fresh, window.Current);
    }

    [Fact]
    public async Task TheStepInHandIsWhatThePageKnows()
    {
        var root = Directory.CreateTempSubdirectory("kos-page-").FullName;
        try
        {
            var page = Page(new BuildRunner(Ok, ["##kos stage mount start", "##kos stage mount done"], 0), root);
            Assert.Equal([$"1. {Txt.BuilderFromIso}", $"2. {Txt.BuilderPreflight}", $"3. {Txt.BuilderOptions}", $"4. {Txt.BuilderBuild}"], page.Steps.Select(s => s.Title));
            Assert.Equal(0, page.Step); // nothing checked yet: the Windows ISO
            Assert.Equal([(false, true), (false, false), (false, false), (false, false)], Marks(page));

            await page.RunPreflightAsync();
            Assert.Equal(2, page.Step); // the checks passed: the options
            Assert.Equal([(true, false), (true, false), (false, true), (false, false)], Marks(page));

            page.IsoDir = Path.Combine(root, "another base"); // a report is for the paths it checked
            Assert.Equal(0, page.Step);
            Assert.Equal([(false, true), (false, false), (false, false), (false, false)], Marks(page));

            await page.RunPreflightAsync();
            await page.BuildAsync(resume: false);
            Assert.NotEmpty(page.Stages);
            Assert.Equal(3, page.Step); // its stages are listed: the build
            Assert.Equal([(true, false), (true, false), (true, false), (false, true)], Marks(page));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task AFailedCheckOrOneStillRunningIsTheChecksStep()
    {
        var failed = new BuilderPageViewModel(new Engine(@"C:\eng"), new FakeRunner(Bad));
        await failed.RunPreflightAsync();
        Assert.Equal(1, failed.Step);
        Assert.Equal([(true, false), (false, true), (false, false), (false, false)], Marks(failed));

        var held = new HeldRunner();
        var page = new BuilderPageViewModel(new Engine(@"C:\eng"), held);
        var run = page.RunPreflightAsync();
        Assert.True(page.Running);
        Assert.Equal(1, page.Step);
        Assert.True(page.Steps[1].IsCurrent);
        held.Gate.SetResult(new ProcessResult(1, "boom", false));
        await run;
        Assert.Equal(1, page.Step); // it wrote nothing: a failure
    }

    [Fact]
    public async Task TheChecksSayHowManyPassedAndListOnlyWhatNeedsALook()
    {
        var page = new BuilderPageViewModel(new Engine(@"C:\eng"), new FakeRunner(Ok));
        Assert.Null(page.ChecksLine); // before the checks ran
        Assert.False(page.HasQuietChecks);

        var raised = new List<string>();
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName!);
        await page.RunPreflightAsync();
        Assert.All(page.Checks, c => Assert.True(c.IsQuiet));
        Assert.Equal(Txt.BuilderChecksLine(page.Checks.Count, 0, 0), page.ChecksLine);
        Assert.True(page.HasQuietChecks);
        Assert.Contains(nameof(BuilderPageViewModel.ChecksLine), raised);
        Assert.Contains(nameof(BuilderPageViewModel.HasQuietChecks), raised);

        // A warning (a build that isn't verified), a failure and a skipped check.
        var mixed = new BuilderPageViewModel(new Engine(@"C:\eng"), new FakeRunner(
            """{ "checks": [ { "id": "admin", "status": "ok", "detail": "" }, { "id": "oscdimg", "status": "fail", "detail": "missing" }, { "id": "apps", "status": "skip", "detail": "" }, { "id": "dism", "status": "warn", "detail": "old" } ], "build": null, "edition": null }"""));
        await mixed.RunPreflightAsync();
        Assert.Equal([true, false, true, false], mixed.Checks.Select(c => c.IsQuiet));
        Assert.Equal(Txt.BuilderChecksLine(1, 2, 1), mixed.ChecksLine);
        Assert.True(mixed.HasQuietChecks);

        var bad = new BuilderPageViewModel(new Engine(@"C:\eng"), new FakeRunner(Bad));
        await bad.RunPreflightAsync();
        Assert.Equal(Txt.BuilderChecksLine(0, 1, 0), bad.ChecksLine);
        Assert.False(bad.HasQuietChecks); // nothing more to show: no "Show all"

        Assert.Equal("12 passed, 1 to look at", Txt.BuilderChecksLine(12, 1, 0));
        Assert.Equal("3 passed, 0 to look at, 2 skipped", Txt.BuilderChecksLine(3, 0, 2));
    }

    [Fact]
    public void ShowAllAndChangeAreSwitchesOfWhatIsShown()
    {
        var page = new BuilderPageViewModel(new Engine(@"C:\eng"), new FakeRunner(Ok));
        Assert.False(page.ShowAllChecks);
        Assert.Equal(Txt.BuilderShowAll, page.ChecksLinkText);
        page.ToggleChecksCommand.Execute(null);
        Assert.True(page.ShowAllChecks);
        Assert.Equal(Txt.BuilderShowLess, page.ChecksLinkText);
        page.ToggleChecksCommand.Execute(null);
        Assert.False(page.ShowAllChecks);

        Assert.False(page.IsoOpen); // the paths as text; "Change" opens their fields
        Assert.Equal(Txt.BuilderChange, page.IsoLinkText);
        page.ToggleIsoCommand.Execute(null);
        Assert.True(page.IsoOpen);
        Assert.Equal(Txt.Close, page.IsoLinkText);
    }

    [Fact]
    public void AnOptionsSegmentsAndItsPropertyAreTheSameChoice()
    {
        var page = new BuilderPageViewModel(new Engine(@"C:\eng"), new FakeRunner(Ok));
        page.SelectedAntiCheat = page.AntiCheatChoices[1]; // before the segments were ever read

        Assert.Equal(page.ProfileChoices.Select(c => (c.Value, c.Label)), page.ProfileSegments.Items.Select(i => (i.Key, i.Label)));
        Assert.Equal(["ask"], page.ProfileSegments.Items.Where(i => i.IsSelected).Select(i => i.Key));
        Assert.Equal(["on"], page.AntiCheatSegments.Items.Where(i => i.IsSelected).Select(i => i.Key));
        Assert.Equal(["off"], page.UtilmanSegments.Items.Where(i => i.IsSelected).Select(i => i.Key));

        page.ProfileSegments.ChooseCommand.Execute("advanced");
        Assert.Equal("advanced", page.SelectedProfile.Value);
        Assert.Equal(["advanced"], page.ProfileSegments.Items.Where(i => i.IsSelected).Select(i => i.Key));

        page.UtilmanSegments.ChooseCommand.Execute("on"); // choosing is not building: the High-risk question comes with Build
        Assert.Equal("on", page.SelectedUtilman.Value);
        Assert.Equal(["on"], page.UtilmanSegments.Items.Where(i => i.IsSelected).Select(i => i.Key));
        page.SelectedUtilman = page.UtilmanChoices[0];
        Assert.Equal(["off"], page.UtilmanSegments.Items.Where(i => i.IsSelected).Select(i => i.Key));

        page.AntiCheatSegments.ChooseCommand.Execute("off");
        Assert.Equal("off", page.SelectedAntiCheat.Value);
        Assert.Equal(["off"], page.AntiCheatSegments.Items.Where(i => i.IsSelected).Select(i => i.Key));
    }

    // ---------- the view, read as source ----------

    static string View()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "builder", "src", "KosBuilder", "BuilderTemplates.xaml")))
                return File.ReadAllText(Path.Combine(dir.FullName, "builder", "src", "KosBuilder", "BuilderTemplates.xaml"));
        throw new FileNotFoundException("builder/src/KosBuilder/BuilderTemplates.xaml was not found above " + AppContext.BaseDirectory);
    }

    [Theory]
    [InlineData(@"Text=""{Binding PrepareSummary}""")]              // how getting the base folder went, the card open or not
    [InlineData(@"Text=""{x:Static t:Txt.BuilderPresetGap}""")]     // a base straight from an ISO skipped the preset step
    [InlineData(@"Text=""{Binding Summary}""")]
    [InlineData(@"Text=""{Binding ChecksLine}""")]
    [InlineData(@"Text=""{Binding ConfirmationPrompt}""")]          // the typed build number
    [InlineData(@"Text=""{Binding TypedConfirmation, UpdateSourceTrigger=PropertyChanged}""")]
    [InlineData(@"Text=""{Binding BuildSummary}""")]
    [InlineData(@"Text=""{Binding LogFolder}""")]
    [InlineData(@"ItemsSource=""{Binding Stages}""")]
    public void AStateOfTheBuildStaysInSight(string shown)
    {
        var view = View();
        Assert.Contains(shown, view);
        // Not inside the part "Change" opens, and not a tooltip.
        var open = Regex.Match(view, @"<StackPanel Visibility=""\{Binding IsoOpen, Converter=\{StaticResource BoolToVis\}\}"">[\s\S]*?\r?\n                        </StackPanel>");
        Assert.True(open.Success);
        Assert.DoesNotContain(shown, open.Value);
        foreach (Match tip in Regex.Matches(view, @"<ToolTip\b[\s\S]*?</ToolTip>")) Assert.DoesNotContain(shown, tip.Value);
    }

    [Fact]
    public void TheViewIsTheStepsAndTheFourCards()
    {
        var view = View();
        Assert.Contains(@"<ItemsControl Style=""{StaticResource StepLine}"" ItemsSource=""{Binding Steps}""", view);
        // A check that passed is hidden only while "Show all" is off; no other trigger hides a check.
        Assert.Matches(@"<Condition Binding=""\{Binding IsQuiet\}"" Value=""True"" />\s*<Condition Binding=""\{Binding DataContext\.ShowAllChecks, RelativeSource=\{RelativeSource AncestorType=ItemsControl\}\}"" Value=""False"" />\s*</MultiDataTrigger\.Conditions>\s*<Setter Property=""Visibility"" Value=""Collapsed"" />", view);
        Assert.Single(Regex.Matches(view, @"Property=""Visibility"" Value=""Collapsed"""));
        // The three options are segments on their own choice; the extras are chips on their own switch, what each does a tooltip and a help text.
        foreach (var option in new[] { "Profile", "AntiCheat", "Utilman" })
            Assert.Contains($@"ItemsSource=""{{Binding {option}Segments.Items}}"" Tag=""{{Binding {option}Segments.ChooseCommand}}""", view);
        Assert.Equal(3, Regex.Matches(view, @"Style=""\{StaticResource Segmented\}""").Count);
        Assert.Contains(@"<ToggleButton Style=""{StaticResource Chip}"" IsChecked=""{Binding IsChecked}"" Content=""{Binding Key}""", view);
        Assert.Contains(@"AutomationProperties.HelpText=""{Binding Text}""", view);
        // Partitions is the side bar's second entry, not a part of this page.
        Assert.DoesNotContain("{Binding Partitions}", view);
        Assert.DoesNotContain("ReadDisksCommand", view);
        // The two ways to get a base folder are under "Change".
        var open = Regex.Match(view, @"<StackPanel Visibility=""\{Binding IsoOpen, Converter=\{StaticResource BoolToVis\}\}"">[\s\S]*?\r?\n                        </StackPanel>").Value;
        foreach (var inside in new[] { "PrepareCommand", "DownloadMediaCommand", "{Binding IsoFile,", "{Binding BaseDestination,", "{Binding MountDir,", "{Binding IsoDir,", "{Binding OutIso," })
            Assert.Contains(inside, open);
        // Build is the page's one main button.
        Assert.Single(Regex.Matches(view, @"Style=""\{StaticResource PrimaryButton\}"""));
        Assert.Matches(@"Style=""\{StaticResource PrimaryButton\}"" Content=""\{x:Static t:Txt\.BuilderStartTest\}""\s+ToolTip=""\{x:Static t:Txt\.BuilderStartTestTip\}"" Command=""\{Binding StartTestBuildCommand\}""", view);
    }
}
