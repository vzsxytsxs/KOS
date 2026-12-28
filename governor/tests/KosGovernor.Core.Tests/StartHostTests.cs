using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>KOS Engine's side of KOS Start: when it runs KosStart.exe, and when it stops starting it again.</summary>
public class StartHostTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData("1", false)] // only the DWORD 1: a string someone wrote isn't the toolbox's choice
    [InlineData(null, false)]
    public void KosStartIsWanted_OnlyForTheDword1(object? value, bool wanted)
    {
        Assert.Equal(wanted, StartHost.Wanted((path, name) => path == @"Software\TheKOS\Start" && name == "Enabled" ? value : null));
        // What it draws with is read the same way: never written, or anything but 1, is the GPU.
        Assert.Equal(wanted, StartHost.CpuDrawing((path, name) => path == @"Software\TheKOS\Start" && name == "CpuDrawing" ? value : null));
    }

    [Fact]
    public void AnUnreadableChoice_IsNotWanted() => Assert.False(StartHost.Wanted((_, _) => throw new UnauthorizedAccessException()));

    [Fact]
    public void ItIsStartedAgain_AtMostThreeTimesInTenMinutes_ThenNotUntilChosenAgain()
    {
        var starts = new List<DateTime>();
        var t0 = new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < StartHost.MaxStarts; i++)
        {
            Assert.True(StartHost.MayStart(starts, t0.AddMinutes(i)));
            starts.Add(t0.AddMinutes(i));
        }
        Assert.False(StartHost.MayStart(starts, t0.AddMinutes(5)));
        // The oldest start leaves the window: one more is allowed (the host itself gives up for good once refused; see Sync).
        Assert.True(StartHost.MayStart(starts, t0 + StartHost.StartWindow + TimeSpan.FromSeconds(1)));
        Assert.Equal(StartHost.MaxStarts - 1, starts.Count);
    }

    [Fact]
    public void ChangingWhatItDrawsWith_FourTimesInARow_StartsItEachTime()
    {
        var starts = new List<DateTime>();
        var t = new DateTime(2026, 12, 28, 18, 0, 0, DateTimeKind.Utc);
        Assert.False(StartHost.Redraws(null, true, starts)); // the engine's first look: whatever runs is left alone
        starts.Add(t);
        for (var i = 0; i < 4; i++)
        {
            Assert.True(StartHost.Redraws(i % 2 == 1, i % 2 == 0, starts));
            Assert.True(StartHost.MayStart(starts, t.AddSeconds(i)));
            starts.Add(t.AddSeconds(i));
        }
        // The same choice forgets nothing: a KosStart that keeps ending by itself still reaches the limit.
        starts.AddRange([t, t]);
        Assert.False(StartHost.Redraws(true, true, starts));
        Assert.False(StartHost.MayStart(starts, t.AddSeconds(5)));
    }

    [Fact]
    public void WithWindowsMenuOff_ItIsNeverGivenUp_AndTheTextSaysNoMenuOpens()
    {
        // Windows' menu in place: given up until chosen again (Windows' menu takes over), as before.
        Assert.True(StartHost.GivesUp(windowsStart: true));
        Assert.Equal("Windows' Start menu", StartHost.Fallback(true));
        // Renamed away (KOS Start chosen, user decision 2026-12-06): nothing else would open, so it is tried again when the window allows,
        // and the text never promises Windows' menu.
        Assert.False(StartHost.GivesUp(windowsStart: false));
        Assert.StartsWith("no Start menu", StartHost.Fallback(false));
        Assert.Contains("Win+R", StartHost.Fallback(false));
    }
}
