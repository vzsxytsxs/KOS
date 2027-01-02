using System.IO;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// Home's Anti-cheat compatibility row: the check is a fake (the system is never read), it runs when asked (Home opening and Check again) and only reads, the row's
/// colour and second line follow the worst finding, and the switch shown is the catalog entry's own card (nothing is applied by showing it).
/// </summary>
[Collection("AppPaths.DataRoot")]
public sealed class AntiCheatViewModelTests
{
    static AntiCheatFinding F(string id, AntiCheatSeverity s, string[]? applies = null, AntiCheatFix? fix = null, bool generic = false) =>
        new(id, s, "text of " + id, applies ?? [], fix, generic ? "GENERIC: a caution" : "the project's text", generic);

    static AntiCheatReport Report(IEnumerable<AntiCheatFinding> findings, string[]? installed = null, bool on = true, bool set = true) =>
        new(installed ?? [], findings.ToList(), on, set, Mode: on ? AntiCheatMode.On : AntiCheatMode.Off);

    static AntiCheatViewModel Make(Func<AntiCheatReport> check, KosProfile? profile = KosProfile.Basic, TweakViewModel? sw = null) => new(check, sw, () => profile);

    [Fact]
    public void BeforeTheFirstCheckTheRowSaysItIsChecking()
    {
        var vm = Make(() => Report([]));
        Assert.Equal(Txt.AntiCheatChecking, vm.Sub);
        Assert.Equal(HomeLevel.Muted, vm.Level);
        Assert.Null(vm.Report);
    }

    [Fact]
    public async Task WithNoAntiCheatInstalledTheRowIsQuiet()
    {
        var vm = Make(() => Report([F("none-installed", AntiCheatSeverity.Info), F("secure-boot-off", AntiCheatSeverity.Info)]));
        await vm.RunAsync();
        Assert.Equal(HomeLevel.Muted, vm.Level);
        Assert.Equal(Txt.AntiCheatRowSub(0, 0, false, AntiCheatMode.On), vm.Sub);
        Assert.Contains("No anti-cheat installed", vm.Sub);
        Assert.Equal(2, vm.Findings.Count);
        Assert.All(vm.Findings, f => Assert.Equal(HomeLevel.Muted, f.Level));
    }

    [Fact]
    public async Task AnInstalledAntiCheatWithNothingFoundIsNormal()
    {
        var vm = Make(() => Report([F("installed", AntiCheatSeverity.Info)], installed: ["Riot Vanguard"]));
        await vm.RunAsync();
        Assert.Equal(HomeLevel.Normal, vm.Level);
        Assert.Contains("Nothing found", vm.Sub);
    }

    [Fact]
    public async Task WhatMayBlockMakesTheRowAWarningAndCountsIt()
    {
        var vm = Make(() => Report([F("a", AntiCheatSeverity.MayBlock, ["FACEIT"]), F("b", AntiCheatSeverity.Info), F("c", AntiCheatSeverity.MayBlock, ["FACEIT"])], installed: ["FACEIT"], on: false));
        await vm.RunAsync();
        Assert.Equal(HomeLevel.Warning, vm.Level);
        Assert.Equal(Txt.AntiCheatRowSub(0, 2, true, AntiCheatMode.Off), vm.Sub);
        Assert.Contains("2 may block", vm.Sub);
        Assert.Equal(["a", "b", "c"], vm.Findings.Select(f => f.Id)); // the order of the report (it sorts worst first itself)
    }

    [Fact]
    public async Task WhatBlocksMakesTheRowAnError()
    {
        var vm = Make(() => Report([F("x", AntiCheatSeverity.Blocks), F("y", AntiCheatSeverity.MayBlock)], installed: ["FACEIT"]));
        await vm.RunAsync();
        Assert.Equal(HomeLevel.Error, vm.Level);
        Assert.Contains("1 blocking", vm.Sub);
    }

    [Theory]
    [InlineData(true, true, KosProfile.Advanced)]
    [InlineData(false, true, KosProfile.Basic)]
    public async Task ASwitchThatIsSetIsShownAsSet(bool on, bool set, KosProfile profile)
    {
        var vm = Make(() => Report([], on: on, set: set), profile);
        await vm.RunAsync();
        Assert.Equal(on ? Txt.AntiCheatSwitchOnSet : Txt.AntiCheatSwitchOffSet, vm.SwitchText);
    }

    [Fact]
    public async Task AutomaticIsShownAsAutomatic()
    {
        var vm = Make(() => new([], [], true, true, Mode: AntiCheatMode.Auto), KosProfile.Advanced);
        await vm.RunAsync();
        Assert.Equal(Txt.AntiCheatSwitchAutoSet, vm.SwitchText);
        Assert.EndsWith("switch automatic", vm.Sub);
    }

    [Theory]
    [InlineData(KosProfile.Basic, true)]
    [InlineData(KosProfile.Advanced, false)]
    [InlineData(null, true)]
    public async Task AnAbsentSwitchIsShownAsTheProfilesDefault(KosProfile? profile, bool on)
    {
        var vm = Make(() => Report([], on: on, set: false), profile);
        await vm.RunAsync();
        Assert.Equal(profile switch { KosProfile.Basic => Txt.AntiCheatSwitchOnDefaultBasic, KosProfile.Advanced => Txt.AntiCheatSwitchOffDefaultAdvanced, _ => Txt.AntiCheatSwitchOnUnknown }, vm.SwitchText);
    }

    [Fact]
    public async Task ACheckThatThrowsNeverBreaksTheRow()
    {
        var vm = Make(() => throw new InvalidOperationException("the registry is gone"));
        await vm.RunAsync(); // does not throw
        Assert.Contains("the registry is gone", vm.Sub);
        Assert.Equal(HomeLevel.Muted, vm.Level);
        Assert.Null(vm.Report);
        Assert.Empty(vm.Findings);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task CheckAgainRunsTheCheckOnceMoreAndShowsTheNewAnswer()
    {
        var calls = 0;
        var vm = Make(() => Report(++calls == 1 ? [] : [F("late", AntiCheatSeverity.MayBlock, ["FACEIT"])], installed: ["FACEIT"]));
        await vm.RunAsync();
        Assert.Equal(1, calls);
        Assert.Equal(HomeLevel.Normal, vm.Level);
        Assert.True(vm.CheckAgainCommand.CanExecute(null));
        vm.CheckAgainCommand.Execute(null);
        for (var i = 0; i < 300 && calls < 2 || vm.IsBusy; i++) await Task.Delay(10);
        Assert.Equal(2, calls);
        Assert.Equal(HomeLevel.Warning, vm.Level);
        Assert.Equal(["late"], vm.Findings.Select(f => f.Id));
    }

    [Fact]
    public async Task ASecondRunWhileOneIsRunningDoesNothing()
    {
        var gate = new TaskCompletionSource();
        var calls = 0;
        var vm = Make(() => { Interlocked.Increment(ref calls); gate.Task.Wait(); return Report([]); });
        var first = vm.RunAsync();
        for (var i = 0; i < 300 && !vm.IsBusy; i++) await Task.Delay(10);
        Assert.True(vm.IsBusy);
        Assert.False(vm.CheckAgainCommand.CanExecute(null)); // the button is off while it runs
        await vm.RunAsync();                                 // returns at once
        gate.SetResult();
        await first;
        Assert.Equal(1, calls);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task AFindingShowsItsSeverityWhoItAppliesToWhatToDoAndWhereItComesFrom()
    {
        var vm = Make(() => Report([F("vbs-off", AntiCheatSeverity.MayBlock, ["Riot Vanguard", "FACEIT"], new AntiCheatFix("Turn VBS on", "vbs", "on")), F("g", AntiCheatSeverity.MayBlock, [Txt.AntiCheatAnyKernel], null, generic: true)], installed: ["FACEIT"]));
        await vm.RunAsync();
        var a = vm.Findings[0];
        Assert.Equal(Txt.AntiCheatSevMayBlock, a.SeverityLabel);
        Assert.Equal(HomeLevel.Warning, a.Level);
        Assert.Equal($"{Txt.AntiCheatAppliesLabel}: Riot Vanguard, FACEIT", a.AppliesTo);
        Assert.Equal($"{Txt.AntiCheatFixLabel}: Turn VBS on", a.Fix);
        Assert.Equal("the project's text", a.Source);
        Assert.False(a.Generic);
        var g = vm.Findings[1];
        Assert.Null(g.Fix);
        Assert.True(g.Generic);
        Assert.StartsWith(Txt.AntiCheatGenericTag, g.Source); // a general caution says so where the user can read it
        Assert.Equal(Txt.AntiCheatSevInfo, new AntiCheatFindingItem(F("i", AntiCheatSeverity.Info)).SeverityLabel);
        Assert.Null(new AntiCheatFindingItem(F("i", AntiCheatSeverity.Info)).AppliesTo);
    }

    [Fact]
    public async Task ShowingTheRowAndCheckingAgainAppliesNothing()
    {
        var applied = 0;
        Task<OperationResult> Apply(Tweak t, string option, CancellationToken ct, Action? started, bool confirmed) { applied++; return Task.FromResult(new OperationResult(true, "applied (fake)", default!)); }
        var entry = KosCatalog.Tweaks.Single(t => t.Id == AntiCheatCompat.TweakId);
        var sw = new TweakViewModel(entry, null, Apply); // the entry's own card, its engine a fake: the state is only read
        var vm = Make(() => Report([F("rtss-governor", AntiCheatSeverity.MayBlock, [Txt.AntiCheatAnyKernel], new AntiCheatFix("x", AntiCheatCompat.TweakId, "on"))], installed: ["FACEIT"], on: false), sw: sw);
        await vm.RunAsync();
        await vm.RunAsync();
        Assert.Same(entry, vm.Switch!.Tweak);
        Assert.Equal(0, applied);
    }

    internal static string Source(params string[] path)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine([dir.FullName, "toolbox", "src", "KosToolbox", .. path]);
            if (File.Exists(file)) return File.ReadAllText(file);
        }
        throw new FileNotFoundException(string.Join('/', path) + " was not found above " + AppContext.BaseDirectory);
    }

    /// <summary>HomeViewModel can't be built without WPF's live data, so its wiring is checked in the source: the row, the check on every refresh in both profiles, the section.</summary>
    [Fact]
    public void HomeHasTheRowAndRunsTheCheckWheneverItIsRefreshedInBothProfiles()
    {
        var pages = Source("ViewModels", "Pages.cs");
        Assert.Contains("new HomeSystemRow(\"anticheat\", Txt.AntiCheatTitle, this)", pages);
        Assert.Contains("Row(\"anticheat\", true, AntiCheat.Sub, AntiCheat.Level);", pages); // always visible
        Assert.Contains("AntiCheat.PropertyChanged += (_, _) => UpdateSystemRows();", pages);
        var refresh = pages.Split('\n').Select(l => l.Trim()).ToList();
        var at = refresh.IndexOf("await AntiCheat.RunAsync(); // read-only, in Basic and Advanced alike");
        Assert.True(at > 0, "RefreshAsync runs the check");
        Assert.Equal("UpdateSystemRows();", refresh[at - 1]);   // straight after the rows are updated, under no condition
        Assert.DoesNotContain("KosProfiles", string.Join('\n', refresh.Skip(at - 8).Take(10))); // no profile test around it
        var templates = Source("Views", "Templates.xaml");
        Assert.Contains("Value=\"anticheat\"><Setter Property=\"ContentTemplate\" Value=\"{StaticResource HomeAntiCheatSection}\"", templates);
        Assert.Contains("{x:Static t:Txt.AntiCheatCheckAgain}", templates);
        Assert.Contains("Command=\"{Binding CheckAgainCommand}\"", templates);
        Assert.Contains("ContentControl Content=\"{Binding Switch}\"", templates);
    }

    /// <summary>What came back on Home, its button and the engine's notice (phase 29e), checked in the source as above.</summary>
    [Fact]
    public void AStartupItemThatCameBackIsOnHomeWithItsButtonAndInTheEnginesNotice()
    {
        var pages = Source("ViewModels", "Pages.cs");
        Assert.Contains("new HomeSystemRow(\"startup\", Txt.StartupBackHomeTitle, this)", pages);
        Assert.Contains("Row(\"startup\", _back.Count > 0, StartupBackText, HomeLevel.Warning);", pages);
        Assert.Contains("MainViewModel.Fire(ReadStartupAsync());", pages[pages.IndexOf("public override async Task RefreshAsync()", StringComparison.Ordinal)..]);
        var templates = Source("Views", "Templates.xaml");
        Assert.Contains("Value=\"startup\"><Setter Property=\"ContentTemplate\" Value=\"{StaticResource HomeStartupSection}\"", templates);
        Assert.Contains("Command=\"{Binding TurnOffAgainCommand}\"", templates);
        Assert.Contains("home.TurnOffAgain = startup.TurnOffAgainAsync;", Source("ViewModels", "MainViewModel.cs"));
        var engine = Source("..", "..", "..", "governor", "src", "KosGovernor.Core", "Engine", "EngineHost.cs");
        Assert.Contains("StartupBack.News()", engine);
        Assert.Contains("TimeSpan.FromMinutes(1), Timeout.InfiniteTimeSpan", engine);
    }

    [Fact]
    public async Task TheChecklistsAreShownWithWhatToChangeOnlyWhereALineDoesNotPass()
    {
        PlatformCheck[] pc = [new(PlatformItem.Tpm2, true, "TPM 2.0, seen by Windows"), new(PlatformItem.SecureBoot, false, "Off"), new(PlatformItem.Ca2023, null, "unknown")];
        AntiCheatChecklist[] lists =
        [
            new("FACEIT", true, [new(PlatformItem.Tpm2, Requirement.Required, CheckResult.Pass, "https://a"), new(PlatformItem.SecureBoot, Requirement.Required, CheckResult.Fail, "https://b")], [PlatformItem.Iommu], "a note", "https://c"),
            new(Txt.AcReqEac, null, [], Enum.GetValues<PlatformItem>(), null, null),
        ];
        var vm = Make(() => new([], [], true, true, pc, lists));
        await vm.RunAsync();
        Assert.Equal([Txt.AcReqPass, Txt.AcReqFail, Txt.AcReqUnknownResult], vm.Platform.Select(p => p.ResultLabel));
        Assert.Null(vm.Platform[0].Fix);
        Assert.Equal($"{Txt.AntiCheatFixLabel}: {Txt.AcReqFix(PlatformItem.SecureBoot)}", vm.Platform[1].Fix);
        var faceit = vm.Checklists[0];
        Assert.Equal(Txt.AcReqInstalled, faceit.Status);
        Assert.Equal($"TPM 2.0 ({Txt.AcReqRequired})", faceit.Rows[0].Name);
        Assert.Null(faceit.Rows[0].Fix);
        Assert.Equal(HomeLevel.Warning, faceit.Rows[1].Level);
        Assert.Equal("https://b", faceit.Rows[1].Source);
        Assert.Contains(Txt.AcReqItem(PlatformItem.Iommu), faceit.NotStated);
        Assert.Equal(Txt.AcReqNotDetected, vm.Checklists[1].Status);
        Assert.Equal(Txt.AcReqNothingStated, vm.Checklists[1].NotStated);
        Assert.Contains("{Binding Checklists}", Source("Views", "Templates.xaml"));
    }

    [Fact]
    public void TheRealEntryIsTheOneHomeShows()
    {
        var entry = KosCatalog.Find(AntiCheatCompat.TweakId);
        Assert.NotNull(entry);
        Assert.Equal("Anti-cheat compatibility", entry!.Group);
        Assert.Equal(Txt.AntiCheatTitle, Txt.AntiCheatToggleName);
    }
}
