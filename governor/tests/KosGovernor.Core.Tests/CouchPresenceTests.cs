using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Couch mode on only with a controller connected: when KosCouch.exe runs, and the logo button's tap kept while it starts.</summary>
public sealed class CouchPresenceTests
{
    const long T = 1_000_000; // the engine's clock: the time since Windows started

    [Fact]
    public void WithNoControllerEver_TheAppStaysClosed()
    {
        var p = new CouchPresence();
        Assert.False(p.Wanted(0, false)); // with the clock at zero too
        Assert.False(p.Wanted(T, false));
        Assert.False(p.Wanted(T + CouchPresence.LingerMs, false));
    }

    [Fact]
    public void AControllerConnected_OrCouchModeOpen_KeepsIt_UntilTenMinutesAfterTheLastOfThem()
    {
        Assert.Equal(600_000, CouchPresence.LingerMs); // the ten minutes asked for
        var p = new CouchPresence();
        Assert.True(p.Wanted(T, true));
        Assert.True(p.Wanted(T + 1, false));                           // gone: kept
        Assert.True(p.Wanted(T + CouchPresence.LingerMs - 1, false));  // to the last millisecond
        Assert.False(p.Wanted(T + CouchPresence.LingerMs, false));     // ten minutes after the last time it was needed
        Assert.False(p.Wanted(T + CouchPresence.LingerMs + 1, false)); // and it stays closed
    }

    [Fact]
    public void AControllerThatComesBack_StartsTheTenMinutesAgain()
    {
        var p = new CouchPresence();
        p.Wanted(T, true);
        Assert.True(p.Wanted(T + 500_000, true));                               // back within the time
        Assert.True(p.Wanted(T + 500_000 + CouchPresence.LingerMs - 1, false)); // counted from when it was last there, not from the first time
        Assert.False(p.Wanted(T + 500_000 + CouchPresence.LingerMs, false));
        Assert.True(p.Wanted(T + 5_000_000, true));                             // connected again after it closed: it runs again
    }

    [Fact]
    public void MovingTheSwitch_ForgetsTheTimeKept()
    {
        var p = new CouchPresence();
        p.Wanted(T, true);
        p.Reset();
        Assert.False(p.Wanted(T + 1, false));
    }

    [Fact]
    public void ATapWhileTheAppStarts_IsKeptOnce_AndOnlyWhileItIsRecent()
    {
        var p = new CouchPresence();
        Assert.False(p.TakeTap(T)); // none
        p.Tapped(T);
        Assert.True(p.TakeTap(T + CouchPresence.TapMs));  // ready within the time: that press opens couch mode
        Assert.False(p.TakeTap(T + CouchPresence.TapMs)); // once

        p.Tapped(T);
        Assert.False(p.TakeTap(T + CouchPresence.TapMs + 1)); // the app took too long: a press that old isn't meant any more
        Assert.False(p.TakeTap(T + 1));                       // and it isn't kept for a later start

        p.Tapped(T);
        p.Reset();
        Assert.False(p.TakeTap(T + 1));
    }
}
