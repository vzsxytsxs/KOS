using KosGovernor.Core;
using KosGovernor.ViewModels;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.App.Tests;

/// <summary>The replay page's Automatic clips card: each control writes its own game's setting, and a list's line is its number.</summary>
public sealed class AutoClipRowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Each_control_writes_its_own_games_setting(bool cs2)
    {
        var c = new GovernorConfig();
        var writes = 0;
        var row = new AutoClipRow(() => c, (change, _) => { change(c); writes++; return true; }, cs2);
        var (mine, other) = cs2 ? (c.Replay.AutoClips.Cs2, c.Replay.AutoClips.Lol) : (c.Replay.AutoClips.Lol, c.Replay.AutoClips.Cs2);

        Assert.Equal((false, true), (row.IsOn, row.Win));
        Assert.Equal(cs2 ? Txt.AutoClipKillsInRound(3) : Txt.AutoClipKillsInRow(3), row.Kills);
        row.IsOn = true;
        row.Win = false;
        for (var i = 0; i < row.KillChoices.Count; i++)
        {
            row.Kills = row.KillChoices[i];
            Assert.Equal(i == 0 ? 0 : i + 1, mine.Kills); // Never, 2, 3, 4, 5
            Assert.Equal(row.KillChoices[i], row.Kills);
        }
        Assert.Equal((true, false, 5), (mine.On, mine.Win, mine.Kills));
        Assert.Equal((false, true, 3), (other.On, other.Win, other.Kills));

        var before = writes;
        row.Kills = "something else"; // no line of the list
        row.Kills = row.Kills;
        row.IsOn = true;
        Assert.Equal((5, before), (mine.Kills, writes));
    }

    [Fact]
    public void The_state_line_follows_what_the_engine_says_and_Riots_notice_shows_with_LoL_on()
    {
        var c = new GovernorConfig();
        AutoClipRow Row(bool cs2) => new(() => c, (change, _) => { change(c); return true; }, cs2);
        var (cs2, lol) = (Row(true), Row(false));
        Assert.False(lol.HasNotice);
        cs2.IsOn = lol.IsOn = true;
        Assert.Equal((false, true), (cs2.HasNotice, lol.HasNotice));
        var status = new AutoClipStatus { Cs2 = AutoClipState.Receiving, Lol = AutoClipState.WaitingForGame };
        cs2.Follow(true, status);
        lol.Follow(true, status);
        Assert.Equal((Txt.AutoClipReceiving, Txt.AutoClipWaitsGame), (cs2.State, lol.State));
        cs2.Follow(false, status);
        Assert.Equal(Txt.AutoClipNoEngine, cs2.State);
    }
}
