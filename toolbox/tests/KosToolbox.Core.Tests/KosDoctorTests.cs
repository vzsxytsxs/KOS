using KosToolbox.Core.KosState;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>KOS Doctor's plan from a made-up check: only what changed outside the toolbox, never the user's own choices.</summary>
public sealed class KosDoctorTests
{
    static KosItem Item(string id, KosSection s, KosArea a = KosArea.Settings, string? notFixable = null) =>
        new(id, s, a, "T " + id, "p", "kos", "now", "") { NotFixable = notFixable };

    static KosReport Report(params KosItem[] items) => new(items, 100, 0, null, null, new KosSnapshot(), new KosSnapshot());

    static Tweak Entry(string id, bool high)
    {
        var t = Tweak.Toggle(id, "Test " + id, "A test entry.", "Windows");
        t.LessSecureOption = Tweak.Off;
        if (high) t.HighRisk("The protection is removed.");
        return t;
    }

    [Fact]
    public void OnlyWhatChangedOutsideTheToolboxIsRepaired_TheRestIsCountedOrListed()
    {
        var risky = Entry("risky", high: true);
        var plain = Entry("plain", high: false);
        var report = Report(
            Item("tweak:risky", KosSection.Outside),
            Item("tweak:plain", KosSection.Outside),
            Item("r:defender", KosSection.Outside, KosArea.Defender),
            Item("r:raw", KosSection.Outside),
            Item("r:locked", KosSection.Outside, notFixable: "in use"),
            Item("tweak:mine", KosSection.Toolbox),
            Item("r:other", KosSection.Other),
            Item("r:other2", KosSection.Other));
        var plan = KosDoctor.Plan(report, id => id switch { "risky" => risky, "plain" => plain, _ => null }, _ => Tweak.Off);

        Assert.Equal(new[] { "tweak:risky", "tweak:plain", "r:defender", "r:raw" }, plan.Repair.Select(r => r.Item.Id));
        // the High-risk entry's KOS option and the Defender item ask first; the others apply directly
        Assert.Equal(new[] { true, false, true, false }, plan.Repair.Select(r => r.AsksFirst));
        Assert.Equal("r:locked", Assert.Single(plan.NotFixable).Id);
        Assert.Equal(1, plan.LeftAsChosen);
        Assert.Equal(2, plan.Other);
        Assert.False(plan.Empty);
    }

    [Fact]
    public void TurningUacOffOnAnOldBasicInstallAsksFirst()
    {
        // A PC installed as Basic before 2026-12-13 has UAC on; the Basic default is now off, so the check lists UAC as changed outside the toolbox.
        var uac = KosToolbox.Core.Catalog.KosCatalog.Tweaks.Single(t => t.Id == "uac");
        var plan = KosDoctor.Plan(Report(Item("tweak:uac", KosSection.Outside)), id => id == "uac" ? uac : null, t => t.DefaultFor(KosToolbox.Core.SystemInfo.KosProfile.Basic));
        Assert.True(Assert.Single(plan.Repair).AsksFirst);
    }

    [Fact]
    public void TheSafeOptionOfAHighRiskEntryDoesntAsk_AndNothingOutsideIsAnEmptyPlan()
    {
        var risky = Entry("risky", high: true);
        var plan = KosDoctor.Plan(Report(Item("tweak:risky", KosSection.Outside)), _ => risky, _ => Tweak.On);
        Assert.False(Assert.Single(plan.Repair).AsksFirst);

        var none = KosDoctor.Plan(Report(Item("tweak:mine", KosSection.Toolbox), Item("r:o", KosSection.Other)), _ => null, _ => null);
        Assert.True(none.Empty);
        Assert.Empty(none.NotFixable);
    }
}
