using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The tray notice when gamemode turns on: which profile, and the game when automatic gamemode turned it on.</summary>
public class GamemodeNoticeTests
{
    [Fact]
    public void ByTheUser_TheNoticeNamesTheProfile()
        => Assert.Equal("Profile: Competitive.", Engine.GamemodeOnText("Competitive", null));

    [Fact]
    public void Automatic_TheNoticeAlsoNamesTheGame()
        => Assert.Equal("Profile: Default. Turned on automatically: cs2.exe (Counter-Strike 2) started.",
            Engine.GamemodeOnText("Default", "cs2.exe (Counter-Strike 2) started"));

    [Theory]
    [InlineData(1040, 100, 12, null, 928)] // in the corner above the tray
    [InlineData(1040, 100, 12, 840, 728)] // above an open firewall question, not over it
    public void TheNoticeSitsAboveTheTrayOrAboveAFirewallQuestion(int workBottom, int height, int margin, int? firewallTop, int top)
        => Assert.Equal(top, NoticePopup.Stack(NoticePopup.Bottom(workBottom, 1500, 1860, firewallTop is { } f ? (1500, 1860, f) : null), [height], margin, 8)[0]);

    [Theory]
    [InlineData(3, true)] // QUNS_RUNNING_D3D_FULL_SCREEN: a topmost window could take the game out of full screen
    [InlineData(2, false)] // QUNS_BUSY (a borderless full-screen window): shown
    [InlineData(5, false)] // QUNS_ACCEPTS_NOTIFICATIONS
    [InlineData(0, false)] // the state couldn't be read: shown
    public void TheNoticeWaitsOnlyForExclusiveFullScreen(int state, bool skip) => Assert.Equal(skip, NoticePopup.Skip(state));

    [Theory]
    [InlineData(false, false, 3, true)] // "Gamemode on" over an exclusive full-screen game: held back
    [InlineData(true, false, 3, false)] // KOS Start's warning (the way back to a Start menu): shown anyway
    [InlineData(true, true, 3, true)]   // low battery, killswitch on: they wait for the game (decision 0059)
    [InlineData(false, false, 5, false)]
    [InlineData(true, true, 5, false)]
    public void AWarningIsShownEvenOverFullScreen(bool warning, bool canWait, int state, bool held)
        => Assert.Equal(held, NoticePopup.Hold(new Notice("t", "x", warning, HoldOverGame: canWait), state));

    [Theory]
    [InlineData(true, false, true)] // KOS Start chosen, Windows' menu renamed away: only the engine starts a menu
    [InlineData(true, true, false)] // Windows' menu there: it opens without the engine
    [InlineData(false, false, false)] // another menu (Open-Shell renames Windows' too)
    [InlineData(false, true, false)]
    public void TheSignInTaskStays_WhileKosStartIsTheOnlyStartMenu(bool kosStartChosen, bool windowsStart, bool refused)
        => Assert.Equal(refused, SignIn.DisableProblem(kosStartChosen, windowsStart) is not null);

    [Fact]
    public void TurningTheSignInTaskOff_DropsTheChangeWaitingForAGoodBoot() // nothing would confirm it: kept, not put back after two boots
    {
        var guard = KosToolbox.Core.Safety.GuardFiles.Folder; // under the test sandbox's TheKOS
        Directory.CreateDirectory(guard);
        File.WriteAllText(KosToolbox.Core.Safety.GuardFiles.Pending, "boots=0\r\nconfirm=120\r\nchange=hvci on off\r\n");
        File.WriteAllText(KosToolbox.Core.Safety.GuardFiles.UndoScript, "@echo off\r\n");
        SignIn.DropBootGuard();
        Assert.False(File.Exists(KosToolbox.Core.Safety.GuardFiles.Pending));
        Assert.False(File.Exists(KosToolbox.Core.Safety.GuardFiles.UndoScript));
        SignIn.DropBootGuard(); // nothing pending: nothing to do
    }

    [Fact]
    public void AShortTextKeepsOneLineOfRoom_ALongOneGrows()
    {
        Assert.Equal(NoticePopup.Height(0), NoticePopup.Height(20));
        Assert.True(NoticePopup.Height(60) > NoticePopup.Height(20));
    }
}
