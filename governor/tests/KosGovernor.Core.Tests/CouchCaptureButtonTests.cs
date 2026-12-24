using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Couch mode's capture button (phase 26d): a PlayStation controller's Share or Create, tapped for a screenshot or held for the replay's
/// clip with the logo button's hold time; with Menu it is the View + Menu combination instead; only when the option is on, and only
/// on the PlayStation controllers (XInput has no such button).
/// </summary>
public sealed class CouchCaptureButtonTests
{
    const PadButtons Share = PadButtons.View;

    [Fact]
    public void ATap_FiresOnRelease_AHold_FiresAtItsTime_AndNeverBoth()
    {
        var b = new CaptureButton(500);
        Assert.Equal(GuideEvent.None, b.Update(0, PadButtons.None));
        Assert.Equal(GuideEvent.None, b.Update(10, Share));
        Assert.Equal(GuideEvent.None, b.Update(509, Share));
        Assert.Equal(GuideEvent.Tap, b.Update(510, PadButtons.None)); // let go before 500 ms

        Assert.Equal(GuideEvent.None, b.Update(1000, Share));
        Assert.Equal(GuideEvent.None, b.Update(1499, Share));
        Assert.Equal(GuideEvent.Hold, b.Update(1500, Share));  // at its time, without waiting for the release
        Assert.Equal(GuideEvent.None, b.Update(1600, Share));  // once
        Assert.Equal(GuideEvent.None, b.Update(1700, PadButtons.None)); // the release after a hold gives nothing
    }

    [Fact]
    public void WithMenu_ItIsTheCombination_AndNothingFiresForThatPress()
    {
        var b = new CaptureButton(500);
        b.Update(0, PadButtons.None);
        b.Update(10, Share);
        Assert.Equal(GuideEvent.None, b.Update(20, Share | PadButtons.Menu));
        Assert.Equal(GuideEvent.None, b.Update(2000, Share | PadButtons.Menu));
        Assert.Equal(GuideEvent.None, b.Update(2100, Share));
        Assert.Equal(GuideEvent.None, b.Update(2200, PadButtons.None));
        b.Update(3000, Share);
        Assert.Equal(GuideEvent.Tap, b.Update(3100, PadButtons.None)); // the next press is its own
    }

    [Fact]
    public void APressThatBeganBeforeListening_IsNotOurs()
    {
        var b = new CaptureButton(500);
        Assert.Equal(GuideEvent.None, b.Update(0, Share));
        Assert.Equal(GuideEvent.None, b.Update(5000, Share));
        Assert.Equal(GuideEvent.None, b.Update(5100, PadButtons.None));
    }

    sealed class Pads : IPadSource
    {
        public readonly PadState?[] Slots = new PadState?[4];
        public bool Read(int slot, out PadState state) { state = Slots[slot] ?? default; return Slots[slot] is not null; }
        public int Battery(int slot) => -1;
    }

    [Fact]
    public void ThePadSet_HearsItOnPlayStationControllersOnly_AndOnlyWhenTurnedOn()
    {
        var (ps, xbox) = (new Pads(), new Pads());
        var set = new PadSet(ps, xbox);
        var keys = new List<PadKey>();
        ps.Slots[0] = new PadState(PadButtons.None, 0, 0);
        xbox.Slots[0] = new PadState(PadButtons.None, 0, 0);

        set.Configure(500, CouchCombo.ViewMenu); // off
        set.Poll(0, true, false, keys);
        ps.Slots[0] = new PadState(Share, 0, 0);
        set.Poll(10, false, false, keys);
        ps.Slots[0] = new PadState(PadButtons.None, 0, 0);
        set.Poll(20, false, false, keys);
        Assert.Equal(GuideEvent.None, set.Captured);

        set.Configure(500, CouchCombo.ViewMenu, capture: true);
        set.Poll(100, false, false, keys);
        xbox.Slots[0] = new PadState(Share, 0, 0); // an Xbox controller's View is View
        ps.Slots[0] = new PadState(Share, 0, 0);
        set.Poll(110, false, false, keys);
        Assert.Equal(GuideEvent.None, set.Captured);
        ps.Slots[0] = new PadState(PadButtons.None, 0, 0);
        xbox.Slots[0] = new PadState(PadButtons.None, 0, 0);
        set.Poll(120, false, false, keys); // heard behind another window too (forward false), like the logo button
        Assert.Equal(GuideEvent.Tap, set.Captured);
        set.Poll(130, false, false, keys);
        Assert.Equal(GuideEvent.None, set.Captured); // one poll's event
        Assert.Empty(keys);

        xbox.Slots[0] = new PadState(Share, 0, 0);
        set.Poll(200, false, false, keys);
        xbox.Slots[0] = new PadState(PadButtons.None, 0, 0);
        set.Poll(300, false, false, keys);
        Assert.Equal(GuideEvent.None, set.Captured); // never on XInput's slots
    }

    [Fact]
    public void ALogoOrCapturePress_StillDownWhenTheControllerTestEnds_CountsForNothing()
    {
        var ps = new Pads();
        var set = new PadSet(ps, new Pads());
        var keys = new List<PadKey>();
        GuideEvent Poll(long ms, PadButtons buttons, bool rescan = false)
        {
            ps.Slots[0] = new PadState(buttons, 0, 0);
            return set.Poll(ms, rescan, false, keys);
        }
        set.Configure(500, CouchCombo.ViewMenu, capture: true);
        Poll(0, PadButtons.None, rescan: true);
        Poll(10, Share | PadButtons.Guide);
        set.IgnoreHeld();
        Assert.Equal((GuideEvent.None, GuideEvent.None), (Poll(20, Share | PadButtons.Guide), set.Captured));
        Assert.Equal((GuideEvent.None, GuideEvent.None), (Poll(700, Share | PadButtons.Guide), set.Captured)); // the hold time passed
        Assert.Equal((GuideEvent.None, GuideEvent.None), (Poll(710, PadButtons.None), set.Captured));
        Poll(800, Share | PadButtons.Guide);
        Assert.Equal((GuideEvent.Tap, GuideEvent.Tap), (Poll(810, PadButtons.None), set.Captured)); // the next press is one
        set.Testing = true; // under test: a tap or a hold of either does nothing else
        Poll(900, Share | PadButtons.Guide);
        Assert.Equal((GuideEvent.None, GuideEvent.None), (Poll(910, PadButtons.None), set.Captured));
        Poll(1000, Share | PadButtons.Guide);
        Assert.Equal((GuideEvent.None, GuideEvent.None), (Poll(1600, Share | PadButtons.Guide), set.Captured));
    }
}
