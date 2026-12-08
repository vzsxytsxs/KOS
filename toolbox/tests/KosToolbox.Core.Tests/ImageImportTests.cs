using System.Security.Cryptography;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Execution;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The KOS image scripts were imported into image/ byte for byte. These tests read the files of the checkout they run in
/// (CI sees a fresh clone), so they catch a line-ending or BOM conversion by Git, an edit that leaves a pinned hash stale,
/// and a missing image folder (which is a failure here, never a skip).
/// </summary>
public class ImageImportTests
{
    /// <summary>The repository's image/ folder; fails the test when it can't be found.</summary>
    internal static string ImageRoot([System.Runtime.CompilerServices.CallerFilePath] string self = "")
    {
        // above the output folder, else above this source file (a build with --artifacts-path outputs outside the repository)
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(self) ?? "" })
            for (var dir = start.Length == 0 ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var image = Path.Combine(dir.FullName, "image");
                if (File.Exists(Path.Combine(image, "src", "ProgramData", "TheKOS", "bin", "2", "kos-expected.json"))) return image;
            }
        throw new Xunit.Sdk.XunitException("image/ was not found above " + AppContext.BaseDirectory + " or " + self + ": the tests must run inside the KOS repository.");
    }

    static string TheKos() => Path.Combine(ImageRoot(), "src", "ProgramData", "TheKOS");

    /// <summary>
    /// The KOS power plan has a fixed GUID: imported with it only when that plan isn't there (a second run, or a PC that has it, adds no
    /// copy), named KOS after the import (the exported file carries another name), then activated.
    /// </summary>
    [Fact]
    public void The_KOS_power_plan_is_imported_once_under_its_fixed_GUID_and_named_KOS()
    {
        const string Guid = "b0a71852-3be4-43b1-9aff-70d3c8430794";
        var lines = File.ReadAllLines(Path.Combine(TheKos(), "Setup", "4-Tweaking", "Bats", "Configure Powersavings.bat")).Select(l => l.Trim()).ToList();
        var imports = lines.Where(l => l.Contains("powercfg /import", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.Single(imports);
        Assert.StartsWith("if errorlevel 1 powercfg /import", imports[0]); // only when /list didn't find the GUID
        Assert.EndsWith(Guid + " || set \"failed=1\"", imports[0]);
        var at = lines.IndexOf(imports[0]);
        Assert.Contains(Guid, lines[at - 1]);
        Assert.StartsWith("powercfg /list", lines[at - 1]);
        var name = lines.FindIndex(l => l.StartsWith($"powercfg /changename {Guid} \"KOS\""));
        var active = lines.FindIndex(l => l.StartsWith($"powercfg /setactive {Guid}"));
        Assert.True(at < name && name < active, "import, then the name, then activate");
        Assert.DoesNotContain(lines, l => l.StartsWith("::") && lines.IndexOf(l) > at - 2 && lines.IndexOf(l) < active); // :: inside a ( ) block can break cmd
    }

    static IEnumerable<string> ImageFiles(params string[] extensions) =>
        Directory.EnumerateFiles(ImageRoot(), "*", SearchOption.AllDirectories)
            .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));

    static string Rel(string path) => Path.GetRelativePath(ImageRoot(), path).Replace('\\', '/');

    internal static IEnumerable<ScriptRef> PinnedScripts() =>
        KosCatalog.Tweaks.SelectMany(t => t.Scripts.Values).Concat(KosCatalog.Actions.Where(a => a.Script is not null).Select(a => a.Script!))
            .DistinctBy(s => (s.RelativePath.ToLowerInvariant(), s.Sha256.ToUpperInvariant()));

    [Fact]
    public void EveryScriptPinnedInTheCatalogHasTheSha256TheCatalogExpects()
    {
        var pins = PinnedScripts().ToList();
        // 17 distinct pinned scripts when this was written (the same 17 SHA-256 literals are in the catalog sources); fewer means the enumeration broke.
        Assert.True(pins.Count >= 17, $"Expected the catalog to pin at least 17 scripts, found {pins.Count}.");
        var problems = new List<string>();
        foreach (var pin in pins)
        {
            var path = Path.Combine(TheKos(), pin.RelativePath);
            if (!File.Exists(path)) { problems.Add($"missing: {pin.RelativePath}"); continue; }
            var actual = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
            if (!actual.Equals(pin.Sha256, StringComparison.OrdinalIgnoreCase)) problems.Add($"hash differs: {pin.RelativePath} (file {actual[..12]}, pin {pin.Sha256[..12]})");
        }
        Assert.True(problems.Count == 0, $"{problems.Count} of {pins.Count} pinned scripts don't match:\n" + string.Join("\n", problems));
    }

    /// <summary>cmd's call/goto label lookup can resume at the wrong line in a script that has LF-only line endings.</summary>
    [Fact]
    public void CmdAndBatFilesOfTheImageAreCrlfOnly()
    {
        var files = ImageFiles(".cmd", ".bat").ToList();
        Assert.True(files.Count > 90, $"Expected the image's 97 .cmd/.bat files, found {files.Count}.");
        var bad = new List<string>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            for (var i = 0; i < b.Length; i++)
            {
                var lone = (b[i] == '\n' && (i == 0 || b[i - 1] != '\r')) || (b[i] == '\r' && (i + 1 >= b.Length || b[i + 1] != '\n'));
                if (lone) { bad.Add(Rel(f)); break; }
            }
        }
        Assert.True(bad.Count == 0, "Lone LF or CR in: " + string.Join(", ", bad));
    }

    // Files that started with a UTF-8 BOM in the old KOS-W11 tree. Windows PowerShell 5.1 reads a BOM-less file as ANSI, so losing the BOM changes how non-ASCII text is read.
    static readonly string[] Utf8Bom =
    [
        "building/build.ps1", "building/ntlite.xml",
        "building/steps/boot/10-resetbase.ps1", "building/steps/boot/20-deltas.ps1", "building/steps/boot/30-wow64.ps1", "building/steps/boot/40-boot-2023.ps1",
        "building/steps/extras/10-edge-webview2.ps1", "building/steps/extras/20-winre.ps1", "building/steps/extras/30-lockapp.ps1", "building/steps/extras/90-winsxs.ps1",
        "building/steps/install/10-copy-src.ps1", "building/steps/install/15-recall.ps1", "building/steps/install/20-resetbase.ps1", "building/steps/install/30-netfx3-sxs.ps1",
        "building/steps/install/50-catroot2.ps1", "building/steps/install/60-asian-fonts.ps1", "building/steps/install/70-drivers.ps1", "building/steps/install/80-syswow64.ps1",
        "src/ProgramData/TheKOS/Setup/3-Support/Services/ServiceBackupUI.ps1", "src/ProgramData/TheKOS/Setup/3-Support/Windows Features/Security Feature Toggle.ps1",
        "src/ProgramData/TheKOS/bin/2/Notepad-SetDefaults.ps1", "src/ProgramData/TheKOS/bin/2/Register-StartupTask.ps1", "tests/verify-iso.ps1",
    ];

    // UTF-16 LE registry files (regedit reads them; the same text in another encoding is a different file).
    static readonly string[] Utf16Le =
    [
        "src/ProgramData/TheKOS/Setup/2-Install-Drivers/Intel/tweaks/depend SENS service remove.reg",
        "src/ProgramData/TheKOS/Setup/2-Install-Drivers/Intel/tweaks/igfxCUIService2.0.0.0 Disable.reg",
        "src/ProgramData/TheKOS/Setup/2-Install-Drivers/Intel/tweaks/igfxCUIService2.0.0.0 Enable.reg",
        "src/ProgramData/TheKOS/Setup/2-Install-Drivers/Intel/tweaks/tweak intel hd graphics.reg",
    ];

    static byte[] Head(string rel, int n)
    {
        using var f = File.OpenRead(Path.Combine(ImageRoot(), rel));
        var b = new byte[n]; var read = f.Read(b, 0, n); return b[..read];
    }

    [Fact]
    public void Utf8BomsOfTheImageScriptsSurvive()
    {
        var bad = Utf8Bom.Where(f => !Head(f, 3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF })).ToList();
        Assert.True(bad.Count == 0, "UTF-8 BOM lost in: " + string.Join(", ", bad));
    }

    [Fact]
    public void Utf16RegistryFilesOfTheImageSurvive()
    {
        var bad = Utf16Le.Where(f => !Head(f, 2).SequenceEqual(new byte[] { 0xFF, 0xFE })).ToList();
        Assert.True(bad.Count == 0, "UTF-16 LE BOM lost in: " + string.Join(", ", bad));
    }
}
