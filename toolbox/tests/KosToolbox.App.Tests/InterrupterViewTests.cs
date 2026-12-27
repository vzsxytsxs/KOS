using KosGovernor.Core;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

public class InterrupterViewTests
{
    static GamemodeSession Session(params Interrupter[] list) => new() { Profile = "A", Interrupters = new() { Samples = 2, Seconds = 10, List = [.. list] } };
    static Interrupter I(InterrupterKind kind, string title = "") => new() { Exe = "backup.exe", Title = title, Kind = kind, Ms = 124, Times = 310 };
    readonly GovernorConfig _config = new() { Profiles = [new() { Name = "A" }] };
    InterruptersView View(GamemodeSession s, string? problem = null, bool efficiency = true) => new(s, _config, efficiency, change => { if (problem is not null) return problem; change(_config); return null; });

    [Fact]
    public void ARowSaysWhoHowMuchAndNothingIsChosenAlready()
    {
        var row = Assert.Single(View(Session(I(InterrupterKind.Program, "Contoso Backup"))).Rows);
        Assert.Equal(("Contoso Backup", "backup.exe · a program", "12.4 ms of waiting a second, 31 times"), (row.Name, row.What, row.Amount));
        Assert.Equal((true, InterrupterChoice.Nothing), (row.CanChoose, row.Selected.Value));
        Assert.Equal([InterrupterChoice.Nothing, InterrupterChoice.Efficiency, InterrupterChoice.Suspend], row.Choices.Select(c => c.Value));
        Assert.Empty(_config.Active.OnEnable.Rules);
    }

    [Fact]
    public void SuspendIsOfferedOnlyForAnOrdinaryProgram()
    {
        foreach (var kind in Enum.GetValues<InterrupterKind>())
        {
            var row = View(Session(I(kind))).Rows[0];
            Assert.Equal(kind == InterrupterKind.Program, row.Choices.Any(c => c.Value == InterrupterChoice.Suspend));
            Assert.Equal(row.Choices.Count > 1, row.CanChoose);
            Assert.NotEmpty(Txt.InterrupterWhat(kind));
        }
    }

    [Fact]
    public void AChoiceIsSavedAndShownNextTimeAndAFailureShowsTheOldOne()
    {
        var row = View(Session(I(InterrupterKind.Program))).Rows[0];
        row.Selected = row.Choices[2];
        Assert.Equal(RuleAction.Suspend, Assert.Single(_config.Active.OnEnable.Rules).Action);
        Assert.Equal(InterrupterChoice.Suspend, View(Session(I(InterrupterKind.Program))).Rows[0].Selected.Value);

        var refused = View(Session(I(InterrupterKind.Program)), "needs administrator").Rows[0];
        refused.Selected = refused.Choices[0];
        Assert.Equal(InterrupterChoice.Suspend, refused.Selected.Value);
        Assert.Single(_config.Active.OnEnable.Rules);
    }

    [Fact]
    public void ARuleOfTheUsersOrUnreadableRulesLeaveNoChoiceAndSayWhy()
    {
        _config.Active.OnEnable.Rules.Add(new() { Exe = "backup.exe", Priority = CpuPriority.Idle });
        var own = View(Session(I(InterrupterKind.Program))).Rows[0];
        Assert.Equal((false, Txt.InterrupterOwnRule), (own.CanChoose, own.Why));
        var unread = new InterruptersView(Session(I(InterrupterKind.Program)), null, true, _ => null).Rows[0];
        Assert.Equal((false, Txt.InterrupterNoConfig), (unread.CanChoose, unread.Why));
        Assert.Equal("", View(Session(I(InterrupterKind.Windows))).Rows[0].Why);
    }

    [Fact]
    public void EfficiencyModeIsNotOfferedWhereWindowsHasNone()
    {
        var view = View(Session(I(InterrupterKind.Program)), efficiency: false);
        var row = view.Rows[0];
        Assert.Contains(Txt.InterrupterEfficiencyOff, view.Note);
        Assert.DoesNotContain(Txt.InterrupterEfficiencyOff, View(Session(I(InterrupterKind.Program))).Note);
        Assert.DoesNotContain(Txt.InterrupterEfficiencyOff, View(Session(I(InterrupterKind.Windows)), efficiency: false).Note); // nobody there could have it
        Assert.Equal([InterrupterChoice.Nothing, InterrupterChoice.Suspend], row.Choices.Select(c => c.Value));
        Assert.Equal((true, ""), (row.CanChoose, row.Why));
        var launcher = View(Session(I(InterrupterKind.Launcher)), efficiency: false).Rows[0];
        Assert.Equal((false, ""), (launcher.CanChoose, launcher.Why));
        InterrupterRules.Choose(_config, "A", "backup.exe", InterrupterChoice.Efficiency); // chosen before it was turned off: shown as it is
        Assert.Equal(InterrupterChoice.Efficiency, View(Session(I(InterrupterKind.Program)), efficiency: false).Rows[0].Selected.Value);
    }

    [Fact]
    public void NobodyIsSaid() => Assert.Equal(Txt.InterrupterNobody, View(Session()).Summary);
}
