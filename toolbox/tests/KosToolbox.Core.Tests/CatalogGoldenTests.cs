using System.Collections;
using System.Reflection;
using System.Text;
using System.Text.Json;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The catalog is moving from C# to data files (<c>data/</c>, Phase 3 item 1). This is the proof that a migrated entry is the same entry: every tweak, with every property
/// and every setting it writes, is written out as text and compared with the file taken from the C# catalog before the first migration
/// (<c>Golden/catalog-tweaks.txt</c>). The file must not change when an entry moves to <c>data/</c>; a deliberate change to the catalog changes it on purpose, in the same commit.
/// </summary>
public class CatalogGoldenTests
{
    internal static string GoldenPath() => Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "toolbox", "tests", "KosToolbox.Core.Tests", "Golden", "catalog-tweaks.txt");

    /// <summary>Every tweak of <see cref="KosCatalog.Tweaks"/>, in catalog order, one block each. Delegates (they cannot be compared) are written as present or absent.</summary>
    internal static string Dump(IEnumerable<Tweak> tweaks)
    {
        var sb = new StringBuilder();
        foreach (var t in tweaks)
        {
            sb.Append("tweak ").Append(t.Id).Append('\n');
            Properties(sb, t, "  ");
        }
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
            case string s: return JsonSerializer.Serialize(s);
            case Delegate: return "<delegate>";
            // FullPath is the test sandbox's folder plus RelativePath: it differs between runs and PCs
            case KosToolbox.Core.Execution.ScriptRef r: return $"script {{ {r.RelativePath} | sha256 {r.Sha256} | args {JsonSerializer.Serialize(r.Args)} | stdin {JsonSerializer.Serialize(r.Stdin)} | admin {r.RequiresAdmin} | timeout {r.Timeout} }}";
            case ISetting or SettingSpec:
                var sb = new StringBuilder("{ " + v.GetType().Name + "\n");
                Properties(sb, v, indent + "    ");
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
    public void EveryTweakIsExactlyAsInTheGoldenFileTakenBeforeTheMigration()
    {
        var actual = Dump(KosCatalog.Tweaks);
        if (Environment.GetEnvironmentVariable("KOS_WRITE_GOLDEN") == "1") File.WriteAllText(GoldenPath(), actual, new UTF8Encoding(false));
        var golden = File.ReadAllText(GoldenPath()).Replace("\r\n", "\n");
        if (actual == golden) return;
        var a = actual.Split('\n'); var g = golden.Split('\n');
        var i = 0; while (i < a.Length && i < g.Length && a[i] == g[i]) i++;
        Assert.Fail($"The catalog differs from Golden/catalog-tweaks.txt at line {i + 1}:\n  golden: {(i < g.Length ? g[i] : "<end>")}\n  now:    {(i < a.Length ? a[i] : "<end>")}");
    }

    [Fact]
    public void TheDumpIsTheSameOnTwoRuns()
    {
        // the golden file is compared on other PCs (CI): nothing in it may depend on the machine or on the order things were created
        Assert.Equal(Dump(KosCatalog.Tweaks), Dump(KosCatalog.Tweaks));
    }
}
