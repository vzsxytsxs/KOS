using System.Text.Json;
using System.Xml.Linq;
using KosBuilder.Core;

namespace KosBuilder.Core.Tests;

/// <summary>
/// The build's own image changes (data\image) against the NTLite preset the KOS base used to be made with (image\building\ntlite.xml, the
/// preset that was applied): every component, feature and tweak of it is reproduced or named with a reason, and every value taken from
/// a tweak has the tweak's value.
/// </summary>
public class ImageComponentsParityTests
{
    static readonly Engine Engine = Engine.Find(AppContext.BaseDirectory) ?? throw new InvalidOperationException("image\\building not found.");
    static string Data => Path.GetFullPath(Path.Combine(Engine.Folder, "..", "..", "data", "image"));
    static readonly XNamespace N = "urn:schemas-nliteos-com:pn.v1";
    static XDocument Preset => XDocument.Load(Path.Combine(Engine.Folder, "ntlite.xml"));
    static JsonElement Components => JsonDocument.Parse(File.ReadAllText(Path.Combine(Data, "components.json"))).RootElement;
    static JsonElement[] Registry => JsonDocument.Parse(File.ReadAllText(Path.Combine(Data, "registry.json"))).RootElement.EnumerateArray().ToArray();

    static IEnumerable<string> Strings(JsonElement root, string array, string field) =>
        root.TryGetProperty(array, out var a) ? a.EnumerateArray().Select(e => e.GetProperty(field).GetString()!) : [];

    /// <summary>"Group | Name" of each registry.json entry that came from a preset tweak (its source is "Group | Name = value" or "Group | Name").</summary>
    static string TweakOf(JsonElement e) => e.GetProperty("source").GetString()!.Split(" =")[0].Trim();

    [Fact]
    public void EveryRemovedComponentIsRemovedOrHasAReason()
    {
        var c = Components;
        var known = Strings(c, "appx", "preset").Concat(Strings(c, "notReproduced", "preset")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ids = Preset.Root!.Elements(N + "RemoveComponents").SelectMany(r => r.Elements(N + "c")).Select(x => x.Value.Split(' ')[0]).Distinct().ToArray();
        Assert.True(ids.Length > 60, $"only {ids.Length} components read from the preset");
        Assert.DoesNotContain(ids, id => !known.Contains(id));
    }

    [Fact]
    public void EveryFeatureIsSetOrHasAReason()
    {
        var c = Components;
        var known = Strings(c, "features", "preset").Concat(Strings(c, "capabilities", "preset")).Concat(Strings(c, "notReproduced", "preset"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = Preset.Root!.Elements(N + "Features").SelectMany(f => f.Elements(N + "Feature")).Select(f => (string)f.Attribute("name")!).Distinct().ToArray();
        Assert.True(names.Length > 20);
        Assert.DoesNotContain(names, n => !known.Contains(n));
        // and the preset's on/off is what the build does
        foreach (var f in c.GetProperty("features").EnumerateArray())
        {
            var p = Preset.Root!.Elements(N + "Features").SelectMany(x => x.Elements(N + "Feature")).FirstOrDefault(x => (string)x.Attribute("name")! == f.GetProperty("preset").GetString());
            if (p is not null) Assert.Equal(p.Value == "true", f.GetProperty("enabled").GetBoolean());
        }
    }

    [Fact]
    public void EveryTweakIsWrittenOrHasAReason()
    {
        var written = Registry.Select(TweakOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var elsewhere = Strings(Components, "tweaksElsewhere", "tweak").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var tweaks = Preset.Root!.Element(N + "Tweaks")!.Descendants(N + "Tweak")
            .Select(t => $"{(string)t.Parent!.Attribute("name")!} | {(string)t.Attribute("name")!}").Distinct().ToArray();
        Assert.True(tweaks.Length > 150, $"only {tweaks.Length} tweaks read");
        Assert.DoesNotContain(tweaks, t => !written.Contains(t) && !elsewhere.Contains(t));
    }

    [Fact]
    public void AValueTakenFromATweakHasTheTweaksValue()
    {
        var preset = Preset.Root!.Element(N + "Tweaks")!.Descendants(N + "Tweak")
            .GroupBy(t => $"{(string)t.Parent!.Attribute("name")!} | {(string)t.Attribute("name")!}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
        // NTLite writes the DirectX global settings with a trailing ';' it doesn't show in the preset
        var bad = new List<string>();
        foreach (var e in Registry)
        {
            if (!preset.TryGetValue(TweakOf(e), out var want)) continue;
            var v = e.GetProperty("value");
            var ok = e.GetProperty("type").GetString() switch
            {
                "dword" => long.TryParse(want, out var n) && (uint)n == v.GetUInt32(),
                "string" => v.GetString() == want || v.GetString() == want + ";",
                _ => true,
            };
            if (!ok) bad.Add($"{TweakOf(e)}: preset {want}, registry.json {v}");
        }
        Assert.Empty(bad);
    }

    [Fact]
    public void TheRegistryEntriesAreWellFormed()
    {
        var hives = new[] { "SOFTWARE", "SYSTEM", "DEFAULTUSER", "USERLOGON", "SETUP-SYSTEM" };
        var types = new[] { "dword", "qword", "string", "expandstring", "multistring", "binary" };
        foreach (var e in Registry)
        {
            var key = e.GetProperty("key").GetString()!;
            Assert.Contains(e.GetProperty("hive").GetString(), hives);
            Assert.Contains(e.GetProperty("type").GetString(), types);
            Assert.False(key.Length == 0 || key.StartsWith('\\') || key.Contains(".."), key);
            if (e.TryGetProperty("only", out var only)) Assert.Equal("defender=removed", only.GetString());
        }
        // Setup's own checks are the only thing written into boot.wim
        Assert.All(Registry.Where(e => e.GetProperty("hive").GetString() == "SETUP-SYSTEM"), e => Assert.Matches(@"^Setup\\(LabConfig|MoSetup)$", e.GetProperty("key").GetString()!));
    }

    [Fact]
    public void EveryDefenderValueIsOnlyForARemovedDefender()
    {
        // a Disabled build keeps Defender with its protections (RunOnce 48 leaves its policies out the same way)
        var defender = Registry.Where(e => e.GetProperty("key").GetString()!.Contains("Windows Defender", StringComparison.OrdinalIgnoreCase)
            || e.GetProperty("key").GetString()!.EndsWith(@"Autologger\DefenderApiLogger", StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.NotEmpty(defender);
        Assert.All(defender, e => Assert.True(e.TryGetProperty("only", out var o) && o.GetString() == "defender=removed", e.GetProperty("key").GetString()));
    }

    [Fact]
    public async Task TheAnswerFilePassesTheReleaseCheck()
    {
        var tests = Path.GetFullPath(Path.Combine(Engine.Folder, "..", "tests"));
        var file = Path.Combine(Path.GetTempPath(), $"kos-unattend-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(file, $$"""
            $ErrorActionPreference = 'Stop'
            . '{{Path.Combine(tests, "test-artifacts.ps1")}}'
            $r = Find-TestArtifacts -UnattendOnly -Unattend @('{{Path.Combine(Data, "autounattend.xml")}}')
            "found=$(@($r).Count)"
            [xml](Get-Content -Raw '{{Path.Combine(Data, "autounattend.xml")}}') | Out-Null
            "xml=ok"
            """);
        try
        {
            var r = await new PowerShellRunner().RunAsync(file, [], null, TimeSpan.FromMinutes(1), default);
            Assert.Contains("found=0", r.Output);
            Assert.Contains("xml=ok", r.Output);
        }
        finally { File.Delete(file); }
    }
}
