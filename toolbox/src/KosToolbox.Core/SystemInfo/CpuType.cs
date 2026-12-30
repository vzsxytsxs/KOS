using System.Numerics;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.SystemInfo;

/// <summary>What the BIOS recommendations and the power plans choose by. Unknown takes the safe values.</summary>
public enum CpuKind { Unknown, IntelNoECores, IntelHybrid, Ryzen }

/// <summary>
/// The one recognizer of this PC's processor. It counts what is turned on: a hybrid Intel with its E-cores off in the BIOS is an Intel without E-cores.
/// <see cref="PCores"/> and <see cref="ECores"/> are 0 when Windows didn't report the cores. <see cref="Smt"/>: some core has two threads.
/// </summary>
public sealed record CpuType(string? Vendor, int Family, int Model, int PCores = 0, int ECores = 0, bool Smt = false, int Ccds = 0, bool VCache = false)
{
    public bool IsAmd => Vendor == "AuthenticAMD";
    public bool IsIntel => Vendor == "GenuineIntel";

    /// <summary>Zen generation of a Ryzen; 0 for anything else. Zen 4 shares family 19h with Zen 3: models 10h–1Fh and 60h up.</summary>
    public int Zen => !IsAmd ? 0 : Family switch
    {
        0x17 => Model < 0x30 ? 1 : 2,
        0x19 => Model is >= 0x10 and <= 0x1F or >= 0x60 ? 4 : 3,
        >= 0x1A => 5, // shortcut: every later family counts as Zen 5, split when something depends on a newer one
        _ => 0,
    };

    public CpuKind Kind => Zen > 0 ? CpuKind.Ryzen : !IsIntel || PCores + ECores == 0 ? CpuKind.Unknown : ECores > 0 ? CpuKind.IntelHybrid : CpuKind.IntelNoECores;

    /// <summary>"Intel, no E-cores".</summary>
    public string Name => Txt.CpuTypeName(this);
    /// <summary>What was read that makes it that type.</summary>
    public string Why => Txt.CpuTypeWhy(this);

    public static CpuType Current()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        var sig = HardwareInfo.CpuIdSignature();
        return From(k?.GetValue("VendorIdentifier") as string, sig?.Family ?? 0, sig?.Model ?? 0, IrqLayout.ReportedCores);
    }

    /// <param name="cores">The cores as Windows reports them (processor group 0: with more than 64 logical processors the counts are that group's); empty when it doesn't.</param>
    internal static CpuType From(string? vendor, int family, int model, IReadOnlyList<CpuCore> cores)
    {
        var cpu = new CpuType(vendor, family, model);
        if (cores.Count == 0) return cpu;
        var top = cores.Max(c => c.EfficiencyClass);
        var p = !cpu.IsIntel ? cores.Count                  // AMD's compact cores aren't E-cores
            : (family, model) == (6, 0xBE) ? 0              // Alder Lake-N and Twin Lake have E-cores only, so Windows reports a single class
            : cores.Count(c => c.EfficiencyClass == top);
        // An L3 is a CCD, but a CCD of Zen 1 and 2 has two of them, and a laptop chip in one piece can too (16 + 8 MB): since Zen 3, two CCDs
        // have 32 MB each, or 96 MB with 3D V-Cache.
        var l3 = cores.Select(c => c.Cache).Distinct().Count();
        var largest = cores.Max(c => c.L3Bytes);
        return cpu with
        {
            PCores = p, ECores = cores.Count - p, Smt = cores.Any(c => BitOperations.PopCount(c.Mask) > 1),
            Ccds = cpu.Zen == 0 ? 0 : cpu.Zen <= 2 ? (l3 + 1) / 2 : largest < 32L << 20 ? 1 : l3,
            VCache = cpu.Zen >= 3 && largest >= 64L << 20,
        };
    }
}
