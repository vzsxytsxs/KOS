using System.IO;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The A/B tab's real apply path (<see cref="RealAbTweaks"/>) through a tweak card's view model: refused before any run when the option is
/// already set, the High-risk question asked before the runs and only once, a read-back that isn't the option told apart, and Restore going to
/// the state the A/B replaced. The setting lives in memory and the engine is a fake: nothing on the system is read or written.
/// </summary>
[Collection("AppPaths.DataRoot")] // backups are read from the data folder, a static
public sealed class AbTweaksTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-apptests-" + Guid.NewGuid().ToString("N"));

    public AbTweaksTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = _dir;
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ } }

    sealed class MemorySetting(string? value) : ISetting
    {
        public string? Value { get; set; } = value;
        public string Key { get; } = "test:" + Guid.NewGuid().ToString("N");
        public string Display => "in-memory test value";
        public bool MachineWide => false;
        public string? Unavailable() => null;
        public string? Read() => Value;
        public void Write(string? value) => Value = value;
    }

    sealed class FakeConfirmer(bool answer) : IRiskConfirmer
    {
        public int Asked;
        public bool Confirm(string title, string consequence, string applyText) { Asked++; return answer; }
    }

    /// <summary>Writes like the engine: saves the state before (so Restore has it), then the value; <see cref="Writes"/> overrides what it writes.</summary>
    sealed class FakeEngine(Tweak tweak, MemorySetting setting)
    {
        public List<(string Option, bool Confirmed)> Applied { get; } = new();
        public List<RestoreTarget> Restored { get; } = new();
        public string? Writes { get; set; }
        string? _saved;
        public Task<OperationResult> ApplyAsync(Tweak t, string option, CancellationToken ct, Action? started, bool confirmed)
        {
            Applied.Add((option, confirmed));
            _saved = setting.Value;
            TweakEngine.Instance.Backups.Record(t.Id, new Snapshot { TakenAt = DateTime.Now, Option = TweakEngine.Instance.Query(tweak).Option });
            setting.Value = Writes ?? (option == Tweak.On ? "1" : "0");
            return Task.FromResult(new OperationResult(true, "applied (fake)", default!));
        }
        public Task<OperationResult> RestoreAsync(Tweak t, RestoreTarget target, CancellationToken ct, Action? started, bool confirmed)
        {
            Restored.Add(target);
            setting.Value = _saved;
            return Task.FromResult(new OperationResult(true, "restored (fake)", default!));
        }
    }

    static (Tweak, MemorySetting) Entry(string? value, bool highRisk)
    {
        var s = new MemorySetting(value);
        var t = Tweak.Toggle("ab-test-" + Guid.NewGuid().ToString("N"), "Test protection", "A test entry.", "Windows");
        t.Add(s, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        t.LessSecureOption = Tweak.Off;
        if (highRisk) t.HighRisk("The protection is removed.");
        return (t, s);
    }

    static (RealAbTweaks, FakeEngine) Make(Tweak t, MemorySetting s, FakeConfirmer confirmer)
    {
        var engine = new FakeEngine(t, s);
        return (new RealAbTweaks(confirmer, (tw, c) => new TweakViewModel(tw, c, engine.ApplyAsync, engine.RestoreAsync)), engine);
    }

    [Fact]
    public async Task TheOptionAlreadySetIsRefusedBeforeAnyRun()
    {
        var (t, s) = Entry("0", highRisk: false);
        var (ab, engine) = Make(t, s, new FakeConfirmer(true));
        var (problem, before) = await ab.CheckAsync(t, Tweak.Off);
        Assert.Equal(Txt.AbAlreadySet("Disabled"), problem);
        Assert.Equal("Disabled", before);
        Assert.Empty(engine.Applied);
    }

    [Fact]
    public async Task TheHighRiskQuestionComesBeforeTheRunsAndOnlyOnce_AndRestoreGoesBack()
    {
        var (t, s) = Entry("1", highRisk: true);
        var confirmer = new FakeConfirmer(true);
        var (ab, engine) = Make(t, s, confirmer);
        var (problem, before) = await ab.CheckAsync(t, Tweak.Off);
        Assert.Null(problem);
        Assert.Equal("Enabled", before);
        Assert.Equal(1, confirmer.Asked);   // asked before measuring
        Assert.Empty(engine.Applied);

        var (result, now) = await ab.ApplyAsync(t, Tweak.Off);
        Assert.Equal(AbApplied.Applied, result);
        Assert.Equal("Disabled", now);
        Assert.Equal(1, confirmer.Asked);   // not asked again after the runs
        Assert.Equal([(Tweak.Off, true)], engine.Applied);   // and the engine is told it was confirmed

        Assert.Equal("Enabled", await ab.RestoreAsync(t));
        Assert.Equal([RestoreTarget.Previous], engine.Restored);
        Assert.Equal("1", s.Value);
    }

    [Fact]
    public async Task DecliningRefusesBeforeAnyRun()
    {
        var (t, s) = Entry("1", highRisk: true);
        var (ab, engine) = Make(t, s, new FakeConfirmer(false));
        Assert.Equal(Txt.AbDeclined, (await ab.CheckAsync(t, Tweak.Off)).Problem);
        Assert.Empty(engine.Applied);
    }

    [Fact]
    public async Task AWriteThatDoesNotReadBackAsTheOptionIsChanged_NotNothing()
    {
        var (t, s) = Entry("1", highRisk: false);
        var (ab, engine) = Make(t, s, new FakeConfirmer(true));
        engine.Writes = "7";   // matches no option
        Assert.Null((await ab.CheckAsync(t, Tweak.Off)).Problem);
        Assert.Equal(AbApplied.Changed, (await ab.ApplyAsync(t, Tweak.Off)).Result);
    }

    [Fact]
    public async Task RestoringToTheRiskyStateAsks()
    {
        // the A/B moved the tweak from its risky option to its safe one: going back is the risky change, and it asks
        var (t, s) = Entry("0", highRisk: true);
        var confirmer = new FakeConfirmer(true);
        var (ab, engine) = Make(t, s, confirmer);
        Assert.Null((await ab.CheckAsync(t, Tweak.On)).Problem);
        Assert.Equal(AbApplied.Applied, (await ab.ApplyAsync(t, Tweak.On)).Result);
        Assert.Equal(0, confirmer.Asked);   // the safe option asks nothing
        Assert.Equal("Disabled", await ab.RestoreAsync(t));
        Assert.Equal(1, confirmer.Asked);
        Assert.Equal([RestoreTarget.Previous], engine.Restored);
    }

    [Fact]
    public async Task AQuestionAcceptedForASessionThatEndedIsNotReusedByRestore()
    {
        // a risky Previous from an earlier change; this session accepts the same consequence, then ends before applying (cancelled)
        var (t, s) = Entry("1", highRisk: true);
        TweakEngine.Instance.Backups.Record(t.Id, new Snapshot { TakenAt = DateTime.Now, Option = Tweak.Off });
        var confirmer = new FakeConfirmer(true);
        var (ab, engine) = Make(t, s, confirmer);
        Assert.Null((await ab.CheckAsync(t, Tweak.Off)).Problem);
        Assert.Equal(1, confirmer.Asked);
        ab.EndSession();
        await ab.RestoreAsync(t);
        Assert.Equal(2, confirmer.Asked);   // the restore asked its own question
        Assert.Empty(engine.Applied);
    }

    /// <summary>"Another program has Win+V" under an entry whose option is in effect: the line is the warning, read each time the state is.</summary>
    [Fact]
    public async Task AWarningIsTheLineOfAnEntryThatMatches_AndGoesWhenItEnds()
    {
        var (t, s) = Entry("1", false);
        string? warning = "Win+V belongs to another program";
        t.Warning = () => warning;
        var card = new TweakViewModel(t, null, (_, _, _, _, _) => throw new InvalidOperationException("nothing is applied here"));
        await card.RefreshAsync();
        Assert.Equal(warning, card.StatusDetail);
        Assert.True(card.ShowDetailLine);
        warning = null;
        await card.RefreshAsync();
        Assert.False(card.ShowDetailLine);
        warning = "again"; s.Value = "7"; // no option matches: what was read is said, not the warning
        await card.RefreshAsync();
        Assert.NotEqual("again", card.StatusDetail);
    }
}
