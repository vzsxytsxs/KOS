using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

public class StutterViewTests
{
    static SessionStutter Stutter(params StutterReason[] reasons) => new() { Time = new DateTime(2026, 12, 25, 21, 32, 5), Ms = 180, Reasons = [.. reasons] };

    [Fact]
    public void ARowSaysWhatHappenedWhatToTryAndOpensThePageThatHelps()
    {
        var row = new StutterRow(Stutter(new(StutterCause.Network, "", 3), new(StutterCause.Program, "backup.exe", 45)));
        Assert.Equal("180 ms", row.Length);
        Assert.Contains("lost packets", row.What);
        Assert.Contains("backup.exe", row.What);
        Assert.Equal(Txt.GameStutterTry(StutterCause.Network), row.Try);
        var before = StutterReportView.OpenPage;
        try
        {
            string? opened = null;
            StutterReportView.OpenPage = key => opened = key;
            row.OpenCommand!.Execute(null);
            Assert.Equal("latency", opened);
        }
        finally { StutterReportView.OpenPage = before; }
    }

    [Fact]
    public void WithoutACauseItSaysSoAndOffersNothing()
    {
        var row = new StutterRow(Stutter());
        Assert.Equal((Txt.GameStutterUnknown, "", "", true), (row.What, row.Try, row.Link, row.OpenCommand is null));
    }

    [Fact]
    public void EveryCauseHasTextsAndAPageOfTheSidebar()
    {
        var pages = MainViewModel.Layout.SelectMany(g => g.Pages).ToHashSet();
        foreach (var cause in Enum.GetValues<StutterCause>())
        {
            Assert.Contains(StutterRow.PageOf(cause).Key, pages);
            Assert.NotEqual("something else", Txt.GameStutterCauseName(cause));
            Assert.NotEmpty(Txt.GameStutterTry(cause));
            Assert.NotEqual(Txt.GameStutterCauseName(cause), Txt.GameStutterWhat(new(cause, "x", 1)));
        }
    }

    [Fact]
    public void TheNoteSaysWhatTheListAndThePingLack()
    {
        Assert.Equal("", new StutterReportView(new() { Measured = true, Ping = StutterPing.Worked }).Note);
        var view = new StutterReportView(new() { Measured = true, Count = 90, Ping = StutterPing.Failed, List = [Stutter()] });
        Assert.Contains(Txt.GameStutterListed(1, 90), view.Note);
        Assert.Contains(Txt.GameStutterPingFailed, view.Note);
        Assert.Contains("the processor's heat", new StutterReportView(new() { Measured = true, NotWatched = [StutterCause.CpuLimit] }).Note);
        Assert.Contains(Txt.GameStutterPingOff, new StutterReportView(new() { Measured = true, Count = 1, List = [Stutter()] }).Note);
    }
}
