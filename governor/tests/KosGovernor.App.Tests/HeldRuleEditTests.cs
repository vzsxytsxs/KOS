using KosGovernor.Core;
using KosGovernor.ViewModels;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.App.Tests;

/// <summary>A program held back only during the game (chosen in a session's report), seen and edited in KOS Governor.</summary>
public class HeldRuleEditTests
{
    [Fact]
    public void SavingItInTheDialogKeepsThatItIsUndone()
    {
        var old = new ProcessRule { Exe = "backup.exe", UndoAtEnd = true, Action = RuleAction.Suspend };
        Assert.True(ConfigViewModel.Edited(new() { Exe = "backup.exe", Action = RuleAction.Suspend }, old).UndoAtEnd);
        Assert.False(ConfigViewModel.Edited(new() { Exe = "backup.exe" }, new()).UndoAtEnd);
        Assert.False(ConfigViewModel.Edited(new() { Exe = "backup.exe" }, null).UndoAtEnd);
    }

    [Fact]
    public void TheListTellsItFromARuleThatStays()
    {
        var rule = new ProcessRule { Exe = "backup.exe", Action = RuleAction.Suspend };
        var stays = Labels.Summary(rule);
        rule.UndoAtEnd = true;
        Assert.Equal(Txt.InterrupterRuleSummary(Txt.GcSuspend), Labels.Summary(rule));
        Assert.NotEqual(stays, Labels.Summary(rule));
    }
}
