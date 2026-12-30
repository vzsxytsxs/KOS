using System.IO;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// A High-risk entry never applies its risky option unless the user confirms. The view model gets a fake confirmation and a fake
/// engine: nothing is written to the system (the setting it reads is a registry value that does not exist).
/// </summary>
[Collection("AppPaths.DataRoot")] // the data folder is a static: classes that point it at a temp folder run one at a time
public sealed class RiskConfirmationTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-apptests-" + Guid.NewGuid().ToString("N"));

    public RiskConfirmationTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = _dir; // backups and history are read from here, never from the user's data
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ } }

    sealed class FakeConfirmer(bool answer) : IRiskConfirmer
    {
        public List<(string Title, string Message, string Button)> Asked { get; } = new();
        public bool Confirm(string title, string consequence, string applyText) { Asked.Add((title, consequence, applyText)); return answer; }
    }

    sealed class FakeEngine
    {
        public List<string> Applied { get; } = new();
        public List<RestoreTarget> Restored { get; } = new();
        /// <summary>What the view model said about the user's confirmation on each call: it must always be "confirmed" when it reaches the engine.</summary>
        public List<bool> Confirmed { get; } = new();
        /// <summary>When set, applying fails with this message.</summary>
        public string? Fail { get; init; }
        public Task<OperationResult> ApplyAsync(Tweak t, string option, CancellationToken ct, Action? started, bool confirmed)
        {
            Applied.Add(option);
            Confirmed.Add(confirmed);
            return Task.FromResult(new OperationResult(Fail is null, Fail ?? "applied (fake)", default!));
        }
        public Task<OperationResult> RestoreAsync(Tweak t, RestoreTarget target, CancellationToken ct, Action? started, bool confirmed)
        {
            Restored.Add(target);
            Confirmed.Add(confirmed);
            return Task.FromResult(new OperationResult(true, "restored (fake)", default!));
        }
    }

    // A toggle whose setting is a registry value that doesn't exist: reading it is harmless and the fake engine never writes it.
    static Tweak Entry(TweakRisk risk)
    {
        var t = Tweak.Toggle("test-" + Guid.NewGuid().ToString("N"), "Test protection", "A test entry.", "Windows");
        t.Add(new RegistrySetting(Hive.CurrentUser, @"Software\KosAppTests\" + Guid.NewGuid().ToString("N"), "Protection", RegistryValueKind.DWord),
            (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        t.LessSecureOption = Tweak.Off;
        if (risk == TweakRisk.High) t.HighRisk("The protection is removed.");
        return t;
    }

    static async Task<TweakViewModel> Loaded(Tweak tweak, FakeConfirmer confirmer, FakeEngine engine)
    {
        var vm = new TweakViewModel(tweak, confirmer, engine.ApplyAsync, engine.RestoreAsync);
        await vm.RefreshAsync();
        Assert.True(vm.CanChange, "the test entry should be readable and changeable");
        return vm;
    }

    [Fact]
    public async Task DecliningTheConfirmationAppliesNothing()
    {
        var (confirmer, engine) = (new FakeConfirmer(false), new FakeEngine());
        var vm = await Loaded(Entry(TweakRisk.High), confirmer, engine);

        var applied = await vm.ApplyAsync(Tweak.Off);

        Assert.False(applied);
        Assert.True(vm.Declined); // KOS state counts it as declined, not as a failure
        Assert.Empty(engine.Applied);
        var asked = Assert.Single(confirmer.Asked);
        Assert.Contains("The protection is removed.", asked.Message);
        Assert.Contains("Test protection", asked.Title);
    }

    [Fact]
    public async Task ADownloadQuestionIsItsOwnDialog_AndCancelAppliesNothing()
    {
        var tweak = Entry(TweakRisk.Normal);
        tweak.Ask = o => o == Tweak.Off ? "Download it?" : null;
        tweak.AskTexts = (Txt.OpenShellAskTitle, Txt.OpenShellAskApply);
        var (confirmer, engine) = (new FakeConfirmer(false), new FakeEngine());
        var vm = await Loaded(tweak, confirmer, engine);

        Assert.False(await vm.ApplyAsync(Tweak.Off));

        Assert.Empty(engine.Applied);
        var asked = Assert.Single(confirmer.Asked);
        Assert.Equal((Txt.OpenShellAskTitle, "Download it?", Txt.OpenShellAskApply), asked);
    }

    /// <summary>The real entry with anti-cheat compatibility on: Cancel turns nothing on, "Turn on" applies it once.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DarkFileDialogsWithAntiCheatCompatibilityOnAreNotTurnedOnWithoutTheConfirmation(bool answer)
    {
        var was = Core.SystemInfo.AntiCheatCompat.OnOverride;
        try
        {
            Core.SystemInfo.AntiCheatCompat.OnOverride = () => true;
            var real = Core.Catalog.KosCatalog.Find("dark-file-dialogs")!;
            var tweak = Entry(TweakRisk.Normal);
            (tweak.Ask, tweak.AskTexts) = (real.Ask, real.AskTexts);
            var (confirmer, engine) = (new FakeConfirmer(answer), new FakeEngine());
            var vm = await Loaded(tweak, confirmer, engine);

            Assert.Equal(answer, await vm.ApplyAsync(Tweak.On));

            Assert.Equal(answer ? [Tweak.On] : [], engine.Applied);
            Assert.Equal((Txt.DarkFileDialogsAskTitle, Txt.DarkFileDialogsAsk, Txt.DarkFileDialogsAskApply), Assert.Single(confirmer.Asked));
        }
        finally { Core.SystemInfo.AntiCheatCompat.OnOverride = was; }
    }

    [Fact]
    public async Task ConfirmingAppliesTheRiskyOptionOnce()
    {
        var (confirmer, engine) = (new FakeConfirmer(true), new FakeEngine());
        var vm = await Loaded(Entry(TweakRisk.High), confirmer, engine);

        Assert.True(await vm.ApplyAsync(Tweak.Off));

        Assert.Equal([Tweak.Off], engine.Applied);
        Assert.False(vm.Declined);
        Assert.Single(confirmer.Asked);
        Assert.Equal([true], engine.Confirmed); // the engine is told the user accepted
    }

    // Saves a state the way the engine does, so the view model's "restore" commands have something to put back.
    static async Task<TweakViewModel> WithSavedState(Tweak tweak, string? savedOption, FakeConfirmer confirmer, FakeEngine engine)
    {
        TweakEngine.Instance.Backups.Record(tweak.Id, new Snapshot { TakenAt = DateTime.Now, Option = savedOption });
        return await Loaded(tweak, confirmer, engine);
    }

    [Fact]
    public async Task RestoringARiskyStateAsksFirst_AndDecliningRestoresNothing()
    {
        var (confirmer, engine) = (new FakeConfirmer(false), new FakeEngine());
        var tweak = Entry(TweakRisk.High);
        var vm = await WithSavedState(tweak, Tweak.Off, confirmer, engine); // the saved state is the risky option

        await vm.RestoreAsync(RestoreTarget.Previous);
        await vm.RestoreAsync(RestoreTarget.Original);

        Assert.Empty(engine.Restored);
        Assert.Equal(2, confirmer.Asked.Count);
    }

    [Fact]
    public async Task RestoringARiskyStateConfirmedTellsTheEngine_AProtectiveOneDoesNotAsk()
    {
        var (confirmer, engine) = (new FakeConfirmer(true), new FakeEngine());
        var risky = await WithSavedState(Entry(TweakRisk.High), Tweak.Off, confirmer, engine);
        await risky.RestoreAsync(RestoreTarget.Previous);
        Assert.Equal([RestoreTarget.Previous], engine.Restored);
        Assert.Equal([true], engine.Confirmed);
        Assert.Single(confirmer.Asked);

        var (quiet, engine2) = (new FakeConfirmer(false), new FakeEngine());
        var safe = await WithSavedState(Entry(TweakRisk.High), Tweak.On, quiet, engine2);
        await safe.RestoreAsync(RestoreTarget.Previous);
        Assert.Equal([RestoreTarget.Previous], engine2.Restored);
        Assert.Empty(quiet.Asked);
    }

    [Fact]
    public async Task TheProtectiveOptionIsAppliedWithoutAsking()
    {
        var (confirmer, engine) = (new FakeConfirmer(false), new FakeEngine());
        var vm = await Loaded(Entry(TweakRisk.High), confirmer, engine);

        Assert.True(await vm.ApplyAsync(Tweak.On));

        Assert.Equal([Tweak.On], engine.Applied);
        Assert.Empty(confirmer.Asked);
    }

    [Fact]
    public void ARestoreWarnsAboutWhatThePcReadsNotAboutTheOptionNamedInTheSavedFile()
    {
        var tweak = Entry(TweakRisk.Normal); // Off is the less secure option
        tweak.SecurityNote = "The protection is off.";
        string? WarnAfterRestore(TweakState? now) => TweakViewModel.WarningFor(tweak, TweakViewModel.OptionToWarnAboutAfterRestore(tweak, now));

        // matched: the option read now (a tampered snapshot that names On while the PC reads Off warns like Off; the PC reading On warns about nothing)
        Assert.Contains("The protection is off.", WarnAfterRestore(new TweakState(TweakStatus.Matched, Tweak.Off, null)));
        Assert.Null(WarnAfterRestore(new TweakState(TweakStatus.Matched, Tweak.On, null)));
        // no option matches (custom values, a value of another shape, an unreadable state): it warns like the less secure option
        foreach (var status in new[] { TweakStatus.Partial, TweakStatus.NotConfigured, TweakStatus.Unknown })
            Assert.Contains("The protection is off.", WarnAfterRestore(new TweakState(status, null, null)));
        Assert.Contains("The protection is off.", WarnAfterRestore(null));
        // an entry with no less secure option never warns
        var plain = Tweak.Toggle("plain-" + Guid.NewGuid().ToString("N"), "Plain", "d", "Windows");
        Assert.Null(TweakViewModel.WarningFor(plain, TweakViewModel.OptionToWarnAboutAfterRestore(plain, new TweakState(TweakStatus.Partial, null, null))));
    }

    [Fact]
    public async Task ANormalEntryNeverAsksEvenForItsLessSecureOption()
    {
        var (confirmer, engine) = (new FakeConfirmer(false), new FakeEngine());
        var vm = await Loaded(Entry(TweakRisk.Normal), confirmer, engine);

        Assert.True(await vm.ApplyAsync(Tweak.Off));

        Assert.Equal([Tweak.Off], engine.Applied);
        Assert.Empty(confirmer.Asked);
    }

    [Fact]
    public async Task EveryCommandThatApplies_KosDefaultIncluded_GoesThroughTheSameConfirmation()
    {
        var (confirmer, engine) = (new FakeConfirmer(false), new FakeEngine());
        var tweak = Entry(TweakRisk.High);
        tweak.KosDefault = Tweak.Off; // the "KOS default" command applies the risky option
        var vm = await Loaded(tweak, confirmer, engine);

        // Execute is async void, but a declined confirmation completes before the first await: nothing is left running.
        vm.KosDefaultCommand.Execute(null);

        Assert.Empty(engine.Applied);
        Assert.Single(confirmer.Asked);
    }

    [Fact]
    public void WithNoWindowToShowItNothingIsConfirmed()
    {
        // The default confirmer, with no Application running (as in a test or a background job): the answer is "no".
        Assert.False(new DialogRiskConfirmer().Confirm("Title", "Message", "Apply"));
    }

    // ----- the row as one line that opens (Phase 18): what used to sit under the name must still be seen -----

    [Fact]
    public async Task AFailedChangeIsSeenOnAClosedRow_TheLineSaysItAndTheRowOpens()
    {
        var vm = await Loaded(Entry(TweakRisk.Normal), new FakeConfirmer(true), new FakeEngine { Fail = "the write was refused (fake)" });
        Assert.False(vm.IsOpen);
        Assert.Equal(vm.StatusDetail, vm.Line);                       // nothing running: the line says why the entry reads as it does, if anything

        Assert.False(await vm.ApplyAsync(Tweak.On));

        Assert.True(vm.IsError);
        Assert.Equal("the write was refused (fake)", vm.Line);        // on the closed line
        Assert.True(vm.IsOpen);                                        // and the row opens: the whole message is read without a click

        // a change that worked says so on the line and leaves the row as the user had it
        var fine = await Loaded(Entry(TweakRisk.Normal), new FakeConfirmer(true), new FakeEngine());
        Assert.True(await fine.ApplyAsync(Tweak.On));
        Assert.Equal("applied (fake)", fine.Line);
        Assert.False(fine.IsOpen);
    }

    [Fact]
    public async Task ASwitchThatAppliedNothingShowsWhatWasReadAgain()
    {
        // the risky side of this entry is "on": the switch's click asks first, and the answer is no
        var tweak = Entry(TweakRisk.Normal);
        tweak.LessSecureOption = Tweak.On;
        tweak.HighRisk("The protection is removed.");
        var (confirmer, engine) = (new FakeConfirmer(false), new FakeEngine());
        var vm = await Loaded(tweak, confirmer, engine);
        Assert.False(vm.IsChoice);                                     // an on/off entry: the row draws a switch
        Assert.False(vm.IsOn);                                         // the value doesn't exist: neither option, read as off
        var raised = 0;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TweakViewModel.IsOn)) raised++; };

        await vm.ToggleAsync();

        Assert.Single(confirmer.Asked);
        Assert.Empty(engine.Applied);                                  // refused: nothing reached the engine
        Assert.False(vm.IsOn);
        Assert.True(raised > 0, "the switch flipped on the click and must be told to show the read state again");

        // from "off" the click asks for "on"; a list entry has no switch
        var plain = await Loaded(Entry(TweakRisk.Normal), new FakeConfirmer(true), engine);
        await plain.ToggleAsync();
        Assert.Equal([Tweak.On], engine.Applied);
        Assert.True(new TweakViewModel(Tweak.Choice("test-choice", "Test list", "A test list.", "Windows", null, null, ("a", "A"), ("b", "B"))).IsChoice);
    }
}

/// <summary>The history's Undo goes through the real engine: declining leaves the setting alone, accepting puts the state back.</summary>
[Collection("AppPaths.DataRoot")]
public sealed class UndoConfirmationTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-apptests-undo-" + Guid.NewGuid().ToString("N"));
    public UndoConfirmationTests() { Directory.CreateDirectory(_dir); AppPaths.DataRoot = _dir; }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ } }

    sealed class Memory(string value) : ISetting
    {
        public string Value = value;
        public string Key => "test:undo";
        public string Display => "test";
        public bool MachineWide => false;
        public string? Unavailable() => null;
        public string? Read() => Value;
        public void Write(string? v) => Value = v!;
    }

    sealed class Answer(bool yes) : IRiskConfirmer
    {
        public int Asked;
        public bool Confirm(string title, string consequence, string applyText) { Asked++; return yes; }
    }

    static (Tweak, Memory, TweakEngine, HistoryEntry) AppliedFromRisky()
    {
        var setting = new Memory("0"); // "0" is the risky option (off)
        var tweak = Tweak.Toggle("undo-" + Guid.NewGuid().ToString("N"), "Protection", "d", "p").Add(setting, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        tweak.LessSecureOption = Tweak.Off;
        tweak.HighRisk("The protection is removed.");
        var engine = new TweakEngine { VerifyDelay = TimeSpan.Zero };
        Assert.True(engine.ApplyAsync(tweak, Tweak.On).GetAwaiter().GetResult().Success);
        return (tweak, setting, engine, engine.History.Load().Last());
    }

    [Fact]
    public async Task DecliningTheUndoToARiskyStateChangesNothing()
    {
        var (tweak, setting, engine, change) = AppliedFromRisky();
        var answer = new Answer(false);

        Assert.Null(await SettingsViewModel.UndoConfirmedAsync(engine, tweak, change, answer));

        Assert.Equal(1, answer.Asked);
        Assert.Equal("1", setting.Value);
    }

    [Fact]
    public async Task AcceptingTheUndoPutsTheRiskyStateBack()
    {
        var (tweak, setting, engine, change) = AppliedFromRisky();

        var r = await SettingsViewModel.UndoConfirmedAsync(engine, tweak, change, new Answer(true));

        Assert.True(r!.Success, r.Message);
        Assert.Equal("0", setting.Value);
    }
}
