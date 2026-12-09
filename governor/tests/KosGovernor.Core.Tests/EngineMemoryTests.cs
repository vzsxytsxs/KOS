using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>These tests swap <see cref="EngineMemory"/>'s statics and read what the last full collection did: they run alone, so no
/// other test's collections, pinned buffers or screenshots get in between.</summary>
[CollectionDefinition(nameof(EngineMemoryAlone), DisableParallelization = true)]
public sealed class EngineMemoryAlone;

/// <summary>The memory a screenshot leaves (Phase 17b, A6).</summary>
[Collection(nameof(EngineMemoryAlone))]
public sealed class EngineMemoryTests
{
    const int Gray = unchecked((int)0xFF808080);
    static int[] Fill(int w, int h, int color) => Enumerable.Repeat(color, w * h).ToArray();

    [Fact]
    public void SavingOrCopyingAsksForOneCollectionAfterTheLastScreenshot()
    {
        var count = 0;
        var (delay, collect) = (EngineMemory.Delay, EngineMemory.Collect);
        (EngineMemory.Delay, EngineMemory.Collect) = (TimeSpan.FromSeconds(1), () => Interlocked.Increment(ref count));
        // Waits for the timer (a busy machine runs it late), then a while longer: no second collection may follow.
        int Settled(int expected)
        {
            for (var waited = 0; Volatile.Read(ref count) < expected && waited < 20_000; waited += 50) Thread.Sleep(50);
            Thread.Sleep(1500);
            return Volatile.Read(ref count);
        }
        try
        {
            using var o = new ScreenshotOverlay(() => new ScreenshotSettings(), (_, _, _) => { }, window: false);
            o.Load(Fill(100, 80, Gray), new ShotRect(0, 0, 100, 80));
            o.Select(new ShotRect(10, 10, 60, 50));
            for (var i = 0; i < 3; i++) Assert.Equal("x", o.Save(_ => "x")); // three in a row: one collection
            Assert.Equal(1, Settled(1));
            o.Save(_ => "x");
            Assert.Equal(2, Settled(2));
        }
        finally { (EngineMemory.Delay, EngineMemory.Collect) = (delay, collect); }
    }

    [Fact]
    public void TheCollectionCompactsTheLargeObjectHeap()
    {
        var kept = new List<byte[]>();
        for (var i = 1; i <= 8; i++) { var a = new byte[i * 1_000_000]; if (i % 2 == 1) kept.Add(a); } // garbage between live arrays
        EngineMemory.Compact();
        var gc = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        Assert.True(gc.Compacted);
        Assert.True(gc.GenerationInfo[3].FragmentationAfterBytes < 1_000_000, $"{gc.GenerationInfo[3].FragmentationAfterBytes:N0} bytes of holes left in the large object heap");
        GC.KeepAlive(kept);
    }
}
