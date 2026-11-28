using KosToolbox.Core.Catalog;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Static checks over every catalog tweak (Phase 2 item 5; the VM harness, <see cref="TweakHarness"/>, runs the same entries for real): the values a tweak writes can be
/// written, and an option that was just written is read back as that option. Each test fails with the list of every offending tweak, not only the first.
/// </summary>
public class CatalogStaticTests
{
    static IEnumerable<Tweak> WithSpecs => KosCatalog.Tweaks.Where(t => t.Specs.Count > 0);

    /// <summary>What the system would hold right after the option was applied: each setting at the option's target; a setting the option ignores holds something nothing matches.</summary>
    static TweakState AfterApplying(Tweak tweak, string option)
    {
        var current = new Dictionary<ISetting, string?>();
        foreach (var spec in tweak.Specs)
            current[spec.Setting] = spec.Targets.TryGetValue(option, out var t) && !t.Ignore ? t.Value : "\u0001not-this-option";
        return TweakEvaluator.Match(tweak, tweak.Specs, current);
    }

    [Fact]
    public void EveryOptionReadsBackAsItselfRightAfterItIsApplied()
    {
        var problems = new List<string>();
        foreach (var t in WithSpecs)
            foreach (var o in t.Options)
            {
                var s = AfterApplying(t, o.Key);
                if (s.Status != TweakStatus.Matched || s.Option != o.Key) problems.Add($"{t.Id}/{o.Key}: reads {s.Status} {s.Option}");
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void ARegistryValueIsWrittenAsItsKindUnderAHivelessPath()
    {
        var problems = new List<string>();
        foreach (var t in WithSpecs)
            foreach (var spec in t.Specs.Where(s => s.Setting is RegistrySetting))
            {
                var r = (RegistrySetting)spec.Setting;
                if (r.Path.StartsWith('\\') || r.Path.EndsWith('\\') || r.Path.Contains("HKEY_", StringComparison.OrdinalIgnoreCase) || r.Path.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase) || r.Path.StartsWith("HKCU", StringComparison.OrdinalIgnoreCase))
                    problems.Add($"{t.Id}: the key path '{r.Path}' is not a path under the hive");
                foreach (var (option, target) in spec.Targets.Where(x => !x.Value.Ignore && x.Value.Value is not null))
                {
                    var v = target.Value!;
                    var ok = r.Kind switch
                    {
                        RegistryValueKind.DWord => uint.TryParse(v, out _),
                        RegistryValueKind.QWord => ulong.TryParse(v, out _),
                        RegistryValueKind.Binary => v.Length % 2 == 0 && v.All(Uri.IsHexDigit),
                        _ => true,
                    };
                    if (!ok) problems.Add($"{t.Id}/{option}: '{v}' can't be written as {r.Kind} to {r.Display}");
                }
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void ATweakWithSeveralOptionsHasSomethingThatTellsThemApart()
    {
        var problems = new List<string>();
        foreach (var t in WithSpecs.Where(t => t.Options.Count > 1))
            foreach (var pair in t.Options.SelectMany((a, i) => t.Options.Skip(i + 1).Select(b => (a, b))))
            {
                var tell = t.Specs.Any(s =>
                    s.Targets.TryGetValue(pair.a.Key, out var x) && s.Targets.TryGetValue(pair.b.Key, out var y) && !x.Ignore && !y.Ignore && x.Value != y.Value);
                if (!tell) problems.Add($"{t.Id}: '{pair.a.Key}' and '{pair.b.Key}' write the same values everywhere");
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }
}
