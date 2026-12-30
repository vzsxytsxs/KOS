using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using KosGovernor.Core;
using KosToolbox.Core.Phone;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The phone's panel (protocol version 4): the background connection end to end on loopback, beside the app's own.</summary>
public sealed partial class PhoneServerTests
{
    const string Status = """{"t":"l-status","battery":64,"charging":true,"fullMin":40,"dnd":0,"ring":false,"notes":true}""";
    static string Note(string id = "00112233445566aa", string title = "Marina", string text = "What time?", long when = 1000, bool clear = true, bool reply = true) =>
        JsonSerializer.Serialize(new { t = "l-note", id, app = "Chat", icon = "", title, text, when, clear, reply });

    void TurnPanel(bool on)
    {
        _store.State.PanelEnabled = on;
        _server.Update(_store.State);
    }

    (string Id, string Token) PairOnce()
    {
        using var c = new Client(_server.Port);
        return Pair(c, OpenPairing());
    }

    Client LinkUp((string Id, string Token) phone, out JsonElement hello)
    {
        var c = new Client(_server.Port);
        c.Send($$"""{"t":"auth","n":1,"id":"{{phone.Id}}","token":"{{phone.Token}}","link":true}""");
        hello = c.Expect("hello");
        return c;
    }

    PanelLine? View() => ((IPanelPhones)_server).Current(out var name)?.View(name, false);

    static void Until(Func<bool> done, string what)
    {
        for (var i = 0; i < 300; i++) { if (done()) return; Thread.Sleep(10); }
        Assert.Fail("never: " + what);
    }

    [Fact]
    public void Panel_off_the_background_connection_is_told_so_and_closed()
    {
        var phone = PairOnce();
        TurnPanel(false);
        using var c = LinkUp(phone, out var hello);
        Assert.False(hello.GetProperty("panel").GetBoolean());
        Assert.True(c.Closed());
        Assert.Null(View());
        Assert.Null(_store.State.PanelDevice);
    }

    [Fact]
    public void Panel_on_the_phone_shows_and_leaves_with_its_connection()
    {
        var phone = PairOnce();
        TurnPanel(true);
        using (var c = LinkUp(phone, out var hello))
        {
            Assert.True(hello.GetProperty("panel").GetBoolean());
            Assert.False(hello.TryGetProperty("optionTexts", out _)); // nothing of the PC the background doesn't need
            Until(() => _store.State.PanelDevice == phone.Id, "the toolbox reads which phone");
            c.Send(Status);
            c.Send(Note());
            Until(() => View()?.Notes?.Length == 1, "the notification");
            var v = View()!;
            Assert.Equal(("Pixel 8", 64, true, 40, 0), (v.Name, v.Battery, v.Charging, v.FullMin, v.Dnd));
            Assert.Equal(("Marina", "What time?"), (v.Notes![0].Title, v.Notes[0].Text));
        }
        Until(() => View() is null, "gone with the connection");
        Until(() => _store.State.PanelDevice is null, "nobody connected");
    }

    [Fact]
    public void Panel_the_background_connection_alone_reads_no_sensor()
    {
        var phone = PairOnce();
        TurnPanel(true);
        Thread.Sleep(300); // the pairing's own readings end
        _host.Reads = 0;
        _host.SamplingOn = 0;
        using var c = LinkUp(phone, out _);
        c.Send(Status);
        Until(() => View() is not null, "the phone");
        Thread.Sleep(400); // four readings' time
        Assert.Equal((0, 0), (_host.Reads, _host.SamplingOn));
        // the app opened on the same phone: both work at once
        using var app = new Client(_server.Port);
        app.Send($$"""{"t":"auth","n":1,"id":"{{phone.Id}}","token":"{{phone.Token}}"}""");
        Assert.True(app.Expect("hello").GetProperty("panel").GetBoolean());
        app.Expect("state");
        Assert.Equal(1, _server.Clients); // one phone
        c.Send("""{"t":"ping","n":3}""");
        Assert.Equal("pong", c.Next()!.Value.GetProperty("t").GetString()); // and got no "state" or "deck"
        Assert.NotNull(View());
    }

    [Theory]
    [InlineData("""{"t":"gamemode","n":2,"on":true}""")] // the app's own list isn't this connection's
    [InlineData("""{"t":"term-open","n":2,"pin":"123456"}""")]
    [InlineData("""{"t":"l-run","n":2}""")]
    [InlineData("""not json""")]
    [InlineData("""{"t":"l-status","battery":101,"charging":true,"fullMin":40,"dnd":0,"ring":false,"notes":true}""")]
    [InlineData("""{"t":"l-status","battery":50}""")]
    [InlineData("""{"t":"l-done","ok":true}""")]
    [InlineData("""{"t":"l-done","n":1}""")]
    [InlineData("""{"t":"l-gone"}""")]
    [InlineData("""{"t":"l-icon","id":"00000000000000cc"}""")]
    [InlineData("""{"t":"l-media"}""")]
    public void Panel_a_line_off_the_list_closes_the_background_connection(string line)
    {
        var phone = PairOnce();
        TurnPanel(true);
        using var c = LinkUp(phone, out _);
        c.Send(line);
        Assert.Equal("unknown-action", c.Expect("error").GetProperty("error").GetString());
        Assert.True(c.Closed());
        Assert.Empty(_host.Gamemode);
    }

    [Fact]
    public void Panel_the_app_s_connection_takes_none_of_its_lines()
    {
        TurnPanel(true);
        using var c = new Client(_server.Port);
        Pair(c, OpenPairing());
        c.Send(Status);
        Assert.Equal("unknown-action", c.Expect("error").GetProperty("error").GetString());
        Assert.True(c.Closed());
        Assert.Null(View());
    }

    [Fact]
    public void Panel_long_lines_only_after_signing_in_on_the_background_connection()
    {
        var phone = PairOnce();
        TurnPanel(true);
        var text = new string('x', PhoneLinkState.MaxText);
        Assert.True(Note(text: text).Length > PhoneServer.MaxLine);
        using (var before = new Client(_server.Port))
        {
            before.Send(Note(text: text));
            Assert.Null(before.Next()); // closed without an answer: too long
        }
        using (var app = new Client(_server.Port))
        {
            app.Send($$"""{"t":"auth","n":1,"id":"{{phone.Id}}","token":"{{phone.Token}}"}""");
            app.Expect("hello");
            app.Send(Note(text: text));
            Assert.True(app.Closed());
        }
        using var c = LinkUp(phone, out _);
        c.Send(Status);
        c.Send(Note(text: text));
        Until(() => View()?.Notes?.Length == 1, "a long notification");
        c.Send(new string('y', PhoneLinkState.MaxLine + 1));
        Assert.True(c.Closed());
    }

    [Fact]
    public void Panel_requests_reach_the_phone_and_their_answer_comes_back()
    {
        var phone = PairOnce();
        TurnPanel(true);
        var done = new System.Collections.Concurrent.ConcurrentQueue<(string, bool)>();
        _server.PanelDone = (what, ok, _) => done.Enqueue((what, ok));
        using var c = LinkUp(phone, out _);
        c.Send(Status);
        c.Send(Note());
        Until(() => View()?.Notes?.Length == 1, "the notification");
        IPanelPhones panel = _server;
        Assert.True(panel.Ask(new PanelAsk { T = "reply", Id = "00112233445566aa", Text = "at eight" }));
        var asked = c.Expect("l-reply");
        Assert.Equal(("00112233445566aa", "at eight"), (asked.GetProperty("id").GetString(), asked.GetProperty("text").GetString()));
        c.Send($$"""{"t":"l-done","n":{{asked.GetProperty("n").GetInt32()}},"ok":false}""");
        Until(() => done.Contains(("reply", false)), "the answer");
        c.Send("""{"t":"l-done","n":999,"ok":true}"""); // answers nothing that was asked
        c.Send($$"""{"t":"l-done","n":{{asked.GetProperty("n").GetInt32()}},"ok":true}"""); // answered already
        c.Send("""{"t":"ping","n":3}""");
        c.Expect("pong");
        Assert.Single(done);
        Assert.False(panel.Ask(new PanelAsk { T = "dismiss", Id = "ffffffffffffffff" })); // a notification it never showed
        Assert.False(panel.Ask(new PanelAsk { T = "gamemode", On = true }));
    }

    [Fact]
    public void Panel_shows_the_last_phone_connected_then_the_other_and_one_connection_per_phone()
    {
        var one = PairOnce();
        var two = PairOnce();
        TurnPanel(true);
        using var first = LinkUp(one, out _);
        Until(() => _store.State.PanelDevice == one.Id, "the first");
        using (var second = LinkUp(two, out _)) Until(() => _store.State.PanelDevice == two.Id, "the last one connected");
        Until(() => _store.State.PanelDevice == one.Id, "back to the first");
        using var again = LinkUp(one, out _); // it reconnected before the PC noticed the old one was gone
        Assert.True(first.Closed());
        Assert.Equal(one.Id, _store.State.PanelDevice);
    }

    [Fact]
    public void Panel_at_most_four_phones_in_the_background_and_the_app_still_connects()
    {
        TurnPanel(true);
        var phones = Enumerable.Range(0, PhoneServer.MaxLinks + 1).Select(_ => PairOnce()).ToList();
        var links = phones.Take(PhoneServer.MaxLinks).Select(p => LinkUp(p, out var _)).ToList();
        Until(() => LinkCount() == PhoneServer.MaxLinks, "four");
        using (var fifth = LinkUp(phones[^1], out var hello))
        {
            Assert.False(hello.GetProperty("panel").GetBoolean());
            Assert.True(fifth.Closed());
        }
        using var app = new Client(_server.Port); // the background ones don't take the open apps' places
        app.Send($$"""{"t":"auth","n":1,"id":"{{phones[^1].Id}}","token":"{{phones[^1].Token}}"}""");
        app.Expect("hello");
        foreach (var l in links) l.Dispose();
    }

    [Fact]
    public void Panel_many_sign_ins_at_once_leave_one_connection_of_that_phone()
    {
        var phone = PairOnce();
        TurnPanel(true);
        // two at a time: an address may have only two connections not signed in
        for (var round = 0; round < 6; round++)
        {
            var clients = new System.Collections.Concurrent.ConcurrentBag<(Client Client, bool Hello)>();
            Parallel.For(0, 2, _ =>
            {
                var c = new Client(_server.Port);
                c.Send($$"""{"t":"auth","n":1,"id":"{{phone.Id}}","token":"{{phone.Token}}","link":true}""");
                var first = c.Next(); // null: the newer one replaced it before its answer was written, so it only sees the connection close
                if (first is { } hello) Assert.Equal(("hello", true), (hello.GetProperty("t").GetString(), hello.GetProperty("panel").GetBoolean()));
                clients.Add((c, first is not null));
            });
            Until(() => LinkCount() == 1, "one connection");
            Assert.Single(clients, c => c.Hello && Answers(c.Client)); // the one that stays was welcomed and works; the other is closed, not left silent
            foreach (var c in clients) c.Client.Dispose();
            Until(() => LinkCount() == 0, "none left");
        }
    }

    /// <summary>Whether the server still answers there; false once it closed the connection (one that is open and silent throws).</summary>
    static bool Answers(Client c)
    {
        try { c.Send("""{"t":"ping","n":9}"""); }
        catch (IOException) { return false; }
        while (c.Next() is { } m) if (m.GetProperty("t").GetString() == "pong") return true;
        return false;
    }

    int LinkCount()
    {
        object Private(string field) => typeof(PhoneServer).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(_server)!;
        lock (Private("_lock")) // the server removes connections while this counts
            return ((System.Collections.IEnumerable)Private("_connections")).Cast<object>().Count(c => c.GetType().GetProperty("Link")!.GetValue(c) is not null);
    }

    [Fact]
    public void Panel_turned_off_ends_the_background_connection_at_once_and_tells_both()
    {
        var phone = PairOnce();
        TurnPanel(true);
        using var app = new Client(_server.Port);
        app.Send($$"""{"t":"auth","n":1,"id":"{{phone.Id}}","token":"{{phone.Token}}"}""");
        app.Expect("hello");
        using var c = LinkUp(phone, out _);
        TurnPanel(false);
        Assert.False(c.Expect("panel").GetProperty("panel").GetBoolean());
        Assert.True(c.Closed());
        Assert.False(app.Expect("panel").GetProperty("panel").GetBoolean());
        app.Send("""{"t":"ping","n":5}""");
        app.Expect("pong"); // the app itself stays
        Assert.Null(View());
    }

    [Fact]
    public void Panel_the_PC_asks_whether_the_phone_is_there_and_closes_a_silent_one()
    {
        var (ping, idle) = (PhoneServer.LinkPing, PhoneServer.LinkIdle);
        (PhoneServer.LinkPing, PhoneServer.LinkIdle) = (TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(700));
        try
        {
            var phone = PairOnce();
            TurnPanel(true);
            using var c = LinkUp(phone, out _);
            for (var i = 0; i < 10; i++) { c.Expect("ping"); c.Send("""{"t":"pong"}"""); } // over a second, past the limit
            Assert.NotNull(_store.State.PanelDevice);
            Assert.True(c.Closed());
        }
        finally { (PhoneServer.LinkPing, PhoneServer.LinkIdle) = (ping, idle); }
    }

    [Fact]
    public void Panel_a_flood_waits_in_the_phone()
    {
        var (burst, rate) = (PhoneServer.LinkBurst, PhoneServer.LinkPerSecond);
        (PhoneServer.LinkBurst, PhoneServer.LinkPerSecond) = (5, 20);
        try
        {
            var phone = PairOnce();
            TurnPanel(true);
            using var c = LinkUp(phone, out _);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 25; i++) c.Send(Status);
            c.Send("""{"t":"ping","n":3}""");
            c.Expect("pong");
            Assert.True(clock.ElapsedMilliseconds >= 900, $"{clock.ElapsedMilliseconds} ms"); // 21 lines at 20 a second
        }
        finally { (PhoneServer.LinkBurst, PhoneServer.LinkPerSecond) = (burst, rate); }
    }

    [Fact]
    public void Panel_nothing_a_notification_says_reaches_the_log()
    {
        Assert.StartsWith(Path.GetTempPath(), Log.Directory, StringComparison.OrdinalIgnoreCase); // the sandbox's log, never the host's
        var secret = "SECRET" + Guid.NewGuid().ToString("N");
        var phone = PairOnce();
        TurnPanel(true);
        using (var c = LinkUp(phone, out _))
        {
            c.Send(Status);
            c.Send(Note(title: secret + "-title", text: secret + "-text"));
            Until(() => View()?.Notes?.Length == 1, "the notification");
            ((IPanelPhones)_server).Ask(new PanelAsk { T = "reply", Id = "00112233445566aa", Text = secret + "-answer" });
            // version 5: a file's name, a shared text, who calls and what is pasted there
            c.Send(Status[..^1] + ",\"can\":[\"files\",\"photos\",\"clip\",\"calls\"]}");
            c.Send(JsonSerializer.Serialize(new { t = "l-call", id = "00112233445566aa", title = secret + "-caller", decline = true, silence = true, silenced = false }));
            c.Send(JsonSerializer.Serialize(new { t = "l-text", text = secret + "-shared" }));
            Until(() => View()?.Call is not null, "the call");
            IPanelPhones panel = _server;
            Assert.True(panel.Ask(new PanelAsk { T = "file", Name = secret + ".txt", Size = 5 }));
            Assert.False(panel.Ask(new PanelAsk { T = "file", Name = secret + "2.txt", Size = 5 })); // one at a time
            Assert.True(panel.Ask(new PanelAsk { T = "clip", Text = secret + "-pasted" }));
            c.Send(Note(id: secret, title: secret));
            c.Closed();
        }
        Until(() => View() is null, "gone");
        var log = string.Concat(Directory.GetFiles(Log.Directory, "governor-*.log").Select(f =>
        {
            using var file = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return file.ReadToEnd();
        }));
        Assert.Contains("its background connection closed", log);
        Assert.DoesNotContain(secret, log);
        Assert.DoesNotContain(secret, JsonSerializer.Serialize(_store.State));
    }
}

/// <summary>What the engine keeps of a phone, and the channel to KosStart.exe.</summary>
public class PhoneLinkTests
{
    static PhoneLinkLine Line(string json) => PhoneJson.ParseLink(json)!;
    static string NoteJson(object o) => JsonSerializer.Serialize(o);
    const string Id = "00112233445566aa";
    const string Status = """{"t":"l-status","battery":64,"charging":false,"fullMin":-1,"dnd":0,"ring":false,"notes":true}""";

    static PhoneLinkState State() { var s = new PhoneLinkState(); Assert.True(s.Take(Line(Status))); return s; }
    static bool Take(PhoneLinkState s, object o) => s.Take(Line(NoteJson(o)));
    static object Note(string id = Id, string app = "Chat", string icon = "", string title = "a", string text = "b", long when = 1, bool clear = true, bool reply = true) =>
        new { t = "l-note", id, app, icon, title, text, when, clear, reply };

    internal static string Png(int w = 48, int h = 48, int size = 200)
    {
        var b = new byte[size];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 }.CopyTo(b, 0);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), w);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), h);
        return Convert.ToBase64String(b);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("app")]
    [InlineData("icon")]
    [InlineData("title")]
    [InlineData("text")]
    [InlineData("when")]
    [InlineData("clear")]
    [InlineData("reply")]
    public void A_notification_without_a_field_is_refused(string missing)
    {
        var fields = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(NoteJson(Note()))!;
        Assert.True(Take(State(), fields));
        fields.Remove(missing);
        Assert.False(Take(State(), fields));
    }

    [Theory]
    [InlineData("battery")]
    [InlineData("charging")]
    [InlineData("fullMin")]
    [InlineData("dnd")]
    [InlineData("ring")]
    [InlineData("notes")]
    public void A_status_without_a_field_is_refused(string missing)
    {
        var fields = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(Status)!;
        Assert.True(Take(new PhoneLinkState(), fields));
        fields.Remove(missing);
        Assert.False(Take(new PhoneLinkState(), fields));
    }

    [Fact]
    public void Fields_too_long_or_out_of_range_are_refused()
    {
        var s = State();
        Assert.True(Take(s, Note(app: new('a', PhoneLinkState.MaxApp), title: new('a', PhoneLinkState.MaxTitle), text: new('a', PhoneLinkState.MaxText))));
        Assert.False(Take(s, Note(app: new('a', PhoneLinkState.MaxApp + 1))));
        Assert.False(Take(s, Note(title: new('a', PhoneLinkState.MaxTitle + 1))));
        Assert.False(Take(s, Note(text: new('a', PhoneLinkState.MaxText + 1))));
        Assert.False(Take(s, Note(when: -1)));
        Assert.False(Take(s, Note(when: long.MaxValue)));
        Assert.False(Take(s, Note(id: "../../../etc/pwd")));
        Assert.False(Take(s, Note(id: Id + "\n")));
        Assert.False(Take(s, Note(icon: "x")));
        Assert.False(Take(s, new { t = "l-gone", id = "" }));
        Assert.False(Take(s, new { t = "l-media", title = new string('a', PhoneLinkState.MaxTitle + 1), artist = "", playing = true, next = true }));
        Assert.False(Take(s, new { t = "l-media", title = "a", artist = "b" }));
        Assert.Single(s.View("p", false)!.Notes!);
    }

    [Fact]
    public void Text_is_cleaned()
    {
        var s = State();
        Take(s, Note(title: "a\u202Egnp.exe\0\u001b[2J\nb", text: "one\r\ntwo\ttab \uD83C\uDF55"));
        var n = s.View("p", false)!.Notes![0];
        Assert.Equal("agnp.exe[2J b", n.Title);
        Assert.Equal("one\ntwo tab \uD83C\uDF55", n.Text);
        Assert.Equal("half", PhoneLinkState.Clean("half\uD83C"));
        Assert.Equal("half", PhoneLinkState.Clean("\uDF55half"));
    }

    [Fact]
    public void A_repeated_notification_replaces_itself_the_newest_come_first_and_the_oldest_goes_past_the_limit()
    {
        var s = State();
        Take(s, Note(text: "first", when: 5));
        Take(s, Note(text: "again", when: 6));
        Assert.Equal("again", Assert.Single(s.View("p", false)!.Notes!).Text);
        for (var i = 0; i < PhoneLinkState.MaxNotes + 20; i++) Assert.True(Take(s, Note(id: i.ToString("x16"), when: 100 + i)));
        var notes = s.View("p", false)!.Notes!;
        Assert.Equal(PhoneLinkState.MaxNotes, notes.Length);
        Assert.Equal(100 + PhoneLinkState.MaxNotes + 19, notes[0].When);
        Assert.DoesNotContain(notes, n => n.Id == Id);
        Assert.True(notes.Zip(notes.Skip(1)).All(p => p.First.When >= p.Second.When));
        Assert.True(Take(s, new { t = "l-gone", id = notes[0].Id }));
        Assert.Equal(PhoneLinkState.MaxNotes - 1, s.View("p", false)!.Notes!.Length);
    }

    [Fact]
    public void An_icon_is_a_small_PNG_and_nothing_else()
    {
        Assert.True(PhoneLinkState.IsIcon(Png()));
        Assert.True(PhoneLinkState.IsIcon(Png(96, 96, PhoneLinkState.MaxIconBytes)));
        Assert.False(PhoneLinkState.IsIcon(Png(97, 48)));
        Assert.False(PhoneLinkState.IsIcon(Png(48, 100_000)));
        Assert.False(PhoneLinkState.IsIcon(Png(0, 48)));
        Assert.False(PhoneLinkState.IsIcon(Png(size: PhoneLinkState.MaxIconBytes + 1)));
        Assert.False(PhoneLinkState.IsIcon(Convert.ToBase64String(new byte[200])));
        Assert.False(PhoneLinkState.IsIcon("%%%"));
        Assert.False(PhoneLinkState.IsIcon(""));
        Assert.False(PhoneLinkState.IsIcon(null));
        var s = State();
        for (var i = 0; i < PhoneLinkState.MaxIcons + 5; i++) Assert.True(Take(s, new { t = "l-icon", id = i.ToString("x16"), image = Png() }));
        Assert.NotNull(s.Icon((PhoneLinkState.MaxIcons - 1).ToString("x16")));
        Assert.Null(s.Icon(PhoneLinkState.MaxIcons.ToString("x16")));
    }

    [Fact]
    public void In_gamemode_the_notifications_are_only_counted()
    {
        var s = State();
        Take(s, Note(title: "SECRET"));
        var held = s.View("p", true)!;
        Assert.Equal((1, 0), (held.Held, held.Notes!.Length));
        Assert.DoesNotContain("SECRET", PhoneJson.Write(held));
        Assert.Equal((0, 1), (s.View("p", false)!.Held, s.View("p", false)!.Notes!.Length));
    }

    [Fact]
    public void Without_the_notification_access_there_is_neither_notification_nor_music_and_without_music_no_card()
    {
        var s = State();
        Take(s, Note());
        Take(s, new { t = "l-media", title = "Song", artist = "Band", playing = true, next = false });
        Assert.Equal("Song", s.View("p", false)!.Media!.Title);
        Take(s, new { t = "l-media", title = "", artist = "", playing = false, next = false });
        Assert.Null(s.View("p", false)!.Media);
        Assert.Null(s.Ask(new PanelAsk { T = "media", Key = "next" }));
        Take(s, new { t = "l-media", title = "Song", artist = "Band", playing = true, next = false });
        s.Take(Line(Status.Replace("\"notes\":true", "\"notes\":false")));
        var v = s.View("p", false)!;
        Assert.Equal((false, 0), (v.NotesOn, v.Notes!.Length));
        Assert.Null(v.Media);
    }

    [Fact]
    public void Only_the_listed_requests_about_what_the_phone_showed_are_passed_on()
    {
        var s = State();
        Take(s, Note());
        Take(s, Note(id: "00000000000000bb", clear: false, reply: false));
        Assert.Equal("l-dismiss", s.Ask(new PanelAsk { T = "dismiss", Id = Id })!.T);
        Assert.Null(s.Ask(new PanelAsk { T = "dismiss", Id = "00000000000000bb" }));
        Assert.Null(s.Ask(new PanelAsk { T = "reply", Id = "00000000000000bb", Text = "x" }));
        Assert.Null(s.Ask(new PanelAsk { T = "reply", Id = Id, Text = "" }));
        Assert.Null(s.Ask(new PanelAsk { T = "reply", Id = Id, Text = "\u0001 \u0002" }));
        Assert.Null(s.Ask(new PanelAsk { T = "reply", Id = Id, Text = new('a', PhoneLinkState.MaxReply + 1) }));
        Assert.Equal("a b", s.Ask(new PanelAsk { T = "reply", Id = Id, Text = "a\nb" })!.Text);
        Assert.Null(s.Ask(new PanelAsk { T = "ring" }));
        Assert.True(s.Ask(new PanelAsk { T = "ring", On = true })!.On);
        Assert.Equal("l-dnd", s.Ask(new PanelAsk { T = "dnd", On = true })!.T);
        s.Take(Line(Status.Replace("\"dnd\":0", "\"dnd\":-1")));
        Assert.Null(s.Ask(new PanelAsk { T = "dnd", On = true })); // the phone doesn't let the app change it
        Assert.Null(s.Ask(new PanelAsk { T = "run" }));
        Assert.Null(s.Ask(new PanelAsk()));
    }

    [Fact]
    public void The_time_to_full_shows_only_while_charging()
    {
        var s = new PhoneLinkState();
        Assert.Null(s.View("p", false)); // nothing said yet
        s.Take(Line(Status.Replace("\"fullMin\":-1", "\"fullMin\":30")));
        Assert.Equal(-1, s.View("p", false)!.FullMin);
        s.Take(Line(Status.Replace("\"fullMin\":-1", "\"fullMin\":30").Replace("\"charging\":false", "\"charging\":true")));
        Assert.Equal(30, s.View("p", false)!.FullMin);
        foreach (var (said, shown) in new[] { (720, 720), (721, -1), (6000, -1), (0, -1) }) // 6000: what the first app sent for a phone whose Android gives a wrong number ("100 h")
        {
            Assert.True(s.Take(Line(Status.Replace("\"fullMin\":-1", $"\"fullMin\":{said}").Replace("\"charging\":false", "\"charging\":true"))));
            Assert.Equal(shown, s.View("p", false)!.FullMin);
        }
    }

    [Fact]
    public void An_allowance_gives_a_burst_then_so_many_a_second()
    {
        var a = new Allowance(3, 10);
        Assert.Equal([0, 0, 0, 100], Enumerable.Range(0, 4).Select(_ => a.Take(1000)));
        Assert.Equal(0, a.Take(1100));
        Assert.NotEqual(0, a.Take(1100));
        Assert.Equal([0, 0, 0], Enumerable.Range(0, 3).Select(_ => a.Take(60_000)));
        Assert.NotEqual(0, a.Take(60_000)); // never more than the burst
    }

    // ---------- the channel ----------

    sealed class Phones : IPanelPhones
    {
        public volatile PhoneLinkState? Now;
        public readonly System.Collections.Concurrent.ConcurrentQueue<PanelAsk> Asked = new();
        public PhoneLinkState? Current(out string name) { name = "Pixel"; return Now; }
        public bool Ask(PanelAsk ask) { Asked.Enqueue(ask); return true; }
        public int Stopped;
        public void StopMoves() => Interlocked.Increment(ref Stopped);
    }

    static (NamedPipeClientStream Pipe, StreamReader Reader) Open(System.Collections.Concurrent.BlockingCollection<string> offered)
    {
        Assert.True(offered.TryTake(out var id, 5000));
        var pipe = new NamedPipeClientStream(".", PhonePanelHost.PipePrefix + id, PipeDirection.InOut, PipeOptions.Asynchronous);
        pipe.Connect(3000);
        return (pipe, new StreamReader(pipe, Encoding.UTF8));
    }

    static void Until(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++) Thread.Sleep(10);
        Assert.True(done());
    }

    static PanelLine Next(StreamReader reader)
    {
        var line = reader.ReadLineAsync();
        Assert.True(line.Wait(5000), "no line");
        return JsonSerializer.Deserialize(line.Result!, PhoneJson.Default.PanelLine)!;
    }

    [Fact]
    public void The_channel_sends_what_changed_and_forgets_a_phone_that_left()
    {
        var phones = new Phones();
        var offered = new System.Collections.Concurrent.BlockingCollection<string>();
        var game = false;
        using var host = new PhonePanelHost(phones, () => game, id => { offered.Add(id); return true; }, pid => pid == Environment.ProcessId);
        var (pipe, reader) = Open(offered);
        using var _ = pipe;
        var s = State();
        Take(s, new { t = "l-icon", id = "00000000000000cc", image = Png() });
        Take(s, Note(icon: "00000000000000cc"));
        phones.Now = s;
        host.Poke();
        Assert.Equal("none", Next(reader).T);
        Assert.Equal("icon", Next(reader).T);
        Assert.Equal(("phone", "Pixel", 1), Next(reader) is var p ? (p.T, p.Name, p.Notes!.Length) : default);
        host.Poke(); // nothing changed: nothing is sent
        game = true;
        host.Poke();
        Assert.Equal(1, Next(reader).Held);
        host.Done("reply", true, null);
        Assert.Equal(("done", "reply", true), Next(reader) is var d ? (d.T, d.What, d.Ok) : default);
        pipe.Write("""{"t":"ring","on":true}"""u8);
        pipe.Write("\n"u8);
        for (var i = 0; i < 300 && phones.Asked.IsEmpty; i++) Thread.Sleep(10);
        Assert.Equal("ring", Assert.Single(phones.Asked).T);
        phones.Now = null;
        host.Poke();
        Assert.Equal("none", Next(reader).T);
    }

    [Fact]
    public void The_channel_takes_only_paced_whole_requests_from_KOS_Start()
    {
        var phones = new Phones();
        var offered = new System.Collections.Concurrent.BlockingCollection<string>();
        using var host = new PhonePanelHost(phones, () => false, id => { offered.Add(id); return true; }, _ => true);
        var (pipe, reader) = Open(offered);
        using (pipe)
        {
            pipe.Write(Encoding.UTF8.GetBytes("not json\n{}\n[]\n" + string.Concat(Enumerable.Repeat("{\"t\":\"clear\"}\n", 200))));
            for (var i = 0; i < 100 && phones.Asked.Count < 15; i++) Thread.Sleep(10);
            Thread.Sleep(200);
            Assert.InRange(phones.Asked.Count(a => a.T == "clear"), 15, 25); // 20 at once and 5 a second, the junk counted too
            Thread.Sleep(500); // two more may be asked now
            var before = phones.Asked.Count;
            pipe.Write(Encoding.UTF8.GetBytes("{\"t\":\"clear\",\"text\":\"" + new string('x', 5000) + "\"}\n")); // only a transfer's part and a text to copy may be that long
            Thread.Sleep(200);
            Assert.Equal(before, phones.Asked.Count);
            _ = Record.Exception(() => pipe.Write(Encoding.UTF8.GetBytes(new string('x', PhoneLinkState.MaxDataLine + 1)))); // the engine may close it before it is all written
            Assert.True(offered.TryTake(out var _, 6000)); // too long a line: closed, and offered again
        }
    }

    [Fact]
    public void The_channel_ends_the_transfers_when_KOS_Start_or_the_phone_goes_and_answers_what_it_drops()
    {
        var phones = new Phones { Now = State() };
        var offered = new System.Collections.Concurrent.BlockingCollection<string>();
        using var host = new PhonePanelHost(phones, () => false, id => { offered.Add(id); return true; }, _ => true);
        var copied = 0;
        host.Copied = () => Interlocked.Increment(ref copied);
        host.Tell(new PanelLine { T = "text", Text = "before" }, null); // no KOS Start: it doesn't wait for one
        var (pipe, reader) = Open(offered);
        using (pipe)
        {
            Assert.Equal("none", Next(reader).T);
            Assert.Equal("phone", Next(reader).T);
            pipe.Write(Encoding.UTF8.GetBytes("{\"t\":\"copied\",\"on\":true}\n{\"t\":\"copied\",\"on\":false}\n" + string.Concat(Enumerable.Repeat("{\"t\":\"clear\"}\n", 30)) + "{\"t\":\"photo\",\"id\":\"a\",\"move\":5}\n"));
            Assert.Equal(("done", "photo", false, 5), Next(reader) is var d ? (d.T, d.What, d.Ok, d.Move) : default); // faster than a hand, but it waits for an answer
            Assert.Equal(1, copied);
            pipe.Write("{\"t\":\"open\",\"on\":true}\n{\"t\":\"stop\",\"move\":5}\n"u8); // never lost to the pace
            Until(() => host.Open && phones.Asked.Any(a => a.T == "stop"));
            Assert.DoesNotContain(phones.Asked, a => a.T is "copied" or "photo");
            Assert.Equal(0, phones.Stopped);
            phones.Now = State(); // another phone
            host.Poke();
            Assert.Equal("none", Next(reader).T);
            Assert.Equal(1, phones.Stopped);
        }
        for (var i = 0; i < 300 && phones.Stopped < 2; i++) Thread.Sleep(10);
        Assert.Equal(2, phones.Stopped);
    }

    [Fact]
    public void A_phone_that_leaves_with_its_panel_on_screen_leaves_it_closed()
    {
        var phones = new Phones { Now = State() };
        var offered = new System.Collections.Concurrent.BlockingCollection<string>();
        using var host = new PhonePanelHost(phones, () => false, id => { offered.Add(id); return true; }, _ => true);
        var (pipe, reader) = Open(offered);
        using var _ = pipe;
        Assert.Equal("none", Next(reader).T);
        Assert.Equal("phone", Next(reader).T);
        pipe.Write("{\"t\":\"open\",\"on\":true}\n"u8);
        Until(() => host.Open);
        phones.Now = null;
        host.Poke();
        Assert.Equal("none", Next(reader).T);
        phones.Now = State(); // back, and KOS Start shows it only at the next opening: until then a call or a copied text needs its notice
        host.Poke();
        Assert.Equal("none", Next(reader).T);
        Assert.Equal("phone", Next(reader).T);
        Assert.False(host.Open);
        pipe.Write("{\"t\":\"open\",\"on\":true}\n"u8);
        Until(() => host.Open);
    }

    [Fact]
    public void Fifty_small_files_in_a_row_are_not_faster_than_a_hand()
    {
        var phones = new Phones { Now = State() };
        var offered = new System.Collections.Concurrent.BlockingCollection<string>();
        using var host = new PhonePanelHost(phones, () => false, id => { offered.Add(id); return true; }, _ => true);
        var (pipe, reader) = Open(offered);
        using (pipe)
        {
            pipe.Write(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(1, 50).Select(i => $"{{\"t\":\"file\",\"name\":\"a\",\"size\":1,\"move\":{i}}}\n"))));
            for (var i = 0; i < 300 && phones.Asked.Count < 50; i++) Thread.Sleep(10);
            Assert.Equal(Enumerable.Range(1, 50), phones.Asked.Select(a => a.Move!.Value));
        }
    }

    [Fact]
    public void What_waits_for_a_KOS_Start_that_does_not_read_has_a_limit()
    {
        var phones = new Phones { Now = State() };
        var offered = new System.Collections.Concurrent.BlockingCollection<string>();
        using var host = new PhonePanelHost(phones, () => false, id => { offered.Add(id); return true; }, _ => true);
        var (pipe, reader) = Open(offered);
        using (pipe)
        {
            Assert.Equal("none", Next(reader).T);
            Assert.Equal("phone", Next(reader).T);
            var long_ = new string('x', 60_000);
            for (var i = 0; i < 3000; i++) host.Tell(new PanelLine { T = "text", Text = long_ }, null);
            var read = 0;
            for (Task<string?> line; (line = reader.ReadLineAsync()).Wait(700) && line.Result is not null;) read++;
            Assert.InRange(read, 1, PhonePanelHost.MaxWaiting + 40);
        }
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)] // the phone API off: no channel whatever the panel's switch says
    [InlineData(true, true, true)]
    public void The_channel_exists_only_with_the_API_and_the_panel_on(bool api, bool panel, bool wanted) =>
        Assert.Equal(wanted, PhoneApiRunner.Wants(new PhoneApiState { Enabled = api, PanelEnabled = panel, WebEnabled = true }, DateTime.UtcNow).Panel);

    [Fact]
    public void The_channel_is_not_wanted_as_installed() => Assert.False(PhoneApiRunner.Wants(null, DateTime.UtcNow).Panel || PhoneApiRunner.Wants(new PhoneApiState(), DateTime.UtcNow).Panel);

    /// <summary>The engine closes the channel while KosStart.exe is connected and silent: a read is under way, and its end must not end the engine.</summary>
    [Fact]
    public void The_channel_closes_over_a_read_under_way()
    {
        for (var i = 0; i < 5; i++)
        {
            var offered = new System.Collections.Concurrent.BlockingCollection<string>();
            var host = new PhonePanelHost(new Phones { Now = State() }, () => false, id => { offered.Add(id); return true; }, _ => true);
            var (pipe, reader) = Open(offered);
            using (pipe)
            {
                Assert.Equal("none", Next(reader).T);
                Assert.Equal("phone", Next(reader).T);
                host.Dispose();
                var end = reader.ReadLineAsync();
                Assert.True(end.Wait(3000));
                Assert.Null(end.Result);
            }
        }
        Thread.Sleep(200); // an exception on the reading thread would end this process here
    }

    [Fact]
    public void The_channel_refuses_another_program_and_is_offered_again()
    {
        var phones = new Phones { Now = State() };
        var offered = new System.Collections.Concurrent.BlockingCollection<string>();
        var mine = false;
        using var host = new PhonePanelHost(phones, () => false, id => { offered.Add(id); return true; }, _ => mine);
        var (pipe, reader) = Open(offered);
        using (pipe) Assert.Null(reader.ReadLine()); // closed, not a word
        mine = true;
        while (offered.TryTake(out var _)) { }
        var (again, lines) = Open(offered);
        using (again) Assert.Equal("none", Next(lines).T);
    }

    [Fact]
    public void The_channel_is_open_to_the_user_SYSTEM_and_administrators_only()
    {
        var offered = new System.Collections.Concurrent.BlockingCollection<string>();
        using var host = new PhonePanelHost(new Phones(), () => false, id => { offered.Add(id); return true; }, _ => true);
        var (pipe, _) = Open(offered);
        using (pipe)
        {
            var sids = PipesAclExtensions.GetAccessControl(pipe).GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier))
                .Cast<PipeAccessRule>().Select(r => r.IdentityReference.Value).Order();
            Assert.Equal(new[] { "S-1-5-18", "S-1-5-32-544", System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value }.Order(), sids);
        }
    }
}
