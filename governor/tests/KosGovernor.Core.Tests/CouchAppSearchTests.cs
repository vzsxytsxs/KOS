using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Phase 26d's name search in the couch app's games grid (shell\couch, through KosCouchCore.dll): the field the filter
/// row's last chip opens, a keyboard's keys and a paired phone's text.</summary>
public sealed partial class CouchAppTests
{
    static readonly string Games3 = "feed games-begin\n" + G("steam:1", "Pokémon Stadium", "Steam", 9) + "\n" + G("steam:2", "Portal", "Steam", 5) + "\n"
        + G("epic:3", "Hades", "Epic", 3) + "\nfeed games-end" + Open;
    /// The field open: the filters (X), along to the last chip, A.
    static string Searching => Games3 + Press("X") + Times("Right", 8) + Press("A");

    [Fact]
    public void TheSearch_IsTheLastChip_AndShowsTheGamesWhoseNameHoldsTheText()
    {
        Assert.Equal("all,Steam,Epic,*,?", At(Games3, "filters"));
        Assert.Equal("1 Filters", At(Searching, "typing zone"));
        Assert.Equal("po steam:1,steam:2", At(Searching + "\nfeed typed\t0\tpo", "query list"));
        Assert.Equal("POKEMON steam:1", At(Searching + "\nfeed typed\t0\tPOKEMON", "query list")); // capitals and accents aside
        Assert.Equal("xyz ", At(Searching + "\nfeed typed\t0\txyz", "query list"));
    }

    [Fact]
    public void Enter_ADirectionDown_OrA_GoesToWhatWasFound_AndBGivesTheSearchUp()
    {
        var typed = Searching + "\nfeed typed\t0\tport";
        const string keyboard = "\nkeyboard"; // a real keyboard: its arrows and Enter go to the games
        foreach (var done in new[] { "\nfeed typed\t1\tport", keyboard + Press("A"), keyboard + Press("Down") })
            Assert.Equal("0 Grid port steam:2", At(typed + done, "typing zone query list"));
        Assert.Equal("0  steam:1,steam:2,epic:3", At(typed + Press("B"), "typing query list"));
        Assert.Equal("0 port", At(typed + "\nfeed typed\t1\t", "typing query"));      // Enter on the phone's untouched field
        Assert.Equal("1 ", At(typed + "\nfeed typed\t0\t", "typing query"));          // erased on the phone: erased here
        Assert.Equal(" steam:1,steam:2,epic:3", At(typed + Press("A", "B"), "query list")); // B on what was found clears it
        Assert.Equal("1", At(typed + Press("Left", "Right", "Up", "X", "Y"), "typing"));      // nothing else leaves the field
        Assert.Equal("0 Controls", At(typed + keyboard + Press("RB"), "typing screen"));
    }

    [Fact]
    public void AKeyboard_TypesAndErases_APairWhole_AndNothingWithTheFieldShut()
    {
        Assert.Equal("ha", At(Searching + "\nchar 104\nchar 97\nchar 100\nchar 8", "query"));
        Assert.Equal("h", At(Searching + "\nchar 104\nchar 55356\nchar 57262\nchar 8", "query")); // an emoji is two units, erased as one
        Assert.Equal("", At(Searching + "\nchar 8", "query"));
        Assert.Equal("a", At(Searching + "\nchar 97\nchar 9\nchar 13\nchar 27", "query"));          // controls are never text
        Assert.Equal("", At(Games3 + "\nchar 104", "query"));
        Assert.Equal("a b", At(Searching + "\nchar 32\nchar 97\nchar 32\nchar 98", "query")); // Space opened it: not the first character
    }

    [Fact]
    public void APhonesText_IsTakenOnlyWithTheFieldOpen_AndOnlyInItsLimits()
    {
        Assert.Equal("", At(Games3 + "\nfeed typed\t0\thades", "query"));
        Assert.Equal("", At(Searching + Press("B") + "\nfeed typed\t0\thades", "query"));
        foreach (var bad in new[] { "typed\t2\thades", "typed\thades", "typed\t0\thades\tx", "typed\t0\t" + new string('a', 201) })
            Assert.Equal("", At(Searching + "\nfeed " + bad, "query"));
        Assert.Equal(200, At(Searching + "\nfeed typed\t0\t" + new string('a', 200), "query").Length);
    }

    [Fact]
    public void AnotherFilter_AndANewOpening_DropTheText_AGameClosedKeepsIt()
    {
        var found = Searching + "\nfeed typed\t1\tpo";
        Assert.Equal(" Steam", At(found + Press("Up", "Left", "Left", "Left", "A"), "query filter"));
        Assert.Equal("", At(found + Open, "query"));
        Assert.Equal("po", At(found + "\nfeed show\tclosed", "query"));
    }

    [Fact]
    public void OpenedWithTheController_AKeyboardOnTheScreenTypes_ErasesAndSpaces()
    {
        Assert.Equal("1 10 0 ", At(Searching, "keys key abc query")); // the focus starts on the first letter
        Assert.Equal("qw", At(Searching + Press("A", "Right", "A"), "query"));
        Assert.Equal("q q", At(Searching + Press("A", "Y", "Y", "X", "A"), "query")); // two spaces, one erased
        Assert.Equal("", At(Searching + Press("Y", "X"), "query")); // no name begins with a space
        Assert.Equal("po 0", At(Searching + "\nfeed typed\t0\tpo" + Press("Y", "X"), "query gi"));
        Assert.Equal("", At(Searching + Press("B"), "query"));
        Assert.Equal("0 0", At(Searching + Press("B"), "keys typing"));
        Assert.Equal("0", At(Searching + "\nkeyboard", "keys"));
        Assert.Equal("1 port", At(Searching + "\nfeed typed\t0\tport", "keys query")); // a phone types beside it
    }

    [Fact]
    public void TheKeysMoveRoundTheRows_AndTheLastRowsAreWide()
    {
        string Key(params string[] presses) => At(Searching + Press(presses), "key");
        Assert.Equal("19", Key("Left"));                       // round the row's end
        Assert.Equal("10", Key("Left", "Right"));
        Assert.Equal("0", Key("Up", "Up"));                    // the top row is the last one up
        Assert.Equal("40", Key("Down", "Down", "Down"));       // the order key, under the first two columns
        Assert.Equal("40", Key("Down", "Down", "Down", "Down"));
        Assert.Equal("41", Key("Right", "Right", "Down", "Down", "Down"));
        Assert.Equal("41", Key("Right", "Right", "Right", "Right", "Right", "Down", "Down", "Down"));
        Assert.Equal("42", Key("Left", "Left", "Left", "Down", "Down", "Down"));
        Assert.Equal("43", Key("Left", "Down", "Down", "Down"));
        Assert.Equal("40", Key("Left", "Down", "Down", "Down", "Right")); // round the last row too
        Assert.Equal("38", Key("Left", "Down", "Down", "Down", "Up"));
        Assert.Equal("32", Key("Right", "Right", "Down", "Down", "Down", "Up"));
    }

    [Fact]
    public void Done_GoesToWhatWasFound_AndTheLettersChangeOrder()
    {
        var typed = Searching + "\nfeed typed\t0\tport";
        var done = typed + Press("Left", "Down", "Down", "Down", "A");
        Assert.Equal("0 0 Grid port steam:2", At(done, "keys typing zone query list"));
        Assert.Equal("0 Grid port", At(typed + "\nfeed typed\t1\tport", "typing zone query")); // the phone's Enter confirms, it types no key

        Assert.Equal("1 a", At(Searching + Press("RB", "A"), "abc query"));
        Assert.Equal("0 q", At(Searching + Press("RB", "LB", "A"), "abc query"));
        Assert.Equal("1", At(Searching + Press("Down", "Down", "Down", "A"), "abc")); // the order key
        Assert.Contains("Tabs:QWERTY", At(Searching + Press("RB"), "hints"));
        Assert.Equal("A:Type,B:Back,X:Erase,Y:Space,|:,Tabs:ABC,Logo:Close couch mode", At(Searching, "hints"));
        Assert.Contains("press do=KeyLayout 1", Run(Searching + Press("LB"))[^1]);
        Assert.Contains("press do=Exit", Run(Searching + Press("Logo"))[^1]); // the logo button still closes couch mode
    }

    [Fact]
    public void WithTheKeyboardUp_TheHeroGoesUp_SoWhatWasFoundShowsAboveIt()
    {
        Assert.Equal("410", At(Searching, "scroll"));
        Assert.Equal("0", At(Searching + "\nkeyboard", "scroll"));
        Assert.Equal("0", At(Searching + Press("B"), "scroll"));
    }
}
