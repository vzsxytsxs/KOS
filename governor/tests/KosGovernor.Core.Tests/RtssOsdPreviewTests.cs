using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

public sealed class RtssOsdPreviewTests
{
    [Fact]
    public void ThePreviewShowsOnlyTheChosenItemsGroupedLikeTheOverlay()
    {
        Assert.Empty(RtssOsdPreview.Lines(0));
        Assert.Equal(["144 FPS"], RtssOsdPreview.Lines(RtssOsdItems.Fps));
        var all = RtssOsdPreview.Lines(RtssOsdItems.Fps | RtssOsdItems.FrameTime | RtssOsdItems.GpuLoad | RtssOsdItems.GpuTemperature | RtssOsdItems.Cpu | RtssOsdItems.Ram);
        Assert.Equal(["144 FPS", "6.9 ms", "GPU 61 % · 58 °C", "CPU 48 % · RAM 7.7 GB"], all);
        Assert.DoesNotContain(RtssOsdPreview.Lines(RtssOsdItems.Cpu), l => l.StartsWith("GPU"));   // no GPU line without a GPU item
    }
}
