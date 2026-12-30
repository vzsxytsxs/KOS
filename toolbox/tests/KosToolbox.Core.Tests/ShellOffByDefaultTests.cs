using System.Text;
using System.Text.RegularExpressions;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Settings;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Shell is off by default. In the toolbox every setting that feeds it (HKCU\Software\TheKOS\Shell) defaults to "off" or "absent", so
/// "KOS defaults" never switches it on; the image and the installer don't write those switches at all (the engine side is tested in
/// KosGovernor.Core.Tests, ShellOffByDefaultTests).
/// </summary>
public class ShellOffByDefaultTests
{
    static IEnumerable<(Tweaks.Tweak Tweak, Tweaks.SettingSpec Spec)> ShellSpecs() =>
        KosCatalog.Tweaks.SelectMany(t => t.Specs.Select(s => (Tweak: t, Spec: s)))
            .Where(x => x.Spec.Setting is RegistrySetting { Hive: Hive.CurrentUser } r && r.Path.Equals(@"Software\TheKOS\Shell", StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void EveryKosShellSettingDefaultsToOffOrAbsent()
    {
        var specs = ShellSpecs().ToList();
        Assert.True(specs.Select(s => s.Tweak.Id).Distinct().Count() >= 7, "Expected the taskbar (3), dark mode (2), folder and menu icon settings of KOS Shell.");
        foreach (var (tweak, spec) in specs)
        {
            var option = tweak.DefaultFor(null);
            Assert.True(option is not null, $"{tweak.Id}: KOS Shell settings need an explicit KOS default (off).");
            Assert.True(spec.Targets.TryGetValue(option!, out var target), $"{tweak.Id}: no target for its default option '{option}'.");
            Assert.True(target.Ignore || target.Value is null or "0", $"{tweak.Id}: the default option '{option}' writes '{target.Value}' to {((RegistrySetting)spec.Setting).Name}: KOS Shell would be on by default.");
        }
    }

    // The image and the installer are Git-tracked text: none of them may mention the switches (so none can set them).
    [Fact]
    public void TheImageAndTheInstallerDoNotWriteKosShellSwitches()
    {
        var repo = Directory.GetParent(ImageImportTests.ImageRoot())!.FullName;
        var roots = new[] { ImageImportTests.ImageRoot(), Path.Combine(repo, "installer") };
        var text = new[] { ".reg", ".cmd", ".bat", ".ps1", ".json", ".xml", ".vbs", ".ini", ".txt", ".iss", ".inf" };
        var pattern = new Regex(@"TheKOS\\+Shell", RegexOptions.IgnoreCase);
        var scanned = 0;
        var hits = new List<string>();
        foreach (var file in roots.SelectMany(r => Directory.EnumerateFiles(r, "*", SearchOption.AllDirectories)))
        {
            if (!text.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)) continue;
            if (file.Contains(@"\ProgramData\TheKOS\tools\", StringComparison.OrdinalIgnoreCase)) continue; // third-party tools restored from the manifest (git-ignored)
            var bytes = File.ReadAllBytes(file);
            var s = bytes is [0xFF, 0xFE, ..] ? Encoding.Unicode.GetString(bytes) : Encoding.UTF8.GetString(bytes);
            scanned++;
            if (pattern.IsMatch(s)) hits.Add(Path.GetRelativePath(repo, file));
        }
        Assert.True(scanned > 100, $"Expected to scan the image's scripts and the installer, scanned {scanned}.");
        Assert.True(hits.Count == 0, "These files mention the KOS Shell switches: " + string.Join(", ", hits));
    }
}
