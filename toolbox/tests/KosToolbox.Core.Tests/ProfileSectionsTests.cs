using System.Text;
using System.Text.Json.Nodes;
using KosToolbox.Core.Audio;
using KosToolbox.Core.Phone;
using KosToolbox.Core.Profiles;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The .kosprofile's KOS Start, Stream Deck and equalizer parts: never trusted, each value checked as its own app checks it.</summary>
public sealed class ProfileSectionsTests
{
    [Fact]
    public void TheNewSectionsRoundTripAndAStartThatIsntAnObjectIsRefused()
    {
        var f = new ProfileFile { Start = """{"layout":"B1"}""" };
        f.Games.Add("""{"Name":"cs2"}"""); f.Deck.Add("""{"Name":"a"}"""); f.Equalizer.Add("""{"Name":"e"}""");
        var back = ProfileFile.Read(f.Write());
        Assert.Equal(("B1", 1, 1, 1), ((string)JsonNode.Parse(back.Start!)!["layout"]!, back.Games.Count, back.Deck.Count, back.Equalizer.Count));
        Assert.Throws<InvalidDataException>(() => ProfileFile.Read(Encoding.UTF8.GetBytes("""{"format":"kosprofile","version":1,"start":[]}""")));
        Assert.Throws<InvalidDataException>(() => ProfileFile.Read(Encoding.UTF8.GetBytes("""{"format":"kosprofile","version":1,"deck":{}}""")));
    }

    [Fact]
    public void KosStartTakesOnlyWhatKosStartWouldRead()
    {
        var section = """
            {"layout":"B9","quick":["wifi","evil","wifi","bluetooth","volume","kos","gamemode"],
             "pins":["KOS Toolbox","","a\u0001b"],
             "folders":["downloads","\\\\server\\share","relative","C:\\a\\..\\Windows","c:/Games","C:\\Games\\","E:\\x:y"]}
            """;
        var (json, rows, skipped) = StartProfile.Plan(section, """{"version":1,"layout":"B3","animations":"off","pins":["Old"]}""");
        var o = JsonNode.Parse(json!)!;
        Assert.Equal("B3", (string)o["layout"]!);                                         // an unknown layout leaves this PC's
        Assert.Equal("off", (string)o["animations"]!);                                    // not part of the profile
        Assert.Equal(new[] { "wifi", "bluetooth", "volume", "kos" }, o["quick"]!.AsArray().Select(n => (string)n!)); // known, once, at most 4
        Assert.Equal(new[] { "KOS Toolbox" }, o["pins"]!.AsArray().Select(n => (string)n!));
        Assert.Equal(new[] { "downloads", "c:/Games" }, o["folders"]!.AsArray().Select(n => (string)n!)); // no share, relative, "..", stream; C:\Games\ is the same folder
        Assert.Contains(skipped, s => s.What == Txt.ProfileStartLayoutName);
        Assert.Contains(skipped, s => s.Why == Txt.ProfileStartDropped("\\\\server\\share"));
        Assert.Equal(3, rows.Count);
        Assert.Null(StartProfile.Plan(section, json).NewJson);                           // applied: nothing left to change
        Assert.Null(StartProfile.Plan("[1]", null).NewJson);
    }

    [Fact]
    public void AnExportHoldsOnlyTheFourParts() =>
        Assert.Equal("""{"layout":"B1","pins":["x"]}""", StartProfile.Export("""{"version":1,"layout":"B1","animations":"on","pins":["x"]}"""));

    [Theory]
    [InlineData("""{"Name":"x","Path":"obs64.exe","Arguments":""}""")]                         // not a full path
    [InlineData("""{"Name":"x","Path":"\\\\server\\share\\a.exe","Arguments":""}""")]          // a share
    [InlineData("""{"Name":"x","Path":"C:\\a\\b.bat","Arguments":""}""")]                      // not an .exe
    [InlineData("""{"Name":"x","Path":"C:\\a\\\"b.exe","Arguments":""}""")]                    // a quote
    [InlineData("""{"Name":"","Path":"C:\\a\\b.exe","Arguments":""}""")]                       // no name
    [InlineData("""{"Name":"x","Path":"C:\\a\\b.exe","Arguments":"a\u0000b"}""")]              // a control character
    [InlineData("""{"Name":"x","Path":"C:\\a\\b.exe","Arguments":"","Icon":"bm90IGEgcG5n"}""")] // an icon that isn't a PNG
    [InlineData("""{"Name":"x","Path":null,"Arguments":""}""")]
    [InlineData("""[1]""")]
    public void ADeckButtonOutOfRuleIsLeftOut(string json)
    {
        var (add, skipped) = DeckProfile.Plan(new[] { json }, []);
        Assert.Empty(add);
        Assert.Single(skipped);
    }

    [Fact]
    public void DeckButtonsComeInUnconfirmedWithoutTheirIdAndNotTwice()
    {
        var current = new List<DeckButton> { new() { Id = "keep", Name = "A", Path = @"C:\a\a.exe" } };
        var file = new[]
        {
            """{"Id":"keep","Name":"Same program","Path":"C:\\A\\A.EXE","Arguments":""}""",
            """{"Id":"mine","Name":"B","Path":"C:\\b\\b.exe","Arguments":"-x","Unconfirmed":false}""",
        };
        var (add, skipped) = DeckProfile.Plan(file, current);
        var b = Assert.Single(add);
        Assert.Equal(("", true, "-x"), (b.Id, b.Unconfirmed, b.Arguments));
        Assert.Equal(Txt.ProfileDeckAlready, Assert.Single(skipped).Why);
        Assert.DoesNotContain("Unconfirmed", DeckProfile.Export(new PhoneApiState { Deck = { new() { Id = "z", Name = "B", Path = @"C:\b\b.exe", Unconfirmed = true } } })[0]);
        var full = new PhoneApiState();
        for (var i = 0; i < PhoneDeck.MaxButtons; i++) full.Deck.Add(new() { Id = $"i{i}", Name = $"n{i}", Path = $@"C:\p\{i}.exe" });
        Assert.Empty(DeckProfile.Plan(file.Skip(1), full.Deck).Add);
    }

    [Fact]
    public void EqualizerProfilesAreCheckedAsKosEqualizerChecksThem()
    {
        var config = new EqConfig { Devices = { new() { EndpointId = "a", Profiles = { new() { Name = "Has" } } }, new() { EndpointId = "b" } } };
        var file = new[]
        {
            """{"Name":"Loud","Preamp":20,"Bands":[{"Frequency":1000,"Gain":20,"Q":1}]}""", // over the boost limit
            """{"Name":"","Bands":[]}""",
            """{"Name":"Has","Bands":[]}""",
            """{"Name":"Fine","Preamp":-2,"Bands":[{"Frequency":3000,"Gain":2,"Q":1}]}""",
            """{"Name":"Null band","Bands":[null]}""",
        };
        var (add, skipped) = EqualizerProfile.Plan(file, config);
        Assert.Equal(new[] { "Fine 2", "Has 1" }, add.Select(a => $"{a.Profile.Name} {a.Devices}").OrderBy(x => x));
        Assert.Equal(3, skipped.Count);
        Assert.Equal(3, EqualizerProfile.Add(config, add.Select(a => a.Profile)));
        Assert.Equal(2, config.Devices[0].Profiles.Count);                           // its own "Has" kept, "Fine" added
        Assert.Equal(Txt.ProfileEqNoDevice, Assert.Single(EqualizerProfile.Plan(file.Skip(3).Take(1), new EqConfig()).Skipped).Why);
    }
}
