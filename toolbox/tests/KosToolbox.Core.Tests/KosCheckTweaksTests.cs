using KosToolbox.Core.KosState;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>KosCheck's catalog part with fake settings, history and readings: the KOS default, the user's own option, entries without a KOS default, Windows Start next to its .old.</summary>
public sealed class KosCheckTweaksTests
{
    static readonly DateTime At = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    static Tweak T(string id) => Tweak.Toggle(id, "Name " + id, "d", "page");
    static HistoryEntry Applied(string id, string option) => new() { At = At, TweakId = id, Option = option, After = option };
    static TweakState Reads(string option) => new(TweakStatus.Matched, option, null);

    static (List<KosItem> Items, int Compared, int Unreadable) Check(IReadOnlyList<Tweak> withDefault, IEnumerable<Tweak> others, IEnumerable<HistoryEntry> history,
        Dictionary<string, TweakState> now, bool startMenuBoth = false)
    {
        var items = new List<KosItem>();
        int compared = 0, unreadable = 0;
        var all = withDefault.Concat(others).ToDictionary(t => t.Id);
        KosCheck.CheckTweaks(withDefault, _ => Tweak.On, history.GroupBy(e => e.TweakId).ToDictionary(g => g.Key, g => g.Last()),
            id => all.GetValueOrDefault(id), t => now[t.Id], () => startMenuBoth, items, ref compared, ref unreadable, () => { }, default);
        return (items, compared, unreadable);
    }

    [Fact]
    public void AtTheKosDefault_NothingIsReported_OtherwiseOutsideAgainstTheDefault()
    {
        var t = T("a");
        Assert.Empty(Check(new[] { t }, [], [], new() { ["a"] = Reads(Tweak.On) }).Items);

        var (items, compared, _) = Check(new[] { t }, [], [], new() { ["a"] = Reads(Tweak.Off) });
        var item = Assert.Single(items);
        Assert.Equal(("tweak:a", KosSection.Outside, Txt.Enabled, Txt.Disabled, null), (item.Id, item.Section, item.Expected, item.Current, item.Option));
        Assert.Equal(1, compared);
    }

    [Fact]
    public void TheUsersOwnOption_IsReportedAgainstThatOption_AndReappliedAtIt()
    {
        var t = T("a");
        var history = new[] { Applied("a", Tweak.On), Applied("a", Tweak.Off) };   // the latest change is the user's: off

        // still as the user left it: a toolbox change, not something to fix
        var left = Assert.Single(Check(new[] { t }, [], history, new() { ["a"] = Reads(Tweak.Off) }).Items);
        Assert.Equal((KosSection.Toolbox, Tweak.Off), (left.Section, left.Option));

        // an update put the KOS default back: that undid the user's choice, so it is reported against "off" and Reapply applies "off"
        var undone = Assert.Single(Check(new[] { t }, [], history, new() { ["a"] = Reads(Tweak.On) }).Items);
        Assert.Equal((KosSection.Outside, Txt.Disabled, Txt.Enabled, Tweak.Off), (undone.Section, undone.Expected, undone.Current, undone.Option));

        // a restore (no option) or a change that didn't read back isn't the user's choice: the KOS default applies
        foreach (var h in new[] { new HistoryEntry { At = At, TweakId = "a", Option = null, After = Tweak.Off }, new HistoryEntry { At = At, TweakId = "a", Option = Tweak.Off, After = null } })
            Assert.Empty(Check(new[] { t }, [], new[] { h }, new() { ["a"] = Reads(Tweak.On) }).Items);
    }

    [Fact]
    public void WithoutAKosDefault_OnlyTheUsersChoicesThatNoLongerReadAsLeftAreReported()
    {
        var nd = T("nd");
        var history = new[] { Applied("nd", Tweak.On) };

        Assert.Equal((0, 1, 0), Check([], new[] { nd }, history, new() { ["nd"] = Reads(Tweak.On) }) is var a ? (a.Items.Count, a.Compared, a.Unreadable) : default);

        var (items, compared, _) = Check([], new[] { nd }, history, new() { ["nd"] = Reads(Tweak.Off) });
        var item = Assert.Single(items);
        Assert.Equal(("tweak:nd", KosSection.Outside, Txt.Enabled, Txt.Disabled, Tweak.On, Txt.KosYourChoiceDetail(At)),
            (item.Id, item.Section, item.Expected, item.Current, item.Option, item.Detail));
        Assert.Equal(1, compared);

        Assert.Equal((0, 1, 1), Check([], new[] { nd }, history, new() { ["nd"] = new(TweakStatus.ReadError, null, "x") }) is var r ? (r.Items.Count, r.Compared, r.Unreadable) : default);
        Assert.Equal((0, 0, 0), Check([], new[] { nd }, history, new() { ["nd"] = new(TweakStatus.Unavailable, null, "x") }) is var u ? (u.Items.Count, u.Compared, u.Unreadable) : default);
        // a restore, or an id the catalog no longer has: nothing
        Assert.Empty(Check([], new[] { nd }, new[] { new HistoryEntry { At = At, TweakId = "nd", Option = null, After = Tweak.On } }, new() { ["nd"] = Reads(Tweak.Off) }).Items);
        Assert.Empty(Check([], [], history, new()).Items);
        // an entry with a KOS default is compared once, in the first part
        Assert.Single(Check(new[] { nd }, [], history, new() { ["nd"] = Reads(Tweak.Off) }).Items);
    }

    [Fact]
    public void WindowsStartBackNextToItsOld_IsShownNotOffered_AnyOtherReadErrorIsCounted()
    {
        var start = T(KosUpdateReport.StartMenuId);
        var now = new Dictionary<string, TweakState> { [start.Id] = new(TweakStatus.ReadError, null, "both") };

        var item = Assert.Single(Check(new[] { start }, [], [], now, startMenuBoth: true).Items);
        Assert.Equal((KosSection.Outside, Txt.KosStartMenuBoth, Txt.StartMenuHostBoth, true), (item.Section, item.Current, item.NotFixable, item.Machine));

        var unread = Check(new[] { start }, [], [], now, startMenuBoth: false);
        Assert.Equal((0, 1, 1), (unread.Items.Count, unread.Compared, unread.Unreadable));

        // another entry that can't be read isn't the Start menu, whatever the files say
        var other = T("other");
        Assert.Equal(1, Check(new[] { other }, [], [], new() { ["other"] = new(TweakStatus.ReadError, null, "x") }, startMenuBoth: true).Unreadable);
    }
}
