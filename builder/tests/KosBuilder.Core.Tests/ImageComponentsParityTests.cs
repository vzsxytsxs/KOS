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
    static readonly Engine Engine = Engine.Find(AppContext.BaseDirectory, _ => "the test checkout") ?? throw new InvalidOperationException("image\\building not found.");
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
        var known = Strings(c, "appx", "preset").Concat(Strings(c, "packages", "preset")).Concat(Strings(c, "notReproduced", "preset")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ids = Preset.Root!.Elements(N + "RemoveComponents").SelectMany(r => r.Elements(N + "c")).Select(x => x.Value.Split(' ')[0]).Distinct().ToArray();
        Assert.True(ids.Length > 60, $"only {ids.Length} components read from the preset");
        Assert.DoesNotContain(ids, id => !known.Contains(id));
        // a component is either removed or has a reason, never both
        Assert.Empty(Strings(c, "packages", "preset").Intersect(Strings(c, "notReproduced", "preset"), StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void RemovedPackagesAreWholeFamiliesTheNtlitePresetRemoved()
    {
        // every family is a plain package name (Select-PackageKeys refuses patterns) and one the NTLite base was missing; the removed
        // components are the preset's
        var ids = Preset.Root!.Elements(N + "RemoveComponents").SelectMany(r => r.Elements(N + "c")).Select(x => x.Value.Split(' ')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var packages = Components.GetProperty("packages").EnumerateArray().ToArray();
        Assert.True(packages.Length >= 10);
        foreach (var p in packages)
        {
            Assert.Contains(p.GetProperty("preset").GetString()!, ids);
            foreach (var f in p.GetProperty("families").EnumerateArray().Select(x => x.GetString()!))
                // the debugger transports carry kd.dll/kdcom.dll, which every boot loads: removing them made the first boot loop (test VM)
                Assert.DoesNotContain("DebuggerTransport", f);
            foreach (var f in p.GetProperty("families").EnumerateArray().Select(x => x.GetString()!))
                Assert.Matches("^[A-Za-z0-9.-]+-Package(\\.ClientEnterprise)?$|^Microsoft-Windows-RemoteAssistance-Package-Client$", f);
        }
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
            if (e.TryGetProperty("decision", out _)) continue;   // differs from the preset on purpose (DeliberateDifferencesAreTheSecureValues)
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
    public void LaterUsersGetTheAssociationsTheFirstUsersScriptsSet()
    {
        // default associations (every user after setup) = the extensions PhotoViewer-SetDefaults.ps1 and Notepad-SetDefaults.ps1 set for the
        // first user, plus .zip -> 7-Zip (7zip-pexp.bat) and the video types -> KOS Video (no script: VideoPackagingTests)
        var bin2 = Path.GetFullPath(Path.Combine(Engine.Folder, "..", @"src\ProgramData\TheKOS\bin\2"));
        static IEnumerable<string> Listed(string script) =>
            System.Text.RegularExpressions.Regex.Match(File.ReadAllText(script), @"\$extensions = ((?:'\.[a-z]+',?\s*)+)").Groups[1].Value
                .Split(',').Select(s => s.Trim().Trim('\''));
        var photo = Listed(Path.Combine(bin2, "PhotoViewer-SetDefaults.ps1")).ToArray();
        var notepad = Listed(Path.Combine(bin2, "Notepad-SetDefaults.ps1")).ToArray();
        Assert.True(photo.Length > 5 && notepad.Length > 5);
        var xml = XDocument.Load(Path.Combine(Data, "default-app-associations.xml"));
        var map = xml.Root!.Elements("Association").ToDictionary(a => (string)a.Attribute("Identifier")!, a => (string)a.Attribute("ProgId")!);
        var want = photo.ToDictionary(e => e, _ => "PhotoViewer.FileAssoc.Tiff");
        foreach (var e in notepad) want[e] = "txtfilelegacy";
        want[".zip"] = "7-Zip.zip";
        foreach (var e in ".mp4 .m4v .mov .3gp .3g2 .mkv .webm .avi .wmv .ts .m2ts .mts .mpg .mpeg".Split(' ')) want[e] = "KOS.Video.File";
        Assert.Equal(want.OrderBy(p => p.Key), map.OrderBy(p => p.Key));
    }

    [Fact]
    public void DeliberateDifferencesAreTheSecureValues()
    {
        // user decision 2026-12-02: NLA, the Point-and-Print restriction and DCOM hardening back on (the NTLite preset had them off);
        // UAC stays as it was (off in the image so RunOnce runs with full rights, and both security profiles keep it off)
        var decided = Registry.Where(e => e.TryGetProperty("decision", out _))
            .ToDictionary(e => e.GetProperty("name").GetString()!, e => e.GetProperty("value").GetInt64());
        Assert.Equal(new Dictionary<string, long>
        {
            ["UserAuthentication"] = 1,
            ["RestrictDriverInstallationToAdministrators"] = 1,
            ["RequireIntegrityActivationAuthenticationLevel"] = 1,
        }, decided);
        Assert.Contains(Registry, e => e.GetProperty("name").GetString() == "EnableLUA" && e.GetProperty("value").GetInt64() == 0);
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
            Assert.False(e.TryGetProperty("only", out _), "no build option selects image values any more");
        }
        // Setup's own checks are the only thing written into boot.wim
        Assert.All(Registry.Where(e => e.GetProperty("hive").GetString() == "SETUP-SYSTEM"), e => Assert.Matches(@"^Setup\\(LabConfig|MoSetup)$", e.GetProperty("key").GetString()!));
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
