using KosToolbox.Core.Network;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>Phase 4c item 3: buffers a driver doesn't list show as not supported and can't be staged (synthetic properties, nothing read from Windows).</summary>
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
}
