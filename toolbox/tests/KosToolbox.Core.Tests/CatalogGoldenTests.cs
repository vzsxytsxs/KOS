using System.Collections;
using System.Reflection;
using System.Text;
using System.Text.Json;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The catalog is moving from C# to data files (<c>data/</c>, Phase 3 item 1). This is the proof that a migrated entry is the same entry: every tweak and action, with every property
/// and every setting it writes, is written out as text and compared with the file taken from the C# catalog before the first migration
/// (<c>Golden/catalog-tweaks.txt</c>). The file must not change when an entry moves to <c>data/</c>; a deliberate change to the catalog changes it on purpose, in the same commit.
/// The GPU entries are built from the PC's adapters, so the dump builds the catalog for FIXED hardware (two NVIDIA adapters, one of them with no driver key, and two AMD class keys):
/// the same text on every PC. Functions (Compatibility, Refuse, Prepare, a button's Run...) cannot be compared: the text only says whether one is there.
/// </summary>
[Collection("CatalogHardwareSources")] // swaps AmdGpus.ClassKeys, like CatalogTests: never at the same time
public class CatalogGoldenTests
{
    internal static string GoldenPath() => Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "toolbox", "tests", "KosToolbox.Core.Tests", "Golden", "catalog-tweaks.txt");

    const string DisplayClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    /// <summary>Every tweak and action of the catalog, in catalog order, one block each, built for the fixed hardware.</summary>
    internal static string DumpForFixedHardware() => WithFixedHardware(() => Dump(KosCatalog.BuildAllTweaks(), KosCatalog.BuildAllActions()));

    /// <summary>Runs <paramref name="build"/> (which builds the catalog) with the fixed GPUs below in place of this PC's.</summary>
    internal static T WithFixedHardware<T>(Func<T> build)
    {
        _ = KosCatalog.Tweaks; // finish the catalog's own static initialisation (with the PC's real GPUs) before the adapters are replaced below
        var amd = AmdGpus.ClassKeys;
        try
        {
            AmdGpus.ClassKeys = () => new List<string> { DisplayClass + @"\0001", DisplayClass + @"\0002" };
            KosCatalog.NvidiaAdapterSource = () => new List<(string InstanceId, string? DriverKey)>
            {
                (@"PCI\VEN_10DE&DEV_2684&SUBSYS_00000000&REV_A1\4&0000000A&0&0008", @"{4d36e968-e325-11ce-bfc1-08002be10318}\0000"),
                (@"PCI\VEN_10DE&DEV_2204&SUBSYS_00000000&REV_A1\4&0000000B&0&0010", null),
            };
            KosCatalog.NvmlDeviceSource = () => new List<GpuDevice> { new("Fake GPU A", "0000:01:00.0"), new("Fake GPU B", "0000:02:00.0") };
            return build();
        }
        finally { AmdGpus.ClassKeys = amd; KosCatalog.NvidiaAdapterSource = null; KosCatalog.NvmlDeviceSource = null; }
    }

    internal static string Dump(IEnumerable<Tweak> tweaks, IEnumerable<ActionItem> actions)
    {
        var sb = new StringBuilder();
        foreach (var t in tweaks) { sb.Append("tweak ").Append(t.Id).Append('\n'); Properties(sb, t, "  "); }
        foreach (var a in actions) { sb.Append("action ").Append(a.Id).Append('\n'); Properties(sb, a, "  "); }
        return sb.ToString();
    }

    static void Properties(StringBuilder sb, object o, string indent)
    {
        foreach (var p in o.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0).OrderBy(p => p.Name, StringComparer.Ordinal))
            sb.Append(indent).Append(p.Name).Append(" = ").Append(Fmt(p.GetValue(o), indent)).Append('\n');
    }

    static string Fmt(object? v, string indent)
    {
        switch (v)
        {
            case null: return "null";
            // the Windows folder is where this PC has it (C:\Windows almost everywhere): written as a name so the text is the same on a PC that has it elsewhere
            case string s: return JsonSerializer.Serialize(s.Replace(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "<windir>", StringComparison.OrdinalIgnoreCase));
            case Delegate: return "<delegate>";
            // FullPath is the test sandbox's folder plus RelativePath: it differs between runs and PCs
            case KosToolbox.Core.Execution.ScriptRef r: return $"script {{ {r.RelativePath} | sha256 {r.Sha256} | args {JsonSerializer.Serialize(r.Args)} | stdin {JsonSerializer.Serialize(r.Stdin)} | admin {r.RequiresAdmin} | timeout {r.Timeout} }}";
            case ISetting or SettingSpec:
                var sb = new StringBuilder("{ " + v.GetType().Name + "\n");
                Properties(sb, v, indent + "    ");
                // what a setting was built from and keeps private (a captured constructor argument): behaviour depends on it, the public properties do not show it
                foreach (var f in v.GetType().GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Where(f => !f.Name.EndsWith("k__BackingField", StringComparison.Ordinal)).OrderBy(f => f.Name, StringComparer.Ordinal))
                    sb.Append(indent).Append("    field ").Append(f.Name).Append(" = ").Append(Fmt(f.GetValue(v), indent + "    ")).Append('\n');
                return sb.Append(indent).Append("  }").ToString();
            case IDictionary d:
                var keys = d.Keys.Cast<object>().Select(k => (string)k).OrderBy(k => k, StringComparer.Ordinal).ToList();
                return "{" + string.Concat(keys.Select(k => $"\n{indent}  {k}: {Fmt(d[k], indent + "  ")}")) + (keys.Count > 0 ? "\n" + indent : "") + "}";
            case IEnumerable e:
                var items = e.Cast<object?>().Select(i => Fmt(i, indent + "  ")).ToList();
                return "[" + string.Concat(items.Select(i => $"\n{indent}  {i}")) + (items.Count > 0 ? "\n" + indent : "") + "]";
            default: return v.ToString() ?? "";
        }
    }

    [Fact]
    public void EveryTweakAndActionIsExactlyAsInTheGoldenFileTakenBeforeTheMigration()
    {
        var actual = DumpForFixedHardware();
        if (Environment.GetEnvironmentVariable("KOS_WRITE_GOLDEN") == "1") File.WriteAllText(GoldenPath(), actual, new UTF8Encoding(false));
        var golden = File.ReadAllText(GoldenPath()).Replace("\r\n", "\n");
        if (actual == golden) return;
        var a = actual.Split('\n'); var g = golden.Split('\n');
        var i = 0; while (i < a.Length && i < g.Length && a[i] == g[i]) i++;
        // every entry that differs, not only the first (a CI run is slow: one failure should name them all)
        static Dictionary<string, string> Blocks(string text) => System.Text.RegularExpressions.Regex.Split(text, @"\n(?=(?:tweak|action) )").Where(b => b.Length > 0).ToDictionary(b => b.Split('\n')[0], b => b);
        var (ba, bg) = (Blocks(actual), Blocks(golden));
        var differing = ba.Keys.Union(bg.Keys).Where(k => !ba.TryGetValue(k, out var x) || !bg.TryGetValue(k, out var y) || x != y).OrderBy(k => k, StringComparer.Ordinal).ToList();
        Assert.Fail($"The catalog differs from Golden/catalog-tweaks.txt at line {i + 1}:\n  golden: {(i < g.Length ? g[i] : "<end>")}\n  now:    {(i < a.Length ? a[i] : "<end>")}\n  {differing.Count} entries differ: {string.Join(", ", differing.Take(40))}");
    }

    [Fact]
    public void TheGoldenNamesNeitherThisPcNorItsUser()
    {
        // the golden is compared on other PCs (CI): its first version recorded this PC's NVIDIA adapter and CI failed. Nothing of the machine may be in it.
        var text = File.ReadAllText(GoldenPath());
        foreach (var mine in new[] { Environment.MachineName, Environment.UserName, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "kos-coretests-sandbox" })
            Assert.False(System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![A-Za-z0-9])" + System.Text.RegularExpressions.Regex.Escape(mine) + @"(?![A-Za-z0-9])", System.Text.RegularExpressions.RegexOptions.IgnoreCase), $"the golden file contains '{mine}'"); // as a word: a short user name is also inside \"whose\"
        Assert.Contains("nv-pstate", text);
        Assert.Contains("action ", text);
    }

    [Fact]
    public void TheGpuEntriesFollowTheAdaptersTheyAreBuiltFrom()
    {
        // why the hardware is fixed: with no NVIDIA adapter the same entry has no settings, so a golden taken on a PC without a GPU (CI) would differ from one taken with it
        _ = KosCatalog.Tweaks;
        try
        {
            KosCatalog.NvidiaAdapterSource = () => new List<(string InstanceId, string? DriverKey)>();
            Assert.Empty(KosCatalog.BuildAllTweaks().Single(t => t.Id == "nv-pstate").Specs);
        }
        finally { KosCatalog.NvidiaAdapterSource = null; }
        Assert.Contains(@"\\0000\\DisableDynamicPstate", DumpForFixedHardware()); // the text escapes a backslash as two
    }
}
