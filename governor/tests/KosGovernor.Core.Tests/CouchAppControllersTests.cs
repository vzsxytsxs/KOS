using System.Runtime.InteropServices;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Phase 26d's controllers in the couch app (shell\couch, through KosCouchCore.dll): the controllers' card of the Controls
/// tab with the light bar option, the pairing list (what the window's search says is fed here as its lines: no Bluetooth is used) and
/// the controller test as the engine's lines show it.</summary>
public sealed partial class CouchAppTests
{
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchPairListed(int major, int minor, int appearance, string name);

    /// The controllers' card open (Controls, Controllers), and the pairing list open from it (its fourth row).
    static string Pads => OnControl("Pads") + Press("A"); // not fields: Base is another file's, and may not be set yet
    static string Pairing => Pads + Times("Down", 3) + Press("A");
    static string Found => Pairing + "\nfeed pair-device\tBT#1\t0\tWireless Controller\nfeed pair-device\tBT#2\t1\tOld Pad";

    // ---- pairing a controller ----

    [Theory]
    [InlineData(5, 0x02, -1, "Wireless Controller", true)]   // classic Bluetooth: a peripheral that is a gamepad
    [InlineData(5, 0x01, -1, "Stick", true)]                 // or a joystick
    [InlineData(5, 0x12, -1, "Pad with keys", true)]         // whatever else it says it is too (the minor's higher bits)
    [InlineData(5, 0x10, -1, "Keyboard", false)]
    [InlineData(5, 0x03, -1, "Remote", false)]
    [InlineData(4, 0x02, -1, "Headset", false)]              // the same minor under another major is no gamepad
    [InlineData(-1, -1, 0x03C4, "Wireless Controller LE", true)] // Bluetooth LE: its appearance says gamepad
    [InlineData(-1, -1, 0x03C3, "Stick LE", true)]
    [InlineData(-1, -1, 0x03C1, "Keyboard LE", false)]
    [InlineData(-1, -1, -1, "Wireless Controller", false)]   // Windows said nothing of what it is: never by its name alone
    [InlineData(5, 0x02, -1, "", false)]                     // no name yet: it comes with a later line
    public void OnlyAGameController_GoesOnThePairingList(int major, int minor, int appearance, string name, bool listed) =>
        Assert.Equal(listed, KosCouchPairListed(major, minor, appearance, name) != 0);

    [Fact]
    public void ThePairingList_PairsWithA_ForgetsOnlyWhenAskedTwice_AndOneAtATime()
    {
        Assert.Equal("Pads 0", At(Pads, "note pi"));
        Assert.Equal("Pair 0 0", At(Pairing, "note pi radio"));
        Assert.Equal("Wireless Controller|n,Old Pad|p", At(Found, "pairs"));
        // A on one that isn't paired: Windows is asked for that one (by its id), the engine for nothing
        var pair = Last(Found + Press("A"));
        Assert.Equal(("Pair BT#1", ""), (Did(pair), Verb(pair)));
        Assert.Equal("BT#1", At(Found + Press("A"), "busy"));
        // until Windows answers nothing else is asked, of that one or of another
        Assert.Equal("None", Did(Last(Found + Press("A", "A"))));
        Assert.Equal(("None", ""), (Did(Last(Found + Press("A", "Down", "A", "A"))), At(Found + Press("A", "Down", "A", "A"), "ask")));
        // the answer is a toast, and the list shows it paired when the search says so
        Assert.Contains(" toast=Controller paired.", Run(Found + Press("A") + "\nfeed pair-done\tpaired")[^1]);
        Assert.Contains(" toast=That didn't work.", Run(Found + Press("A") + "\nfeed pair-done\tfailed")[^1]);
        var done = Found + Press("A") + "\nfeed pair-done\tpaired\nfeed pair-device\tBT#1\t1\tWireless Controller";
        Assert.Equal(("", "Wireless Controller|p,Old Pad|p"), (At(done, "busy"), At(done, "pairs")));
        // a paired one: the first A only asks, moving away takes the question back, the second A forgets it
        var ask = Found + Press("Down", "A");
        Assert.Equal(("None", "BT#2", ""), (Did(Last(ask)), At(ask, "ask"), At(ask, "busy")));
        Assert.Equal("", At(ask + Press("Up"), "ask"));
        Assert.Equal("None", Did(Last(ask + Press("Up", "Down", "A")))); // asked again from the start
        Assert.Equal(("Forget BT#2", ""), (Did(Last(ask + Press("A"))), Verb(Last(ask + Press("A")))));
        Assert.Contains(" toast=Controller forgotten.", Run(ask + Press("A") + "\nfeed pair-done\tforgot")[^1]);
    }

    [Fact]
    public void ThePairingList_FollowsTheSearch_OnlyWhileItIsOpen_AndHoldsEightAtMost()
    {
        Assert.Equal("Old Pad|p", At(Found + "\nfeed pair-gone\tBT#1", "pairs"));
        Assert.Equal("Renamed|n,Old Pad|p", At(Found + "\nfeed pair-device\tBT#1\t0\tRenamed", "pairs")); // the same id: the same row
        var many = Pairing + string.Concat(Enumerable.Range(0, 12).Select(i => $"\nfeed pair-device\tBT#{i}\t0\tPad {i}"));
        Assert.Equal(8, At(many, "pairs").Split(',').Length);
        Assert.Equal("8", At(many + Times("Down", 20), "pi")); // Close, after the last
        Assert.Equal(60, At(Pairing + "\nfeed pair-device\tBT#1\t0\t" + new string('n', 300), "pairs").Length - 2); // a name is cut, not trusted to be short
        // a name came over the air: what would hide or reorder its letters (a right-to-left override, a zero-width space) is taken out,
        // and a name of nothing else is no device
        var (bidi, hidden) = ((char)0x202E, (char)0x200B);
        Assert.Equal("Pad|n", At(Pairing + $"\nfeed pair-device\tBT#1\t0\tP{bidi}a{hidden}d", "pairs"));
        Assert.Equal("", At(Pairing + $"\nfeed pair-device\tBT#1\t0\t{bidi}{hidden}", "pairs"));
        Assert.Equal("Pad|n", At(Pairing + $"\nfeed pair-device\tBT#1\t0\tP{(char)0x61C}a{(char)0x2028}{(char)0xAD}d", "pairs")); // an Arabic letter mark, a line separator, a soft hyphen
        // the cut never leaves half of a pair: 59 letters and an emoji are cut to the 59
        Assert.Equal(59, At(Pairing + "\nfeed pair-device\tBT#1\t0\t" + new string('n', 59) + char.ConvertFromUtf32(0x1F3AE) + "tail", "pairs").Length - 2);
        // Close and B go back to the card, on its pairing row
        Assert.Equal("Pads 3", At(Found + Press("B"), "note pi"));
        Assert.Equal("Pads 3", At(Found + Press("Down", "Down", "A"), "note pi"));
        // with the list closed the search's lines are nobody's, and opening it again starts from an empty list
        Assert.Equal("", At(Pads + "\nfeed pair-device\tBT#1\t0\tWireless Controller", "pairs"));
        Assert.Equal("", At(Found + Press("B") + "\nfeed pair-device\tBT#3\t0\tLate", "pairs").Replace("Wireless Controller|n,Old Pad|p", ""));
        Assert.Equal(("Pair", ""), (At(Found + Press("B", "A"), "note"), At(Found + Press("B", "A"), "pairs")));
        // why there is nothing to search with: no Bluetooth on this PC (1), Bluetooth off (2), the search refused (3)
        foreach (var radio in new[] { 1, 2, 3 }) Assert.Equal(radio.ToString(), At(Pairing + "\nfeed pair-radio\t" + radio, "radio"));
        Assert.Equal("0", At(Pairing + "\nfeed pair-radio\t2" + Press("B", "A"), "radio")); // asked again when it opens again
    }

    [Theory]
    [InlineData("pair-device\tBT#1\t2\tPad")]       // paired is 0 or 1
    [InlineData("pair-device\t\t0\tPad")]           // no id
    [InlineData("pair-device\tBT#1\t0\t")]          // no name
    [InlineData("pair-device\tBT#1\t0\tPad\tmore")] // a name with a tab in it
    [InlineData("pair-gone\tBT#9")]                 // one the list never had
    [InlineData("pair-radio\t4")]
    [InlineData("pair-done\tsure")]
    public void AMalformedLineOfTheSearch_ChangesNothing(string line)
    {
        var after = Run(Found + Press("A") + "\nfeed " + line + "\ndump");
        Assert.StartsWith("feed changed=0 ", after[^2]);
        Assert.Equal(At(Found + Press("A"), "pairs radio busy"), At(Found + Press("A") + "\nfeed " + line, "pairs radio busy"));
    }

    // ---- the light bar ----

    [Fact]
    public void TheLightBarsMode_AndItsOneColor_AreChosenOnTheControllersCard_AndAskedOfTheEngineAsOneNumber()
    {
        Assert.Equal("0,0", At(Pads, "light"));
        var right = Last(Pads + Press("Right"));
        Assert.Equal(("Light 8", "light\t8"), (Did(right), Verb(right)));       // one color, the first of the list
        Assert.Equal("light\t24", Verb(Last(Pads + Press("Left"))));            // round and round: by game
        Assert.Equal("light\t8", Verb(Last(Pads + Press("A"))));                // A (a click) is the next one
        Assert.Equal("light\t16", Verb(Last(Pads + Press("Right", "Right"))));  // by the battery
        // the color's row changes nothing unless the mode is one color
        Assert.Equal("None", Did(Last(Pads + Press("Down", "Right"))));
        var color = Pads + Press("Right", "Down");
        Assert.Equal("light\t9", Verb(Last(color + Press("Right"))));
        Assert.Equal("light\t15", Verb(Last(color + Press("Left"))));
        Assert.Equal("None", Did(Last(Pads + Press("Right", "Right", "Down", "Right")))); // by the battery: no color to choose
        // what the engine says is what is shown (the toolbox's controller card changes it too), and only inside its ranges
        Assert.Equal("2,5", At(Pads + "\nfeed light\t2\t5", "light"));
        foreach (var bad in new[] { "light\t4\t0", "light\t1\t8", "light\t1", "light\t-1\t0", "light\t1\t2\t3" }) Assert.Equal("0,0", At(Pads + "\nfeed " + bad, "light"));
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
        // the pairing list at its fullest: eight controllers and Close
        var full = Pairing + string.Concat(Enumerable.Range(0, 8).Select(i => $"\nfeed pair-device\tBT#{i}\t{i % 2}\tWireless Controller {i}")) + Press("Down");
        var list = Draw(full, width, height).Where(b => b.Part == NoticeButton).OrderBy(b => b.Index).ToList();
        Assert.Equal(Enumerable.Range(0, 9).Select(i => (i, i == 1)), list.Select(b => (b.Index, b.Focus)));
        // with no Bluetooth: Close alone, in focus
        var none = Draw(Pairing + "\nfeed pair-radio\t1", width, height).Where(b => b.Part == NoticeButton).ToList();
        Assert.Equal((0, true), (Assert.Single(none).Index, none[0].Focus));
        foreach (var b in card.Concat(list).Concat(none)) Inside(b, width, height);
        // the test has nothing to press (its buttons are the controller's), with or without a reading; a PlayStation controller's names fit too
        var test = Pads + Times("Down", 2) + Press("A");
        Assert.DoesNotContain(Draw(test, width, height), b => b.Part == NoticeButton);
        Assert.DoesNotContain(Draw("feed controller\tps\n" + test + "\nfeed padtest\t500\t-1000\t0\t250\t1000\t2\t131071\nfeed padrest\t30\t-10\t12\t50\t0\t0\t0\t30", width, height), b => b.Part == NoticeButton);
    }
}
