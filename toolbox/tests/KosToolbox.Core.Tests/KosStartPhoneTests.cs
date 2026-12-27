using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The phone's panel on KOS Start's side: its logic (shell\start\PhoneCore.h) through KosStartCore.dll, as KosStartPanelTests.</summary>
public class KosStartPhoneTests
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosStartCore.dll");

    static KosStartPhoneTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string Core = "KosStartCore.dll";
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPhoneLines(string[] lines, int count, char[] output, int length);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPhoneAsk(string what, int on, string id, string text, char[] output, int length);
    [DllImport(Core)] static extern int KosPhoneFits(int toTheLeft, int x, int width, int gap, int left, int right);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPhonePipeId(string text);
    [DllImport(Core, CharSet = CharSet.Unicode)] static extern int KosPhoneType(string keys, char[] output, int length);

    const int Bad = 0, Phone = 1, None = 2, Icon = 3, Done = 4;

    static (int Kind, string Text) Read(params string[] lines)
    {
        var b = new char[200_000];
        var r = KosPhoneLines(lines, lines.Length, b, b.Length);
        return (r, new string(b, 0, Array.IndexOf(b, '\0')));
    }

    static JsonObject Line() => JsonNode.Parse("""
        {"t":"phone","name":"Pixel 8","battery":64,"charging":true,"fullMin":40,"dnd":0,"ring":false,"notesOn":true,"held":0,
         "notes":[{"id":"00112233445566aa","app":"Chat","icon":"","title":"Marina","text":"What time?","when":1000,"clear":true,"reply":true}],
         "media":{"title":"Song","artist":"Band","playing":true,"next":true}}
        """)!.AsObject();

    [Fact]
    public void Phone_line_is_read_and_a_phone_that_left_leaves_nothing()
    {
        var (kind, text) = Read(Line().ToJsonString());
        Assert.Equal(Phone, kind);
        Assert.Equal("there|Pixel 8|64|40|0|0|Song||no\n00112233445566aa|Marina|What time?|x|r", text);
        (kind, text) = Read(Line().ToJsonString(), """{"t":"none"}""");
        Assert.Equal(None, kind);
        Assert.Equal("gone||0|-1|-1|0|-||no", text);
    }

    [Fact]
    public void Without_music_or_notifications_there_are_none()
    {
        var line = Line();
        line.Remove("media");
        line["notes"] = new JsonArray();
        Assert.Equal((Phone, "there|Pixel 8|64|40|0|0|-||no"), Read(line.ToJsonString()));
    }

    [Theory]
    [InlineData("name")]
    [InlineData("battery")]
    [InlineData("charging")]
    [InlineData("fullMin")]
    [InlineData("dnd")]
    [InlineData("ring")]
    [InlineData("notesOn")]
    [InlineData("held")]
    [InlineData("notes")]
    public void A_line_without_a_field_or_with_another_type_changes_nothing(string field)
    {
        var good = Read(Line().ToJsonString()).Text;
        var missing = Line();
        missing.Remove(field);
        var wrong = Line();
        wrong[field] = new JsonObject();
        foreach (var bad in new[] { missing, wrong }) Assert.Equal((Bad, good), Read(Line().ToJsonString(), bad.ToJsonString()));
    }

    [Fact]
    public void Hostile_lines_are_bad()
    {
        JsonObject With(Action<JsonObject> change) { var l = Line(); change(l); return l; }
        static JsonObject Note(JsonObject l) => l["notes"]![0]!.AsObject();
        foreach (var line in new[]
                 {
                     "", "null", "[]", "{", "{}", """{"t":"run"}""", """{"t":5}""", """{"t":"icon","id":"a"}""", """{"t":"done","what":"reply"}""",
                     """{"t":"icon","id":"a","image":"IMAGE"}""".Replace("IMAGE", new string('A', 20_000)),
                     With(l => l["battery"] = 101).ToJsonString(), With(l => l["battery"] = -1).ToJsonString(), With(l => l["name"] = new string('a', 65)).ToJsonString(),
                     With(l => Note(l)["text"] = new string('a', 1001)).ToJsonString(), With(l => Note(l)["title"] = new string('a', 101)).ToJsonString(),
                     With(l => Note(l).Remove("reply")).ToJsonString(), With(l => Note(l)["when"] = 1e300).ToJsonString(), With(l => l["notes"]!.AsArray().Add("x")).ToJsonString(),
                     With(l => { for (var i = 0; i < 50; i++) l["notes"]!.AsArray().Add(Note(l).DeepClone()); }).ToJsonString(),
                     With(l => l["media"] = 3).ToJsonString(), new string('[', 5000), "\"" + new string('a', (1 << 20) + 1) + "\"",
                 })
            Assert.Equal(Bad, Read(line).Kind);
    }

    [Fact]
    public void Icons_and_answers_are_read()
    {
        Assert.Equal((Icon, "gone||0|-1|-1|0|-|00000000000000cc|no"), Read("""{"t":"icon","id":"00000000000000cc","image":"AAAA"}"""));
        Assert.Equal((Done, "gone||0|-1|-1|0|-|reply|ok"), Read("""{"t":"done","what":"reply","ok":true}"""));
    }

    static JsonElement Ask(string what, bool on = false, string id = "", string text = "")
    {
        var b = new char[4096];
        Assert.True(KosPhoneAsk(what, on ? 1 : 0, id, text, b, b.Length) > 0);
        var line = new string(b, 0, Array.IndexOf(b, '\0'));
        Assert.DoesNotContain('\n', line);
        return JsonDocument.Parse(line).RootElement;
    }

    [Fact]
    public void Requests_are_one_line_with_the_text_escaped()
    {
        Assert.True(Ask("ring", true).GetProperty("on").GetBoolean());
        Assert.False(Ask("dnd").GetProperty("on").GetBoolean());
        Assert.Equal("next", Ask("media", text: "next").GetProperty("key").GetString());
        var hostile = "\"},{\"t\":\"clear\"}\n\\";
        var reply = Ask("reply", id: "00112233445566aa", text: hostile);
        Assert.Equal(("reply", "00112233445566aa", hostile), (reply.GetProperty("t").GetString(), reply.GetProperty("id").GetString(), reply.GetProperty("text").GetString()));
        Assert.Equal(["t"], Ask("clear").EnumerateObject().Select(p => p.Name));
    }

    [Theory] // x of the quick panel, both 368 wide, 12 apart
    [InlineData(1, 1540, 0, 1920, true)]
    [InlineData(1, 380, 0, 760, true)]   // to the last pixel
    [InlineData(1, 379, 0, 759, false)]
    [InlineData(1, 1540, 1200, 1920, false)] // a second screen starts at 1200
    [InlineData(0, 12, 0, 760, true)]    // a taskbar at the left: the phone goes to the right
    [InlineData(0, 12, 0, 759, false)]
    public void Both_halves_or_the_quick_panel_alone(int left, int x, int from, int to, bool fits) => Assert.Equal(fits, KosPhoneFits(left, x, 368, 12, from, to) == 1);

    [Theory]
    [InlineData("0123456789ABCDEF0123456789ABCDEF", true)]
    [InlineData("0123456789abcdef0123456789abcdef", false)]
    [InlineData("0123456789ABCDEF0123456789ABCDE", false)]
    [InlineData(@"..\..\pipe\other-aaaaaaaaaaaaaaa", false)]
    [InlineData("", false)]
    public void Only_a_pipe_name_as_the_engine_makes_it(string id, bool ok) => Assert.Equal(ok, KosPhonePipeId(id) == 1);

    /// <summary>What a notification says goes to no log and no file: the panel's code logs only fixed texts and opens nothing but the pipe.</summary>
    [Fact]
    public void KOS_Start_s_phone_code_logs_fixed_texts_only_and_opens_only_the_pipe()
    {
        var folder = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "start");
        var code = string.Concat(new[] { "PhoneCore.h", "PhoneData.h", "PhonePanel.h", "NoticeCore.h", "NoticeData.h", "Notices.h" }.Select(f => File.ReadAllText(Path.Combine(folder, f))));
        foreach (System.Text.RegularExpressions.Match log in System.Text.RegularExpressions.Regex.Matches(code, @"\bLog\((.*?)\);")) Assert.Matches("^L\"[^\"]*\"$", log.Groups[1].Value);
        Assert.DoesNotMatch(@"\bWriteText\(|WriteLogLine|RegSet|OutputDebugString|ofstream|_wfopen", code);
        Assert.Contains(@"CreateFileW((L""\\\\.\\pipe\\"" + name).c_str()", code); // the one way to a pipe, which refuses any that isn't the engine's
        Assert.Contains("if (pipe == INVALID_HANDLE_VALUE || EngineAt(pipe)) return pipe;", code);
        Assert.Contains(@"OpenEnginePipe(L""KOS-phone-"" + name)", code);
        Assert.Contains(@"OpenEnginePipe(L""KOS-notices-"" + name)", code);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(code, "CreateFileW"));
    }

    [Fact]
    public void Typing_an_answer()
    {
        string Type(string keys) { var b = new char[2000]; KosPhoneType(keys, b, b.Length); return new string(b, 0, Array.IndexOf(b, '\0')); }
        Assert.Equal("ab d", Type("abc\b\u0001\u001b d"));
        Assert.Equal("", Type("\b\b"));
        Assert.Equal("a", Type("a\uD83C\uDF55\b")); // both halves of an emoji
        Assert.Equal(500, Type(new string('x', 900)).Length);
    }
}
