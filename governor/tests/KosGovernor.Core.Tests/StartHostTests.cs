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
        Assert.Equal(wanted, StartHost.Wanted((path, name) => path == @"Software\TheKOS\Shell" && name == "KosStart" ? value : null));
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
}
