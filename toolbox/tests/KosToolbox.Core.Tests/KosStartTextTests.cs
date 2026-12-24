using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Start's texts (shell\start\Text.h, C++): every text is a pair { L"English", L"Portuguese" }, the Portuguese is written (not the
/// English copied, except the names below) and has the same printf specifiers. Read from the source: the C++ has no reflection.
/// </summary>
public sealed class KosStartTextTests
{
    /// <summary>English texts that are rightly the same in Portuguese (names Windows and KOS keep in both).</summary>
    static readonly HashSet<string> SameInBoth = ["Wi-Fi", "Bluetooth", "Volume", "Gamemode", "Mouse", "Windows Update", "HDR", "VPN", "%d h %d min"];

    const string Literal = "L\"((?:[^\"\\\\]|\\\\.)*)\"";
    static readonly Regex PairPattern = new($"\\{{\\s*{Literal}\\s*,\\s*{Literal}\\s*\\}}");
    static readonly Regex Specifier = new(@"%(?:%|[-+ #0]*(?:\d+|\*)?(?:\.(?:\d+|\*))?(?:hh|h|ll|l|L|w|I32|I64|I|z|j|t)?[a-zA-Z])");

    static string Source()
    {
        var path = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "start", "Text.h");
        return Regex.Replace(File.ReadAllText(path), @"//[^\n]*", ""); // comments may quote a pair
    }

    static List<(string En, string Pt)> Pairs(string source) => PairPattern.Matches(source).Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();

    [Fact]
    public void EveryTextIsAPair()
    {
        var source = Source();
        Assert.True(Pairs(source).Count > 70, "the pairs of Text.h weren't found"); // ~50 texts and 22 settings pages (names, keywords)
        // What's left once the pairs and the pages' ms-settings: addresses are taken out: a text without its Portuguese.
        var rest = Regex.Replace(PairPattern.Replace(source, ""), "L\"ms-settings:[a-z-]+\"", "");
        Assert.Empty(Regex.Matches(rest, Literal).Select(m => m.Value));
    }

    [Fact]
    public void ThePortugueseIsWritten_NotTheEnglishCopied()
    {
        var bad = Pairs(Source()).Where(p => p.Pt.Trim().Length == 0 || (p.Pt == p.En && !SameInBoth.Contains(p.En))).Select(p => p.En).ToList();
        Assert.Empty(bad);
    }

    [Fact]
    public void BothLanguagesHaveTheSamePrintfSpecifiers()
    {
        static string Specifiers(string s) => string.Join(" ", Specifier.Matches(s).Select(m => m.Value));
        var pairs = Pairs(Source());
        Assert.Contains(pairs, p => Specifiers(p.En) == "%d"); // KosChangedFormat: the check reaches it
        Assert.Empty(pairs.Where(p => Specifiers(p.En) != Specifiers(p.Pt)).Select(p => $"{p.En} | {p.Pt}"));
    }
}
