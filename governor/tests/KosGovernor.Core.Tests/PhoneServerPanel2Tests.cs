using System.Text.Json;
using KosGovernor.Core;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Protocol version 5: a file to the phone, its newest pictures, the clipboards and a call, end to end on loopback.</summary>
public sealed partial class PhoneServerTests
{
    const string StatusAll = """{"t":"l-status","battery":64,"charging":false,"fullMin":-1,"dnd":0,"ring":false,"notes":true,"can":["files","photos","clip","calls"]}""";

    [Fact]
    public void Panel_a_file_goes_to_the_phone_in_parts_only_as_far_as_the_phone_took_them()
    {
        var phone = PairOnce();
        TurnPanel(true);
        var told = new System.Collections.Concurrent.ConcurrentQueue<PanelLine>();
        var done = new System.Collections.Concurrent.ConcurrentQueue<(string, bool)>();
        (_server.PanelTell, _server.PanelDone) = ((line, _) => told.Enqueue(line), (what, ok, _) => done.Enqueue((what, ok)));
        using var c = LinkUp(phone, out _);
        c.Send(StatusAll);
        Until(() => View()?.Can?.Length == 4, "what the phone allows");
        IPanelPhones panel = _server;
        var part = Convert.ToBase64String(new byte[PhoneLinkState.MaxPart]);
        Assert.False(panel.Ask(new PanelAsk { T = "file-data", Data = part })); // nothing started
        Assert.True(panel.Ask(new PanelAsk { T = "file", Name = "film.mp4", Size = 20L * PhoneLinkState.MaxPart }));
        var file = c.Expect("l-file");
        Assert.Equal(("film.mp4", 20L * PhoneLinkState.MaxPart), (file.GetProperty("name").GetString(), file.GetProperty("size").GetInt64()));
        var n = file.GetProperty("n").GetInt32();
        Assert.False(panel.Ask(new PanelAsk { T = "file-data", Data = part })); // the phone hasn't said go
        c.Send($$"""{"t":"l-go","n":{{n}}}""");
        Until(() => told.Any(l => l.T == "file-go"), "go");
        for (var i = 0; i < 8; i++)
        {
            Assert.True(panel.Ask(new PanelAsk { T = "file-data", Data = part }));
            Assert.Equal(n, c.Expect("l-data").GetProperty("n").GetInt32()); // read as it comes: nobody acknowledged any yet
        }
        Assert.False(panel.Ask(new PanelAsk { T = "file-data", Data = part })); // eight parts ahead of the phone: no more
        c.Send($$"""{"t":"l-got","n":{{n}},"size":{{PhoneLinkState.MaxPart}}}""");
        Until(() => told.Any(l => l.T == "file-got" && l.Size == PhoneLinkState.MaxPart), "got");
        Assert.True(panel.Ask(new PanelAsk { T = "file-data", Data = part }));
        c.Send($$"""{"t":"l-done","n":{{n}},"ok":false}"""); // the phone ran out of room, or it was stopped there
        Until(() => done.Contains(("file", false)), "the end");
        Assert.False(panel.Ask(new PanelAsk { T = "file-data", Data = part }));
        Assert.True(panel.Ask(new PanelAsk { T = "file", Name = "again", Size = 0 })); // the next one may start
    }

    [Fact]
    public void Panel_a_picture_comes_only_when_asked_and_only_as_long_as_it_said()
    {
        var phone = PairOnce();
        TurnPanel(true);
        var told = new System.Collections.Concurrent.ConcurrentQueue<(PanelLine Line, Action? Then)>();
        _server.PanelTell = (line, then) => told.Enqueue((line, then));
        using var c = LinkUp(phone, out _);
        c.Send(StatusAll);
        c.Send("""{"t":"l-photos","ids":["00000000000000d1"]}""");
        Until(() => View()?.Photos?.Length == 1, "the list");
        IPanelPhones panel = _server;
        Assert.False(panel.Ask(new PanelAsk { T = "photo", Id = "00000000000000d2" })); // not one it showed
        Assert.True(panel.Ask(new PanelAsk { T = "photo", Id = "00000000000000d1" }));
        Assert.False(panel.Ask(new PanelAsk { T = "photo", Id = "00000000000000d1" })); // one at a time
        var n = c.Expect("l-get").GetProperty("n").GetInt32();
        var part = Convert.ToBase64String(new byte[PhoneLinkState.MaxPart]);
        c.Send($$"""{"t":"l-send","n":{{n}},"name":"IMG_1.jpg","size":{{PhoneLinkState.MaxPart + 5}}}""");
        c.Send($$"""{"t":"l-data","n":{{n}},"data":"{{part}}"}"""); // longer than any other line may be
        Until(() => told.Count == 2, "its first part");
        told.TryDequeue(out var start);
        Assert.Equal(("photo-send", "IMG_1.jpg"), (start.Line.T, start.Line.Name));
        told.TryDequeue(out var first);
        first.Then!(); // KOS Start has it: only now does the phone hear so
        Assert.Equal(PhoneLinkState.MaxPart, c.Expect("l-got").GetProperty("size").GetInt64());
        c.Send($$"""{"t":"l-data","n":{{n}},"data":"{{Convert.ToBase64String(new byte[6])}}"}"""); // a byte more than it said
        Assert.Equal("unknown-action", c.Expect("error").GetProperty("error").GetString());
        Assert.True(c.Closed());
    }

    [Fact]
    public void Panel_a_long_line_is_a_transfer_s_part_or_nothing()
    {
        var phone = PairOnce();
        TurnPanel(true);
        using var c = LinkUp(phone, out _);
        c.Send(StatusAll);
        c.Send($$"""{"t":"l-text","text":"hi","image":"{{new string('A', PhoneLinkState.MaxLine)}}"}""");
        Assert.Equal("unknown-action", c.Expect("error").GetProperty("error").GetString());
        Assert.True(c.Closed());
    }
}

public class PhoneLinkTransferTests
{
    const string Id = "00000000000000d1";
    static PhoneLinkLine Line(string json) => PhoneJson.ParseLink(json)!;
    static PhoneLinkState State(string can = """["files","photos","clip","calls"]""")
    {
        var s = new PhoneLinkState();
        Assert.True(s.Take(Line($$"""{"t":"l-status","battery":64,"charging":false,"fullMin":-1,"dnd":0,"ring":false,"notes":true,"can":{{can}}}""")));
        return s;
    }
    static bool Take(PhoneLinkState s, object o) => s.Take(Line(JsonSerializer.Serialize(o)));
    static string Jpeg(int size = 500) { var b = new byte[size]; (b[0], b[1], b[2]) = (0xFF, 0xD8, 0xFF); return Convert.ToBase64String(b); }

    [Theory]
    [InlineData("files")]
    [InlineData("photos")]
    [InlineData("clip")]
    [InlineData("calls")]
    public void Each_part_works_only_while_it_is_on_in_the_app(string off)
    {
        foreach (var on in new[] { true, false })
        {
            var s = State(JsonSerializer.Serialize(PhoneLinkState.Features.Where(f => on || f != off)));
            Assert.Equal(on || off != "files", s.Ask(new PanelAsk { T = "file", Name = "a", Size = 1 }) is not null);
            Assert.Equal(on || off != "clip", s.Ask(new PanelAsk { T = "clip", Text = "a" }) is not null);
            Assert.Equal(on || off != "clip", Take(s, new { t = "l-text", text = "a" }));
            Assert.Equal(on || off != "photos", Take(s, new { t = "l-photos", ids = new[] { Id } }));
            Assert.Equal(on || off != "calls", Take(s, new { t = "l-call", id = Id, title = "Marina", decline = true, silence = true, silenced = false }));
        }
    }

    [Fact]
    public void An_app_without_these_parts_has_none_and_one_that_turns_them_off_takes_what_was_shown_away()
    {
        var old = new PhoneLinkState();
        Assert.True(old.Take(Line("""{"t":"l-status","battery":64,"charging":false,"fullMin":-1,"dnd":0,"ring":false,"notes":true}""")));
        Assert.Empty(old.View("p", false)!.Can!);
        Assert.Null(old.Ask(new PanelAsk { T = "file", Name = "a", Size = 1 }));
        var s = State();
        Take(s, new { t = "l-photos", ids = new[] { Id } });
        Take(s, new { t = "l-photo", id = Id, image = Jpeg() });
        Take(s, new { t = "l-call", id = Id, title = "Marina", decline = true, silence = true, silenced = false });
        Assert.NotNull(s.Photo(Id));
        Assert.Equal("Marina", s.View("p", true)!.Call!.Name); // gamemode holds notifications, not calls
        s.Take(Line("""{"t":"l-status","battery":64,"charging":false,"fullMin":-1,"dnd":0,"ring":false,"notes":true,"can":[]}"""));
        Assert.Null(s.Photo(Id));
        Assert.Empty(s.View("p", false)!.Photos!);
        Assert.Null(s.View("p", false)!.Call);
    }

    [Fact]
    public void Hostile_lines_are_refused()
    {
        foreach (var bad in new[]
                 {
                     """{"t":"l-status","battery":64,"charging":false,"fullMin":-1,"dnd":0,"ring":false,"notes":true,"can":["terminal"]}""",
                     """{"t":"l-status","battery":64,"charging":false,"fullMin":-1,"dnd":0,"ring":false,"notes":true,"can":["files","files","files","files","files"]}""",
                     """{"t":"l-photos"}""", """{"t":"l-photos","ids":["x"]}""", """{"t":"l-photos","ids":["00000000000000d1","00000000000000d2","00000000000000d3","00000000000000d4","00000000000000d5"]}""",
                     """{"t":"l-photo","id":"00000000000000d1"}""", """{"t":"l-photo","id":"00000000000000d1","image":"AAAA"}""",
                     """{"t":"l-call","id":"00000000000000d1","title":"a"}""", """{"t":"l-call","title":"a"}""", """{"t":"l-text"}""", """{"t":"l-text","text":""}""",
                     """{"t":"l-go"}""", """{"t":"l-got","n":1}""", """{"t":"l-got","n":1,"size":-1}""", """{"t":"l-send","n":1,"size":5}""", """{"t":"l-send","n":1,"name":"a","size":0}""",
                     """{"t":"l-send","n":1,"name":"a","size":99999999999}""", """{"t":"l-data","n":1}""",
                 })
            Assert.False(State().Take(Line(bad)), bad);
        Assert.False(Take(State(), new { t = "l-text", text = new string('a', PhoneLinkState.MaxShared + 1) }));
        Assert.False(Take(State(), new { t = "l-photo", id = Id, image = Jpeg(PhoneLinkState.MaxPhotoBytes + 1) }));
        Assert.False(Take(State(), new { t = "l-photo", id = Id, image = PhoneLinkTests.Png() }));
        Assert.True(Take(State(), new { t = "l-photo", id = Id, image = Jpeg(PhoneLinkState.MaxPhotoBytes) }));
    }

    [Fact]
    public void Lines_of_a_transfer_that_is_over_say_nothing()
    {
        var s = State();
        Assert.True(Take(s, new { t = "l-go", n = 7 }));
        Assert.True(Take(s, new { t = "l-got", n = 7, size = 5 }));
        Assert.True(Take(s, new { t = "l-send", n = 7, name = "a.jpg", size = 5 }));
        Assert.True(Take(s, new { t = "l-data", n = 7, data = "AAAA" }));
        Assert.Null(s.Tell());
        Assert.NotNull(s.Ask(new PanelAsk { T = "file", Name = "a", Size = 10 }, 8));
        Assert.Equal(("l-stop", 8), s.Ask(new PanelAsk { T = "stop" }) is { } stop ? (stop.T, stop.N) : default);
        Assert.Null(s.Ask(new PanelAsk { T = "stop" }));
        Assert.True(Take(s, new { t = "l-go", n = 8 })); // it crossed the stop on the way
        Assert.Null(s.Tell());
        Assert.Null(s.Ask(new PanelAsk { T = "file-data", Data = "AAAA" }));
    }

    [Fact]
    public void A_phone_that_says_it_has_more_than_was_sent_or_less_than_before_is_refused()
    {
        var s = State();
        s.Ask(new PanelAsk { T = "file", Name = "a", Size = 10 }, 1);
        Take(s, new { t = "l-go", n = 1 });
        Assert.NotNull(s.Ask(new PanelAsk { T = "file-data", Data = Convert.ToBase64String(new byte[6]) }));
        Assert.Null(s.Ask(new PanelAsk { T = "file-data", Data = Convert.ToBase64String(new byte[5]) })); // past its size
        Assert.Null(s.Ask(new PanelAsk { T = "file-data", Data = "not base64" }));
        Assert.Null(s.Ask(new PanelAsk { T = "file-data" }));
        Assert.False(Take(s, new { t = "l-got", n = 1, size = 7 }));
        Assert.True(Take(s, new { t = "l-got", n = 1, size = 6 }));
        Assert.False(Take(s, new { t = "l-got", n = 1, size = 5 }));
    }

    [Fact]
    public void A_phone_answers_once_for_each_part_and_can_t_flood_the_channel()
    {
        var s = State();
        s.Ask(new PanelAsk { T = "file", Name = "a", Size = 100 }, 1);
        Take(s, new { t = "l-go", n = 1 });
        void Part(int size) => Assert.NotNull(s.Ask(new PanelAsk { T = "file-data", Data = Convert.ToBase64String(new byte[size]) }));
        Part(30); Part(30);
        Assert.True(Take(s, new { t = "l-got", n = 1, size = 10 }));
        Assert.False(Take(s, new { t = "l-got", n = 1, size = 10 })); // the same again
        Assert.True(Take(s, new { t = "l-got", n = 1, size = 11 }));
        Assert.False(Take(s, new { t = "l-got", n = 1, size = 12 })); // two parts were sent: no third answer
        Part(30);
        Assert.True(Take(s, new { t = "l-got", n = 1, size = 90 }));
    }

    [Fact]
    public void A_late_line_about_one_transfer_never_touches_the_next()
    {
        var s = State();
        Take(s, new { t = "l-photos", ids = new[] { Id } });
        s.Ask(new PanelAsk { T = "photo", Id = Id, Move = 7 }, 3);
        Assert.Null(s.Ask(new PanelAsk { T = "stop", Move = 6 }));
        Assert.Equal(3, s.Ask(new PanelAsk { T = "stop", Move = 7 })!.N);
        s.Ask(new PanelAsk { T = "photo", Id = Id, Move = 8 }, 4);
        Take(s, new { t = "l-send", n = 4, name = "a.jpg", size = 3 });
        Take(s, new { t = "l-data", n = 4, data = "AAAA" });
        while (s.Tell() is { } line) if (line.T.StartsWith("photo-")) Assert.True(line.Move == (line.T == "photo-send" ? 8 : line.Move));
        Assert.Null(s.PictureTaken(7, 3)); // the first one's
        Assert.NotNull(s.PictureTaken(8, 3));
        // a file and a picture at once: each stops by its own number
        s.Ask(new PanelAsk { T = "file", Name = "a", Size = 9, Move = 9 }, 5);
        s.Ask(new PanelAsk { T = "photo", Id = Id, Move = 10 }, 6);
        Take(s, new { t = "l-go", n = 5 });
        Assert.Null(s.Ask(new PanelAsk { T = "file-data", Data = "AAAA", Move = 8 }));
        Assert.Equal(6, s.Ask(new PanelAsk { T = "stop", Move = 10 })!.N);
        Assert.NotNull(s.Ask(new PanelAsk { T = "file-data", Data = "AAAA", Move = 9 }));
        Assert.True(s.Ended(5, out var move));
        Assert.Equal(9, move);
    }

    [Fact]
    public void With_KOS_Start_gone_both_end_and_new_ones_may_start()
    {
        var s = State();
        Take(s, new { t = "l-photos", ids = new[] { Id } });
        s.Ask(new PanelAsk { T = "file", Name = "a", Size = 9 }, 1);
        s.Ask(new PanelAsk { T = "photo", Id = Id }, 2);
        Assert.Equal([("l-stop", 1), ("l-stop", 2)], s.StopAll().Select(m => (m.T, m.N!.Value)));
        Assert.Empty(s.StopAll());
        Assert.NotNull(s.Ask(new PanelAsk { T = "file", Name = "a", Size = 9 }, 3));
        Assert.NotNull(s.Ask(new PanelAsk { T = "photo", Id = Id }, 4));
    }

    [Fact]
    public void A_text_from_the_phone_is_said_after_the_game_not_lost()
    {
        var q = new NoticeQueue();
        Assert.False(q.Add(PhoneApiRunner.TextCopied(), 0, fullscreen: true));
        Assert.True(q.Release(1));
        Assert.Equal(Txt.EngPhoneText, Assert.Single(q.Shown).Notice.Title);
    }

    [Fact]
    public void A_picture_that_was_not_announced_or_runs_ahead_of_KOS_Start_is_refused()
    {
        var s = State();
        Take(s, new { t = "l-photos", ids = new[] { Id } });
        s.Ask(new PanelAsk { T = "photo", Id = Id }, 3);
        Assert.False(Take(s, new { t = "l-data", n = 3, data = "AAAA" })); // no size yet
        Assert.True(Take(s, new { t = "l-send", n = 3, name = "a.jpg", size = 50_000_000 }));
        Assert.False(Take(s, new { t = "l-send", n = 3, name = "a.jpg", size = 5 })); // twice
        var part = Convert.ToBase64String(new byte[PhoneLinkState.MaxPart]);
        for (var i = 0; i < 8; i++) Assert.True(Take(s, new { t = "l-data", n = 3, data = part }));
        Assert.False(Take(s, new { t = "l-data", n = 3, data = part }));
        Assert.Equal(PhoneLinkState.MaxPart, s.PictureTaken(null, PhoneLinkState.MaxPart)!.Size);
        Assert.True(Take(s, new { t = "l-data", n = 3, data = part }));
        Assert.True(s.Ended(3, out _)); // the phone couldn't go on
        Assert.False(s.Ended(3, out _)); // its answer crossed ours: not the next one's
        Assert.Null(s.PictureTaken(null, 1));
        Assert.NotNull(s.Ask(new PanelAsk { T = "photo", Id = Id }, 4));
    }

    [Fact]
    public void What_the_panel_asks_is_checked()
    {
        var s = State();
        Assert.Null(s.Ask(new PanelAsk { T = "file", Size = 1 }));
        Assert.Null(s.Ask(new PanelAsk { T = "file", Name = "\u0001", Size = 1 }));
        Assert.Null(s.Ask(new PanelAsk { T = "file", Name = "a" }));
        Assert.Null(s.Ask(new PanelAsk { T = "file", Name = "a", Size = PhoneLinkState.MaxFile + 1 }));
        Assert.Null(s.Ask(new PanelAsk { T = "file", Name = "a", Size = -1 }));
        Assert.Null(s.Ask(new PanelAsk { T = "clip", Text = new('a', PhoneLinkState.MaxClip + 1) }));
        Assert.Null(s.Ask(new PanelAsk { T = "call", Key = "decline" })); // nobody is calling
        Take(s, new { t = "l-call", id = Id, title = "Marina", decline = false, silence = true, silenced = false });
        Assert.Null(s.Ask(new PanelAsk { T = "call", Key = "decline" })); // that call can't be declined from here
        Assert.Null(s.Ask(new PanelAsk { T = "call", Key = "answer" }));
        Assert.Equal((Id, "silence"), s.Ask(new PanelAsk { T = "call", Key = "silence" }) is { } m ? (m.Id, m.Key) : default);
    }

    [Fact]
    public void A_call_is_noticed_once_with_the_panel_closed_and_the_notice_goes_with_the_call()
    {
        var shown = new List<Notice>();
        var ended = new List<string>();
        var calls = new PhoneCallNotice(shown.Add, ended.Add);
        var marina = new PanelCall { Id = Id, Name = "Marina" };
        calls.Look(null, false);
        Assert.Empty(shown);
        calls.Look(marina, false);
        calls.Look(new PanelCall { Id = Id, Name = "Marina", Silenced = true }, false); // the same call
        var notice = Assert.Single(shown);
        Assert.Equal(Txt.EngPhoneCall("Marina"), notice.Title);
        Assert.DoesNotContain("Marina", notice.ForLog); // who calls goes to no log
        Assert.True(notice.WaitsForGame); // over a full-screen game it waits, as the others
        var quiet = new Quiet(true, true, true); // KOS Start's Do Not Disturb, by hand and in gamemode
        Assert.False(quiet.Holds(notice, listed: true) || quiet.Holds(PhoneApiRunner.TextCopied(), listed: true));
        Assert.True(notice.StillValid!());
        calls.Look(null, false);
        Assert.Equal([notice.Title], ended);
        Assert.False(notice.StillValid()); // so it isn't shown after the game when the call is over
        calls.Look(marina, true); // on screen in the panel already
        Assert.Single(shown);
    }
}
