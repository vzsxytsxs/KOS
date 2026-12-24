using System.Runtime.InteropServices;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Phase 26f's Steam overlay switch in the couch app (shell\couch, through KosCouchCore.dll): its row on the
/// controllers' card, and the one value it changes in Steam's settings file (SteamOverlay.h), over files of the tests' own.
/// No test reads, closes or writes the real Steam: it is played by the test.</summary>
public sealed partial class CouchAppTests
{
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchOverlayRead(string file);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchOverlayFolder(string path, char[] output, int outLength);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchOverlayFile(string steam, uint user, char[] output, int outLength);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosCouchOverlaySwitch(string file, int on, int gameRunning, int closes, int starts, byte[]? saved, char[] calls, int callsLength);

    // ---- the row on the controllers' card ----

    [Fact]
    public void SteamsOverlay_IsAskedAboutBeforeSteamIsClosed_AndOnlyYesAsksForTheOtherState()
    {
        var row = Pads + "\nsteam 1" + Times("Down", 3);
        Assert.Equal(("SteamOverlay", "1", "None"), (At(row + Press("A"), "note"), At(row + Press("A"), "ni"), Did(Last(row + Press("A"))))); // on Cancel
        var yes = Last(row + Press("A", "Left", "A"));
        Assert.Equal(("SteamOverlay 0", ""), (Did(yes), Verb(yes))); // the app's own: the engine is asked nothing
        Assert.Equal("SteamOverlay 1", Did(Last(Pads + "\nsteam 0" + Times("Down", 3) + Press("A", "Left", "A"))));
        foreach (var no in new[] { Press("A"), Press("B"), Press("Left", "B"), Press("Left", "Logo"), Press("Left", "Right", "A") })
            Assert.Equal(("Pads 3", "None"), (At(row + Press("A") + no, "note pi"), Did(Last(row + Press("A") + no))));
        // Left and right on the row change nothing by themselves
        Assert.Equal(("Pads", "None"), (At(row + Press("Left", "Right"), "note"), Did(Last(row + Press("Right")))));
        // not open, a file KOS can't read, a switch under way: A asks nothing, and says so with the sound of a button that does nothing
        foreach (var cant in new[] { -1, -2, -3 })
        {
            var script = Pads + "\nsteam " + cant + Times("Down", 3) + Press("A");
            Assert.Equal(("Pads", "None", "Deny"), (At(script, "note"), Did(Last(script)), At(script, "cue")));
        }
    }

    [Fact]
    public void WhileSteamIsBeingRestarted_PlayStartsNoneOfItsGames_AndOtherStoresGamesAsAlways()
    {
        // "Continue" at the top is steam:1; Down from it is nothing to do with the switch
        var hero = Base + Press("Up", "Up");
        Assert.Equal(("Hero", "Play steam:1"), (At(hero, "zone"), Did(Last(hero + Press("A")))));
        var busy = hero + "\nsteam -3";
        Assert.Equal(("SteamBusy", "", "Deny"), (Did(Last(busy + Press("A"))), Verb(Last(busy + Press("A"))), At(busy + Press("A"), "cue")));
        // from a game's page too
        var page = Base + Press("A");
        Assert.Equal(("Detail", "Play steam:1", "SteamBusy"), (At(page, "screen"), Did(Last(page + Press("A"))), Did(Last(page + "\nsteam -3" + Press("A")))));
        // another store's game starts, and so does Steam's once the switch is over
        Assert.Equal("Play epic:2", Did(Last(Base + "\nsteam -3" + Press("Right", "A", "A"))));
        Assert.Equal("Play steam:1", Did(Last(busy + "\nsteam 0" + Press("A"))));
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    public void TheQuestionAboutSteamsOverlay_IsDrawnInsideTheScreen_WithItsTwoButtons(int width, int height)
    {
        foreach (var language in new[] { "en", "pt" })
        {
            var question = Draw(language + "\n" + Pads + "\nsteam 1" + Times("Down", 3) + Press("A"), width, height).Where(b => b.Part == NoticeButton).OrderBy(b => b.Index).ToList();
            Assert.Equal(new[] { (0, false), (1, true) }, question.Select(b => (b.Index, b.Focus)));
            foreach (var b in question) Inside(b, width, height);
        }
    }

    // ---- Steam's settings file ----

    /// As Steam writes it: tabs, quoted names and values, a line feed each. The same name in another block is not the switch.
    static string Vdf(string system) =>
        "\"UserLocalConfigStore\"\n{\n\t\"friends\"\n\t{\n\t\t\"EnableGameOverlay\"\t\t\"1\"\n\t\t\"note\"\t\t\"a \\\"quoted\\\" }\"\n\t}\n\t\"system\"\n\t{\n"
        + system + "\t\t\"language\"\t\t\"english\"\n\t}\n}\n";

    const string On = "\t\t\"EnableGameOverlay\"\t\t\"1\"\n", Off = "\t\t\"EnableGameOverlay\"\t\t\"0\"\n";

    enum Switched { Done, NotOpen, GameRunning, NotClosed, NotWritten, NotReopened }

    /// A settings file of the test's own, switched with Steam played by the arguments. Returns what became of it: the result,
    /// what was asked of Steam, the file and its backup (null: none was made).
    static (Switched Result, string Calls, string File, string? Backup) Switch(string content, bool on, bool game = false, bool closes = true, bool starts = true, string? saved = null)
    {
        var folder = Path.Combine(Path.GetTempPath(), "kos-couch-steam-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var file = Path.Combine(folder, "localconfig.vdf");
            File.WriteAllText(file, content);
            var calls = new char[256];
            var result = KosCouchOverlaySwitch(file, on ? 1 : 0, game ? 1 : 0, closes ? 1 : 0, starts ? 1 : 0,
                saved is null ? null : System.Text.Encoding.UTF8.GetBytes(saved + "\0"), calls, calls.Length);
            Assert.False(File.Exists(file + ".kos-new"));
            return ((Switched)result, new string(calls).TrimEnd('\0', ' '), File.ReadAllText(file),
                File.Exists(file + ".kos-backup") ? File.ReadAllText(file + ".kos-backup") : null);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void TurningSteamsOverlayOffOrOn_ChangesThatOneValue_AndKeepsTheFileAsItWasBesideIt()
    {
        Assert.Equal((Switched.Done, "game close start", Vdf(Off), Vdf(On)), Switch(Vdf(On), false));
        Assert.Equal((Switched.Done, "game close start", Vdf(On), Vdf(Off)), Switch(Vdf(Off), true));
        // an account that never changed it has no key (Steam's default, on): off adds it in the system block, on changes nothing
        Assert.Equal((Switched.Done, "game close start", Vdf(Off), Vdf("")), Switch(Vdf(""), false));
        Assert.Equal((Switched.Done, "game close start", Vdf(""), (string?)null), Switch(Vdf(""), true));
    }

    [Fact]
    public void WhatSteamSavesAsItCloses_IsKept_TheFileBeingReadAgainAfterIt()
    {
        const string New = "\t\t\"SavedOnExit\"\t\t\"yes\"\n";
        var switched = Switch(Vdf(On), false, saved: Vdf(On + New));
        Assert.Equal((Switched.Done, Vdf(Off + New), Vdf(On + New)), (switched.Result, switched.File, switched.Backup));
    }

    [Fact]
    public void SteamIsNotClosedForAChangeThatCantBeMade_AndNothingIsWrittenUnlessItClosed()
    {
        // a game open through Steam, a file KOS can't read: never asked to close
        Assert.Equal((Switched.GameRunning, "game", Vdf(On), (string?)null), Switch(Vdf(On), false, game: true));
        foreach (var bad in new[]
                 {
                     "", "\"UserLocalConfigStore\"\n{\n}\n",                    // no system block
                     Vdf(On + Off),                                            // the key twice
                     Vdf(On) + "\"UserLocalConfigStore\"\n{\n\t\"system\"\n\t{\n\t}\n}\n", // the block twice
                     Vdf(On)[..^3], Vdf(On) + "}\n", Vdf(On).Replace("\"english\"", "english"), Vdf("\t\t\"EnableGameOverlay\"\n"),
                 })
            Assert.Equal((Switched.NotWritten, "game", bad, (string?)null), Switch(bad, false));
        // Steam didn't close: nothing written, and it isn't started again
        Assert.Equal((Switched.NotClosed, "game close", Vdf(On), (string?)null), Switch(Vdf(On), false, closes: false));
        // it closed and left a file KOS can't read: nothing written, and it is opened again all the same
        var left = Switch(Vdf(On), false, saved: "\"UserLocalConfigStore\"\n{\n");
        Assert.Equal((Switched.NotWritten, "game close start", "\"UserLocalConfigStore\"\n{\n"), (left.Result, left.Calls, left.File));
        Assert.Equal(Switched.NotReopened, Switch(Vdf(On), false, starts: false).Result);
        // no one signed in to an open Steam
        var calls = new char[64];
        Assert.Equal((int)Switched.NotOpen, KosCouchOverlaySwitch("", 0, 0, 1, 1, null, calls, calls.Length));
        Assert.Equal("", new string(calls).TrimEnd('\0'));
    }

    [Fact]
    public void TheAccountIsTheOneSteamNames_AndWhenItNamesNone_TheOneWhoseFileWasWrittenLast()
    {
        var steam = Path.Combine(Path.GetTempPath(), "kos-couch-steam-" + Guid.NewGuid().ToString("N"));
        string Of(string account) => Path.Combine(steam, "userdata", account, "config", "localconfig.vdf");
        string Picked(uint user)
        {
            var path = new char[1024];
            Assert.True(KosCouchOverlayFile(steam, user, path, path.Length) >= 0);
            return new string(path).TrimEnd('\0');
        }
        void Written(string account, int day)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Of(account))!);
            File.WriteAllText(Of(account), "");
            File.SetLastWriteTimeUtc(Of(account), new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc));
        }
        try
        {
            Assert.Equal("", Picked(0));                        // no userdata folder
            Written("222", 2);
            Written("111", 3);
            Written("333", 1);
            // neither Steam's own "0" nor a folder that isn't an account, however new their files
            Written("0", 9);
            Written("anonymous", 9);
            Directory.CreateDirectory(Path.Combine(steam, "userdata", "444")); // an account with no file
            Assert.Equal(Of("111"), Picked(0));
            Assert.Equal(Of("333"), Picked(333));               // the one Steam names, newest or not
        }
        finally { Directory.Delete(steam, true); }
    }

    [Fact]
    public void SteamsFolder_IsUsedOnlyAsAFullPathOnADriveOfThisPc()
    {
        string Folder(string path)
        {
            var output = new char[1024];
            Assert.True(KosCouchOverlayFolder(path, output, output.Length) >= 0);
            return new string(output).TrimEnd('\0');
        }
        var drive = Path.GetPathRoot(Path.GetTempPath())![..2];
        Assert.Equal(drive + @"\program files (x86)\steam", Folder(drive + "/program files (x86)/steam"));
        foreach (var no in new[] { "", "Steam", drive + "Steam", @"\Steam", @"\\server\share\Steam", "//server/share/Steam", @"\\?\C:\Steam" })
            Assert.Equal((no, ""), (no, Folder(no)));
    }

    [Fact]
    public void TheCopyBesideTheFile_IsTheOneFromBeforeTheLastChange_AndLeftoversAreReplaced()
    {
        var folder = Path.Combine(Path.GetTempPath(), "kos-couch-steam-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var file = Path.Combine(folder, "localconfig.vdf");
            File.WriteAllText(file, Vdf(On));
            File.WriteAllText(file + ".kos-backup", "a copy from before");
            File.WriteAllText(file + ".kos-new", "left by a write that was cut");
            var calls = new char[64];
            Assert.Equal((int)Switched.Done, KosCouchOverlaySwitch(file, 0, 0, 1, 1, null, calls, calls.Length));
            Assert.Equal((Vdf(Off), Vdf(On), false), (File.ReadAllText(file), File.ReadAllText(file + ".kos-backup"), File.Exists(file + ".kos-new")));
            Assert.Equal((int)Switched.Done, KosCouchOverlaySwitch(file, 1, 0, 1, 1, null, calls, calls.Length));
            Assert.Equal((Vdf(On), Vdf(Off)), (File.ReadAllText(file), File.ReadAllText(file + ".kos-backup")));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void TheSwitchAsRead_IsOffOnlyForAZeroInTheSystemBlock()
    {
        var file = Path.Combine(Path.GetTempPath(), "kos-couch-steam-" + Guid.NewGuid().ToString("N") + ".vdf");
        try
        {
            foreach (var (content, read) in new[] { (Vdf(On), 1), (Vdf(Off), 0), (Vdf(""), 1), (Vdf(Off).Replace("EnableGameOverlay\"\t\t\"0", "enablegameoverlay\"\t\t\"0"), 0), ("{", -2) })
            {
                File.WriteAllText(file, content);
                Assert.Equal((content, read), (content, KosCouchOverlayRead(file)));
            }
        }
        finally { File.Delete(file); }
        Assert.Equal(-2, KosCouchOverlayRead(file)); // no file
    }
}
