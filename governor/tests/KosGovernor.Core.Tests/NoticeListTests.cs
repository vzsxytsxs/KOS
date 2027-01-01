using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The notices KOS Start lists: what stays, what leaves, Do Not Disturb by hand and by gamemode, and the channel.</summary>
public class NoticeListTests
{
    static Notice N(string title, string text = "text", Func<bool>? valid = null, bool important = false) => new(title, text, false, StillValid: valid, Important: important);
    static string[] Titles(NoticeList l) => l.Items.Select(i => i.Notice.Title).ToArray();

    [Fact]
    public void AnUnlistedNotice_IsNeverInTheList()
    {
        var l = new NoticeList();
        l.Add(N("a")); l.Add(new Notice("Text copied", "a password", false, Important: true, Private: true, Unlisted: true));
        Assert.Equal(["a"], Titles(l));
    }

    [Fact]
    public void Newest_IsFirst_AndTheSameOneAgainIsOneEntry()
    {
        var now = DateTimeOffset.UnixEpoch;
        var l = new NoticeList(() => now);
        l.Add(N("a")); l.Add(N("b"));
        now = now.AddMinutes(5);
        l.Add(N("a"));
        Assert.Equal(["a", "b"], Titles(l));
        Assert.Equal(now, l.Items[0].At);
    }

    [Fact]
    public void Full_TheOldestLeaves()
    {
        var l = new NoticeList();
        for (var i = 0; i < NoticeList.Max + 7; i++) l.Add(N($"n{i}"));
        Assert.Equal(NoticeList.Max, l.Items.Count);
        Assert.Equal(($"n{NoticeList.Max + 6}", "n7"), (Titles(l)[0], Titles(l)[^1]));
    }

    [Fact]
    public void OverOnes_Leave_AndOneWhoseCheckFailsToo()
    {
        var low = true;
        var l = new NoticeList();
        l.Add(N("battery low", valid: () => low)); l.Add(N("plain")); l.Add(N("broken", valid: () => throw new InvalidOperationException()));
        l.Prune();
        Assert.Equal(["plain", "battery low"], Titles(l));
        low = false; // charged
        l.Prune();
        Assert.Equal(["plain"], Titles(l));
        l.Add(N("Gamemode on"));
        l.End("Gamemode on");
        Assert.Equal(["plain"], Titles(l));
    }

    [Fact]
    public void Taken_OnlyOnce()
    {
        var l = new NoticeList();
        l.Add(N("a"));
        var id = l.Items[0].Id;
        Assert.Equal("a", l.Take(id)!.Title);
        Assert.Null(l.Take(id));
    }

    [Fact]
    public void HugeText_IsCut() { var l = new NoticeList(); l.Add(N("a", new string('x', 100_000))); Assert.Equal(NoticePopup.MaxText, l.Items[0].Notice.Text.Length); }

    [Theory]
    [InlineData(false, true, false, false, false)]
    [InlineData(true, true, false, true, false)]   // by hand
    [InlineData(false, true, true, true, true)]    // gamemode brought it: it goes with it
    [InlineData(true, true, true, true, false)]    // both: by hand, so it stays on after the game
    [InlineData(false, false, true, false, false)] // the option off: notices show over a game as always
    [InlineData(true, false, true, true, false)]
    public void Quiet_ByHandAndByGamemode(bool manual, bool auto, bool game, bool on, bool byGame)
    {
        var q = new Quiet(manual, auto, game);
        Assert.Equal((on, byGame), (q.On, q.ByGame));
        Assert.Equal(manual, new Quiet(manual, auto, false).On); // the game ended
    }

    [Fact]
    public void Quiet_HoldsNothingImportant_AndNothingWithoutAList()
    {
        var q = new Quiet(true, true, false);
        Assert.True(q.Holds(N("a"), listed: true));
        Assert.False(q.Holds(N("killswitch", important: true), listed: true));
        Assert.False(q.Holds(N("a"), listed: false)); // no KOS Start: as before this existed
    }

    /// <summary>Which notices Do Not Disturb never keeps off the screen: a program of the user can turn it on, so nothing about the network's
    /// protection may be among the ones it hides.</summary>
    [Fact]
    public void Important_IsEveryKillswitchAndFirewallNotice()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "governor", "KosGovernor.sln")) && Path.GetDirectoryName(folder) is { } up) folder = up;
        var engine = File.ReadAllLines(Path.Combine(folder, "governor", "src", "KosGovernor.Core", "Engine", "EngineHost.cs"));
        var raised = engine.Where(l => l.Contains("Notice(") && !l.Contains("EndNotice(") && (l.Contains("Killswitch") || l.Contains("FirewallWatch("))).ToArray();
        Assert.Equal(5, raised.Length); // on, off, failed, hotkey taken, KOS Firewall's
        Assert.All(raised, l => Assert.Matches(@"Important: (true|id == HotkeyKillswitch)\)", l));
        Assert.Equal(4, engine.Count(l => l.Contains(", tray.Answer"))); // screenshots, the replay, the quick panel, couch mode
        Assert.Single(engine, l => l.Contains("new Notice(title, text, false, Important: true, Private: true, Unlisted: true)")); // the text read from the screen: shown, in no log or list
    }

    [Theory]
    [InlineData(null, null, false, true)] // the default: automatic in gamemode
    [InlineData(1, 0, true, false)]
    [InlineData("1", "0", false, true)] // another type isn't a choice
    public void Quiet_ReadsTheUsersValues(object? manual, object? auto, bool isManual, bool isAuto) =>
        Assert.Equal(new Quiet(isManual, isAuto, true), Quiet.Read(true, name => name == "DoNotDisturb" ? manual : auto));

    // ---------- the channel ----------

    static NoticesLine Next(StreamReader reader)
    {
        var line = reader.ReadLineAsync();
        Assert.True(line.Wait(5000), "no line");
        return JsonSerializer.Deserialize(line.Result!, PhoneJson.Default.NoticesLine)!;
    }

    [Fact]
    public void Channel_SendsEverything_WithGamemodeOnToo_AndDoesWhatIsAsked()
    {
        var opened = 0;
        var manual = false;
        var list = new NoticeList();
        list.Add(N("one")); list.Add(new Notice("two", "<b>\n\"x\"", true, Click: () => opened++)); list.Add(N("over", valid: () => false));
        var offered = new System.Collections.Concurrent.BlockingCollection<string>();
        using var host = new NoticeHost(list, () => new Quiet(manual, true, true), on => manual = on, id => { offered.Add(id); return true; }, pid => pid == Environment.ProcessId);
        Assert.False(host.Listed);
        Assert.True(offered.TryTake(out var name, 5000));
        using var pipe = new NamedPipeClientStream(".", NoticeHost.PipePrefix + name, PipeDirection.InOut, PipeOptions.Asynchronous);
        pipe.Connect(5000);
        using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, leaveOpen: true);
        void Ask(string json) => pipe.Write(Encoding.UTF8.GetBytes(json + "\n"));

        var first = Next(reader);
        Assert.Equal((true, true), (first.Quiet, first.ByGame));
        Assert.Equal(["over", "two", "one"], first.Items.Select(i => i.Title)); // gamemode hides nothing here
        Assert.Equal(("<b>\n\"x\"", true, true), (first.Items[1].Text, first.Items[1].Warning, first.Items[1].Act));
        Assert.True(host.Listed);
        Ask("""{"t":"look"}""");
        Assert.Equal(["two", "one"], Next(reader).Items.Select(i => i.Title));
        Ask($$"""{"t":"open","id":"{{first.Items[1].Id}}"}""");
        Assert.Equal(["one"], Next(reader).Items.Select(i => i.Title));
        Assert.Equal(1, opened);
        Ask("""{"t":"quiet","on":true}""");
        Assert.False(Next(reader).ByGame); // by hand now
        Assert.True(manual);
        Ask("junk"); Ask("""{"t":"run","id":"1"}"""); Ask("""{"t":"dismiss","id":"-1"}"""); // refused, nothing happens
        Ask("""{"t":"clear"}""");
        Assert.Empty(Next(reader).Items);
        pipe.Dispose(); // KOS Start ended: nothing may be held back any more
        for (var i = 0; i < 300 && host.Listed; i++) Thread.Sleep(10);
        Assert.False(host.Listed);
    }
}
