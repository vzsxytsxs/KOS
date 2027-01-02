using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Power;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The Power page against a fake set of power plans (no PowrProf, no elevated process), a fake prompt and a fake "post to the UI thread":
/// nothing is read from or written to Windows. The import and export commands (they open Windows file dialogs) are not covered.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer, AppPaths for the log): one class at a time
public sealed class PowerPageTests : IDisposable
{
    static readonly Guid PlanA = Guid.Parse("11111111-0000-0000-0000-00000000000a"), PlanB = Guid.Parse("11111111-0000-0000-0000-00000000000b");
    static readonly Guid SubSleep = Guid.Parse("22222222-0000-0000-0000-000000000001"), SubCpu = Guid.Parse("22222222-0000-0000-0000-000000000002"),
        SubSecret = Guid.Parse("22222222-0000-0000-0000-000000000003");
    static readonly Guid SleepAfter = Guid.Parse("33333333-0000-0000-0000-000000000001"), Hybrid = Guid.Parse("33333333-0000-0000-0000-000000000002"),
        HiddenSetting = Guid.Parse("33333333-0000-0000-0000-000000000003"), Boost = Guid.Parse("33333333-0000-0000-0000-000000000004"),
        SecretSetting = Guid.Parse("33333333-0000-0000-0000-000000000005");

    readonly List<(string Message, ToastKind Kind)> _toasts = new();
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-power-" + Guid.NewGuid().ToString("N"));

    public PowerPageTests()
    {
        Directory.CreateDirectory(_dir);
        Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    List<(string Message, ToastKind Kind)> Toasted() { lock (_toasts) return _toasts.ToList(); }

    // ---------- fakes ----------

    sealed class FakePower : IPowerService
    {
        readonly object _gate = new();
        readonly List<string> _calls = new();
        public List<string> Calls { get { lock (_gate) return _calls.ToList(); } }
        void Log(string c) { lock (_gate) _calls.Add(c); }
        public void ForgetCalls() { lock (_gate) _calls.Clear(); }

        public List<(Guid Id, string Name, string Description)> Plans { get; } = new() { (PlanA, "Balanced", "The balanced plan."), (PlanB, "High performance", "Fast.") };
        public Guid Active { get; set; } = PlanA;
        /// <summary>(plan, setting, ac) -> value.</summary>
        public Dictionary<(Guid, Guid, bool), uint> Values { get; } = new();
        public HashSet<(Guid Plan, Guid Setting, bool Ac)> NotStored { get; } = new();
        public HashSet<Guid> HiddenOverride { get; } = new() { HiddenSetting };
        public List<List<PowerWrite>> Writes { get; } = new();
        public List<PowerPlanOp> Ops { get; } = new();
        public List<Guid> Activated { get; } = new();
        public Exception? ListError { get; set; }
        public Exception? ReadError { get; set; }
        public Exception? WriteError { get; set; }
        public Exception? OpError { get; set; }
        public Exception? ActivateError { get; set; }
        public bool IgnoreWrites { get; set; }
        public bool ReadValueFails { get; set; }
        public bool IgnoreActivate { get; set; }
        public bool VerifyResult { get; set; } = true;
        public ManualResetEventSlim? WriteGate { get; set; }
        public int PlanReads;
        public string PlanName(Guid id) => Plans.First(p => p.Id == id).Name;

        public FakePower()
        {
            foreach (var plan in new[] { PlanA, PlanB })
            {
                Values[(plan, SleepAfter, true)] = plan == PlanA ? 10u : 0u; Values[(plan, SleepAfter, false)] = 5;
                Values[(plan, Hybrid, true)] = 1; Values[(plan, Hybrid, false)] = 0;
                Values[(plan, HiddenSetting, true)] = 0; Values[(plan, HiddenSetting, false)] = 0;
                Values[(plan, Boost, true)] = plan == PlanA ? 1u : 2u; Values[(plan, Boost, false)] = 0;
                Values[(plan, SecretSetting, true)] = 3; Values[(plan, SecretSetting, false)] = 3;
            }
        }

        static readonly PowerChoice[] OffOn = { new(0, "Off"), new(1, "On") };
        static readonly PowerChoice[] Boosts = { new(0, "Disabled"), new(1, "Enabled"), new(2, "Aggressive") };

        PowerSettingInfo Info(Guid plan, Guid sub, Guid setting, string name, string description, PowerValueKind kind, IReadOnlyList<PowerChoice>? choices = null, bool hidden = false)
        {
            lock (_gate)
                return new PowerSettingInfo
                {
                    Subgroup = sub, Setting = setting, Name = name, Description = description, Kind = kind, Choices = choices ?? Array.Empty<PowerChoice>(),
                    Hidden = hidden || HiddenOverride.Contains(setting), Min = 0, Max = 100, Increment = 5, Units = kind == PowerValueKind.Range ? "minutes" : "",
                    Ac = Values[(plan, setting, true)], Dc = Values[(plan, setting, false)],
                    StoredAc = !NotStored.Contains((plan, setting, true)), StoredDc = !NotStored.Contains((plan, setting, false)),
                };
        }

        PowerSettingInfo Meta(Guid plan, Guid setting) => setting switch
        {
            _ when setting == SleepAfter => Info(plan, SubSleep, setting, "Sleep after", "Idle time before sleep.", PowerValueKind.Range),
            _ when setting == Hybrid => Info(plan, SubSleep, setting, "Hybrid sleep", "Keeps memory on disk.", PowerValueKind.Choice, OffOn),
            _ when setting == HiddenSetting => Info(plan, SubSleep, setting, "Unlisted option", "Rarely needed.", PowerValueKind.Choice, OffOn),
            _ when setting == Boost => Info(plan, SubCpu, setting, "Boost mode", "CPU boost policy.", PowerValueKind.Choice, Boosts),
            _ => Info(plan, SubSecret, setting, "Secret setting", "In a hidden group.", PowerValueKind.Range),
        };

        public List<PowerPlan> List()
        {
            Log("list");
            if (ListError is not null) throw ListError;
            lock (_gate) return Plans.Select(p => new PowerPlan(p.Id, p.Name, p.Id == Active)).ToList();
        }

        public List<PowerSubgroupInfo> Read(Guid scheme)
        {
            Log("read " + scheme.ToString()[^1]);
            Interlocked.Increment(ref PlanReads);
            if (ReadError is not null) throw ReadError;
            var sleep = new PowerSubgroupInfo { Id = SubSleep, Name = "Sleep" };
            sleep.Settings.AddRange(new[] { Meta(scheme, SleepAfter), Meta(scheme, Hybrid), Meta(scheme, HiddenSetting) });
            var cpu = new PowerSubgroupInfo { Id = SubCpu, Name = "Processor" };
            cpu.Settings.Add(Meta(scheme, Boost));
            var secret = new PowerSubgroupInfo { Id = SubSecret, Name = "Secret group", Hidden = true };
            secret.Settings.Add(Meta(scheme, SecretSetting));
            return new List<PowerSubgroupInfo> { sleep, cpu, secret };
        }

        public string Description(Guid id) { lock (_gate) return Plans.First(p => p.Id == id).Description; }

        public void Activate(Guid scheme)
        {
            Log("activate " + scheme.ToString()[^1]);
            if (ActivateError is not null) throw ActivateError;
            lock (_gate) { Activated.Add(scheme); if (!IgnoreActivate) Active = scheme; }
        }

        public Guid ActiveScheme() => Active;

        public async Task WriteAsync(IReadOnlyList<PowerWrite> writes)
        {
            Log("write " + writes.Count);
            lock (_gate) Writes.Add(writes.ToList());
            if (WriteGate is { } g) await Task.Run(() => g.Wait(TimeSpan.FromSeconds(10)));
            await Task.Yield();
            if (WriteError is not null) throw WriteError;
            if (IgnoreWrites) return;
            lock (_gate) foreach (var w in writes) Values[(w.Scheme, w.Setting, w.Ac)] = w.Value;
        }

        public uint ReadValue(Guid scheme, Guid sub, Guid setting, bool ac)
        {
            if (ReadValueFails) throw new IOException("cannot read back");
            lock (_gate) return Values[(scheme, setting, ac)];
        }
        public uint? TryReadValue(Guid scheme, Guid sub, Guid setting, bool ac) { lock (_gate) return Values.TryGetValue((scheme, setting, ac), out var v) ? v : null; }

        public async Task RunAsync(PowerPlanOp op)
        {
            Log("op " + op.Op);
            lock (_gate) Ops.Add(op);
            await Task.Yield();
            if (OpError is not null) throw OpError;
            lock (_gate)
            {
                switch (op.Op)
                {
                    case PowerPlanOp.Duplicate:
                        Plans.Add((op.NewScheme, op.Name!, ""));
                        foreach (var k in Values.Keys.Where(k => k.Item1 == op.Scheme).ToList()) Values[(op.NewScheme, k.Item2, k.Item3)] = Values[k];
                        break;
                    case PowerPlanOp.Rename:
                        var i = Plans.FindIndex(p => p.Id == op.Scheme);
                        Plans[i] = (op.Scheme, op.Name ?? Plans[i].Name, op.Description ?? Plans[i].Description);
                        break;
                    case PowerPlanOp.CreateKos:
                        Plans.Add((op.Scheme, KosPowerPlans.Find(op.Scheme)!.Name, "KOS"));
                        foreach (var k in Values.Keys.Where(k => k.Item1 == PlanB).ToList()) Values[(op.Scheme, k.Item2, k.Item3)] = Values[k];
                        break;
                    case PowerPlanOp.Delete: Plans.RemoveAll(p => p.Id == op.Scheme); break;
                    case PowerPlanOp.RemoveValue: NotStored.Add((op.Scheme, op.Setting, op.Ac)); break;
                    case PowerPlanOp.SetHidden: if (op.Hidden) HiddenOverride.Add(op.Setting); else HiddenOverride.Remove(op.Setting); break;
                }
            }
        }

        public bool Verify(PowerPlanOp op, DateTime startedUtc) => VerifyResult;

        public PowerSettingInfo ReadSetting(Guid scheme, Guid sub, Guid setting) { Log("readsetting"); return Meta(scheme, setting); }

        public KosPowerPlan? Recommended { get; set; } = KosPowerPlans.All[0];
        public List<KosPlanDifference> Differences { get; } = new();
        public KosPowerPlan? KosRecommended() => Recommended;
        public bool DifferencesFail { get; set; }
        public IReadOnlyList<KosPlanDifference> KosDifferences(KosPowerPlan plan) => DifferencesFail ? throw new InvalidOperationException("no access") : Differences;
        public IReadOnlyList<KosPlanSetting> KosSkipped(KosPowerPlan plan) => [plan.Settings[0]];
    }

    sealed class Rig
    {
        public required PowerPageViewModel Page { get; init; }
        public required FakePower Svc { get; init; }
        public Queue<(bool Ok, string Text, bool Checked)> Answers { get; } = new();
        public List<(string Title, string Initial, string? ValidNameProblem, string? EmptyNameProblem)> Prompts { get; } = new();
        public int Posted;
    }

    static Rig NewRig()
    {
        var svc = new FakePower();
        Rig? rig = null;
        var page = new PowerPageViewModel(Array.Empty<ICatalogItem>(), svc,
            (title, message, initial, validate, checkText) =>
            {
                rig!.Prompts.Add((title, initial, validate("ok name"), validate("")));
                return rig.Answers.Count > 0 ? rig.Answers.Dequeue() : (false, "", false);
            },
            a => { rig!.Posted++; a(); });
        rig = new Rig { Page = page, Svc = svc };
        return rig;
    }

    static async Task WaitUntil(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException("The view model did not finish in 10 s.");
            await Task.Delay(5);
        }
    }

    /// <summary>Waits until the page is idle (a command ends with a reload): twice, with a pause between.</summary>
    static async Task Settle(PowerPageViewModel page)
    {
        await WaitUntil(() => !page.IsBusy);
        await Task.Delay(60);
        await WaitUntil(() => !page.IsBusy);
    }

    static async Task Run(PowerPageViewModel page, ICommand command)
    {
        command.Execute(null);
        await Settle(page);
    }

    /// <summary>Shown: plans read, the active plan selected and its settings listed.</summary>
    static async Task<Rig> Shown()
    {
        var rig = NewRig();
        await rig.Page.RefreshAsync();
        rig.Svc.ForgetCalls();
        return rig;
    }

    static List<PowerSettingViewModel> Rows(Rig r) => r.Page.Groups.SelectMany(g => g.Visible).ToList();
    static PowerSettingViewModel Row(Rig r, Guid setting) => r.Page.Groups.SelectMany(g => g.Settings).First(s => s.Info.Setting == setting);
    static async Task SelectPlan(Rig r, Guid id)
    {
        r.Page.SelectedPlan = r.Page.Plans.First(p => p.Id == id);
        await WaitUntil(() => r.Page.SelectedPlan?.Id == id && r.Page.PlanDescription == r.Svc.Plans.First(p => p.Id == id).Description);
        await Settle(r.Page);
    }

    // ---------- KOS plans ----------

    [Fact]
    public void HomeSaysAKosPlanMadeForAnotherProcessor()
    {
        KosPowerPlan intel = KosPowerPlans.All[0], ryzen = KosPowerPlans.All[2];
        string Text(Guid id, string name, KosPowerPlan? mine) => HomeViewModel.PlanText(new PowerPlan(id, name, true), mine);
        Assert.Equal("KOS Intel", Text(intel.Scheme, "KOS Intel", intel));
        Assert.Equal(Txt.KosPlanWrongPc("KOS Ryzen", "KOS Intel"), Text(ryzen.Scheme, "KOS Ryzen", intel));
        Assert.Equal(Txt.KosPlanWrongPc("KOS Ryzen", null), Text(ryzen.Scheme, "KOS Ryzen", null));
        Assert.Equal("Balanced", Text(Guid.NewGuid(), "Balanced", intel));
    }

    static KosPlanRow Kos(Rig r, string id) => r.Page.KosPlans.Single(p => p.Plan.Id == id);

    [Fact]
    public async Task OnlyThePlanOfThisPcIsRecommendedAndNoneIsMadeByOpeningThePage()
    {
        var rig = await Shown();
        Assert.Equal(["intel"], rig.Page.KosPlans.Where(p => p.IsRecommended).Select(p => p.Plan.Id));
        Assert.DoesNotContain(Txt.KosPlanOtherPc, Kos(rig, "intel").Notes);
        Assert.Contains(Txt.KosPlanOtherPc, Kos(rig, "ryzen").Notes);
        Assert.Contains(Txt.KosPlanNotTried, Kos(rig, "ryzen").Notes);
        Assert.All(rig.Page.KosPlans, p => Assert.False(p.IsInstalled || p.IsActive));
        Assert.Null(rig.Page.KosWarning);
        Assert.Empty(rig.Svc.Ops);
    }

    [Fact]
    public async Task UseMakesThePlanOnceAndActivatesIt()
    {
        var rig = await Shown();
        var row = Kos(rig, "intel");
        await Run(rig.Page, row.UseCommand);

        Assert.Equal((PowerPlanOp.CreateKos, row.Plan.Scheme), (Assert.Single(rig.Svc.Ops).Op, rig.Svc.Ops[0].Scheme));
        Assert.Equal(row.Plan.Scheme, rig.Svc.Active);
        Assert.True(row.IsActive);
        Assert.False(row.UseCommand.CanExecute(null));
        Assert.Equal(row.Plan.Scheme, rig.Page.SelectedPlan?.Id);

        rig.Svc.Active = PlanA; // back to Balanced, then to the installed plan: it isn't made again, so its edits stay
        await rig.Page.RefreshAsync();
        await Run(rig.Page, row.UseCommand);
        Assert.Single(rig.Svc.Ops);
        Assert.Equal(row.Plan.Scheme, rig.Svc.Active);
    }

    [Fact]
    public async Task APlanThatCannotBeMadeLeavesTheActiveOne()
    {
        var rig = await Shown();
        rig.Svc.OpError = new InvalidOperationException("refused");
        await Run(rig.Page, Kos(rig, "intel").UseCommand);
        Assert.Empty(rig.Svc.Activated);
        Assert.Equal(PlanA, rig.Svc.Active);
        Assert.True(rig.Page.IsError);
    }

    [Fact]
    public async Task APlanForAnotherProcessorWarnsOnceActive()
    {
        var rig = await Shown();
        await Run(rig.Page, Kos(rig, "ryzen-x3d").UseCommand);
        Assert.Contains(Txt.KosPlanX3D, rig.Page.Message);
        Assert.Equal(Txt.KosPlanWrongPc("KOS Ryzen X3D", "KOS Intel"), rig.Page.KosWarning);
    }

    [Fact]
    public async Task AnOpenedPlanSaysWhatDiffersAndResetPutsItBack()
    {
        var rig = await Shown();
        var row = Kos(rig, "intel");
        Assert.False(row.ResetCommand.CanExecute(null)); // not installed
        await Run(rig.Page, row.UseCommand);
        rig.Svc.Differences.Add(new(SubCpu, Boost, true, 0, 2));
        row.IsOpen = true;
        await WaitUntil(() => row.Differences.Count == 1);
        Assert.Equal(Txt.KosPlanDifference("Boost mode", Txt.PowerAc, "Disabled", "Aggressive"), row.Differences[0]);
        Assert.Contains(row.Plan.Settings[0].Name, row.Skipped);

        await Run(rig.Page, row.ResetCommand);
        Assert.Equal((PowerPlanOp.ResetKos, row.Plan.Scheme), (rig.Svc.Ops[^1].Op, rig.Svc.Ops[^1].Scheme));
    }

    [Fact]
    public async Task AComparisonThatFailsSaysWhy_NotThatSomethingDiffers()
    {
        var rig = await Shown();
        var row = Kos(rig, "intel");
        await Run(rig.Page, row.UseCommand);
        rig.Svc.DifferencesFail = true;
        row.IsOpen = true;
        await WaitUntil(() => row.DifferencesText == "no access");
        Assert.Empty(row.Differences);

        rig.Svc.DifferencesFail = false;
        row.IsOpen = false;
        row.IsOpen = true;
        await WaitUntil(() => row.DifferencesText == Txt.KosPlanNoDifferences);
    }

    [Fact]
    public async Task TheOlderKosPlanIsSaidToStay()
    {
        var rig = NewRig();
        rig.Svc.Plans.Add((KosPowerPlans.Previous, "CoreVeeAir's", ""));
        await rig.Page.RefreshAsync();
        Assert.Contains(Txt.KosPlanPrevious, Kos(rig, "intel").Notes);
        Assert.DoesNotContain(Txt.KosPlanPrevious, Kos(rig, "ryzen").Notes);
    }

    // ---------- reading ----------

    [Fact]
    public void ConstructingThePageReadsNothingAndOffersNoAction()
    {
        var rig = NewRig();

        Assert.Empty(rig.Svc.Calls);
        Assert.True(rig.Page.IsAc);
        Assert.True(rig.Page.Modes[0].IsSelected);
        Assert.False(rig.Page.ActivateCommand.CanExecute(null));
        Assert.False(rig.Page.ApplyCommand.CanExecute(null));
        Assert.False(rig.Page.DiscardCommand.CanExecute(null));
        Assert.False(rig.Page.RenameCommand.CanExecute(null));
        Assert.True(rig.Page.ImportCommand.CanExecute(null));
        Assert.True(rig.Page.RestoreDefaultsCommand.CanExecute(null));
        Assert.Equal("", rig.Page.PlanStatus);
    }

    [Fact]
    public async Task RefreshReadsThePlansSelectsTheActiveOneAndListsItsVisibleSettings()
    {
        var rig = NewRig();

        await rig.Page.RefreshAsync();

        Assert.Equal(new[] { "Balanced — " + Txt.Active, "High performance" }, rig.Page.Plans.Select(p => p.Display));
        Assert.Equal(PlanA, rig.Page.SelectedPlan?.Id);
        Assert.Equal(Txt.PlanIsActive, rig.Page.PlanStatus);
        Assert.Equal("The balanced plan.", rig.Page.PlanDescription);
        Assert.Equal(new[] { "Sleep", "Processor" }, rig.Page.Groups.Select(g => g.Name)); // the hidden group stays out
        Assert.Equal(new[] { "Sleep after", "Hybrid sleep", "Boost mode" }, Rows(rig).Select(r => r.Name)); // so does the hidden setting
        Assert.Null(rig.Page.LoadError);
        Assert.Equal("10", Row(rig, SleepAfter).Text);
        Assert.False(rig.Page.NoMatches);
    }

    [Fact]
    public async Task APlanListThatCannotBeReadIsShownAsALoadError()
    {
        var rig = NewRig();
        rig.Svc.ListError = new InvalidOperationException("PowrProf failed");

        await rig.Page.RefreshAsync();

        Assert.Equal(Txt.PowerPlansFailed("PowrProf failed"), rig.Page.LoadError);
        Assert.True(rig.Page.HasLoadError);
        Assert.Empty(rig.Page.Plans);
    }

    [Fact]
    public async Task APlanThatCannotBeReadNamesItInTheLoadError()
    {
        var rig = NewRig();
        rig.Svc.ReadError = new IOException("access denied");

        await rig.Page.RefreshAsync();

        Assert.Equal(Txt.PowerPlanReadFailed("Balanced", "access denied"), rig.Page.LoadError);
        Assert.Empty(rig.Page.Groups);
    }

    [Fact]
    public async Task AdvancedShowsTheHiddenGroupAndTheHiddenSettings()
    {
        var rig = await Shown();

        rig.Page.ShowAdvanced = true;

        Assert.Equal(new[] { "Sleep", "Processor", "Secret group" }, rig.Page.Groups.Select(g => g.Name));
        Assert.Contains("Unlisted option", Rows(rig).Select(r => r.Name));
        rig.Page.ShowAdvanced = false;
        Assert.Equal(2, rig.Page.Groups.Count);
    }

    [Fact]
    public async Task SearchMatchesNameDescriptionAndTechnicalIdAndOpensTheGroupsThatMatch()
    {
        var rig = await Shown();

        rig.Page.SearchText = "boost";
        Assert.Equal(new[] { "Boost mode" }, Rows(rig).Select(r => r.Name));
        Assert.True(rig.Page.Groups.Single().IsExpanded);

        rig.Page.SearchText = "keeps memory"; // description
        Assert.Equal(new[] { "Hybrid sleep" }, Rows(rig).Select(r => r.Name));

        rig.Page.SearchText = SleepAfter.ToString("D"); // technical text (the setting id)
        Assert.Equal(new[] { "Sleep after" }, Rows(rig).Select(r => r.Name));

        rig.Page.SearchText = "nothing like it";
        Assert.True(rig.Page.NoMatches);
        rig.Page.ClearSearchCommand.Execute(null);
        Assert.Equal("", rig.Page.SearchText);
        Assert.Equal(3, Rows(rig).Count);
    }

    [Fact]
    public async Task SwitchingToBatteryShowsTheBatteryValues()
    {
        var rig = await Shown();
        Assert.Equal("10", Row(rig, SleepAfter).Text);

        rig.Page.SelectModeCommand.Execute("dc");

        Assert.False(rig.Page.IsAc);
        Assert.True(rig.Page.Modes[1].IsSelected);
        Assert.False(rig.Page.Modes[0].IsSelected);
        Assert.Equal("5", Row(rig, SleepAfter).Text);
        Assert.Equal("Off", Row(rig, Hybrid).SelectedChoice?.Label);
        rig.Page.SelectModeCommand.Execute("ac");
        Assert.Equal("10", Row(rig, SleepAfter).Text);
    }

    // ---------- choosing a plan ----------

    [Fact]
    public async Task ChoosingAnotherPlanReadsItAndShowsItsValuesAndAChosenPlanTwiceReadsNothing()
    {
        var rig = await Shown();

        await SelectPlan(rig, PlanB);

        Assert.Equal(Txt.PlanNotActive, rig.Page.PlanStatus);
        Assert.Equal("0", Row(rig, SleepAfter).Text);
        Assert.Equal("Fast.", rig.Page.PlanDescription);
        Assert.True(rig.Page.ActivateCommand.CanExecute(null));
        rig.Svc.ForgetCalls();
        rig.Page.SelectedPlan = rig.Page.Plans.First(p => p.Id == PlanB);
        await Task.Delay(60);
        Assert.Empty(rig.Svc.Calls);
    }

    [Fact]
    public async Task ChoosingAnotherPlanDiscardsUnsavedEditsAndSaysSo()
    {
        var rig = await Shown();
        await Run(rig.Page, rig.Page.RestoreDefaultsCommand); // leaves a message on the page
        Assert.NotNull(rig.Page.Message);
        Row(rig, SleepAfter).Text = "15";
        Assert.Equal(1, rig.Page.PendingCount);

        await SelectPlan(rig, PlanB);

        Assert.Null(rig.Page.Message);          // discarding clears the old message too
        Assert.Equal(0, rig.Page.PendingCount);
        Assert.Contains(Toasted(), t => t.Message == Txt.PendingDiscarded(1) && t.Kind == ToastKind.Info);
        Assert.Equal("0", Row(rig, SleepAfter).Text);
    }

    [Fact]
    public async Task ChoosingAnotherPlanWhileASaveRunsIsRefusedAndPostedBackToTheUi()
    {
        var rig = await Shown();
        Row(rig, SleepAfter).Text = "15";
        var gate = new ManualResetEventSlim();
        rig.Svc.WriteGate = gate;
        rig.Page.ApplyCommand.Execute(null);
        await WaitUntil(() => rig.Page.IsBusy && rig.Svc.Calls.Contains("write 1"));

        rig.Page.SelectedPlan = rig.Page.Plans.First(p => p.Id == PlanB);

        Assert.Equal(1, rig.Posted);
        Assert.Equal(PlanA, rig.Page.SelectedPlan?.Id); // unchanged
        gate.Set();
        await Settle(rig.Page);
    }

    // ---------- editing and saving ----------

    [Fact]
    public async Task ATypedNumberIsCheckedAgainstTheSettingAndOnlyAValidOneBecomesAPendingEdit()
    {
        var rig = await Shown();
        var row = Row(rig, SleepAfter);

        row.Text = "abc";
        Assert.Equal(Txt.PowerEnterNumber, row.Error);
        Assert.False(rig.Page.ApplyCommand.CanExecute(null)); // an invalid value blocks Apply

        row.Text = "7"; // step is 5
        Assert.Equal(Txt.PowerNotAStep(5, 0), row.Error);

        row.Text = "200";
        Assert.Equal(Txt.PowerOutOfRange(0, 100, "minutes"), row.Error);
        Assert.Equal(0, rig.Page.PendingCount);

        row.Text = "15";
        Assert.Null(row.Error);
        Assert.True(row.IsModified);
        Assert.True(row.IsModifiedHere);
        Assert.Equal(1, rig.Page.PendingCount);
        Assert.Equal(Txt.PowerPending(1), rig.Page.PendingText);
        Assert.True(rig.Page.ApplyCommand.CanExecute(null));

        row.Text = "10"; // back to the saved value: nothing pending
        Assert.False(row.IsModified);
        Assert.Equal(0, rig.Page.PendingCount);
    }

    [Fact]
    public async Task AnInvalidValueBlocksApplyEvenWhenAnotherRowHasAValidEdit()
    {
        var rig = await Shown();
        var boost = Row(rig, Boost);
        boost.SelectedChoice = boost.Choices.First(c => c.Label == "Aggressive");
        Assert.True(rig.Page.ApplyCommand.CanExecute(null));

        Row(rig, SleepAfter).Text = "abc";

        Assert.False(rig.Page.ApplyCommand.CanExecute(null));
        Row(rig, SleepAfter).Text = "10";
        Assert.True(rig.Page.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task AChoiceIsPendingOnlyWhenItDiffersFromTheSavedValue()
    {
        var rig = await Shown();
        var row = Row(rig, Boost);

        row.SelectedChoice = row.Choices.First(c => c.Label == "Aggressive");
        Assert.True(row.IsModified);
        Assert.Equal("Aggressive", row.SelectedChoice?.Label);
        Assert.Equal(1, rig.Page.PendingCount);

        row.SelectedChoice = row.Choices.First(c => c.Label == "Enabled"); // the saved value
        Assert.False(row.IsModified);
        Assert.Equal(0, rig.Page.PendingCount);
    }

    [Fact]
    public async Task AnEditForAcAndOneForBatteryAreKeptApartAndDiscardClearsBoth()
    {
        var rig = await Shown();
        var row = Row(rig, SleepAfter);
        row.Text = "15";
        rig.Page.IsAc = false;
        Assert.Equal("5", row.Text);       // the battery value is shown
        Assert.False(row.IsModifiedHere);  // nothing edited for battery yet
        Assert.True(row.IsModified);       // but the AC edit is still pending
        Row(rig, Hybrid).SelectedChoice = Row(rig, Hybrid).Choices.First(c => c.Label == "On"); // another row edited in battery mode
        Assert.Equal(2, rig.Page.PendingCount);  // the AC edit of the first row still counts
        row.Text = "20";
        Assert.Equal(2, rig.Page.PendingCount); // one setting, two values
        rig.Page.IsAc = true;
        Assert.Equal("15", row.Text);      // the AC edit is shown again

        Assert.True(rig.Page.DiscardCommand.CanExecute(null));
        rig.Page.DiscardCommand.Execute(null);

        Assert.Equal(0, rig.Page.PendingCount);
        Assert.Equal("10", row.Text);
        Assert.False(rig.Page.DiscardCommand.CanExecute(null));
    }

    [Fact]
    public async Task ApplyWritesOnlyTheEditedValuesReadsThemBackAndReportsTheSave()
    {
        var rig = await Shown();
        Row(rig, SleepAfter).Text = "15";
        Row(rig, Boost).SelectedChoice = Row(rig, Boost).Choices.First(c => c.Label == "Aggressive");
        rig.Page.IsAc = false;
        Row(rig, SleepAfter).Text = "20";
        rig.Page.IsAc = true;

        await Run(rig.Page, rig.Page.ApplyCommand);

        var writes = Assert.Single(rig.Svc.Writes);
        Assert.Equal(3, writes.Count);
        Assert.All(writes, w => Assert.Equal(PlanA, w.Scheme));
        Assert.Contains(writes, w => w.Setting == SleepAfter && w.Ac && w.Value == 15 && w.Subgroup == SubSleep && !w.Custom);
        Assert.Contains(writes, w => w.Setting == SleepAfter && !w.Ac && w.Value == 20);
        Assert.Contains(writes, w => w.Setting == Boost && w.Ac && w.Value == 2 && w.Subgroup == SubCpu);
        Assert.Equal(Txt.PowerSaved(3), rig.Page.Message);
        Assert.False(rig.Page.IsError);
        Assert.Equal(0, rig.Page.PendingCount);
        Assert.Equal("15", Row(rig, SleepAfter).Text); // the screen shows what the plan holds now
    }

    [Fact]
    public async Task AValueThatDoesNotReadBackIsReportedAsNotConfirmedAndTheScreenShowsWhatTheSystemHas()
    {
        var rig = await Shown();
        rig.Svc.IgnoreWrites = true;
        Row(rig, SleepAfter).Text = "15";

        await Run(rig.Page, rig.Page.ApplyCommand);

        Assert.Equal(Txt.PowerNotConfirmed(1, 1), rig.Page.Message);
        Assert.True(rig.Page.IsError);
        Assert.Equal("10", Row(rig, SleepAfter).Text);
    }

    [Fact]
    public async Task AValueThatCannotBeReadBackCountsAsNotConfirmed()
    {
        var rig = await Shown();
        rig.Svc.ReadValueFails = true;
        Row(rig, SleepAfter).Text = "15";

        await Run(rig.Page, rig.Page.ApplyCommand);

        Assert.Equal(Txt.PowerNotConfirmed(1, 1), rig.Page.Message);
        Assert.True(rig.Page.IsError);
    }

    [Fact]
    public async Task TheActivePlanIsSelectedEvenWhenItIsNotTheFirstInTheList()
    {
        var rig = NewRig();
        rig.Svc.Active = PlanB;

        await rig.Page.RefreshAsync();

        Assert.Equal(PlanB, rig.Page.SelectedPlan?.Id);
        Assert.Equal(Txt.PlanIsActive, rig.Page.PlanStatus);
    }

    [Fact]
    public async Task AFailedWriteIsAnErrorAndKeepsTheEditsAndACancelledPromptIsOnlyAMessage()
    {
        var rig = await Shown();
        Row(rig, SleepAfter).Text = "15";

        rig.Svc.WriteError = new InvalidOperationException("access denied");
        await Run(rig.Page, rig.Page.ApplyCommand);
        Assert.Equal("access denied", rig.Page.Message);
        Assert.True(rig.Page.IsError);
        Assert.Equal(1, rig.Page.PendingCount); // the edit is still there to retry

        rig.Svc.WriteError = new ElevationCancelledException();
        await Run(rig.Page, rig.Page.ApplyCommand);
        Assert.Equal(new ElevationCancelledException().Message, rig.Page.Message);
        Assert.False(rig.Page.IsError);
        Assert.Equal(1, rig.Page.PendingCount);
    }

    [Fact]
    public async Task WhileASaveRunsTheCommandsAreOffTheMessageSaysApplyingAndTheyComeBack()
    {
        var rig = await Shown();
        Row(rig, SleepAfter).Text = "15";
        var gate = new ManualResetEventSlim();
        rig.Svc.WriteGate = gate;

        rig.Page.ApplyCommand.Execute(null);
        await WaitUntil(() => rig.Svc.Calls.Contains("write 1"));

        Assert.True(rig.Page.IsBusy);
        Assert.Equal(Txt.Applying, rig.Page.Message);
        Assert.False(rig.Page.DiscardCommand.CanExecute(null));
        Assert.False(rig.Page.RestoreDefaultsCommand.CanExecute(null));
        Assert.False(rig.Page.ImportCommand.CanExecute(null));
        Assert.False(Row(rig, Hybrid).RemoveValueCommand.CanExecute(null)); // idle it is offered for an unedited stored value
        gate.Set();
        await Settle(rig.Page);
        Assert.True(rig.Page.RestoreDefaultsCommand.CanExecute(null));
        Assert.True(Row(rig, Hybrid).RemoveValueCommand.CanExecute(null));
    }

    // ---------- activating a plan ----------

    [Fact]
    public async Task ActivatingAPlanChecksWhichPlanIsActiveNowAndReloadsThePlans()
    {
        var rig = await Shown();
        await SelectPlan(rig, PlanB);

        await Run(rig.Page, rig.Page.ActivateCommand);

        Assert.Equal(new[] { PlanB }, rig.Svc.Activated);
        Assert.Equal(Txt.PlanActivated("High performance"), rig.Page.Message);
        Assert.False(rig.Page.IsError);
        Assert.Equal(Txt.PlanIsActive, rig.Page.PlanStatus);
        Assert.False(rig.Page.ActivateCommand.CanExecute(null)); // it is the active one now
    }

    [Fact]
    public async Task AnActivationWindowsDoesNotConfirmOrThatFailsIsAnError()
    {
        var rig = await Shown();
        await SelectPlan(rig, PlanB);

        rig.Svc.IgnoreActivate = true;
        await Run(rig.Page, rig.Page.ActivateCommand);
        Assert.Equal(Txt.PlanNotConfirmed, rig.Page.Message);
        Assert.True(rig.Page.IsError);

        rig.Svc.ActivateError = new InvalidOperationException("powrprof says no");
        await Run(rig.Page, rig.Page.ActivateCommand);
        Assert.Equal("powrprof says no", rig.Page.Message);
        Assert.True(rig.Page.IsError);
    }

    // ---------- managing plans ----------

    [Fact]
    public async Task PlanOperationsAreRefusedWhileThereAreUnsavedEditsAndNothingRuns()
    {
        var rig = await Shown();
        Row(rig, SleepAfter).Text = "15";

        foreach (var command in new[] { rig.Page.SaveCopyCommand, rig.Page.RenameCommand, rig.Page.DeletePlanCommand, rig.Page.RestoreDefaultsCommand })
            await Run(rig.Page, command);

        Assert.Equal(4, Toasted().Count(t => t.Message == Txt.PowerPendingFirst && t.Kind == ToastKind.Warning));
        Assert.Empty(rig.Svc.Ops);
        Assert.Empty(rig.Prompts);
    }

    [Fact]
    public async Task SavingACopyAsksForANameCreatesThePlanAndOpensIt()
    {
        var rig = await Shown();
        rig.Answers.Enqueue((true, "My plan", false));

        await Run(rig.Page, rig.Page.SaveCopyCommand);

        var op = Assert.Single(rig.Svc.Ops);
        Assert.Equal(PowerPlanOp.Duplicate, op.Op);
        Assert.Equal(PlanA, op.Scheme);
        Assert.Equal("My plan", op.Name);
        Assert.NotEqual(Guid.Empty, op.NewScheme);
        var prompt = Assert.Single(rig.Prompts);
        Assert.Equal(Txt.CopyName("Balanced"), prompt.Initial);
        Assert.Null(prompt.ValidNameProblem);        // the dialog is given the name rules
        Assert.NotNull(prompt.EmptyNameProblem);
        Assert.Equal(Txt.PlanCopied("My plan"), rig.Page.Message);
        Assert.Equal(op.NewScheme, rig.Page.SelectedPlan?.Id);   // the new plan is opened
        Assert.Contains(rig.Page.Plans, p => p.Name == "My plan");
    }

    [Fact]
    public async Task ACopyIsNotCreatedWhenThePromptIsCancelledOrTheNameIsInvalid()
    {
        var rig = await Shown();

        rig.Answers.Enqueue((false, "Whatever", false));
        await Run(rig.Page, rig.Page.SaveCopyCommand);
        rig.Answers.Enqueue((true, " padded ", false));
        await Run(rig.Page, rig.Page.SaveCopyCommand);

        Assert.Empty(rig.Svc.Ops);
        Assert.Null(rig.Page.Message);
    }

    [Fact]
    public async Task RenamingSendsOnlyWhatChangedAndNothingWhenNothingChanged()
    {
        var rig = await Shown();

        rig.Answers.Enqueue((true, "Renamed", false));
        rig.Answers.Enqueue((true, "The balanced plan.", false)); // description unchanged
        await Run(rig.Page, rig.Page.RenameCommand);
        var rename = Assert.Single(rig.Svc.Ops);
        Assert.Equal(PowerPlanOp.Rename, rename.Op);
        Assert.Equal("Renamed", rename.Name);
        Assert.Null(rename.Description);
        Assert.Equal(Txt.PlanRenamed("Renamed"), rig.Page.Message);

        rig.Answers.Enqueue((true, "Renamed", false)); // same name
        rig.Answers.Enqueue((true, "New text", false));
        await Run(rig.Page, rig.Page.RenameCommand);
        var describe = rig.Svc.Ops[1];
        Assert.Null(describe.Name);
        Assert.Equal("New text", describe.Description);
        Assert.Equal(Txt.PlanDescriptionChanged("Renamed"), rig.Page.Message);

        rig.Answers.Enqueue((true, "Renamed", false));
        rig.Answers.Enqueue((true, "New text", false)); // nothing changed at all
        await Run(rig.Page, rig.Page.RenameCommand);
        Assert.Equal(2, rig.Svc.Ops.Count);

        rig.Answers.Enqueue((true, "Another", false));
        rig.Answers.Enqueue((false, "ignored", false)); // the description prompt cancelled
        await Run(rig.Page, rig.Page.RenameCommand);
        Assert.Equal(2, rig.Svc.Ops.Count);

        rig.Answers.Enqueue((true, " padded ", false)); // a name the rules refuse
        rig.Answers.Enqueue((true, "never asked", false));
        await Run(rig.Page, rig.Page.RenameCommand);
        Assert.Equal(2, rig.Svc.Ops.Count);
    }

    [Fact]
    public async Task TheActivePlanCannotBeDeletedAndAnotherPlanIsDeletedAndTheListReloaded()
    {
        var rig = await Shown();

        await Run(rig.Page, rig.Page.DeletePlanCommand);
        Assert.Empty(rig.Svc.Ops);
        Assert.Contains(Toasted(), t => t.Message == Txt.PowerDeleteActive && t.Kind == ToastKind.Warning);

        await SelectPlan(rig, PlanB);
        await Run(rig.Page, rig.Page.DeletePlanCommand);

        var op = Assert.Single(rig.Svc.Ops);
        Assert.Equal(PowerPlanOp.Delete, op.Op);
        Assert.Equal(PlanB, op.Scheme);
        Assert.Equal(Txt.PlanDeleted("High performance"), rig.Page.Message);
        Assert.Single(rig.Page.Plans);
        Assert.Equal(PlanA, rig.Page.SelectedPlan?.Id); // back to the active plan
    }

    [Fact]
    public async Task RestoringTheDefaultPlansRunsTheOperationAndReloads()
    {
        var rig = await Shown();

        await Run(rig.Page, rig.Page.RestoreDefaultsCommand);

        Assert.Equal(PowerPlanOp.RestoreDefaults, Assert.Single(rig.Svc.Ops).Op);
        Assert.Equal(Txt.PlansRestored, rig.Page.Message);
        Assert.False(rig.Page.IsError);
    }

    [Fact]
    public async Task AnOperationWindowsDoesNotConfirmOrThatFailsIsAnErrorAndACancelledPromptIsNot()
    {
        var rig = await Shown();

        rig.Svc.VerifyResult = false;
        await Run(rig.Page, rig.Page.RestoreDefaultsCommand);
        Assert.Equal(Txt.PowerOpNotConfirmed, rig.Page.Message);
        Assert.True(rig.Page.IsError);

        rig.Svc.VerifyResult = true;
        rig.Svc.OpError = new InvalidOperationException("the elevated process failed");
        await Run(rig.Page, rig.Page.RestoreDefaultsCommand);
        Assert.Equal("the elevated process failed", rig.Page.Message);
        Assert.True(rig.Page.IsError);

        rig.Svc.OpError = new ElevationCancelledException();
        await Run(rig.Page, rig.Page.RestoreDefaultsCommand);
        Assert.Equal(new ElevationCancelledException().Message, rig.Page.Message);
        Assert.False(rig.Page.IsError);
    }

    // ---------- comparing plans ----------

    [Fact]
    public async Task CompareShowsTheOtherPlansValuesMarksTheDifferencesAndCanShowOnlyThose()
    {
        var rig = await Shown();

        rig.Page.Compare = true;
        await WaitUntil(() => Row(rig, SleepAfter).Others is not null);

        var sleep = Row(rig, SleepAfter);
        Assert.True(sleep.Differs);                      // 10 here, 0 in the other plan
        var line = Assert.Single(sleep.Comparison);
        Assert.Equal(Txt.PowerCompareLine("High performance", "0 minutes"), line.Text);
        Assert.True(line.Differs);
        Assert.False(Row(rig, Hybrid).Differs);          // same everywhere
        Assert.False(Assert.Single(Row(rig, Hybrid).Comparison).Differs);

        rig.Page.OnlyDifferent = true;
        Assert.Equal(new[] { "Sleep after", "Boost mode" }, Rows(rig).Select(r => r.Name));

        rig.Page.IsAc = false; // on battery only the other plan's battery values count: sleep-after is equal there
        Assert.DoesNotContain("Sleep after", Rows(rig).Select(r => r.Name));

        rig.Page.Compare = false;
        await WaitUntil(() => Row(rig, SleepAfter).Others is null);
        Assert.Empty(Row(rig, SleepAfter).Comparison);
    }

    // ---------- the menu of a setting ----------

    [Fact]
    public async Task RemovingAStoredValueRunsTheOperationForTheShownModeAndReadsThatRowAgain()
    {
        var rig = await Shown();
        var row = Row(rig, SleepAfter);
        Assert.True(row.RemoveValueCommand.CanExecute(null));

        row.Text = "15"; // edited here: removing the stored value is not offered
        Assert.False(row.RemoveValueCommand.CanExecute(null));
        row.Text = "10";
        rig.Page.IsAc = false;
        await Run(rig.Page, row.RemoveValueCommand);

        var op = Assert.Single(rig.Svc.Ops);
        Assert.Equal(PowerPlanOp.RemoveValue, op.Op);
        Assert.Equal(SubSleep, op.Subgroup);
        Assert.Equal(SleepAfter, op.Setting);
        Assert.False(op.Ac);                              // battery was shown
        Assert.Equal(Txt.PowerValueRemoved("Sleep after"), rig.Page.Message);
        Assert.False(row.IsStoredHere);                   // the row was read again
        Assert.True(Row(rig, SleepAfter).Info.StoredAc);  // the AC value is untouched
        Assert.Contains("readsetting", rig.Svc.Calls);
    }

    [Fact]
    public async Task HidingASettingChangesItsAttributeAndItLeavesTheListUnlessAdvancedIsOn()
    {
        var rig = await Shown();

        await Run(rig.Page, Row(rig, Hybrid).ToggleHiddenCommand);

        var op = Assert.Single(rig.Svc.Ops);
        Assert.Equal(PowerPlanOp.SetHidden, op.Op);
        Assert.True(op.Hidden);
        Assert.Equal(Hybrid, op.Setting);
        Assert.Equal(Txt.PowerAttributeChanged("Hybrid sleep", true), rig.Page.Message);
        Assert.DoesNotContain("Hybrid sleep", Rows(rig).Select(r => r.Name));
    }

    [Fact]
    public async Task ShowingASettingThatIsInAHiddenGroupWarnsAndChangesNothing()
    {
        var rig = NewRig();
        rig.Svc.HiddenOverride.Add(SecretSetting); // hidden itself and in a hidden group
        await rig.Page.RefreshAsync();
        rig.Page.ShowAdvanced = true;
        rig.Svc.ForgetCalls();

        await Run(rig.Page, Row(rig, SecretSetting).ToggleHiddenCommand);

        Assert.Empty(rig.Svc.Ops);
        Assert.Contains(Toasted(), t => t.Kind == ToastKind.Warning && t.Message == Txt.PowerSubgroupIsHidden("Secret setting", "Secret group"));
    }

    [Fact]
    public async Task ShowingAHiddenSettingOfAVisibleGroupClearsItsAttribute()
    {
        var rig = await Shown();
        rig.Page.ShowAdvanced = true;

        await Run(rig.Page, Row(rig, HiddenSetting).ToggleHiddenCommand);

        var op = Assert.Single(rig.Svc.Ops);
        Assert.Equal(PowerPlanOp.SetHidden, op.Op);
        Assert.False(op.Hidden);
        Assert.Equal(HiddenSetting, op.Setting);
        Assert.Equal(Txt.PowerAttributeChanged("Unlisted option", false), rig.Page.Message);
        Assert.False(Row(rig, HiddenSetting).IsHidden);
    }

    [Fact]
    public async Task ACustomValueTypedInTheMenuBecomesAnEditAndIsWrittenAsCustom()
    {
        var rig = await Shown();
        var row = Row(rig, Boost); // a list setting: 7 is outside the list

        rig.Answers.Enqueue((true, "7", false));
        row.CustomValueCommand.Execute(null);

        Assert.True(row.IsModified);
        Assert.Equal(1, rig.Page.PendingCount);
        Assert.Equal("1", rig.Prompts.Single().Initial); // the shown value is offered
        await Run(rig.Page, rig.Page.ApplyCommand);
        var write = Assert.Single(Assert.Single(rig.Svc.Writes));
        Assert.Equal(7u, write.Value);
        Assert.True(write.Custom);
    }

    [Fact]
    public async Task ACustomValueThatIsNotANumberOrIsCancelledChangesNothing()
    {
        var rig = await Shown();
        var row = Row(rig, Boost);

        rig.Answers.Enqueue((true, "seven", false));
        row.CustomValueCommand.Execute(null);
        rig.Answers.Enqueue((false, "7", false));
        row.CustomValueCommand.Execute(null);

        Assert.False(row.IsModified);
        Assert.Equal(0, rig.Page.PendingCount);
        Assert.True(row.CustomValueCommand.CanExecute(null));
        Assert.False(Row(rig, SleepAfter).CustomValueCommand.CanExecute(null)); // a range setting has no custom value
    }

    // ---------- coming back to the page ----------

    [Fact]
    public async Task ReturningToThePageKeepsUnsavedEditsAndDoesNotReloadThePlan()
    {
        var rig = await Shown();
        Row(rig, SleepAfter).Text = "15";
        rig.Svc.Values[(PlanA, SleepAfter, true)] = 30; // changed outside the toolbox meanwhile
        rig.Svc.ForgetCalls();

        await rig.Page.RefreshAsync();

        Assert.Equal(1, rig.Page.PendingCount);
        Assert.Equal("15", Row(rig, SleepAfter).Text);
        Assert.DoesNotContain(rig.Svc.Calls, c => c.StartsWith("read ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task IfTheEditedPlanDisappearsTheEditsAreDiscardedNotSentToAnotherPlan()
    {
        var rig = await Shown();
        await SelectPlan(rig, PlanB);
        Row(rig, SleepAfter).Text = "15";
        rig.Svc.Plans.RemoveAll(p => p.Id == PlanB);

        await rig.Page.RefreshAsync();

        Assert.Equal(0, rig.Page.PendingCount);
        Assert.Equal(PlanA, rig.Page.SelectedPlan?.Id);
    }

    // ---------- Phase 18: the window's bar, the filters, the row's line ----------

    [Fact]
    public async Task TheWindowsBarCountsTheUnsavedSettings_AWrongEntryWritesNothing_DiscardEmptiesIt()
    {
        var rig = await Shown();
        var bar = rig.Page.PendingBar!;
        Assert.False(bar.IsVisible);
        var boost = Row(rig, Boost);
        boost.SelectedChoice = boost.Choices.First(c => c.Label == "Aggressive");
        Assert.Equal(1, bar.Count);
        Assert.Equal(Txt.PowerPending(1), bar.Text);

        var sleep = Row(rig, SleepAfter);
        sleep.Text = "abc";                                       // a wrong entry: the closed row's line says it
        Assert.Equal(Txt.PowerEnterNumber, sleep.Line);
        bar.ApplyCommand.Execute(null);                           // the bar's Apply is always there: the page's guard runs inside it
        await Settle(rig.Page);
        Assert.Empty(rig.Svc.Writes);                             // nothing written, not even the valid edit
        Assert.Equal(2, bar.Count);                               // the wrong entry waits too
        Assert.Equal(1, rig.Page.Filters[1].Count);               // Changed counts what would be written
        Assert.Contains(Toasted(), x => x.Message == Txt.FixValueFirst && x.Kind == ToastKind.Warning);

        bar.DiscardCommand.Execute(null);
        Assert.Equal(0, bar.Count);
        Assert.False(bar.IsVisible);
        Assert.Null(sleep.Line);
        Assert.Equal("10", sleep.Text);

        sleep.Text = "abc";                                       // a wrong entry alone: the bar is the only place that discards it (seen in real use)
        Assert.Equal(1, bar.Count);
        Assert.True(bar.IsVisible);
        bar.ApplyCommand.Execute(null);
        await Settle(rig.Page);
        Assert.Empty(rig.Svc.Writes);
        bar.DiscardCommand.Execute(null);
        Assert.False(bar.IsVisible);
        Assert.Equal("10", sleep.Text);
        Assert.Null(sleep.Line);

        boost.SelectedChoice = boost.Choices.First(c => c.Label == "Aggressive");
        bar.ApplyCommand.Execute(null);
        await Settle(rig.Page);
        Assert.Single(rig.Svc.Writes);
        Assert.Equal(0, bar.Count);
    }

    [Fact]
    public async Task ChangedShowsEverySettingWithAnUnsavedChange_InEitherSource_HiddenOnesToo_AndCountsWhatTheBarCounts()
    {
        var rig = await Shown();
        Assert.Equal(new[] { "all", "changed" }, rig.Page.Filters.Select(f => f.Key));
        Assert.Same(rig.Page.Filters[0], rig.Page.SelectedFilter);
        Assert.True(rig.Page.ShowProfiles);
        Assert.Equal(3, rig.Page.Filters[0].Count);               // the three settings that are not hidden
        Assert.Equal(Txt.PowerFilterAll(3), rig.Page.Filters[0].Text);
        Assert.Equal(new[] { Txt.SettingsCount(2), Txt.SettingsCount(1) }, rig.Page.Groups.Select(g => g.CountText));

        var sleep = Row(rig, SleepAfter);
        sleep.Text = "15";                                        // plugged in
        var unlisted = Row(rig, HiddenSetting);                   // hidden in Windows: not on the page until asked for
        unlisted.SelectedChoice = unlisted.Choices.First(c => c.Label == "On");
        Assert.Equal(2, rig.Page.Filters[1].Count);
        Assert.Equal(2, rig.Page.PendingBar!.Count);
        Assert.Equal(Txt.PowerPending(2), rig.Page.Groups[0].CountText);       // the header says it in the bar's words
        Assert.Equal(Txt.SettingsCount(1), rig.Page.Groups[1].CountText);

        rig.Page.SelectedFilter = rig.Page.Filters[1];
        Assert.Equal(new[] { "Sleep after", "Unlisted option" }, Rows(rig).Select(r => r.Name));   // Apply writes the hidden one too
        Assert.Equal(new[] { "Sleep" }, rig.Page.Groups.Select(g => g.Name));
        Assert.False(rig.Page.ShowProfiles);                      // the KOS profiles apply at once: never "changed"

        rig.Page.IsAc = false;                                    // on battery nothing was edited: the same two settings still wait
        Assert.Equal(2, rig.Page.Filters[1].Count);
        Assert.True(sleep.IsModified);
        Assert.Equal(Txt.PowerPending(2), rig.Page.Groups[0].CountText);       // one meaning of "changed": either source
        Assert.Equal(new[] { "Sleep after", "Unlisted option" }, Rows(rig).Select(r => r.Name));
        rig.Page.IsAc = true;

        sleep.Text = "10";                                        // put back: the count follows, the row stays while it is edited
        Assert.Equal(1, rig.Page.Filters[1].Count);
        Assert.Contains(sleep, Rows(rig));

        rig.Page.SelectedFilter = null!;                          // the chip list clearing its selection is not a filter
        Assert.Same(rig.Page.Filters[1], rig.Page.SelectedFilter);
        rig.Page.SelectedFilter = rig.Page.Filters[0];
        Assert.Equal(new[] { "Sleep after", "Hybrid sleep", "Boost mode" }, Rows(rig).Select(r => r.Name));

        rig.Page.ShowAdvanced = true;                             // All is what the switches leave
        Assert.Equal(5, rig.Page.Filters[0].Count);
    }

    // ---------- the real wiring ----------

    [Fact]
    public void TheDefaultConstructorUsesTheRealServiceAndStillReadsNothing()
    {
        var page = new PowerPageViewModel(Array.Empty<ICatalogItem>());

        Assert.Equal("power", page.Key);
        Assert.Empty(page.Plans);
        Assert.Empty(page.Groups);
    }
}
