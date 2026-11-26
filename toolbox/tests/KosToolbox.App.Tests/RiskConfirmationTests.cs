using System.IO;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// A High-risk entry never applies its risky option unless the user confirms. The view model gets a fake confirmation and a fake
/// engine: nothing is written to the system (the setting it reads is a registry value that does not exist).
/// </summary>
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
        public Task<OperationResult> ApplyAsync(Tweak t, string option, CancellationToken ct, Action? started)
        {
            Applied.Add(option);
            return Task.FromResult(new OperationResult(true, "applied (fake)", default!));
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
        var vm = new TweakViewModel(tweak, confirmer, engine.ApplyAsync);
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
        Assert.Empty(engine.Applied);
        var asked = Assert.Single(confirmer.Asked);
        Assert.Contains("The protection is removed.", asked.Message);
        Assert.Contains("Test protection", asked.Title);
    }

    [Fact]
    public async Task ConfirmingAppliesTheRiskyOptionOnce()
    {
        var (confirmer, engine) = (new FakeConfirmer(true), new FakeEngine());
        var vm = await Loaded(Entry(TweakRisk.High), confirmer, engine);

        Assert.True(await vm.ApplyAsync(Tweak.Off));

        Assert.Equal([Tweak.Off], engine.Applied);
        Assert.Single(confirmer.Asked);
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
}
