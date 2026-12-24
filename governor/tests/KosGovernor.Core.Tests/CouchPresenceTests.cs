using Microsoft.Win32;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Couch mode on only with a controller connected: when KosCouch.exe runs, the logo button's tap kept while it starts, and
/// the Start menu shortcut's request to the engine.</summary>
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
    public void TheLog_CanTellTheTimeRunningOut_FromNothingHavingNeededTheApp()
    {
        var p = new CouchPresence();
        Assert.False(p.Wanted(T, false));
        Assert.False(p.Waited); // closed because the switch was moved here with no controller
        p.Wanted(T, true);
        Assert.False(p.Wanted(T + CouchPresence.LingerMs, false));
        Assert.True(p.Waited); // closed after the ten minutes
        p.Reset();
        Assert.False(p.Waited);
    }

    // ---- the round's two questions, as the host asks them ----

    [Theory]
    [InlineData(false, false, false)] // nothing: it stays closed
    [InlineData(true, false, true)]   // a controller
    [InlineData(false, true, true)]   // the Start menu shortcut's request, with no controller
    [InlineData(true, true, true)]
    public void Closed_ItStartsForAController_OrForTheShortcutsRequest(bool connected, bool asked, bool starts)
    {
        var p = new CouchPresence();
        Assert.Equal(starts, p.Starts(T, connected, asked));
        Assert.Equal(starts, p.Starts(T + CouchPresence.LingerMs - 1, false, false)); // one that ended by itself: started again while it is still kept
        Assert.False(p.Starts(T + CouchPresence.LingerMs, false, false));             // and not after that
    }

    [Theory]
    [InlineData(false, false, false)] // neither, and nothing needed it before: closed at once
    [InlineData(true, false, true)]   // a controller
    [InlineData(false, true, true)]   // couch mode open, used with the keyboard or the mouse
    [InlineData(true, true, true)]
    public void Running_ItStaysForAController_OrWhileCouchModeIsOpen(bool connected, bool couchOpen, bool stays)
    {
        var p = new CouchPresence();
        Assert.Equal(stays, p.Stays(T, connected, couchOpen));
        Assert.Equal(stays, p.Stays(T + CouchPresence.LingerMs - 1, false, false)); // kept ten minutes after the last of them
        Assert.False(p.Stays(T + CouchPresence.LingerMs, false, false));
    }

    [Fact]
    public void TheShortcutsRequest_KeepsTheAppItStarted_UntilCouchModeOpens()
    {
        var p = new CouchPresence();
        Assert.True(p.Starts(T, connected: false, asked: true));
        Assert.True(p.Stays(T + 1_000, connected: false, couchOpen: false)); // ready, couch mode not open yet: not closed under the request
        Assert.False(p.Stays(T + CouchPresence.LingerMs, connected: false, couchOpen: false));
    }

    [Fact]
    public void ATapWhileTheAppStarts_IsKeptOnce_AndOnlyWhileItIsRecent()
    {
        var p = new CouchPresence();
        Assert.False(p.TakeTap(T, out _)); // none
        p.Tapped(T);
        Assert.True(p.TakeTap(T + CouchPresence.TapMs, out var byButton)); // ready within the time: that press opens couch mode
        Assert.True(byButton);
        Assert.False(p.TakeTap(T + CouchPresence.TapMs, out _));           // once

        p.Tapped(T);
        Assert.False(p.TakeTap(T + CouchPresence.TapMs + 1, out _)); // the app took too long: a press that old isn't meant any more
        Assert.False(p.TakeTap(T + 1, out _));                       // and it isn't kept for a later start

        p.Tapped(T);
        p.Reset();
        Assert.False(p.TakeTap(T + 1, out _));
    }

    [Fact]
    public void TheShortcutsRequest_IsKeptLikeATap_ThatIsNotTheButtons()
    {
        var p = new CouchPresence();
        p.Tapped(T, byButton: false);
        Assert.True(p.TakeTap(T + 1, out var byButton));
        Assert.False(byButton); // so that the notice about the Game Bar, which answers the logo button, isn't looked for
        p.Tapped(T + 2);        // the button, after it
        Assert.True(p.TakeTap(T + 3, out byButton));
        Assert.True(byButton);
    }

    // ---- the shortcut's request (CouchSettings.TakeOpenAsked) ----

    static readonly DateTime Now = new(2026, 12, 19, 22, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(CouchSettings.AskedMs * 10_000L, true)]      // ten seconds, in FILETIME's 100 ns
    [InlineData(CouchSettings.AskedMs * 10_000L + 1, false)] // older: left while nobody looked
    [InlineData(-1, false)]                                  // from the future
    [InlineData(long.MaxValue, false)]
    public void ARequestCounts_OnlyWhileItIsRecent(long age, bool recent) =>
        Assert.Equal(recent, CouchSettings.Recent(Now.ToFileTimeUtc() - age, Now.ToFileTimeUtc()));

    [Fact]
    public void ATimeTooFarOffToSubtract_IsNotRecent()
    {
        Assert.Equal(10_000, CouchSettings.AskedMs);
        Assert.False(CouchSettings.Recent(long.MinValue, Now.ToFileTimeUtc())); // the difference wraps around
        Assert.False(CouchSettings.Recent(long.MaxValue, Now.ToFileTimeUtc()));
        Assert.False(CouchSettings.Recent(0, Now.ToFileTimeUtc()));
    }

    /// <summary>In a key of its own, never couch mode's: the user's own key is not touched.</summary>
    [Fact]
    public void TheShortcutsRequest_IsTakenOnce_AndRemovedWhateverItHolds()
    {
        var path = @"Software\TheKOS-test-" + Guid.NewGuid().ToString("N");
        try
        {
            Assert.False(CouchSettings.TakeOpenAsked(Now, path)); // no key
            using var key = Registry.CurrentUser.CreateSubKey(path);
            Assert.False(CouchSettings.TakeOpenAsked(Now, path)); // no value
            key.SetValue("Enabled", 2, RegistryValueKind.DWord);

            key.SetValue("OpenAsked", Now.AddSeconds(-2).ToFileTimeUtc(), RegistryValueKind.QWord);
            Assert.True(CouchSettings.TakeOpenAsked(Now, path));
            Assert.Null(key.GetValue("OpenAsked"));                // removed: one request opens couch mode once
            Assert.False(CouchSettings.TakeOpenAsked(Now, path));

            key.SetValue("OpenAsked", Now.AddSeconds(-11).ToFileTimeUtc(), RegistryValueKind.QWord);
            Assert.False(CouchSettings.TakeOpenAsked(Now, path)); // too old
            Assert.Null(key.GetValue("OpenAsked"));                // and removed all the same

            foreach (var (other, kind) in new (object, RegistryValueKind)[] { (1, RegistryValueKind.DWord), (Now.ToFileTimeUtc().ToString(), RegistryValueKind.String), (new byte[8], RegistryValueKind.Binary) })
            {
                key.SetValue("OpenAsked", other, kind);
                Assert.False(CouchSettings.TakeOpenAsked(Now, path)); // not a time: no request
                Assert.Null(key.GetValue("OpenAsked"));
            }
            Assert.Equal(2, key.GetValue("Enabled")); // nothing else of the key is touched
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false); }
    }
}
