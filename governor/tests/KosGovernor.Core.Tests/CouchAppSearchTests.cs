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
        foreach (var done in new[] { "\nfeed typed\t1\tport", Press("A"), Press("Down") })
            Assert.Equal("0 Grid port steam:2", At(typed + done, "typing zone query list"));
        Assert.Equal("0  steam:1,steam:2,epic:3", At(typed + Press("B"), "typing query list"));
        Assert.Equal("0 port", At(typed + "\nfeed typed\t1\t", "typing query"));      // Enter on the phone's untouched field
        Assert.Equal("1 ", At(typed + "\nfeed typed\t0\t", "typing query"));          // erased on the phone: erased here
        Assert.Equal(" steam:1,steam:2,epic:3", At(typed + Press("A", "B"), "query list")); // B on what was found clears it
        Assert.Equal("1", At(typed + Press("Left", "Right", "Up", "X", "Y"), "typing"));      // nothing else leaves the field
        Assert.Equal("0 Controls", At(typed + Press("RB"), "typing screen"));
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
}
