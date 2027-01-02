using System.Runtime;

namespace KosGovernor.Core;

/// <summary>
/// A screenshot leaves 15-20 MB of large arrays (the pixels, the PNG and its copies, the phone's JPEG in base64) that an idle engine
/// never collects, and that a plain collection doesn't give back: the large object heap isn't compacted (Phase 17b, A6). A few seconds
/// after the last screenshot, one collection that does. The same after the game library is read, which also covers what starting left.
/// </summary>
public static class EngineMemory
{
    internal static TimeSpan Delay = TimeSpan.FromSeconds(3);
    internal static Action Collect = Compact;
    static readonly Timer Timer = new(_ => Collect(), null, Timeout.Infinite, Timeout.Infinite);

    /// <summary>After a screenshot or a read of the game library (any thread): <see cref="Collect"/> runs once, <see cref="Delay"/> after the last of several calls,
    /// on a pool thread, when whoever called has let go of the pixels.</summary>
    public static void TrimSoon() => Timer.Change(Delay, Timeout.InfiniteTimeSpan);

    /// <summary>A blocking full collection that also compacts the large object heap and gives the freed pages back (~5 ms measured).</summary>
    internal static void Compact()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }
}
