using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Video's texts (shell\video\Text.h, C++), held as KosStartTextTests holds KOS Start's: every text is a pair
/// { L"English", L"Portuguese" }, the Portuguese is written (not the English copied) and has the same printf specifiers.
/// And the texts the phase requires are there: what the app doesn't do, and an encoder's mark that is never called removed.
/// </summary>
public sealed class KosVideoTextTests
{
    const string Literal = "L\"((?:[^\"\\\\]|\\\\.)*)\"";
    static readonly Regex PairPattern = new($"\\{{\\s*{Literal}\\s*,\\s*{Literal}\\s*\\}}");
    static readonly Regex Specifier = new(@"%(?:%|[-+ #0]*(?:\d+|\*)?(?:\.(?:\d+|\*))?(?:hh|h|ll|l|L|w|I32|I64|I|z|j|t)?[a-zA-Z])");

    static string Source()
    {
        var path = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "video", "Text.h");
        return Regex.Replace(File.ReadAllText(path), @"//[^\n]*", ""); // comments may quote a pair
    }

    static List<(string En, string Pt)> Pairs(string source) => PairPattern.Matches(source).Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();

    [Fact]
    public void EveryTextIsAPair()
    {
        var source = Source();
        Assert.True(Pairs(source).Count > 100, "the pairs of Text.h weren't found");
        // What's left once the pairs are taken out: a text without its Portuguese.
        Assert.Empty(Regex.Matches(PairPattern.Replace(source, ""), Literal).Select(m => m.Value));
    }

    [Fact]
    public void ThePortugueseIsWritten_NotTheEnglishCopied()
    {
        // The app's name is the only text that is the same in both.
        Assert.Empty(Pairs(Source()).Where(p => p.Pt.Trim().Length == 0 || (p.Pt == p.En && p.En != "KOS Video")).Select(p => p.En));
    }

    [Fact]
    public void BothLanguagesHaveTheSamePrintfSpecifiers()
    {
        static string Specifiers(string s) => string.Join(" ", Specifier.Matches(s).Select(m => m.Value));
        var pairs = Pairs(Source());
        Assert.Contains(pairs, p => Specifiers(p.En) == "%s %u %u %.2f"); // VideoFormat: the check reaches the longest one
        Assert.Empty(pairs.Where(p => Specifiers(p.En) != Specifiers(p.Pt)).Select(p => $"{p.En} | {p.Pt}"));
    }

    [Fact]
    public void TheTextsSayWhatTheAppDoesNotDo()
    {
        var pairs = Pairs(Source());
        // An encoder's mark inside the video is reported with these words, never as removed.
        Assert.Contains(pairs, p => p.En == "found, not removable without re-encoding" && p.Pt == "encontrado, n\\u00E3o remov\\u00EDvel sem recodificar");
        // FLV, AC-3 and DTS sound, subtitles on screen, editing outside the MP4 family: each has its text, in both languages.
        foreach (var word in new[] { "FLV", "AC-3", "DTS", "MP4, M4V, MOV" })
            Assert.Contains(pairs, p => p.En.Contains(word, StringComparison.Ordinal) && p.Pt.Contains(word, StringComparison.Ordinal));
        Assert.Contains(pairs, p => p.En.Contains("doesn't show subtitles", StringComparison.Ordinal) && p.Pt.Contains("n\\u00E3o mostra legendas", StringComparison.Ordinal));
    }
}
