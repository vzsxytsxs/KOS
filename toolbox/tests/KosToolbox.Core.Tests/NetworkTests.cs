using KosToolbox.Core.Execution;
using KosToolbox.Core.Network;
using Xunit;

namespace KosToolbox.Core.Tests;

public class NetworkTests
{
    static NetProperty Prop(string type, long? min = null, long? max = null, long? step = null, int numberBase = 10, params string[] options) =>
        new("*Test", "Test", type, null, null, options.Select(o => new KeyValuePair<string, string>(o, "Label " + o)).ToList(), min, max, step, numberBase, 8);

    [Theory]
    [InlineData(@"{4d36e972-e325-11ce-bfc1-08002be10318}\0007", "0007")]
    [InlineData(@"{4D36E972-E325-11CE-BFC1-08002BE10318}\0012", "0012")]
    [InlineData(@"{4d36e968-e325-11ce-bfc1-08002be10318}\0000", null)] // video class, not network
    [InlineData(@"{4d36e972-e325-11ce-bfc1-08002be10318}\..\x", null)]
    [InlineData(@"{4d36e972-e325-11ce-bfc1-08002be10318}\12", null)]
    [InlineData(null, null)]
    public void DriverKeyOnlyForNetClassInstances(string? driver, string? expected) => Assert.Equal(expected, NetAdapters.ParseDriverKey(driver));

    [Fact]
    public void EnumAcceptsOnlyListedValues()
    {
        var p = Prop("enum", options: new[] { "0", "1" });
        Assert.Null(NetAdapters.Problem(p, "1"));
        Assert.NotNull(NetAdapters.Problem(p, "2"));
        Assert.Null(NetAdapters.Problem(p, null)); // deleting goes back to the driver default
    }

    [Fact]
    public void NumbersRespectRangeStepAndBase()
    {
        var p = Prop("int", 0, 3000, 8);
        Assert.Null(NetAdapters.Problem(p, "200"));
        Assert.NotNull(NetAdapters.Problem(p, "201"));   // step
        Assert.NotNull(NetAdapters.Problem(p, "4000"));  // maximum
        Assert.NotNull(NetAdapters.Problem(p, "abc"));
        var hex = Prop("dword", 0, 255, numberBase: 16);
        Assert.Null(NetAdapters.Problem(hex, "FF"));
        Assert.NotNull(NetAdapters.Problem(hex, "100"));
    }

    static NetProperty Buffers(string keyword, long? min, long? max, bool unlisted = false) =>
        new(keyword, keyword, "int", "512", null, Array.Empty<KeyValuePair<string, string>>(), min, max, 8, 10, 8) { Unlisted = unlisted };

    [Theory]
    [InlineData("*ReceiveBuffers")]
    [InlineData("*TransmitBuffers")]
    public void BuffersAreWrittenOnlyWhereTheDriverListsThemAndNeverBelow192(string keyword)
    {
        var listed = Buffers(keyword, 80, 4096);
        Assert.Null(NetAdapters.Problem(listed, "192"));
        Assert.Null(NetAdapters.Problem(listed, "2048"));
        Assert.NotNull(NetAdapters.Problem(listed, "184")); // in the driver's range, but below 192
        Assert.Equal("1024", NetAdapters.Fit(listed, "1024"));
        Assert.Equal("512", NetAdapters.Fit(Buffers(keyword, 80, 512), "1024")); // the driver's maximum
        Assert.Null(NetAdapters.Fit(Buffers(keyword, 64, 128), "1024"));         // its maximum is below 192: no recommendation

        // A driver that doesn't list it (NetAdapterCx): shown as not supported, nothing is recommended or accepted, deleting still works.
        var unlisted = Buffers(keyword, 64, 4096, unlisted: true);
        Assert.True(unlisted.Unsupported);
        Assert.Equal(Text.Txt.NicNotSupported, NetAdapters.Problem(unlisted, "1024"));
        Assert.Null(NetAdapters.Fit(unlisted, "1024"));
        Assert.Null(NetAdapters.Problem(unlisted, null));
        // another keyword the driver doesn't list is still written straight to the registry, as before
        Assert.False((Prop("int", 0, 10) with { Unlisted = true }).Unsupported);
    }

    [Fact]
    public void EditTextIsLimited()
    {
        var p = Prop("edit");
        Assert.Null(NetAdapters.Problem(p, "001122334455"[..8]));
        Assert.NotNull(NetAdapters.Problem(p, "0011223344556"));
        Assert.NotNull(NetAdapters.Problem(p, "a\nb"));
    }

    [Fact]
    public void ElevatedNetworkRequestsAreValidated()
    {
        Assert.ThrowsAny<Exception>(() => new ElevatedJob { NetAdapter = new NetAdapterJob { InstanceId = @"PCI\VEN_FFFF&DEV_FFFF\0", Writes = { new() { Keyword = "*JumboPacket", Value = "1514" } } } }.Validate());
        Assert.ThrowsAny<Exception>(() => new ElevatedJob { NetAdapter = new NetAdapterJob { InstanceId = @"PCI\VEN_FFFF&DEV_FFFF\0" } }.Validate()); // no values
        Assert.ThrowsAny<Exception>(() => new ElevatedJob { NetAdapter = new NetAdapterJob(), TweakId = "any-other-kind" }.Validate());
    }
}
