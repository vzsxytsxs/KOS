using KosToolbox.Core.Network;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>Phase 4c item 3: buffers a driver doesn't list show as not supported and can't be staged (synthetic properties, nothing read from Windows).</summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer): one class at a time
public sealed class NetworkPageTests
{
    static NetProperty Receive(bool unlisted, string? current = null) =>
        new("*ReceiveBuffers", "Receive Buffers", "int", unlisted ? null : "512", current, Array.Empty<KeyValuePair<string, string>>(), 64, 4096, null, 10, 16) { Unlisted = unlisted };

    [Fact]
    public void UnlistedBuffersShowNotSupportedInsteadOfAnEditor()
    {
        var changes = 0;
        var row = new NetPropertyViewModel(Receive(unlisted: true), NetAdapters.Fit(Receive(unlisted: true), "1024"), () => changes++);
        Assert.True(row.IsUnsupported);
        Assert.False(row.IsEnum || row.IsText);
        Assert.Equal(Txt.NicNotSupported, row.UnsupportedText);
        Assert.False(row.HasRecommended);
        row.SetValue("1024");           // what Recommended would do
        row.Text = "1024";              // typing can't stage it either: the problem is reported
        Assert.False(row.IsModified);
        Assert.Equal(0, changes);
        Assert.Equal(Txt.NicNotSupported, row.Error);
    }

    [Fact]
    public void ListedBuffersStayEditableAndRecommendAtLeast192()
    {
        var row = new NetPropertyViewModel(Receive(unlisted: false), NetAdapters.Fit(Receive(unlisted: false), "1024"), () => { });
        Assert.False(row.IsUnsupported);
        Assert.True(row.IsText);
        Assert.Equal("1024", row.Recommended);
        row.Text = "128";
        Assert.False(row.IsModified);   // below 192 is refused
        Assert.NotNull(row.Error);
        row.Text = "2048";
        Assert.True(row.IsModified);
    }

    // ---------- Phase 18: the window's bar ----------

    [Fact]
    public void TheWindowsBarCountsWhatWaits_SaysTheConnectionDropsOnlyForAnAdapterProperty_AWrongEntryStopsApply_DiscardEmptiesIt()
    {
        var toasts = new List<(string Message, ToastKind Kind)>();
        Toasts.Observer = (m, k) => { lock (toasts) toasts.Add((m, k)); };
        try
        {
            var page = new NetworkPageViewModel();   // no adapter chosen: nothing is read from Windows or written
            page.ShowProperties([Receive(unlisted: false), new NetProperty("EnableGigaLite", "Giga Lite", "enum", null, null,
                [new("0", "Disabled"), new("1", "Enabled")], null, null, null, 10, 0) { Unlisted = true }], "");
            page.ShowGlobals([new NetGlobal("kos-test", "A global", "tcp", ["enabled", "disabled"], 0, 0, "enabled")], [new NetBinding("ms_lltdio", "LLTD", true)]);
            var bar = page.PendingBar!;
            Assert.False(bar.IsVisible);
            Assert.Equal(new[] { "Receive Buffers" }, page.AdvancedRows.Select(r => r.Name));          // the one the driver doesn't list is not shown...
            Assert.Equal(Txt.NetNotRecommended(1), page.AdvancedText);                                  // ...and not counted: 512 is not the 1024 KOS recommends
            Assert.Equal(Txt.SettingsCount(1), page.BindingsText);                                      // KOS recommends nothing for a binding
            page.ShowUnlisted = true;
            Assert.Equal(Txt.NetNotRecommended(2), page.AdvancedText);
            page.ShowUnlisted = false;

            page.BindingRows[0].IsEnabled = false;                 // a binding and a TCP/UDP setting don't restart the adapter
            page.GlobalRows[0].SetValue("disabled");
            Assert.Equal(2, bar.Count);
            Assert.Equal(Txt.NicPending(2), bar.Text);
            Assert.Null(bar.Note);

            var buffers = page.AdvancedRows[0];
            buffers.Text = "1024";                                 // an adapter property does
            Assert.Equal(3, bar.Count);
            Assert.Equal(Txt.NetApplyNote, bar.Note);
            Assert.Equal(Txt.SettingsCount(1), page.AdvancedText);

            buffers.Text = "abc";                                  // a wrong entry: Apply says so and does nothing; the entry waits too
            Assert.Equal(3, bar.Count);
            Assert.Null(bar.Note);
            Assert.Equal(Txt.NetNotRecommended(1), page.AdvancedText);     // the header counts what is in effect: a wrong entry changes nothing
            Assert.False(page.ApplyCommand.CanExecute(null));
            bar.ApplyCommand.Execute(null);
            lock (toasts) Assert.Contains(toasts, x => x.Message == Txt.FixValueFirst && x.Kind == ToastKind.Warning);
            Assert.Equal(3, bar.Count);

            bar.DiscardCommand.Execute(null);
            Assert.Equal(0, bar.Count);
            Assert.False(bar.IsVisible);
            Assert.Null(buffers.Error);
            Assert.True(page.BindingRows[0].IsEnabled);

            buffers.Text = "abc";                                  // a wrong entry alone: the bar is the only place that discards it (seen in real use)
            Assert.Equal(1, bar.Count);
            Assert.True(bar.IsVisible);
            bar.DiscardCommand.Execute(null);
            Assert.False(bar.IsVisible);
            Assert.Null(buffers.Error);
            Assert.Equal("512", buffers.Text);
        }
        finally { Toasts.Observer = null; }
    }

    // ---------- Phase 18: what the closed row and the group's header say ----------

    [Fact]
    public void ARowSaysWhatKosRecommendsUntilItsValueIsThat_AndAGroupsHeaderCountsThoseRows()
    {
        var row = new NetPropertyViewModel(Receive(unlisted: false), NetAdapters.Fit(Receive(unlisted: false), "1024"), () => { });
        Assert.Equal(Txt.NetKosRecommends("1024"), row.Suggestion);
        Assert.Equal(Txt.NetNotRecommended(1), NetworkPageViewModel.Header([row.Suggestion, null]));
        var told = 0;
        row.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(NetPropertyViewModel.Suggestion)) told++; };

        row.UseRecommendedCommand.Execute(null);   // staged, not applied: the row now shows the recommended value

        Assert.True(row.IsModified);
        Assert.Null(row.Suggestion);
        Assert.NotEqual(0, told);
        Assert.Equal(Txt.SettingsCount(2), NetworkPageViewModel.Header([row.Suggestion, null]));

        row.DiscardCommand.Execute(null);
        Assert.Equal(Txt.NetKosRecommends("1024"), row.Suggestion);
    }

    [Fact]
    public void ABindingSaysWhatKosRecommendsWhileItIsTheOtherWay()
    {
        var binding = new NetBindingViewModel(new NetBinding("ms_lltdio", "Link-Layer Topology Discovery Mapper I/O Driver", true), false, () => { });
        Assert.Equal(Txt.NetKosRecommends(Txt.Off), binding.Suggestion);
        var told = 0;
        binding.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(NetBindingViewModel.Suggestion)) told++; };

        binding.IsEnabled = false;

        Assert.True(binding.IsModified);
        Assert.Null(binding.Suggestion);
        Assert.Equal(1, told);
        Assert.Null(new NetBindingViewModel(new NetBinding("ms_tcpip", "IPv4", true), null, () => { }).Suggestion);   // no recommendation: nothing to say
    }

    // ---------- Hygiene: the adapter's IP interface and Winsock (AFD) ----------

    [Fact]
    public void InterfaceAndWinsockRowsGetTheirOwnGroups_WaitOnTheBar_AndGoBackToTheWindowsDefault()
    {
        var page = new NetworkPageViewModel();   // no adapter chosen: nothing is read from Windows or written
        var ip = NetIpInterface.Parse("[{\"AddressFamily\":2,\"Forwarding\":1,\"NlMtu\":1400}]");
        page.ShowGlobals([new NetGlobal("kos-test", "A global", "tcp", ["enabled", "disabled"], 0, 0, "enabled"), .. ip], []);
        page.ShowWinsock(NetWinsock.Read(null));
        var bar = page.PendingBar!;
        Assert.Single(page.GlobalRows);                                     // the interface rows are not TCP/UDP globals
        Assert.Equal(NetIpInterface.Rows.Count(r => !r.V6Only), page.InterfaceRows.Count);   // the adapter has only IPv4 here
        Assert.Equal(NetWinsock.Rows.Length, page.WinsockRows.Count);
        Assert.Equal(Txt.SettingsCount(page.InterfaceRows.Count), page.InterfaceText);   // KOS recommends nothing here

        var forwarding = page.InterfaceRows.Single(r => r.Key == "ipv4:Forwarding");
        Assert.True(forwarding.HasDefault);
        Assert.Null(forwarding.Suggestion);
        forwarding.UseDefaultCommand.Execute(null);                         // staged, not applied
        Assert.Equal("Disabled", forwarding.PendingValue);
        Assert.False(forwarding.UseDefaultCommand.CanExecute(null));        // already at the default
        Assert.Equal(1, bar.Count);

        var mtu = page.InterfaceRows.Single(r => r.Key == "ipv4:NlMtu");
        mtu.Text = "100";                                                    // out of range: refused and said
        Assert.Equal(Txt.NetGlobalRange(576, 9216), mtu.Error);
        Assert.Equal(2, bar.Count);
        mtu.Text = "1500";
        Assert.Null(mtu.Error);

        var window = page.WinsockRows.Single(r => r.Key == "afd:DefaultReceiveWindow");
        Assert.Equal(Txt.NetWindowsDefault, window.Placeholder);           // empty box = Windows decides
        Assert.False(window.UseDefaultCommand.CanExecute(null));
        window.Text = "65536";
        Assert.True(window.IsModified);
        Assert.True(window.UseDefaultCommand.CanExecute(null));
        window.UseDefaultCommand.Execute(null);                            // back to nothing saved: no change left
        Assert.False(window.IsModified);
        window.Text = "65536";
        Assert.Equal(3, bar.Count);

        bar.DiscardCommand.Execute(null);
        Assert.Equal(0, bar.Count);
        Assert.Equal("Enabled", forwarding.SelectedOption?.Key);
        Assert.Equal("", window.Text);
        Assert.Null(page.GlobalRows[0].Placeholder);                       // a netsh row has no "nothing saved"
        Assert.False(page.GlobalRows[0].HasDefault);
    }
}
