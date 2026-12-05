using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Start's own logic (shell\start\StartCore.cpp: the user's config and the search ranking), through shell\bin\KosStartCore.dll, which
/// shell\build.cmd builds from the same source as KosStart.exe (CI runs it before the tests). A missing DLL fails: it is never skipped.
/// </summary>
public class KosStartCoreTests
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosStartCore.dll");

    static KosStartCoreTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll); // the DllImports below find it by name once it's loaded
    }

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartNormalizeConfig(string json, char[] output, int length);

    [DllImport("KosStartCore.dll", CharSet = CharSet.Unicode)]
    static extern int KosStartRank(string query, [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] names,
        [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] keys, int[] kinds, int count, int[] output, int max);

    sealed record Config(string Layout, string[] Quick, string[] Pins);

    static Config Normalize(string json)
    {
        var buffer = new char[64 * 1024];
        var n = KosStartNormalizeConfig(json, buffer, buffer.Length);
        Assert.True(n > 0, $"normalize returned {n}");
        using var doc = JsonDocument.Parse(new string(buffer, 0, n));
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        return new(root.GetProperty("layout").GetString()!, root.GetProperty("quick").EnumerateArray().Select(e => e.GetString()!).ToArray(),
            root.GetProperty("pins").EnumerateArray().Select(e => e.GetString()!).ToArray());
    }

    static void Same(Config c, string layout, string[] quick, string[] pins)
    {
        Assert.Equal(layout, c.Layout);
        Assert.Equal(quick, c.Quick);
        Assert.Equal(pins, c.Pins);
    }

    static readonly string[] DefaultQuick = ["wifi", "bluetooth", "volume", "kos"];
    static readonly string[] DefaultPins = ["KOS Toolbox", "KOS Governor", "KOS Firewall", "KOS Equalizer", "File Explorer", "Settings", "Task Manager", "Terminal"];

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"version\":1,\"layout\":\"B3\"")] // cut short
    [InlineData("[1,2,3]")]
    [InlineData("{\"version\":2,\"layout\":\"B1\",\"quick\":[],\"pins\":[]}")] // a later format is not guessed at
    [InlineData("{\"layout\":\"B1\"}")] // no version
    [InlineData("{\"version\":\"1\",\"layout\":\"B1\"}")]
    public void AConfigItCantRead_IsTheDefaults(string json)
    {
        var c = Normalize(json);
        Assert.Equal("B5c", c.Layout);
        Assert.Equal(DefaultQuick, c.Quick);
        Assert.Equal(DefaultPins, c.Pins);
    }

    [Fact]
    public void AValidConfig_ComesBackAsItWas()
    {
        var c = Normalize("{\"version\":1,\"layout\":\"B3\",\"quick\":[\"gamemode\",\"volume\"],\"pins\":[\"Microsoft.WindowsTerminal_8wekyb3d8bbwe!App\",\"KOS Toolbox\"]}");
        Assert.Equal("B3", c.Layout);
        Assert.Equal(["gamemode", "volume"], c.Quick);
        Assert.Equal(["Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", "KOS Toolbox"], c.Pins);
    }

    [Fact]
    public void EachBrokenPart_FallsBackAlone_TheOthersStay()
    {
        // An unknown layout is the default; the valid buttons and pins are kept.
        var c = Normalize("{\"version\":1,\"layout\":\"B9\",\"quick\":[\"volume\"],\"pins\":[\"A\"]}");
        Same(c, "B5c", ["volume"], ["A"]);
        // A part of the wrong type keeps its default; the layout stays.
        c = Normalize("{\"version\":1,\"layout\":\"B1\",\"quick\":\"wifi\",\"pins\":{\"a\":1}}");
        Same(c, "B1", DefaultQuick, DefaultPins);
        c = Normalize("{\"version\":1,\"layout\":7}");
        Assert.Equal("B5c", c.Layout);
    }

    [Fact]
    public void QuickButtons_OnlyKnownOnes_NoDuplicates_AtMostFour_AndNoneIsAChoice()
    {
        var c = Normalize("{\"version\":1,\"quick\":[\"wifi\",\"telemetry\",\"wifi\",42,\"bluetooth\",\"volume\",\"kos\",\"gamemode\"]}");
        Assert.Equal(["wifi", "bluetooth", "volume", "kos"], c.Quick);
        Assert.Empty(Normalize("{\"version\":1,\"quick\":[]}").Quick);
        Assert.Equal(["gamemode"], Normalize("{\"version\":1,\"quick\":[\"GAMEMODE\",\"gamemode\"]}").Quick); // ids are exact
    }

    [Fact]
    public void Pins_NoEmptyOrHugeOnes_NoDuplicates_AtMost24()
    {
        var many = string.Join(",", Enumerable.Range(0, 40).Select(i => $"\"app{i}\""));
        var c = Normalize($"{{\"version\":1,\"pins\":[\"\",\"{new string('x', 5000)}\",\"a\",\"a\",{many}]}}");
        Assert.Equal(24, c.Pins.Length);
        Assert.Equal("a", c.Pins[0]);
        Assert.Equal("app0", c.Pins[1]);
        Assert.Equal(c.Pins.Length, c.Pins.Distinct().Count());
        Assert.Empty(Normalize("{\"version\":1,\"pins\":[]}").Pins); // the user unpinned everything
    }

    [Fact]
    public void TooSmallABuffer_IsRefused_NotCut()
    {
        var buffer = new char[10];
        Assert.Equal(-1, KosStartNormalizeConfig("", buffer, buffer.Length));
    }

    static string[] Rank(string query, params (string Name, string Keys, int Kind)[] items)
    {
        var output = new int[items.Length];
        var n = KosStartRank(query, items.Select(i => i.Name).ToArray(), items.Select(i => i.Keys).ToArray(), items.Select(i => i.Kind).ToArray(), items.Length, output, items.Length);
        Assert.True(n >= 0);
        return output.Take(n).Select(i => items[i].Name).ToArray();
    }

    const int App = 0, Setting = 1, Folder = 2, File_ = 3;

    [Fact]
    public void Ranking_NameStart_ThenWordStart_ThenInside_ThenKeyword()
    {
        var r = Rank("dis",
            ("Media Discovery", "", App),       // a word of the name starts with it
            ("Kosdisk", "", App),               // inside the name
            ("Sound", "display speakers", Setting), // only a keyword
            ("Discord", "", App),               // the name starts with it
            ("Notepad", "", App));              // no match
        Assert.Equal(["Discord", "Media Discovery", "Kosdisk", "Sound"], r);
    }

    [Fact]
    public void Ranking_TiesGoByKind_ThenByName_IgnoringCase()
    {
        var r = Rank("st",
            ("Storage", "", Setting),
            ("steam", "", App),
            ("Stats.txt", "", File_),
            ("Start", "", App),
            ("Stuff", "", Folder));
        Assert.Equal(["Start", "steam", "Storage", "Stuff", "Stats.txt"], r);
    }

    [Fact]
    public void Ranking_IgnoresCaseAndOuterSpaces_AnEmptyQueryFindsNothing_AndMaxHolds()
    {
        Assert.Equal(["Discord"], Rank("  DISC ", ("Discord", "", App)));
        Assert.Empty(Rank("", ("Discord", "", App)));
        Assert.Empty(Rank("   ", ("Discord", "", App)));
        var items = Enumerable.Range(0, 20).Select(i => ($"App {i:00}", "", App)).ToArray();
        var output = new int[20];
        Assert.Equal(8, KosStartRank("app", items.Select(i => i.Item1).ToArray(), items.Select(i => i.Item2).ToArray(), items.Select(i => i.Item3).ToArray(), 20, output, 8));
    }
}
