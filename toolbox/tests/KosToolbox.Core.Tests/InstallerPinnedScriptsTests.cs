using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Setup carries the scripts the catalog pins and replaces one in ProgramData\TheKOS only when it is an older KOS version (installer\pinned-scripts.ini,
/// written by installer\Update-PinnedScripts.ps1; RefreshPinnedScripts in KOS-Setup.iss). These tests keep the .ini, the [Files] it needs and the scripts part
/// in step with the catalog. That every pin matches image\src is ImageImportTests.EveryScriptPinnedInTheCatalogHasTheSha256TheCatalogExpects.
/// </summary>
public class InstallerPinnedScriptsTests
{
    static string Installer(string name) => Path.Combine(ImageImportTests.ImageRoot(), "..", "installer", name);

    sealed record Entry(int Index, string Path, string Sha256, HashSet<string> Old);

    static List<Entry> Ini()
    {
        var entries = new List<Entry>();
        var count = -1;
        Entry? e = null;
        foreach (var line in File.ReadAllLines(Installer("pinned-scripts.ini")))
        {
            if (line.StartsWith(';') || line.Length == 0) continue;
            var section = Regex.Match(line, @"^\[(\d+)\]$");
            if (section.Success) { e = new Entry(int.Parse(section.Groups[1].Value), "", "", []); entries.Add(e); continue; }
            if (line.StartsWith("count=")) { count = int.Parse(line[6..]); continue; }
            if (line == "[pins]") continue;
            Assert.NotNull(e);
            if (line.StartsWith("path=")) e = entries[^1] = e with { Path = line[5..] };
            else if (line.StartsWith("sha256=")) e = entries[^1] = e with { Sha256 = line[7..] };
            else { var old = Regex.Match(line, "^([0-9A-F]{64})=old$"); Assert.True(old.Success, "pinned-scripts.ini: " + line); e.Old.Add(old.Groups[1].Value); }
        }
        Assert.Equal(count, entries.Count);
        Assert.Equal(Enumerable.Range(1, count), entries.Select(x => x.Index));
        return entries;
    }

    /// <summary>Carried though the catalog doesn't pin them (Update-PinnedScripts.ps1): the scripts whose older versions called PowerRun, which KOS Setup deletes,
    /// and startup.vbs, which pins windir and SystemRoot before the logon scripts that run superUser.</summary>
    static readonly string[] Carried = [@"bin\3\windows-update-policy.cmd", @"bin\3\startup.vbs", @"Setup\3-Support\Windows Features\MS-Store Enable-Disable.cmd",
        @"Setup\3-Support\Windows Features\Safe FiveM-Minecraft Services.cmd", @"Setup\3-Support\Windows Features\Taskmgr Enable-Disable.bat",
        @"Setup\3-Support\Windows Features\TextInputHost Enable-Disable.bat"];

    /// <summary>Every image script that ran PowerRun before 2026-12-18 and that an older install keeps (bin\3 and Setup) is carried or pinned, so KOS Setup
    /// replaces its PowerRun version when it deletes PowerRun 1.6.</summary>
    [Fact]
    public void EveryKeptScriptThatCallsSuperUserIsCarried()
    {
        var root = Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS");
        var ini = Ini().Select(e => e.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var kept = new[] { "Setup", @"bin\3" }.SelectMany(d => Directory.EnumerateFiles(Path.Combine(root, d), "*", SearchOption.AllDirectories))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"(?i)superUser64\.exe|%SUPERUSER%")).Select(f => Path.GetRelativePath(root, f)).ToList();
        Assert.True(kept.Count >= 15, string.Join(", ", kept));
        Assert.Empty(kept.Where(f => !ini.Contains(f)));
    }

    [Fact]
    public void TheIniListsExactlyTheCatalogsPins()
    {
        var pins = ImageImportTests.PinnedScripts().ToList();
        Assert.Equal(pins.Count, pins.Select(p => p.RelativePath.ToLowerInvariant()).Distinct().Count()); // one SHA-256 per path
        var ini = Ini().ToDictionary(e => e.Path, e => e.Sha256, StringComparer.OrdinalIgnoreCase);
        var catalog = pins.ToDictionary(p => p.RelativePath, p => p.Sha256.ToUpperInvariant(), StringComparer.OrdinalIgnoreCase);
        foreach (var c in Carried)
            catalog[c] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS", c))));
        Assert.True(ini.Count == catalog.Count && catalog.All(p => ini.TryGetValue(p.Key, out var s) && s == p.Value),
            "installer\\pinned-scripts.ini is out of date: run installer\\Update-PinnedScripts.ps1 (it keeps the old pin as an older version).\n" +
            string.Join("\n", catalog.Where(p => !ini.TryGetValue(p.Key, out var s) || s != p.Value).Select(p => "catalog: " + p.Key + " " + p.Value)
                .Concat(ini.Where(p => !catalog.ContainsKey(p.Key)).Select(p => "only in the .ini: " + p.Key))));
    }

    [Fact]
    public void OlderVersionsAreNeverThePinOrAnEmptyFile()
    {
        foreach (var e in Ini())
        {
            Assert.Matches("^[0-9A-F]{64}$", e.Sha256);
            Assert.DoesNotContain(e.Sha256, e.Old);
            Assert.DoesNotContain("E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855", e.Old);
            Assert.Matches(@"^(bin|Setup)\\", e.Path);
            Assert.DoesNotContain("..", e.Path);
        }
    }

    /// <summary>KOS Setup adds a missing pinned bin script on every run (bin is there only on a KOS install), so no pinned script may be one the image build
    /// leaves out on purpose (robocopy /XF in the image's copy steps, as Defender Enable-Disable.cmd).</summary>
    [Fact]
    public void NoPinnedScriptIsOneTheImageLeavesOut()
    {
        var steps = Directory.GetFiles(Path.Combine(ImageImportTests.ImageRoot(), "building", "steps"), "*.ps1", SearchOption.AllDirectories).Select(File.ReadAllText).ToList();
        var excluded = steps.SelectMany(s => Regex.Matches(s, @"/XF((?:\s+(?:""[^""]+""|[^\s/""]+))+)").SelectMany(m => Regex.Matches(m.Groups[1].Value, @"""([^""]+)""|(\S+)")
            .Select(x => x.Groups[1].Success ? x.Groups[1].Value : x.Groups[2].Value))).ToList();
        Assert.Contains("Defender Enable-Disable.cmd", excluded); // the parse finds the known one
        foreach (var e in Ini().Where(e => e.Path.StartsWith(@"bin\")))
            Assert.DoesNotContain(excluded, x => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(x, Path.GetFileName(e.Path)));
    }

    /// <summary>The versions an older install had (the 2026-11-15 scripts, copied from an older install on 2026-12-07; the XHCI one is in no commit): KOS Setup must recognise them as older KOS versions.</summary>
    [Theory]
    [InlineData(@"Setup\3-Support\Windows Features\HyperV Enable-Disable.cmd", "4F922AF38E974A0DCBC375509E8D4326A435983FADD59E9743061A394F5F29F6")]
    [InlineData(@"Setup\3-Support\Windows Features\Start Menu Enable-Disable.bat", "CC3288D9A1EA660860E15AFB3D169EC523A99AA1860C0D66837F9695B363D039")]
    [InlineData(@"bin\3\XHCI-IMOD-Interval.ps1", "6C4B04C03B2CDE824E185966B9F42A9FC00007929052C5B1149BAA7177B4FA47")]
    // Its PowerRun version (every logon): KOS Setup deletes PowerRun 1.6, so it must be replaced by the superUser one.
    [InlineData(@"bin\3\windows-update-policy.cmd", "018E467EBB572A4128FB2225F024532CA8A6F91E0D3A874B1BE4F975FF43461C")]
    public void TheScriptsOfAnOlderInstallAreKnownOlderVersions(string path, string sha) =>
        Assert.Contains(sha, Ini().Single(e => e.Path == path).Old);

    [Fact]
    public void KosSetupCarriesEveryPinnedScript()
    {
        Assert.Contains("#include \"pinned-scripts.iss\"", IssPowershell.Iss());
        var files = File.ReadAllLines(Installer("pinned-scripts.iss")).Where(l => l.StartsWith("Source:")).ToList();
        Assert.Contains("Source: \"pinned-scripts.ini\"; DestDir: \"{tmp}\"; Flags: dontcopy", files);
        var entries = Ini();
        Assert.Equal(entries.Count + 1, files.Count);
        foreach (var e in entries)
            Assert.Contains($"Source: \"..\\image\\src\\ProgramData\\TheKOS\\{e.Path}\"; DestDir: \"{{tmp}}\"; DestName: \"kos-pin-{e.Index}{Path.GetExtension(e.Path)}\"; Flags: dontcopy", files);
        // RefreshPinnedScripts extracts the same names.
        Assert.Contains("Tmp := 'kos-pin-' + Section + ExtractFileExt(Path);", IssPowershell.Procedure("RefreshPinnedScripts"));
    }

    /// <summary>build-release.ps1 (never run in tests) zips the staged folder as the scripts part, not image\src's Setup, which holds the pinned scripts.</summary>
    [Fact]
    public void TheReleaseBuildsTheScriptsPartFromTheStagedFolder()
    {
        var release = File.ReadAllText(Installer("build-release.ps1"));
        Assert.Contains("& (Join-Path $PSScriptRoot 'Stage-ScriptsPart.ps1') -Out $stage", release);
        Assert.Single(Regex.Matches(release, @"Key = 'scripts';[^\r\n]*"));
        Assert.Contains("Src = Join-Path $stage 'Setup'; Zip = 'TheKOS-Setup.zip'", Regex.Match(release, @"Key = 'scripts';[^\r\n]*").Value);
    }

    /// <summary>What RefreshPinnedScripts decides (its behaviour was checked in the KOS-test VM; this keeps the decisions from changing unnoticed): a file with the
    /// pin is left, one that isn't listed as an older version is left, a missing Setup one waits for the scripts part, and it runs after the folders are locked.</summary>
    [Fact]
    public void TheRefreshReplacesOnlyOlderVersions_AndRunsAfterTheFoldersAreLocked()
    {
        var refresh = IssPowershell.Procedure("RefreshPinnedScripts");
        Assert.Contains("if Have = Pin then Continue;", refresh);
        Assert.Contains("if GetIniString(Section, Have, '', Ini) <> 'old' then begin", refresh);
        Assert.Contains("else if (Top = 'Setup') and not WizardIsComponentSelected('scripts') then Continue;", refresh);
        Assert.Contains("if ((Top <> 'bin') and (Top <> 'Setup')) or (Pos('..', Path) > 0) or (Length(Pin) <> 64) then", refresh);
        Assert.Contains("if not DirExists(Root + Top) then Continue;", refresh);
        Assert.Contains("if Uppercase(GetSHA256OfFile(Tmp)) <> Pin then", refresh);
        Assert.Contains("if Uppercase(GetSHA256OfFile(Target)) <> Pin then", refresh);
        Assert.Contains("/setowner *S-1-5-32-544 /L", refresh);
        var install = IssPowershell.Procedure("InstallParts");
        var locked = install.IndexOf("LockTheKosFolders;", StringComparison.Ordinal);
        var check = install.IndexOf("CheckTheKos;", locked, StringComparison.Ordinal);
        var call = install.IndexOf("RefreshPinnedScripts;", StringComparison.Ordinal);
        Assert.True(locked > 0 && check > locked && call > check, "RefreshPinnedScripts must run after LockTheKosFolders and the second CheckTheKos.");
    }

    /// <summary>The scripts part (Stage-ScriptsPart.ps1, used by build-release.ps1) is the image's Setup folder without the pinned scripts, so extracting it never overwrites an edited one.</summary>
    [Fact]
    public async Task TheScriptsPartLeavesThePinnedScriptsOut()
    {
        var setup = Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS", "Setup");
        var outDir = Path.Combine(Path.GetTempPath(), "kos-stage-" + Guid.NewGuid().ToString("N"));
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{Installer("Stage-ScriptsPart.ps1")}\" -Out \"{outDir}\"")
            { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
            psi.Environment.Remove("PSModulePath"); // started from pwsh (CI), Windows PowerShell would load pwsh's modules and miss Get-FileHash
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEndAsync();
            var err = await p.StandardError.ReadToEndAsync() + await output;
            p.WaitForExit();
            Assert.True(p.ExitCode == 0, err);
            static List<string> Files(string dir) => Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f)).ToList();
            var pinned = Ini().Select(e => e.Path).Where(x => x.StartsWith(@"Setup\")).Select(x => x[6..]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.True(pinned.Count >= 13, $"Expected at least 13 pinned scripts in Setup, found {pinned.Count}.");
            var expected = Files(setup).Where(f => !pinned.Contains(f)).Order(StringComparer.OrdinalIgnoreCase).ToList();
            Assert.Equal(expected, Files(Path.Combine(outDir, "Setup")).Order(StringComparer.OrdinalIgnoreCase).ToList());
        }
        finally { if (Directory.Exists(outDir)) Directory.Delete(outDir, true); }
    }
}
