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

    [Fact]
    public void TheSearchHostGrantUsesTheAdministratorsSid()
    {
        var line = ScriptLines(Src("Windows", "RunOnce.cmd")).Single(l => l.Contains("SearchHost.exe\" /grant", StringComparison.Ordinal));
        Assert.EndsWith("/grant *S-1-5-32-544:F", line.TrimEnd());
    }
}
