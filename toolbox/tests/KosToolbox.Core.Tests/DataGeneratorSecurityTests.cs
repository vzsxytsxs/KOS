using System.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The data files become C# that runs with the toolbox's rights (and in the elevated process), so what the generator lets through is a security boundary. Each case is hostile or wrong data run
/// through the real generator, in a temp folder, and must be refused (nothing written) or come out harmless. Found by the security review of Phase 3 item 1 (a note with U+2028 ended its // comment
/// and the rest of the line compiled as code).
/// </summary>
public class DataGeneratorSecurityTests
{
    const string Entry = """
        {
          "type": "tweak", "id": "sample", "kind": "toggle", "name": "Sample", "description": "A sample entry.", "page": "windows", "tab": "System", "group": "Interface",
          "settings": [ {"type": "registry", "hive": "CurrentUser", "path": "Software\\Sample", "name": "Value", "kind": "DWord", "targets": {"on": "1", "off": null}} ]
          @@EXTRA@@
        }
        """;

    /// <summary>A data folder with one tweak file (and the order file), and the folder the generator would write to.</summary>
    static (string Dir, string Data, string Out) Folder(string entryJson)
    {
        var dir = Directory.CreateTempSubdirectory("kos-gensec-").FullName;
        var data = Path.Combine(dir, "tweaks"); Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(data, "sample.json"), "{ \"category\": \"Sample\", \"entries\": [" + entryJson + "] }", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(data, "order.json"), "{ \"order\": [\"sample\"] }", new UTF8Encoding(false));
        return (dir, data, Path.Combine(dir, "out"));
    }

    /// <summary>The sample's Portuguese (Phase 16: the generator refuses an entry without it).</summary>
    const string SamplePt = "{\"name\": \"Amostra\", \"description\": \"Uma entrada de exemplo.\"}";

    static string WithExtra(string extra, string? replaceSettings = null, string pt = SamplePt)
    {
        var e = Entry.Replace("@@EXTRA@@", extra + ", \"pt\": " + pt);
        return replaceSettings is null ? e : e.Replace("""[ {"type": "registry", "hive": "CurrentUser", "path": "Software\\Sample", "name": "Value", "kind": "DWord", "targets": {"on": "1", "off": null}} ]""", replaceSettings);
    }

    [Fact]
    public void AValidSampleGenerates()
    {
        var (dir, data, outDir) = Folder(WithExtra(""));
        try
        {
            var (code, output) = DataCatalogTests.RunGenerator("-DataDir", DataCatalogTests.Q(data), "-OutDir", DataCatalogTests.Q(outDir));
            Assert.True(code == 0, output);
            var text = File.ReadAllText(Path.Combine(outDir, "KosCatalog.Sample.g.cs"));
            Assert.Contains("Toggle(\"sample\"", text);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void EvidenceBecomesTheTweaksEvidenceAndAWrongLevelIsRefused()
    {
        var (dir, data, outDir) = Folder(WithExtra(", \"evidence\": { \"level\": \"marginal\", \"note\": \"A/B 2026-12-04: \\\"x\\\" +3 %\" }",
            pt: "{\"name\": \"Amostra\", \"description\": \"Uma entrada de exemplo.\", \"evidence\": \"A/B 2026-12-04: \\\"x\\\" +3 % (pt)\"}"));
        try
        {
            var (code, output) = DataCatalogTests.RunGenerator("-DataDir", DataCatalogTests.Q(data), "-OutDir", DataCatalogTests.Q(outDir));
            Assert.True(code == 0, output);
            var text = File.ReadAllText(Path.Combine(outDir, "KosCatalog.Sample.g.cs"));
            Assert.Contains("t.Evidence = Evidence.Marginal; t.EvidenceNote = UiLanguage.Pick(\"A/B 2026-12-04: \\\"x\\\" +3 %\", \"A/B 2026-12-04: \\\"x\\\" +3 % (pt)\");", text);
        }
        finally { Directory.Delete(dir, true); }
        foreach (var bad in new[] { "{ \"level\": \"Proven; System.Diagnostics.Process.Start(\\\"x\\\")\", \"note\": \"n\" }", "{ \"level\": \"proven\" }", "{ \"level\": 1, \"note\": \"n\" }" })
        {
            (dir, data, outDir) = Folder(WithExtra(", \"evidence\": " + bad));
            try
            {
                var (code, output) = DataCatalogTests.RunGenerator("-DataDir", DataCatalogTests.Q(data), "-OutDir", DataCatalogTests.Q(outDir));
                Assert.True(code != 0, bad + " -> " + output);
                Assert.Contains("evidence", output);
                Assert.False(Directory.Exists(outDir) && Directory.EnumerateFiles(outDir).Any());
            }
            finally { Directory.Delete(dir, true); }
        }
    }

    [Fact]
    public void ANoteCannotEndItsCommentWhateverTheLineTerminator()
    {
        // U+2028, U+2029 and U+0085 end a // comment in C# like a newline does; CR and LF too. None may reach the file raw.
        var (dir, data, outDir) = Folder(WithExtra(", \"notes\": [\"a\\u2028 b\\u2029 c\\u0085 d\\r e\\n f\\u202e g\"]"));
        try
        {
            var (code, output) = DataCatalogTests.RunGenerator("-DataDir", DataCatalogTests.Q(data), "-OutDir", DataCatalogTests.Q(outDir));
            Assert.True(code == 0, output);
            var text = File.ReadAllText(Path.Combine(outDir, "KosCatalog.Sample.g.cs"));
            Assert.All(text, c => Assert.True(c is '\n' or (>= ' ' and <= '~'), $"U+{(int)c:X4} reached the generated file raw"));
            Assert.Contains(@"a\u2028 b\u2029 c\u0085 d\u000d e\u000a f\u202e g", text);
            var comment = text.Split('\n').Single(l => l.TrimStart().StartsWith("// a"));
            Assert.DoesNotContain("\n", comment);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData(", \"securityNote\": \"x\", \"kosDefault\": \"neither\"", null, "kosDefault")]                  // an option that does not exist
    [InlineData(", \"scripts\": {\"on\": {\"path\": \"..\\\\..\\\\Windows\\\\evil.cmd\", \"sha256\": \"0000000000000000000000000000000000000000000000000000000000000000\"}}", null, "script path")]
    [InlineData(", \"scripts\": {\"on\": {\"path\": \"C:\\\\Windows\\\\evil.cmd\", \"sha256\": \"0000000000000000000000000000000000000000000000000000000000000000\"}}", null, "script path")]
    [InlineData(", \"scripts\": {\"on\": {\"path\": \"Setup\\\\ok.cmd\", \"sha256\": \"0000000000000000000000000000000000000000000000000000000000000000\", \"timeoutSeconds\": -5}}", null, "timeoutSeconds")]
    [InlineData(", \"scripts\": {\"on\": {\"path\": \"Setup\\\\ok.cmd\", \"sha256\": \"abcdef\"}}", null, "SHA-256")]
    [InlineData(", \"scripts\": {\"on\": {\"path\": \"Setup\\\\ok.cmd\", \"sha256\": \"0000000000000000000000000000000000000000000000000000000000000000\", \"args\": \"on & calc.exe\"}}", null, "args")]       // cmd would run the second command, elevated
    [InlineData(", \"scripts\": {\"on\": {\"path\": \"Setup\\\\ok.cmd\", \"sha256\": \"0000000000000000000000000000000000000000000000000000000000000000\", \"args\": \"on\\\" | evil\"}}", null, "args")]
    [InlineData(", \"scripts\": {\"on\": {\"path\": \"Setup\\\\ok.cmd\", \"sha256\": \"0000000000000000000000000000000000000000000000000000000000000000\", \"stdin\": \"1 & evil\\r\\n\"}}", null, "stdin")]
    [InlineData("", "[ {\"type\": \"registry\", \"hive\": \"LocalMachine\", \"path\": \"SYSTEM\\\\CurrentControlSet\\\\Control\\\\DeviceGuard\\\\Scenarios\\\\HypervisorEnforcedCodeIntegrity\", \"name\": \"Enabled\", \"kind\": \"DWord\", \"targets\": {\"on\": \"1\", \"off\": \"0\"}} ]", "holds a protection")]  // memory integrity off, with no risk block
    [InlineData("", "[ {\"type\": \"registry\", \"hive\": \"LocalMachine\", \"path\": \"SYSTEM\\\\CurrentControlSet\\\\Control\\\\CI\\\\Config\", \"name\": \"VulnerableDriverBlocklistEnable\", \"kind\": \"DWord\", \"targets\": {\"on\": \"1\", \"off\": \"0\"}} ]", "holds a protection")]
    [InlineData("", "[ {\"type\": \"custom\", \"class\": \"BcdSetting\", \"args\": [\"nx\"], \"targets\": {\"on\": \"OptIn\", \"off\": \"AlwaysOff\"}} ]", "weakens a protection")]   // DEP off, with no risk block
    [InlineData(", \"risk\": {\"note\": \"Weakens it.\"}", "[ {\"type\": \"custom\", \"class\": \"UtilmanSetting\", \"args\": [], \"targets\": {\"on\": \"on\", \"off\": \"off\"}} ]", "must be High risk")]  // a risk block that names no risky option
    [InlineData(", \"lessSecureOption\": \"off\", \"risk\": {\"note\": \"\"}", "[ {\"type\": \"custom\", \"class\": \"UtilmanSetting\", \"args\": [], \"targets\": {\"on\": \"on\", \"off\": \"off\"}} ]", "must be High risk")]  // an empty note
    [InlineData("", "[ {\"type\": \"registry\", \"hive\": \"LocalMachine\", \"path\": \"SYSTEM\\\\CurrentControlSet\\\\Control\\\\\\\\CI\\\\Config\", \"name\": \"VulnerableDriverBlocklistEnable\", \"kind\": \"DWord\", \"targets\": {\"on\": \"1\", \"off\": \"0\"}} ]", "single backslashes")]   // the same key written with an empty segment
    [InlineData("", "[ {\"type\": \"registry\", \"hive\": \"LocalMachine\", \"path\": \"SOFTWARE\\\\Policies\\\\Microsoft\\\\Windows\\\\DeviceGuard\\\\\", \"name\": \"EnableVirtualizationBasedSecurity\", \"kind\": \"DWord\", \"targets\": {\"on\": \"1\", \"off\": \"0\"}} ]", "single backslashes")]   // a trailing backslash
    [InlineData("", "[ {\"type\": \"custom\", \"class\": \"BcdSetting\", \"args\": [\"NX\"], \"targets\": {\"on\": \"OptIn\", \"off\": \"AlwaysOff\"}} ]", "lower-case word")]   // another spelling of nx
    [InlineData("", "[ {\"type\": \"custom\", \"class\": \"BcdSetting\", \"args\": [\"nx /f\"], \"targets\": {\"on\": \"OptIn\", \"off\": \"AlwaysOff\"}} ]", "lower-case word")]   // an argument injected into the bcdedit command line
    [InlineData("", "[ {\"type\": \"custom\", \"class\": \"BcdSetting\", \"args\": [\"debug\"], \"targets\": {\"on\": \"Yes\", \"off\": \"No\"}} ]", "weakens a protection")]
    [InlineData("", "[ {\"type\": \"registry\", \"hive\": \"LocalMachine\", \"path\": \"SYSTEM\\\\CurrentControlSet\\\\Control\\\\Session Manager\\\\Memory Management\", \"name\": \"FeatureSettingsOverride\", \"kind\": \"DWord\", \"targets\": {\"on\": \"0\", \"off\": \"3\"}} ]", "holds a protection")]   // the Spectre/Meltdown mitigations
    [InlineData("", "[ {\"type\": \"registry\", \"hive\": \"LocalMachine\", \"path\": \"SOFTWARE\\\\Policies\\\\Microsoft\\\\WindowsFirewall\\\\StandardProfile\", \"name\": \"EnableFirewall\", \"kind\": \"DWord\", \"targets\": {\"on\": \"1\", \"off\": \"0\"}} ]", "holds a protection")]
    [InlineData(", \"lessSecureOption\": null, \"risk\": {\"note\": \"Weakens it.\"}", "[ {\"type\": \"custom\", \"class\": \"UtilmanSetting\", \"args\": [], \"targets\": {\"on\": \"on\", \"off\": \"off\"}} ]", "lessSecureOption")]   // a High entry that never asks
    [InlineData(", \"risk\": {\"note\": \"Weakens it.\", \"alsoOptions\": [null]}", "[ {\"type\": \"custom\", \"class\": \"UtilmanSetting\", \"args\": [], \"targets\": {\"on\": \"on\", \"off\": \"off\"}} ]", "alsoOptions")]
    [InlineData(", \"scripts\": {\"on\": {\"path\": \"Setup\\\\ok.cmd\", \"sha256\": \"0000000000000000000000000000000000000000000000000000000000000000\", \"requiresAdmin\": false}}", "[ {\"type\": \"service-start\", \"service\": \"Spooler\", \"targets\": {\"on\": \"2\", \"off\": \"4\"}} ]", "owner check")]   // a script that skips the owner check, for an entry that writes the machine
    [InlineData(", \"compatibility\": \"Process.Start\"", null, "not one of the methods")]
    [InlineData(", \"refuse\": \"XhciRefuse(); Evil\"", null, "not one of the methods")]
    [InlineData("", "[ {\"type\": \"custom\", \"class\": \"UtilmanSetting\", \"args\": [], \"targets\": {\"on\": \"on\", \"off\": \"off\"}} ]", "must be High risk")]  // weakens a protection without risk
    [InlineData("", "[ {\"type\": \"custom\", \"class\": \"CfgSetting\", \"args\": [], \"targets\": {\"on\": \"on\", \"off\": \"off\"}} ]", "must be High risk")]
    [InlineData("", "[ {\"type\": \"custom\", \"class\": \"PowerSetting\", \"args\": [{\"guid\": \"not-a-guid\"}], \"targets\": {\"on\": \"on\", \"off\": \"off\"}} ]", "setting argument")]
    [InlineData("", "[ {\"type\": \"custom\", \"class\": \"PowerSetting\", \"args\": [{\"guid\": \"11111111-2222-3333-4444-555555555555\\n\"}], \"targets\": {\"on\": \"on\"}} ]", "setting argument")]
    [InlineData("", "[ {\"type\": \"custom\", \"class\": \"RenamedExeSetting\", \"args\": [\"file:x\", {\"windowsFolder\": \"System32\\\\..\\\\..\\\\x.exe\"}], \"targets\": {\"on\": \"on\"}} ]", "windowsFolder")]
    [InlineData("", "[ {\"type\": \"custom\", \"class\": \"Process\", \"args\": [], \"targets\": {\"on\": \"on\"}} ]", "unknown setting class")]
    [InlineData("", "[ {\"type\": \"registry\", \"hive\": \"ClassesRoot\", \"path\": \"x\", \"name\": \"y\", \"kind\": \"DWord\", \"targets\": {\"on\": \"1\"}} ]", "unknown hive")]
    [InlineData("", "[ {\"type\": \"registry\", \"hive\": \"CurrentUser\", \"path\": \"x\", \"name\": \"y\", \"kind\": \"DWord\", \"targets\": {\"maybe\": \"1\"}} ]", "not one of the options")]
    public void TheGeneratorRefusesWhatItMustNot(string extra, string? settings, string expect)
    {
        var (dir, data, outDir) = Folder(WithExtra(extra, settings));
        try
        {
            var (code, output) = DataCatalogTests.RunGenerator("-DataDir", DataCatalogTests.Q(data), "-OutDir", DataCatalogTests.Q(outDir));
            Assert.NotEqual(0, code);
            Assert.Contains(expect, output);
            Assert.False(Directory.Exists(outDir) && Directory.GetFiles(outDir).Length > 0, "nothing may be written for refused data");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AProtectionWeakeningSettingIsAcceptedOnceTheEntryIsCompletelyHighRisk()
    {
        // the other side of the rules above: a complete High entry (a note and the risky option) must generate, or the rule would block the entries it is for
        var (dir, data, outDir) = Folder(WithExtra(", \"lessSecureOption\": \"off\", \"risk\": {\"note\": \"Turning it off weakens the system.\"}",
            "[ {\"type\": \"custom\", \"class\": \"UtilmanSetting\", \"args\": [], \"targets\": {\"on\": \"on\", \"off\": \"off\"}} ]",
            "{\"name\": \"Amostra\", \"description\": \"Uma entrada de exemplo.\", \"risk\": \"Desligar enfraquece o sistema.\"}"));
        try
        {
            var (code, output) = DataCatalogTests.RunGenerator("-DataDir", DataCatalogTests.Q(data), "-OutDir", DataCatalogTests.Q(outDir));
            Assert.True(code == 0, output);
            Assert.Contains(".HighRisk(", File.ReadAllText(Path.Combine(outDir, "KosCatalog.Sample.g.cs")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("{\"name\": \"Amostra\"}", "missing for description")]                                                     // a text without its Portuguese
    [InlineData("{\"name\": \"Amostra\", \"description\": \"\"}", "missing for description")]                               // an empty one
    [InlineData("{\"name\": \"Amostra\", \"description\": \"Uma.\", \"nmae\": \"x\"}", "pt.nmae is not a text")]                  // a misspelt key would be lost silently
    [InlineData("{\"name\": \"Amostra\", \"description\": \"Uma.\", \"options\": {\"maybe\": \"x\"}}", "pt.options.maybe is not a text")] // a label for no option
    [InlineData("{\"name\": \"Amostra\", \"description\": 5}", "missing for description")]                              // not a string
    [InlineData("\"Amostra\"", "pt is an object")]
    public void AnEntryWithoutItsPortugueseOrWithAStrayOneIsRefused(string pt, string expect)
    {
        var (dir, data, outDir) = Folder(WithExtra("", pt: pt));
        try
        {
            var (code, output) = DataCatalogTests.RunGenerator("-DataDir", DataCatalogTests.Q(data), "-OutDir", DataCatalogTests.Q(outDir));
            Assert.NotEqual(0, code);
            Assert.Contains(expect, output);
            Assert.False(Directory.Exists(outDir) && Directory.GetFiles(outDir).Length > 0, "nothing may be written for refused data");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void APortugueseForATxtTextIsRefused()
    {
        // "@Txt.Name" has its Portuguese in Txt: a second one in the data would be two places for one text
        var (dir, data, outDir) = Folder(WithExtra(", \"securityNote\": \"@Txt.Enabled\"", pt: "{\"name\": \"Amostra\", \"description\": \"Uma.\", \"securityNote\": \"Ativado\"}"));
        try
        {
            var (code, output) = DataCatalogTests.RunGenerator("-DataDir", DataCatalogTests.Q(data), "-OutDir", DataCatalogTests.Q(outDir));
            Assert.NotEqual(0, code);
            Assert.Contains("pt.securityNote is not needed", output);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AHostilePortugueseTextStaysInsideItsLiteral()
    {
        // the Portuguese becomes C# too: a quote, a backslash or a line terminator must not end the literal
        var pt = "{\"name\": \"a\\\"); System.Diagnostics.Process.Start(\\\"calc\\\"); //\", \"description\": \"b\\\\\\u2028c\\nd\\u202e\"}";
        var (dir, data, outDir) = Folder(WithExtra("", pt: pt));
        try
        {
            var (code, output) = DataCatalogTests.RunGenerator("-DataDir", DataCatalogTests.Q(data), "-OutDir", DataCatalogTests.Q(outDir));
            Assert.True(code == 0, output);
            var text = File.ReadAllText(Path.Combine(outDir, "KosCatalog.Sample.g.cs"));
            Assert.All(text, c => Assert.True(c is '\n' or (>= ' ' and <= '~'), $"U+{(int)c:X4} reached the generated file raw"));
            Assert.Contains("UiLanguage.Pick(\"Sample\", \"a\\\"); System.Diagnostics.Process.Start(\\\"calc\\\"); //\")", text);
            Assert.Contains("UiLanguage.Pick(\"A sample entry.\", \"b\\\\\\u2028c\\u000ad\\u202e\")", text);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void TheAggregateFilesNameCannotBeACategory()
    {
        var (dir, data, outDir) = Folder(WithExtra(""));
        try
        {
            File.WriteAllText(Path.Combine(data, "sample.json"), File.ReadAllText(Path.Combine(data, "sample.json")).Replace("\"category\": \"Sample\"", "\"category\": \"Generated\""));
            var (code, output) = DataCatalogTests.RunGenerator("-DataDir", DataCatalogTests.Q(data), "-OutDir", DataCatalogTests.Q(outDir));
            Assert.NotEqual(0, code);
            Assert.Contains("aggregate", output);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void TwoFilesWithTheSameCategoryAreRefused()
    {
        var (dir, data, outDir) = Folder(WithExtra(""));
        try
        {
            File.Copy(Path.Combine(data, "sample.json"), Path.Combine(data, "sample-copy.json"));
            var (code, output) = DataCatalogTests.RunGenerator("-DataDir", DataCatalogTests.Q(data), "-OutDir", DataCatalogTests.Q(outDir));
            Assert.NotEqual(0, code);
            Assert.Contains("already defined", output);
        }
        finally { Directory.Delete(dir, true); }
    }
}
