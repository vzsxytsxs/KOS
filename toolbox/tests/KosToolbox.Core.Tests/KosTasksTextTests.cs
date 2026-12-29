using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Tasks' texts (shell\tasks\Text.h, C++): every text is a pair { L"English", L"Portuguese" }, the Portuguese is written (not the
/// English copied, except the names below) and has the same printf specifiers in the same order (the code fills them by position).
/// Read from the source: the C++ has no reflection.
/// </summary>
public sealed class KosTasksTextTests
{
    /// <summary>English texts that are rightly the same in Portuguese.</summary>
    static readonly HashSet<string> SameInBoth = ["Manual", "KOS Tasks", "PID", "CPU", "GPU", "Threads", "PID %u", "Status", "GPU %d", "R:", "Normal", "CPU %d", "OK", "P-core", "E-core", "LP E-core", "CCD %d", "CCX %d", "V-Cache"];

    const string Literal = "L\"((?:[^\"\\\\]|\\\\.)*)\"";
    static readonly Regex PairPattern = new($"\\{{\\s*{Literal}\\s*,\\s*{Literal}\\s*\\}}");
    static readonly Regex Specifier = new(@"%(?:%|[-+ #0]*(?:\d+|\*)?(?:\.(?:\d+|\*))?(?:hh|h|ll|l|L|w|I32|I64|I|z|j|t)?[a-zA-Z])");

    static string Source()
    {
        var path = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "tasks", "Text.h");
        return Regex.Replace(File.ReadAllText(path), @"//[^\n]*", ""); // comments may quote a pair
    }

    static List<(string En, string Pt)> Pairs(string source) => PairPattern.Matches(source).Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();

    [Fact]
    public void EveryTextIsAPair()
    {
        var source = Source();
        Assert.True(Pairs(source).Count > 50, "the pairs of Text.h weren't found");
        // What's left once the pairs are taken out: a text without its Portuguese.
        Assert.Empty(Regex.Matches(PairPattern.Replace(source, ""), Literal).Select(m => m.Value));
    }

    [Fact]
    public void ThePortugueseIsWritten_NotTheEnglishCopied()
    {
        var bad = Pairs(Source()).Where(p => p.Pt.Trim().Length == 0 || (p.Pt == p.En && !SameInBoth.Contains(p.En))).Select(p => p.En).ToList();
        Assert.Empty(bad);
    }

    /// <summary>The compiler reads these sources in the PC's ANSI code page (no BOM, no /utf-8), so an accent or an icon typed as
    /// itself inside a text would reach the screen as two wrong characters, and no other test would see it.</summary>
    [Fact]
    public void NoTextHasACharacterOutsideAscii_TheyAreEscapes()
    {
        var shell = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell");
        var files = new[] { "tasks" }.SelectMany(d => Directory.GetFiles(Path.Combine(shell, d))).Where(f => f.EndsWith(".cpp") || f.EndsWith(".h")).ToList();
        Assert.Contains(files, f => f.EndsWith("Text.h"));
        var bad = from file in files
                  from line in File.ReadAllLines(file).Select((text, i) => (Text: Regex.Replace(text, @"//.*", ""), Number: i + 1)) // a comment may have them
                  where line.Text.Any(c => c > 127)
                  select $"{Path.GetFileName(file)}:{line.Number}";
        Assert.Empty(bad);
        Assert.Contains(@"L""Mem\u00F3ria""", File.ReadAllText(Path.Combine(shell, "tasks", "Text.h"))); // and the escapes are there
    }

    [Fact]
    public void BothLanguagesHaveTheSamePrintfSpecifiers()
    {
        static string Specifiers(string s) => string.Join(" ", Specifier.Matches(s).Select(m => m.Value));
        var pairs = Pairs(Source());
        Assert.Contains(pairs, p => Specifiers(p.En) == "%d"); // CountProcesses: the check reaches it
        Assert.Empty(pairs.Where(p => Specifiers(p.En) != Specifiers(p.Pt)).Select(p => $"{p.En} | {p.Pt}"));
    }
}
