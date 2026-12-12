using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The engine's notices: stacked, the newest at the bottom, at most three, each going at its own time or on a click.</summary>
public class NoticeQueueTests
{
    static Notice Info(string title, string text = "text") => new(title, text, false);
    static Notice Warn(string title, string text = "text") => new(title, text, true);
    static string[] Titles(NoticeQueue q) => q.Shown.Select(e => e.Notice.Title).ToArray();

    [Fact]
    public void TheNewestIsAtTheBottom_AtMostThreeShown()
    {
        var q = new NoticeQueue();
        Assert.True(q.Add(Info("a"), 0, false));
        q.Add(Info("b"), 10, false);
        q.Add(Warn("c"), 20, false);
        Assert.Equal(new[] { "a", "b", "c" }, Titles(q)); // oldest first: the top of the stack
        q.Add(Info("d"), 30, false);
        Assert.Equal(new[] { "b", "c", "d" }, Titles(q)); // a fourth: the oldest goes
        // On screen the last one sits right above the bottom, the others above it.
        Assert.Equal(new[] { 708, 808, 908 }, NoticePopup.Stack(1000, [92, 92, 80], 12, 8));
    }

    [Fact]
    public void AnEqualNoticeOnlyRenewsItsTime()
    {
        var q = new NoticeQueue();
        q.Add(Info("a"), 0, false);
        q.Add(Info("b"), 0, false);
        Assert.True(q.Add(Info("a"), 3000, false));
        Assert.Equal(new[] { "a", "b" }, Titles(q));
        Assert.Equal(3000 + NoticePopup.InfoMs, q.Shown[0].Until);
        q.Add(Info("a", "other text"), 3000, false); // same title, other text: another notice
        Assert.Equal(3, q.Shown.Count);
    }

    [Fact]
    public void EachGoesAtItsOwnTime()
    {
        Assert.Equal(5000u, NoticePopup.InfoMs);
        Assert.Equal(12000u, NoticePopup.WarningMs);
        var q = new NoticeQueue();
        q.Add(Warn("w"), 0, false);
        q.Add(Info("i"), 1000, false);
        Assert.Equal(6000, q.NextExpiry);
        Assert.False(q.Expire(5999));
        Assert.True(q.Expire(6000));
        Assert.Equal(new[] { "w" }, Titles(q));
        Assert.Equal(12000, q.NextExpiry);
        Assert.False(q.Expire(11999));
        Assert.True(q.Expire(12000));
        Assert.Empty(q.Shown);
        Assert.Null(q.NextExpiry);
    }

    [Fact]
    public void AClickClosesOnlyThatOne_AndHandsItsAction()
    {
        var q = new NoticeQueue();
        var opened = 0;
        q.Add(new Notice("Session", "report", false, Click: () => opened++), 0, false);
        q.Add(Info("other"), 0, false);
        var clicked = q.Clicked(q.Shown[0].Id);
        Assert.NotNull(clicked);
        clicked!.Notice.Click!();
        Assert.Equal(1, opened);
        Assert.Equal(new[] { "other" }, Titles(q));
        Assert.Null(q.Clicked(999));
    }

    [Fact]
    public void EndNoticeClosesOnlyThatTitle()
    {
        var q = new NoticeQueue();
        q.Add(Info("Gamemode on"), 0, false);
        q.Add(Warn("Battery"), 0, false);
        q.Add(Info("Gamemode on", "another profile"), 0, false);
        Assert.True(q.End("Gamemode on"));
        Assert.Equal(new[] { "Battery" }, Titles(q));
        Assert.False(q.End("Gamemode on"));
        // Held too: it doesn't come back after the game leaves full screen.
        q.Add(new Notice("Gamemode on", "x", false, StillValid: () => true), 0, true);
        Assert.Single(q.Held);
        q.End("Gamemode on");
        Assert.Empty(q.Held);
        Assert.False(q.Release(0));
    }

    [Fact]
    public void OverAFullScreenGame_InfosWait_WarningsShow_AndOnlyStillValidOnesComeBack()
    {
        var q = new NoticeQueue();
        var valid = true;
        Assert.False(q.Add(new Notice("Gamemode on", "x", false, StillValid: () => valid), 0, true));
        Assert.False(q.Add(Info("no check"), 0, true)); // nothing says it's still worth it: dropped
        Assert.False(q.Add(new Notice("Replay", "x", false, StillValid: () => false), 0, true));
        Assert.False(q.Add(new Notice("Broken", "x", false, StillValid: () => throw new InvalidOperationException()), 0, true));
        Assert.True(q.Add(Warn("Battery low"), 0, true)); // a warning is shown anyway
        Assert.Equal(new[] { "Battery low" }, Titles(q));
        Assert.Equal(3, q.Held.Count);
        Assert.True(q.Release(500));
        Assert.Equal(new[] { "Battery low", "Gamemode on" }, Titles(q));
        Assert.Equal(500 + NoticePopup.InfoMs, q.Shown[1].Until); // its time starts when it shows
        Assert.Empty(q.Held);
        // Held twice: one copy; no longer valid: dropped.
        q.Clear();
        q.Add(new Notice("a", "x", false, StillValid: () => valid), 0, true);
        q.Add(new Notice("a", "x", false, StillValid: () => valid), 0, true);
        Assert.Single(q.Held);
        valid = false;
        Assert.False(q.Release(0));
        Assert.Empty(q.Shown);
    }

    [Theory]
    [InlineData(1040, null, null, 1040)]
    [InlineData(1040, 840, null, 840)]    // an open firewall question in the column
    [InlineData(1040, 840, 600, 600)]     // and the quick panel above it: the higher one
    [InlineData(1040, null, -1, 1040)]    // a window outside the column (-1 here: left of it) doesn't count
    public void TheStackEndsAboveWhatIsOpenInItsColumn(int work, int? firewall, int? panel, int bottom)
    {
        (int, int, int)? Box(int? top) => top switch { null => null, -1 => (0, 400, 100), { } t => (1500, 1860, t) };
        Assert.Equal(bottom, NoticePopup.Bottom(work, 1500, 1860, Box(firewall), Box(panel)));
    }
}
