using KosToolbox.Core.Devices;
using KosToolbox.Core.SystemInfo;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>Processors as Windows reports them, for whatever depends on the type.</summary>
internal static class CpuSamples
{
    const long MB = 1L << 20;

    /// <param name="smt">Threads of each P-core; E-cores have one.</param>
    /// <param name="l3">L3 of each cache domain; the cores are split evenly among them.</param>
    static List<CpuCore> Cores(int p, int e, int smt, params long[] l3)
    {
        var next = 0;
        return Enumerable.Range(0, p + e).Select(i =>
        {
            var threads = i < p ? smt : 1;
            var first = next;
            next += threads;
            var cache = i * l3.Length / (p + e);
            return new CpuCore(first, ((1UL << threads) - 1) << first, e > 0 && i < p ? 1 : 0, 0, cache, l3[cache]);
        }).ToList();
    }

    const string IntelId = "GenuineIntel", AmdId = "AuthenticAMD";
    public static readonly CpuType I5_9400F = CpuType.From(IntelId, 6, 0x9E, Cores(6, 0, 1, 9 * MB)), I7_8700K = CpuType.From(IntelId, 6, 0x9E, Cores(6, 0, 2, 12 * MB)),
        I7_13700K = CpuType.From(IntelId, 6, 0xB7, Cores(8, 8, 2, 30 * MB)), I7_13700K_ECoresOff = CpuType.From(IntelId, 6, 0xB7, Cores(8, 0, 2, 30 * MB)),
        N100 = CpuType.From(IntelId, 6, 0xBE, Cores(4, 0, 1, 6 * MB)), IntelUnreported = CpuType.From(IntelId, 6, 0x9E, []),
        R3700X = CpuType.From(AmdId, 0x17, 0x71, Cores(8, 0, 2, 16 * MB, 16 * MB)), R3950X = CpuType.From(AmdId, 0x17, 0x71, Cores(16, 0, 2, 16 * MB, 16 * MB, 16 * MB, 16 * MB)),
        R5800X = CpuType.From(AmdId, 0x19, 0x21, Cores(8, 0, 2, 32 * MB)), R5800X3D = CpuType.From(AmdId, 0x19, 0x21, Cores(8, 0, 1, 96 * MB)),
        R7700X = CpuType.From(AmdId, 0x19, 0x61, Cores(8, 0, 2, 32 * MB)), R7950X = CpuType.From(AmdId, 0x19, 0x61, Cores(16, 0, 2, 32 * MB, 32 * MB)),
        R7950X3D = CpuType.From(AmdId, 0x19, 0x61, Cores(16, 0, 2, 96 * MB, 32 * MB)), RyzenAi370 = CpuType.From(AmdId, 0x1A, 0x24, Cores(12, 0, 2, 16 * MB, 8 * MB)),
        AmdOld = CpuType.From(AmdId, 0x15, 0x02, Cores(4, 0, 2, 8 * MB)),
        Other = CpuType.From("VMwareVMware", 6, 0, Cores(4, 0, 1, 8 * MB));

    public static CpuType Get(string name) => (CpuType)typeof(CpuSamples).GetField(name)!.GetValue(null)!;
}

public class CpuTypeTests
{
    [Theory]
    [InlineData(nameof(CpuSamples.I5_9400F), CpuKind.IntelNoECores, 6, 0, false, 0, false)]
    [InlineData(nameof(CpuSamples.I7_8700K), CpuKind.IntelNoECores, 6, 0, true, 0, false)]
    [InlineData(nameof(CpuSamples.I7_13700K), CpuKind.IntelHybrid, 8, 8, true, 0, false)]
    [InlineData(nameof(CpuSamples.I7_13700K_ECoresOff), CpuKind.IntelNoECores, 8, 0, true, 0, false)]
    [InlineData(nameof(CpuSamples.N100), CpuKind.IntelHybrid, 0, 4, false, 0, false)] // only E-cores
    [InlineData(nameof(CpuSamples.IntelUnreported), CpuKind.Unknown, 0, 0, false, 0, false)]
    [InlineData(nameof(CpuSamples.R3700X), CpuKind.Ryzen, 8, 0, true, 1, false)]     // two L3s in one CCD
    [InlineData(nameof(CpuSamples.R3950X), CpuKind.Ryzen, 16, 0, true, 2, false)]
    [InlineData(nameof(CpuSamples.R5800X), CpuKind.Ryzen, 8, 0, true, 1, false)]
    [InlineData(nameof(CpuSamples.R5800X3D), CpuKind.Ryzen, 8, 0, false, 1, true)]   // SMT off
    [InlineData(nameof(CpuSamples.R7700X), CpuKind.Ryzen, 8, 0, true, 1, false)]
    [InlineData(nameof(CpuSamples.R7950X), CpuKind.Ryzen, 16, 0, true, 2, false)]
    [InlineData(nameof(CpuSamples.R7950X3D), CpuKind.Ryzen, 16, 0, true, 2, true)]
    [InlineData(nameof(CpuSamples.RyzenAi370), CpuKind.Ryzen, 12, 0, true, 1, false)] // two L3s in one chip
    [InlineData(nameof(CpuSamples.AmdOld), CpuKind.Unknown, 4, 0, true, 0, false)]
    [InlineData(nameof(CpuSamples.Other), CpuKind.Unknown, 4, 0, false, 0, false)]
    public void RecognizesTheType(string sample, CpuKind kind, int p, int e, bool smt, int ccds, bool vcache)
    {
        var c = CpuSamples.Get(sample);
        Assert.Equal((kind, p, e, smt, ccds, vcache), (c.Kind, c.PCores, c.ECores, c.Smt, c.Ccds, c.VCache));
    }

    [Theory]
    [InlineData(0x17, 0x01, 1)] // Zen (Summit Ridge)
    [InlineData(0x17, 0x71, 2)] // Zen 2
    [InlineData(0x19, 0x21, 3)] // Zen 3 (Vermeer)
    [InlineData(0x19, 0x44, 3)] // Zen 3 (Rembrandt)
    [InlineData(0x19, 0x50, 3)] // Zen 3 (Cezanne)
    [InlineData(0x19, 0x61, 4)] // Zen 4 (Raphael)
    [InlineData(0x19, 0x74, 4)] // Zen 4 (Phoenix)
    [InlineData(0x19, 0x11, 4)] // Zen 4 (Genoa)
    [InlineData(0x1A, 0x44, 5)] // Zen 5
    [InlineData(0x15, 0x02, 0)] // before Ryzen
    public void KnowsTheRyzenGeneration(int family, int model, int zen) => Assert.Equal(zen, new CpuType("AuthenticAMD", family, model).Zen);

    [Fact]
    public void AnIntelIsNeverARyzen() => Assert.Equal(0, new CpuType("GenuineIntel", 0x1A, 0x44).Zen);

    [Fact]
    public void SaysTheTypeAndWhatItWasReadFrom()
    {
        Assert.Equal(("Intel, no E-cores", "Windows reports 6 cores, all of the same type, with one thread each."), (CpuSamples.I5_9400F.Name, CpuSamples.I5_9400F.Why));
        Assert.Equal(("Intel with E-cores", "Windows reports 8 P-cores and 8 E-cores."), (CpuSamples.I7_13700K.Name, CpuSamples.I7_13700K.Why));
        Assert.Equal("AMD Ryzen, 2 CCDs, 3D V-Cache", CpuSamples.R7950X3D.Name);
        Assert.Equal("Intel, type not recognized", CpuSamples.IntelUnreported.Name);
    }

    /// <summary>The PC the test runs on: whatever it is, the read doesn't throw and counts its cores.</summary>
    [Fact]
    public void ReadsThisPc()
    {
        var c = CpuType.Current();
        Assert.InRange(c.PCores + c.ECores, 1, 64);
    }
}
