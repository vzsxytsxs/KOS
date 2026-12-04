using System.IO;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// KOS Doctor's Repair through the page's real apply: each card's risk question and the Defender question still decide, a "no" is
/// counted as declined, not as a failure. The engine, the raw items' apply and the check after are fakes: nothing is written.
/// </summary>
[Collection("AppPaths.DataRoot")]
public sealed class KosDoctorPageTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-apptests-" + Guid.NewGuid().ToString("N"));
    readonly List<(string Message, ToastKind Kind)> _toasts = new();

    public KosDoctorPageTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = _dir;
        Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    List<(string Message, ToastKind Kind)> Toasted() { lock (_toasts) return _toasts.ToList(); }

    sealed class Confirmer(bool answer) : IRiskConfirmer
    {
        public int Asked;
        public bool Confirm(string title, string consequence, string applyText) { Asked++; return answer; }
    }

    // A High-risk toggle whose setting is a registry value that doesn't exist (reading it is harmless; the fake engine never writes it).
    static Tweak Risky()
    {
        var t = Tweak.Toggle("test-" + Guid.NewGuid().ToString("N"), "Test protection", "A test entry.", "Windows");
        t.Add(new RegistrySetting(Hive.CurrentUser, @"Software\KosAppTests\" + Guid.NewGuid().ToString("N"), "Protection", RegistryValueKind.DWord),
            (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        t.LessSecureOption = Tweak.Off;
        t.KosDefault = Tweak.Off;
        t.HighRisk("The protection is removed.");
        return t;
    }

    static KosItem Item(string id, KosArea area = KosArea.Settings) => new(id, KosSection.Outside, area, "T" + id, "p", "kos", "now", "");
    static KosReport Report(params KosItem[] items) => new(items, 10, 0, null, null, new KosSnapshot(), new KosSnapshot());

    Confirmer? _defender;

    (KosStatePageViewModel Page, List<string> Engine, List<string> Raw) Page(Tweak t, bool tweakAnswer, bool defenderAnswer, KosReport after)
    {
        _defender = new Confirmer(defenderAnswer);
        var engine = new List<string>();
        var raw = new List<string>();
        var card = new TweakViewModel(t, new Confirmer(tweakAnswer), (tw, option, ct, started, confirmed) =>
        {
            engine.Add($"{tw.Id}={option}");
            return Task.FromResult(new OperationResult(true, "applied (fake)", default!));
        });
        var page = new KosStatePageViewModel([card])
        {
            DefenderConfirmer = _defender,
            RawApplier = ids => { raw.AddRange(ids); return Task.CompletedTask; },
            Recheck = () => Task.FromResult<KosReport?>(after),
        };
        return (page, engine, raw);
    }

    static async Task WaitUntil(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) await Task.Delay(25);
        Assert.True(done());
    }

    [Fact]
    public async Task ANoToARiskQuestionLeavesOnlyThatItem_AndCountsAsDeclined()
    {
        var t = Risky();
        var (tweak, defender, plain) = (Item("tweak:" + t.Id), Item("e:def", KosArea.Defender), Item("e:raw"));
        var (page, engine, raw) = Page(t, tweakAnswer: false, defenderAnswer: false, after: Report(tweak, defender)); // e:raw read back as repaired
        page.Show(Report(tweak, defender, plain));
        page.ShowDoctorPlan(Report(tweak, defender, plain));

        page.DoctorRepairCommand.Execute(null); // the page's own apply, not a replaced one
        await WaitUntil(() => Toasted().Any(x => x.Message == Txt.KosDeclined(2)));

        Assert.Empty(engine);                                      // the High-risk entry never reached the engine
        Assert.Equal(new[] { "e:raw" }, raw);                       // the Defender item was left out, the plain one went on
        Assert.Contains((Txt.KosApplied(1, 1), ToastKind.Success), Toasted());
        Assert.DoesNotContain(Toasted(), x => x.Kind == ToastKind.Error);
    }

    [Fact]
    public async Task WhenEveryItemIsDeclinedNothingClaimsSuccess()
    {
        var t = Risky();
        var tweak = Item("tweak:" + t.Id);
        var (page, engine, raw) = Page(t, tweakAnswer: false, defenderAnswer: true, after: Report(tweak));
        page.Show(Report(tweak));
        page.ShowDoctorPlan(Report(tweak));

        page.DoctorRepairCommand.Execute(null);
        await WaitUntil(() => Toasted().Any(x => x.Message == Txt.KosDeclined(1)));

        Assert.Empty(engine);
        Assert.Empty(raw);
        Assert.Equal(0, _defender!.Asked); // no Defender item: no Defender question
        Assert.DoesNotContain(Toasted(), x => x.Message.Contains("back to the KOS state"));
    }

    [Fact]
    public async Task AYesToTheDefenderQuestionSendsItsItems_AndADeclinedOneNeverWarns()
    {
        var t = Risky();
        var defender = Item("e:def", KosArea.Defender);
        var (page, _, raw) = Page(t, tweakAnswer: true, defenderAnswer: true, after: Report());
        page.Show(Report(defender));
        page.ShowDoctorPlan(Report(defender));
        page.DoctorRepairCommand.Execute(null);
        await WaitUntil(() => Toasted().Any(x => x.Message == Txt.KosApplied(1, 1)));
        Assert.Equal(1, _defender!.Asked);
        Assert.Equal(new[] { "e:def" }, raw);
        Assert.Contains((Txt.KosDefenderNote, ToastKind.Warning), Toasted());

        // declined, and gone from the check after (Windows changed it meanwhile): KOS changed nothing, so no Defender warning
        lock (_toasts) _toasts.Clear();
        var (page2, _, raw2) = Page(t, tweakAnswer: true, defenderAnswer: false, after: Report());
        page2.Show(Report(defender));
        page2.ShowDoctorPlan(Report(defender));
        page2.DoctorRepairCommand.Execute(null);
        await WaitUntil(() => Toasted().Any(x => x.Message == Txt.KosDeclined(1)));
        Assert.Empty(raw2);
        Assert.DoesNotContain(Toasted(), x => x.Message == Txt.KosDefenderNote);
    }
}
