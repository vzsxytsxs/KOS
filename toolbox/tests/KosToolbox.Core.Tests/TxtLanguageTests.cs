using System.Text.RegularExpressions;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Every text of <see cref="Txt"/> is written in English and in Portuguese (Brazil), with the same parameters in both (Phase 16). Each member is read in both languages
/// (<see cref="TxtDump"/>, its sentinel arguments: "[pN]" for a string, 7001+N for a number) in this test's flow only (<see cref="UiLanguage.Use"/>; other tests keep English).
/// </summary>
public class TxtLanguageTests
{
    /// <summary>
    /// Texts that are the same in both languages on purpose (names, symbols, numbers only): TxtSameInBoth/&lt;Txt file&gt;.txt, one member name per line (as TxtDump names it,
    /// without arguments), "#" starts a comment. A Txt file is translated when its list exists (even empty).
    /// </summary>
    internal static readonly HashSet<string> SameInBoth = Directory.GetFiles(SameFolder(), "*.txt")
        .SelectMany(File.ReadAllLines).Select(l => l.Split('#')[0].Trim()).Where(l => l.Length > 0).ToHashSet(StringComparer.Ordinal);

    static string SameFolder() => Path.Combine(Path.GetDirectoryName(CatalogGoldenTests.GoldenPath())!, "..", "TxtSameInBoth");

    static Dictionary<string, string> Dump(bool portuguese)
    {
        using var _ = UiLanguage.Use(portuguese);
        return TxtDump.Lines().ToDictionary(l => l.Member, l => l.Value);
    }

    static string Base(string member) => member.Split('[')[0].Split('(')[0];

    static readonly Regex Sentinel = new(@"\[p\d+[ab]?\]|(?<!\d)70\d\d(?!\d)|\{\d+(?:[,:][^}]*)?\}", RegexOptions.CultureInvariant);

    /// <summary>The sentinels a text shows, and its string.Format holes ({0}): the parameters it uses.</summary>
    internal static SortedSet<string> Parameters(string text) => new(Sentinel.Matches(text).Select(m => m.Value), StringComparer.Ordinal);

    internal static string TextFolder() => Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "toolbox", "src", "KosToolbox.Core", "Text");

    [Fact]
    public void NoTextIsAConstantOrAFieldFixedAtStart()
    {
        // a constant is English only, and a static readonly field keeps the language of the moment the class loaded (a private constant is a name used inside texts)
        var fields = typeof(Txt).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Where(f => !f.Name.Contains('<') && (f.IsPublic || !f.IsLiteral) && (f.FieldType == typeof(string) || typeof(System.Collections.IEnumerable).IsAssignableFrom(f.FieldType))).Select(f => f.Name).ToList();
        Assert.True(fields.Count == 0, "Txt texts that don't follow the language (make them properties): " + string.Join(", ", fields));
    }

    [Fact]
    public void EveryTxtFileHasItsSameInBothListAndEveryListedNameExists()
    {
        var lists = Directory.GetFiles(SameFolder(), "*.txt").Select(Path.GetFileNameWithoutExtension).ToHashSet();
        var files = Directory.GetFiles(TextFolder(), "Txt*.cs").Select(Path.GetFileNameWithoutExtension).ToHashSet();
        Assert.Empty(files.Except(lists)); // a new Txt file: translate it and add TxtSameInBoth/<name>.txt (even empty)
        Assert.Empty(lists.Except(files));
        var members = TxtDump.Lines().Select(l => Base(l.Member)).ToHashSet();
        Assert.Empty(SameInBoth.Except(members));
    }

    [Fact]
    public void EveryTextHasItsPortuguese()
    {
        var (en, pt) = (Dump(false), Dump(true));
        // a member is missing when none of its calls reads differently in Portuguese (one call may be only numbers, as "7001–7002")
        var missing = en.GroupBy(e => Base(e.Key))
            .Where(g => !SameInBoth.Contains(g.Key)
                && g.All(e => pt[e.Key] == e.Value) && g.Any(e => !e.Value.StartsWith('!') && e.Value != "null" && e.Value != "\"\""))
            .Select(g => $"{g.First().Key} = {g.First().Value}").ToList();
        Assert.True(missing.Count == 0, $"{missing.Count} texts are the same in Portuguese as in English (translate them, or list a name on purpose in SameInBoth):\n  " + string.Join("\n  ", missing.Take(60)));
    }

    [Fact]
    public void BothLanguagesUseTheSameParameters()
    {
        var (en, pt) = (Dump(false), Dump(true));
        var differ = en.Where(e => !Parameters(e.Value).SetEquals(Parameters(pt[e.Key])))
            .Select(e => $"{e.Key}\n    en: {e.Value}\n    pt: {pt[e.Key]}").ToList();
        Assert.True(differ.Count == 0, $"{differ.Count} texts use other parameters in Portuguese than in English:\n  " + string.Join("\n  ", differ.Take(60)));
    }

    [Fact]
    public void AMethodThatFailsInOneLanguageFailsInTheOther()
    {
        var (en, pt) = (Dump(false), Dump(true));
        var differ = en.Where(e => e.Value.StartsWith('!') != pt[e.Key].StartsWith('!')).Select(e => $"{e.Key}: en {e.Value} / pt {pt[e.Key]}").ToList();
        Assert.True(differ.Count == 0, "Texts that throw in one language only:\n  " + string.Join("\n  ", differ));
    }

    [Fact]
    public void TheChoiceIsSavedForTheUserAndEnglishIsTheDefault()
    {
        var key = $@"Software\KosTest-{Guid.NewGuid():N}";
        try
        {
            Assert.False(UiLanguage.ReadSaved(key)); // absent: English
            UiLanguage.Save(true, key);
            Assert.True(UiLanguage.ReadSaved(key));
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key)!) Assert.Equal("pt-BR", k.GetValue("Language"));
            UiLanguage.Save(false, key);
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key)!) Assert.Null(k.GetValue("Language")); // English removes the value
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key)) k.SetValue("Language", "pt-PT");
            Assert.False(UiLanguage.ReadSaved(key)); // only pt-BR is Portuguese
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false); }
    }

    [Fact]
    public void FirewallProfiles()
    {
        // FwProfileName is a table (listed in TxtSameInBoth): each of Windows Firewall's three profiles has its Portuguese name
        foreach (var p in KosToolbox.Core.Firewall.WindowsFirewall.Profiles)
        {
            using (UiLanguage.Use(false)) Assert.Equal(p, Txt.FwProfileName(p));
            using (UiLanguage.Use(true)) Assert.NotEqual(p, Txt.FwProfileName(p));
        }
        using (UiLanguage.Use(true)) Assert.Equal("Público desligado", Txt.FwProfile("Public", false, false));
    }

    [Fact]
    public void TheChecksSeeAMissingPortugueseAndAChangedParameter()
    {
        Assert.Equal(new[] { "7001", "[p0]" }, Parameters("Read 7001 of [p0]"));
        Assert.False(Parameters("Erro: [p0]").SetEquals(Parameters("Error: [p1]")));
        using (UiLanguage.Use(true)) Assert.Equal("Configurações", Txt.PageSettings);
        using (UiLanguage.Use(false)) Assert.Equal("Settings", Txt.PageSettings);
    }
}
