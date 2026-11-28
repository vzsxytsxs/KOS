using KosToolbox.Core.Catalog;
using KosToolbox.Core.Devices;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The RW driver option refuses while anti-cheat compatibility is on, with its own reason. Only <see cref="RwDriver.Blocked"/> and the catalog entry's Refuse are
/// called: nothing here installs RW, downloads it or runs a script (the answer comes before any of that).
/// </summary>
[Collection("AppPaths.DataRoot")] // the override seams are statics (this one and RwTests' BlockedOverride): one test class at a time
public sealed class AntiCheatRwGateTests
{
    static T WithCompat<T>(bool on, Func<T> act)
    {
        var saved = AntiCheatCompat.OnOverride;
        try { AntiCheatCompat.OnOverride = () => on; return act(); }
        finally { AntiCheatCompat.OnOverride = saved; }
    }

    [Fact]
    public void WithTheSwitchOnRwIsRefusedWithItsOwnReason()
    {
        var reason = WithCompat(true, RwDriver.Blocked);
        Assert.Equal(Txt.RwAntiCheatCompat, reason);
        Assert.Contains("Anti-cheat compatibility", reason);
        Assert.Contains("Windows › Security", reason);
        Assert.DoesNotContain("Windows blocks", reason); // it isn't Windows that refuses here
        // It says what it does and what it does not: KOS stops installing RW, an RW that is already installed keeps loading until the option is turned off.
        Assert.Contains("does not install RW", reason);
        Assert.DoesNotContain("or load RW", reason);
        Assert.Contains("already installed keeps loading at sign-in until USB interrupt moderation off is turned off", reason);
    }

    [Fact]
    public void WithTheSwitchOffTheAnswerIsWindowsOwn()
    {
        var reason = WithCompat(false, RwDriver.Blocked); // reads this PC's blocklist state: null or one of Windows' reasons
        Assert.NotEqual(Txt.RwAntiCheatCompat, reason);
    }

    [Fact]
    public void TheCatalogEntryRefusesTurningRwOnNotOff()
    {
        var entry = KosCatalog.Tweaks.Single(t => t.Id == "xhci-imod");
        Assert.Equal(Txt.RwAntiCheatCompat, WithCompat(true, () => entry.Refuse!(Tweak.On)));
        Assert.Null(WithCompat(true, () => entry.Refuse!(Tweak.Off))); // turning it off always works: it is how RW goes
        Assert.NotEqual(Txt.RwAntiCheatCompat, WithCompat(false, () => entry.Refuse!(Tweak.On)));
    }

    [Fact]
    public void TheTestOverrideOfWindowsStateStillComesFirst()
    {
        var saved = RwDriver.BlockedOverride;
        try
        {
            RwDriver.BlockedOverride = () => "forced by a test";
            Assert.Equal("forced by a test", WithCompat(true, RwDriver.Blocked));
        }
        finally { RwDriver.BlockedOverride = saved; }
    }

    [Fact]
    public void WindowsOwnRulesAreUnchangedByTheSwitch()
    {
        // Reason() mirrors Windows' rules and the sign-in script's; the switch is not part of it.
        Assert.Null(RwDriver.Reason(0, null, 0));
        Assert.NotNull(RwDriver.Reason(1, null, 0));
    }
}
