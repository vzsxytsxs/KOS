using KosToolbox.Core.Phone;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The Stream Deck's buttons: what may be saved, and the phone's only input (an id) finding exactly one saved button.</summary>
public sealed class PhoneDeckTests
{
    const string Png = "iVBORw0KGgoAAAANSUhEUg=="; // the PNG signature and a few bytes

    static DeckButton Button(string path = @"C:\Games\game.exe", string name = "Game", string args = "", string? icon = null) =>
        new() { Name = name, Path = path, Arguments = args, Icon = icon };

    [Theory]
    [InlineData(@"C:\Games\game.exe")]
    [InlineData(@"D:\Program Files\Discord\Update.exe")]
    public void A_full_path_to_an_exe_can_be_saved(string path) => Assert.Null(PhoneDeck.Problem(Button(path)));

    [Theory]
    [InlineData("")]
    [InlineData("game.exe")]                       // not a full path
    [InlineData(@"Games\game.exe")]
    [InlineData(@"\\server\share\game.exe")]        // a network share
    [InlineData(@"C:\Games\game.bat")]              // not an .exe
    [InlineData(@"C:\Games\game.exe"" /c calc")]    // a quote would let arguments into the path
    [InlineData(@"C:\Games\x"" /c calc.exe")]        // the same, ending in .exe
    [InlineData("C:\\Games\\game\n.exe")]
    public void Anything_but_a_local_exe_is_refused(string path) => Assert.NotNull(PhoneDeck.Problem(Button(path)));

    [Fact]
    public void Names_arguments_and_icons_are_bounded()
    {
        Assert.NotNull(PhoneDeck.Problem(Button(name: "")));
        Assert.NotNull(PhoneDeck.Problem(Button(name: new string('a', PhoneDeck.MaxName + 1))));
        Assert.NotNull(PhoneDeck.Problem(Button(args: "-a\r\n-b")));
        Assert.NotNull(PhoneDeck.Problem(Button(args: new string('a', PhoneDeck.MaxArguments + 1))));
        Assert.Null(PhoneDeck.Problem(Button(icon: Png)));
        Assert.NotNull(PhoneDeck.Problem(Button(icon: Convert.ToBase64String("GIF89a.."u8.ToArray()))));
        Assert.NotNull(PhoneDeck.Problem(Button(icon: "not base64!")));
        var big = new byte[PhoneDeck.MaxIconBytes + 1];
        Convert.FromBase64String(Png).CopyTo(big, 0);
        Assert.NotNull(PhoneDeck.Problem(Button(icon: Convert.ToBase64String(big))));
    }

    [Fact]
    public void Saving_gives_a_new_button_a_random_id_and_replaces_one_with_the_same_id()
    {
        var state = new PhoneApiState();
        Assert.Null(PhoneDeck.Save(state, Button()));
        var id = state.Deck[0].Id;
        Assert.Equal(8, id.Length);
        Assert.Null(PhoneDeck.Save(state, Button(name: "Other")));
        Assert.NotEqual(id, state.Deck[1].Id);
        Assert.Null(PhoneDeck.Save(state, new DeckButton { Id = id, Name = "Renamed", Path = @"C:\Games\game.exe" }));
        Assert.Equal(["Renamed", "Other"], state.Deck.Select(b => b.Name));
        Assert.NotNull(PhoneDeck.Save(state, Button(path: "game.exe")));
        Assert.Equal(2, state.Deck.Count);
    }

    [Fact]
    public void The_deck_is_bounded_and_buttons_move_and_go()
    {
        var state = new PhoneApiState();
        for (var i = 0; i < PhoneDeck.MaxButtons; i++) Assert.Null(PhoneDeck.Save(state, Button(name: $"B{i}")));
        Assert.NotNull(PhoneDeck.Save(state, Button(name: "one too many")));
        PhoneDeck.Move(state, state.Deck[0].Id, +1);
        Assert.Equal(["B1", "B0"], state.Deck.Take(2).Select(b => b.Name));
        PhoneDeck.Move(state, state.Deck[0].Id, -1); // already first: stays
        Assert.Equal("B1", state.Deck[0].Name);
        Assert.True(PhoneDeck.Remove(state, state.Deck[0].Id));
        Assert.Equal(PhoneDeck.MaxButtons - 1, state.Deck.Count);
    }

    [Fact]
    public void The_phone_s_id_finds_only_that_exact_saved_button()
    {
        var deck = new[] { new DeckButton { Id = "aB3", Name = "A" }, new DeckButton { Id = "zz9", Name = "Z" } };
        Assert.Equal("A", PhoneDeck.Find(deck, "aB3")!.Name);
        Assert.Null(PhoneDeck.Find(deck, "ab3"));   // case matters
        Assert.Null(PhoneDeck.Find(deck, null));
        Assert.Null(PhoneDeck.Find(deck, ""));
        Assert.Null(PhoneDeck.Find(deck, "aB3 "));
        Assert.Null(PhoneDeck.Find(deck, new string('a', 33)));
    }
}
