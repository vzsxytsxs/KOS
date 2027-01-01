using System.Runtime.InteropServices;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>KOS Start's notifications (shell\start\NoticeCore.h) through KosStartCore.dll: what the engine's line may say, what each press opens.</summary>
public class KosStartNoticesTests
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosStartCore.dll");

    static KosStartNoticesTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string Core = "KosStartCore.dll";
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosNotices(string[] lines, int count, char[] output, int length);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosNoticeAsk(string what, int id, int on, char[] output, int length);
    [DllImport(Core)] static extern int KosNoticesView(int clock, int together);
    [DllImport(Core)] static extern float KosNoticesRoom(float asked, float room, float calendar, float gap);

    static (bool Taken, string[] Lines) Read(params string[] lines)
    {
        var output = new char[100_000];
        var taken = KosNotices(lines, lines.Length, output, output.Length) == 1;
        return (taken, new string(output, 0, Array.IndexOf(output, '\0')).Split('\n'));
    }

    static string Item(string title = "T", string text = "x", string id = "7", string when = "5", string more = "") => $$"""{"id":{{id}},"title":"{{title}}","text":"{{text}}","warning":true,"act":false,"when":{{when}}{{more}}}""";
    static string Line(params string[] items) => $$"""{"t":"notices","quiet":true,"byGame":true,"items":[{{string.Join(",", items)}}]}""";

    [Fact]
    public void Everything_IsListed_WithGamemodeOnToo()
    {
        var (taken, lines) = Read(Line(Item("a"), Item("b", id: "8")));
        Assert.True(taken);
        Assert.Equal(["1|1|1", "7|a|x|5|w|", "8|b|x|5|w|"], lines);
    }

    public static TheoryData<string> Bad() => new()
    {
        "", "x", "[]", "{}", """{"t":"phone"}""", """{"t":"notices","quiet":true,"byGame":false}""",
        Line(Item(id: "0")), Line(Item(id: "-1")), Line(Item(id: "3e9")), Line(Item(id: "\"7\"")), Line(Item(when: "-1")), Line(Item(when: "1e300")), Line("1"), Line("null"),
        Line(Item(new string('t', 201))), Line(Item(text: new string('t', 1001))), Line(Enumerable.Repeat(Item(), 51).ToArray()),
        "{\"t\":\"notices\",\"quiet\":" + new string('[', 5000),
    };

    [Theory, MemberData(nameof(Bad))]
    public void BadLine_ChangesNothing(string line)
    {
        var (taken, lines) = Read(Line(Item("kept")), line);
        Assert.False(taken);
        Assert.Equal(["1|1|1", "7|kept|x|5|w|"], lines);
    }

    [Fact]
    public void LongestAllowed_IsTaken() => Assert.True(Read(Line(Enumerable.Repeat(Item(new string('t', 200), new string('x', 1000)), 50).ToArray())).Taken);

    [Theory]
    [InlineData("look", 0, 0, """{"t":"look"}""")]
    [InlineData("dismiss", 7, 0, """{"t":"dismiss","id":"7"}""")]
    [InlineData("quiet", 0, 0, """{"t":"quiet","on":false}""")]
    public void Asks(string what, int id, int on, string json)
    {
        var output = new char[200];
        var length = KosNoticeAsk(what, id, on, output, output.Length);
        Assert.Equal(json, new string(output, 0, length));
    }

    const int Calendar = 1, Notices = 2, Both = 3;

    [Theory]
    [InlineData(1, 0, Calendar)]
    [InlineData(0, 0, Notices)]
    [InlineData(1, 1, Both)]
    [InlineData(0, 1, Both)]
    public void Style_SaysWhatEachPressOpens(int clock, int together, int view) => Assert.Equal(view, KosNoticesView(clock, together));

    [Theory]
    [InlineData(100, 1000, 400, 100)]  // room for all
    [InlineData(900, 1000, 400, 588)]  // the list scrolls, the calendar is whole
    [InlineData(900, 450, 400, 120)]
    [InlineData(900, 700, 0, 700)]     // alone
    public void LowScreen_CutsTheListOnly(float asked, float room, float calendar, float height) => Assert.Equal(height, KosNoticesRoom(asked, room, calendar, 12));
}
