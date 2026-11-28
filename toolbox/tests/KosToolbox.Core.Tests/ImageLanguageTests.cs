using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The image scripts must work on a Windows whose display language is not English (pt-BR is the target). Well-known accounts are
/// named by SID, devices by instance id. These tests read the files of the checkout, so a new English name in a script fails here
/// even though nothing can run on a pt-BR Windows in CI.
/// </summary>
public class ImageLanguageTests
{
    static string ImageRoot() => ImageImportTests.ImageRoot();

    static string Src(params string[] parts) => Path.Combine([ImageRoot(), "src", .. parts]);

    static IEnumerable<string> ScriptLines(string path) => File.ReadAllLines(path);

    /// <summary>The account and group names Windows translates ("Administradores", "Usuários", "SISTEMA" on pt-BR).</summary>
    static readonly Regex NamedAccountInAcl = new(
        @"\bicacls\b.*\s/(grant|deny|setowner)(:[rd])?\s+""?(Administrators|Users|SYSTEM|Everyone|Authenticated Users|TrustedInstaller)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [Fact]
    public void NoIcaclsLineNamesAWellKnownAccountByItsEnglishName()
    {
        // PrivacySexy Cleanup.bat is generated code that derives the localized names itself (from the SIDs); the rest must say *S-1-5-...
        var files = Directory.EnumerateFiles(Src(), "*", SearchOption.AllDirectories)
            .Where(f => new[] { ".cmd", ".bat", ".ps1" }.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !Path.GetFileName(f).StartsWith("PrivacySexy", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.True(files.Count > 80, $"Expected the image's scripts, found {files.Count}.");
        var bad = new List<string>();
        foreach (var f in files)
        {
            var n = 0;
            foreach (var line in ScriptLines(f))
            {
                n++;
                if (NamedAccountInAcl.IsMatch(line)) bad.Add($"{Path.GetRelativePath(ImageRoot(), f)}:{n}: {line.Trim()}");
            }
        }
        Assert.True(bad.Count == 0, "A well-known account is named in English (use its SID, e.g. *S-1-5-32-544):\n" + string.Join("\n", bad));
    }

    // English device name (kept, it still matches on an English Windows) -> the instance id pattern read with Get-PnpDevice on an English Windows 11
    // (the audit's table). ACPI\PNP0200 and ACPI\PNP0800 are the standard ACPI ids of the DMA controller and the system speaker (not on the audit machine).
    static readonly (string Name, string Pattern)[] DeviceIds =
    [
        ("Microsoft Virtual Drive Enumerator", @"ROOT\VDRVROOT\*"),
        ("Microsoft Hyper-V Virtualization Infrastructure Driver", @"ROOT\VID\*"),
        ("Communications Port (COM1)", @"ACPI\PNP0501\*"),
        ("Direct memory access Controller", @"ACPI\PNP0200\*"),
        ("High Precision Event Timer", @"ACPI\PNP0103\*"),
        ("Remote Desktop Device Redirector Bus", @"ROOT\RDPBUS\*"),
        ("NDIS Virtual Network Adapter Enumerator", @"ROOT\NDISVIRTUALBUS\*"),
        ("UMBus Root Bus Enumerator", @"ROOT\UMBUS\*"),
        ("Programmable interrupt controller", @"ACPI\PNP0000\*"),
        ("Numeric data processor", @"ACPI\PNP0C04\*"),
        ("System Speaker", @"ACPI\PNP0800\*"),
        ("System Timer", @"ACPI\PNP0100\*"),
    ];

    [Fact]
    public void EveryDeviceWithAFixedInstanceIdIsAlsoDisabledByThatId()
    {
        var lines = ScriptLines(Src("Windows", "RunOnce.cmd")).Select(l => l.TrimEnd()).ToList();
        foreach (var (name, pattern) in DeviceIds)
        {
            var at = lines.IndexOf($"devmanview /disable \"{name}\"");
            Assert.True(at >= 0, $"the by-name line for '{name}' is gone (it still matches on an English Windows)");
            Assert.True(at + 1 < lines.Count && lines[at + 1] == $"devmanview /disable \"{pattern}\" /use_wildcard",
                $"'{name}' has no instance id line ({pattern}) right under it");
        }
    }

    [Fact]
    public void EveryWildcardDeviceLineIsAnInstanceIdWithEnoughFixedCharacters()
    {
        var wild = ScriptLines(Src("Windows", "RunOnce.cmd")).Where(l => l.StartsWith("devmanview ", StringComparison.Ordinal) && l.Contains("/use_wildcard", StringComparison.Ordinal)).ToList();
        Assert.Equal(DeviceIds.Length, wild.Count);
        // ROOT\<enumerator>\* or ACPI\<id>\*: never a bare "*" or a name; DevManView ignores a wildcard of fewer than 5 characters.
        var shape = new Regex(@"^devmanview /disable ""(ROOT|ACPI)\\[A-Z0-9_]{3,}\\\*"" /use_wildcard\s*$");
        Assert.All(wild, l => Assert.Matches(shape, l));
    }

    [Fact]
    public void TheSearchHostGrantUsesTheAdministratorsSid()
    {
        var line = ScriptLines(Src("Windows", "RunOnce.cmd")).Single(l => l.Contains("SearchHost.exe\" /grant", StringComparison.Ordinal));
        Assert.EndsWith("/grant *S-1-5-32-544:F", line.TrimEnd());
    }
}
