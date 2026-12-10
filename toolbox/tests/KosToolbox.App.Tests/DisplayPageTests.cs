using KosToolbox.Core.Display;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// GPU › Display against a made-up monitor (<see cref="DisplayPageViewModel.ShowMonitors"/>): nothing is read from the registry and
/// Save override is never pressed, so nothing is written.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts): one class at a time
public sealed class DisplayPageTests
{
    /// <summary>Synthetic EDID: 1920×1080@60 in the base block, a name, 48–75 Hz limits and an empty CTA extension.</summary>
    static byte[] Sample()
    {
        var b = new byte[256];
        new byte[] { 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00 }.CopyTo(b, 0);
        b[8] = 0x10; b[9] = 0xAC;
        b[10] = 0x34; b[11] = 0x12;
        b[17] = 30; b[18] = 1; b[19] = 4; b[21] = 60; b[22] = 34;
        new DetailedTiming(148_500, 1920, 280, 88, 44, 1080, 45, 4, 5, VPositive: true).Encode().CopyTo(b, 54);
        new byte[] { 0, 0, 0, 0xFD, 0, 48, 75, 30, 160, 17, 0, 0x0A, 0x20, 0x20, 0x20, 0x20, 0x20, 0x20 }.CopyTo(b, 72);
        new byte[] { 0, 0, 0, 0xFC, 0 }.Concat("TEST MON\n    "u8.ToArray()).ToArray().CopyTo(b, 90);
        new byte[] { 0, 0, 0, 0x10 }.CopyTo(b, 108);
        b[126] = 1;
        b[128] = 0x02; b[129] = 0x03; b[130] = 4; b[131] = 0x00;
        return b;
    }

    [Fact]
    public void TheWindowsBarCountsTheEdidChangesThatWait_TheClosedGroupSaysHowItStands_DiscardPutsThemBack()
    {
        var page = new DisplayPageViewModel();
        page.ShowMonitors([new MonitorInfo(@"DISPLAY\TEST\1", true, Sample(), null)]);
        Assert.True(page.HasEdid);
        Assert.False(page.Bar.IsVisible);
        Assert.Equal(Txt.SaveOverride, page.Bar.ApplyText);
        Assert.Equal(Txt.EdidBarNote, page.Bar.Note);
        Assert.Equal(Txt.EdidNoOverride, page.EdidSummary);
        Assert.True(page.RangeEnabled);

        page.AllEstablishedCommand.Execute(null);                 // one change...
        Assert.Equal(1, page.Bar.Count);
        page.NoEstablishedCommand.Execute(null);                  // ...the same thing changed again is still one
        Assert.Equal(1, page.Bar.Count);
        page.RangeEnabled = false;                                // another
        Assert.Equal(2, page.Bar.Count);
        Assert.Equal(Txt.EdidPending(2), page.Bar.Text);
        Assert.Equal(Txt.EdidPending(2), page.EdidSummary);       // the group's header says it too, closed or not

        page.Bar.DiscardCommand.Execute(null);
        Assert.False(page.Bar.IsVisible);
        Assert.True(page.RangeEnabled);
        Assert.Equal(Txt.EdidNoOverride, page.EdidSummary);

        page.ShowMonitors([new MonitorInfo(@"DISPLAY\TEST\1", true, Sample(), Sample())]);
        Assert.Equal(Txt.OverridePill, page.EdidSummary);         // an override is saved for this monitor
        Assert.False(page.Bar.IsVisible);
    }
}
