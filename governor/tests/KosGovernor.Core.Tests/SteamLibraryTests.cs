using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Steam's library files, read by our own small parser: both libraryfolders.vdf formats, app manifests, and files that aren't well formed.</summary>
public sealed class SteamLibraryTests
{
    const string NewFormat = """
        "libraryfolders"
        {
        	"contentstatsid"		"-123"
        	"0"
        	{
        		"path"		"C:\\Program Files (x86)\\Steam"
        		"apps" { "730" "123" }
        	}
        	"1"
        	{
        		"path"		"D:\\SteamLibrary"   // a comment
        	}
        	"2" { "path" "\\\\server\\share\\Steam" }
        	"3" { "path" "E:\\Games\\..\\Windows" }
        }
        """;

    [Fact]
    public void BothLibraryFolderFormatsAreRead()
    {
        Assert.Equal(new[] { @"C:\Program Files (x86)\Steam", @"D:\SteamLibrary" }, SteamLibrary.Libraries(@"C:\Program Files (x86)\Steam", NewFormat)); // the share and the ".." are left out
        const string old = "\"LibraryFolders\"\n{\n\t\"TimeNextStatsReport\"\t\"1\"\n\t\"1\"\t\"E:\\\\Steam Games\"\n}\n";
        Assert.Equal(new[] { @"C:\Steam", @"E:\Steam Games" }, SteamLibrary.Libraries(@"C:\Steam", old));
        Assert.Equal(new[] { @"C:\Steam" }, SteamLibrary.Libraries(@"C:\Steam", null)); // no file: Steam's own folder only
    }

    [Fact]
    public void AManifestGivesTheGame()
    {
        var g = SteamLibrary.Manifest("""
            "AppState"
            {
            	"appid"		"730"
            	"name"		"Counter-Strike 2"
            	"installdir"		"Counter-Strike Global Offensive"
            	"UserConfig" { "language" "english" }
            }
            """)!;
        Assert.Equal((730, "Counter-Strike 2", "Counter-Strike Global Offensive"), (g.AppId, g.Name, g.InstallDir));
        Assert.Null(SteamLibrary.Manifest("\"AppState\" { \"name\" \"No id\" }"));
        Assert.Null(SteamLibrary.Manifest("\"AppState\" { \"appid\" \"-1\" \"name\" \"x\" }"));
        Assert.Null(SteamLibrary.Manifest("\"Other\" { \"appid\" \"1\" \"name\" \"x\" }"));
    }

    [Theory]
    [InlineData("\"a\" { \"b\" \"c\"")]                 // a block never closed
    [InlineData("\"a\" { \"b\" \"c\" } }")]             // a } too many
    [InlineData("\"a\" \"unterminated")]                // a quote never closed
    [InlineData("\"a\"")]                               // a key without a value
    [InlineData("{ \"a\" \"b\" }")]                     // a block without a name
    [InlineData("\"a\" { \"b\" }")]                     // a key without a value inside
    public void TextThatIsntWellFormedGivesNull(string text) => Assert.Null(Vdf.Parse(text));

    [Fact]
    public void LimitsHold()
    {
        var deep = string.Concat(Enumerable.Repeat("\"a\" { ", 40)) + string.Concat(Enumerable.Repeat("} ", 40));
        Assert.Null(Vdf.Parse(deep));
        Assert.Null(Vdf.Parse(new string(' ', Vdf.MaxChars + 1)));
        Assert.Null(Vdf.Parse("\"" + new string('x', Vdf.MaxToken + 1) + "\" \"v\""));
        Assert.Null(Vdf.Parse(string.Concat(Enumerable.Repeat("\"k\" \"v\" ", Vdf.MaxEntries + 1))));
        Assert.NotNull(Vdf.Parse(string.Concat(Enumerable.Repeat("\"k\" \"v\" ", 100))));
    }

    [Fact]
    public void ManyConditionalsOrBlocksInARowNeverOverflowTheStack()
    {
        // ~1 MB of conditionals (under the size cap): one recursion each used to end the elevated process with a stack overflow
        var conditionals = string.Concat(Enumerable.Repeat("[x ", 330_000));
        Assert.Null(Vdf.Parse("\"a\" " + conditionals));
        Assert.Equal("v", Vdf.Parse("\"a\" " + conditionals + "\"v\"")!.Text("a")); // skipped, then the value
        // blocks opened 200 000 deep: refused at MaxDepth, before any deep recursion
        Assert.Null(Vdf.Parse(string.Concat(Enumerable.Repeat("\"a\" { ", 200_000))));
    }

    [Fact]
    public void EscapesCommentsAndConditionalsAreRead()
    {
        var n = Vdf.Parse("// header\n\"r\" { \"p\" \"C:\\\\a \\\"b\\\"\" \"w\" \"1\" [$WIN32] \"bare\" word }")!.Block("r")!;
        Assert.Equal("C:\\a \"b\"", n.Text("p"));
        Assert.Equal("1", n.Text("w"));
        Assert.Equal("word", n.Text("bare"));
    }

    [Theory]
    [InlineData(@"C:\Steam", @"C:\Steam")]
    [InlineData("c:/Program Files (x86)/Steam/", @"c:\Program Files (x86)\Steam")]
    [InlineData(@"\\server\share", null)]
    [InlineData(@"\\?\C:\Steam", null)]
    [InlineData(@"Steam", null)]
    [InlineData(@"C:\a\..\b", null)]
    [InlineData(@"C:\a:stream", null)]
    [InlineData("", null)]
    public void OnlyFullLocalFoldersAreRead(string path, string? expected) => Assert.Equal(expected, SteamLibrary.LocalFolder(path));

    [Fact]
    public void SuggestionsMatchTheListByName()
    {
        var list = new GameList(new[] { new GameEntry("cs2", "Counter-Strike 2", false), new GameEntry("tool", "Some Tool", true) }, Array.Empty<GameEntry>());
        var s = SteamLibrary.Suggest(new[] { new SteamGame(730, "Counter Strike 2", "csgo"), new SteamGame(1, "SOME TOOL", "t"), new SteamGame(2, "Unknown Game", "u") }, list);
        Assert.Equal(new[] { "cs2.exe True", "tool.exe False", " False" }, s.Select(x => $"{x.Program} {x.InList}"));
    }
}
