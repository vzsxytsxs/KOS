using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Phase 26d's controllers in the couch app (shell\couch, through KosCouchCore.dll): the controllers' card of the Controls
/// tab with the light bar option and
/// the controller test as the engine's lines show it.</summary>
public sealed partial class CouchAppTests
{
    /// The controllers' card open (Controls, Controllers).
    static string Pads => OnControl("Pads") + Press("A"); // not a field: Base is another file's, and may not be set yet

    // ---- the light bar ----

    [Fact]
    public void TheLightBarsMode_AndItsOneColor_AreChosenOnTheControllersCard_AndAskedOfTheEngineAsOneNumber()
    {
        Assert.Equal("0,0", At(Pads, "light"));                                // the controller's own, until something is chosen
        // shown as own, off, one color, by battery, by game; asked by the numbers kept: off is 4, the others what they were
        var right = Last(Pads + Press("Right"));
        Assert.Equal(("Light 32", "light\t32"), (Did(right), Verb(right)));     // off
        Assert.Equal("light\t24", Verb(Last(Pads + Press("Left"))));            // round and round: by game
        Assert.Equal("light\t32", Verb(Last(Pads + Press("A"))));               // A (a click) is the next one
        Assert.Equal("light\t8", Verb(Last(Pads + Press("Right", "Right"))));   // one color, the first of the list
        Assert.Equal("light\t16", Verb(Last(Pads + Press("Right", "Right", "Right")))); // by the battery
        Assert.Equal("light\t0", Verb(Last(Pads + Press("Right", "Left"))));    // and back to the controller's own
        // the color's row changes nothing unless the mode is one color
        Assert.Equal("None", Did(Last(Pads + Press("Down", "Right"))));
        Assert.Equal("None", Did(Last(Pads + Press("Right", "Down", "Right")))); // off: no color to choose
        var color = Pads + Press("Right", "Right", "Down");
        Assert.Equal("light\t9", Verb(Last(color + Press("Right"))));
        Assert.Equal("light\t15", Verb(Last(color + Press("Left"))));
        Assert.Equal("None", Did(Last(Pads + Press("Right", "Right", "Right", "Down", "Right")))); // by the battery: no color to choose
        // what the engine says is what is shown (the toolbox's controller card changes it too), and only inside its ranges
        Assert.Equal("4,5", At(Pads + "\nfeed light\t4\t5", "light"));
        foreach (var bad in new[] { "light\t5\t0", "light\t1\t8", "light\t1", "light\t-1\t0", "light\t1\t2\t3" }) Assert.Equal("0,0", At(Pads + "\nfeed " + bad, "light"));
        // B and Close leave the card; no other row asks the engine for a light
        Assert.Equal("None", At(Pads + Press("B"), "note"));
        Assert.Equal(("None", "None"), (At(Pads + Times("Down", 4) + Press("A"), "note"), Did(Last(Pads + Times("Down", 4) + Press("A")))));
        Assert.Equal("4", At(Pads + Times("Down", 9), "pi"));
    }

    // ---- the controller test ----

    [Fact]
    public void TheControllerTest_ShowsWhatTheEngineSays_AndIsLeftByItsEndOrFromTheKeyboard()
    {
        var open = Pads + Times("Down", 2) + Press("A");
        var asked = Last(open);
        Assert.Equal(("PadTest 1", "padtest\t1", "PadTest", ""), (Did(asked), Verb(asked), At(open, "note"), At(open, "test"))); // nothing read yet
        // each reading: the sticks, the triggers, the buttons down now, and every button seen down since the test opened (16 + 32, then 256)
        var live = open + "\nfeed padtest\t500\t-1000\t0\t250\t1000\t2\t48\nfeed padtest\t0\t0\t0\t0\t0\t0\t256";
        Assert.Equal("500,-1000,0,250,1000,2,48,48", At(open + "\nfeed padtest\t500\t-1000\t0\t250\t1000\t2\t48", "test"));
        Assert.Equal("0,0,0,0,0,0,256,304", At(live, "test"));
        // the rest, once the engine measured it: each stick's place, how far it wandered, the dead zone suggested
        Assert.Equal("0,0,0,0,0,0,256,304;30,-10,12,50,0,0,0,30", At(live + "\nfeed padrest\t30\t-10\t12\t50\t0\t0\t0\t30", "test"));
        foreach (var bad in new[] { "padtest\t1001\t0\t0\t0\t0\t0\t0", "padtest\t0\t0\t0\t0\t-1\t0\t0", "padtest\t0\t0\t0\t0\t0\t0", "padtest\t0\t0\t0\t0\t0\t0\tx",
            "padtest\t0\t0\t0\t0\t0\t0\t4294967296", "padrest\t0\t0\t0\t0\t0\t0\t0", "padrest\t0\t0\t0\t0\t0\t0\t0\t2001" })
            Assert.Equal("0,0,0,0,0,0,256,304", At(live + "\nfeed " + bad, "test"));
        // the keyboard: no key does anything there but B (Esc), which leaves it and tells the engine
        Assert.Equal(("None", "PadTest"), (Did(Last(open + Press("A"))), At(open + Press("A", "Down", "RB", "X"), "note")));
        Assert.Equal(("padtest\t0", "Pads 2"), (Verb(Last(open + Press("B"))), At(open + Press("B"), "note pi")));
        // the engine ends it (B held on the controller, or couch mode left the front): back on the card, with nothing asked
        Assert.Equal(("Pads 2", "None"), (At(open + "\nfeed padtest-end", "note pi"), Did(Run(open + "\nfeed padtest-end")[^1])));
        // a line of the test that comes after it was left changes nothing, and a new test starts with nothing seen
        Assert.Equal("", At(open + Press("B") + "\nfeed padtest\t0\t0\t0\t0\t0\t0\t16", "test"));
        Assert.Equal("Pads", At(Pads + "\nfeed padtest-end", "note"));
        Assert.Equal(("PadTest", ""), (At(live + "\nfeed padtest-end" + Press("A"), "note"), At(live + "\nfeed padtest-end" + Press("A"), "test")));
        // a question about the game takes the test's place, and the engine is told the test is over
        Assert.Equal(("padtest\t0", "Stuck"), (Verb(Run(open + "\nfeed note\tstuck")[^1]), At(open + "\nfeed note\tstuck", "note")));
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheControllersScreens_AreDrawnInsideTheScreen_WithABoxForEachRow(int width, int height)
    {
        // the card: its four rows and Close, the focus on the first
        var card = Draw(Pads, width, height).Where(b => b.Part == NoticeButton).OrderBy(b => b.Index).ToList();
        Assert.Equal(new[] { (0, true), (1, false), (2, false), (3, false), (4, false) }, card.Select(b => (b.Index, b.Focus)));
        foreach (var b in card) Inside(b, width, height);
        // the test has nothing to press (its buttons are the controller's), with or without a reading; a PlayStation controller's names fit too
        var test = Pads + Times("Down", 2) + Press("A");
        Assert.DoesNotContain(Draw(test, width, height), b => b.Part == NoticeButton);
        Assert.DoesNotContain(Draw("feed controller\tps\n" + test + "\nfeed padtest\t500\t-1000\t0\t250\t1000\t2\t131071\nfeed padrest\t30\t-10\t12\t50\t0\t0\t0\t30", width, height), b => b.Part == NoticeButton);
    }
}
