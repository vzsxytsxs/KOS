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
}
