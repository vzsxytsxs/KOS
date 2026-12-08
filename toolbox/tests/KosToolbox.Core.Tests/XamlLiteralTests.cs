using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Phase 16: what a window shows comes from Txt (English and Portuguese), so no XAML of the KOS apps (Toolbox, Firewall, Equalizer, Builder, Governor) may write a shown text
/// as a literal attribute. Names, units, symbols and sample values that read the same in both languages are listed on purpose.
/// </summary>
public class XamlLiteralTests
{
    /// <summary>Literal values allowed in a shown attribute: names, units, symbols, sample input.</summary>
    static readonly HashSet<string> SameInBoth = new(StringComparer.Ordinal)
    {
        "KOS", "HDR", "HDR10", "MHz", "mV", "Hz", "kHz", "Q", "DNS", "1 % low", "Receive Side Scaling", "nvram.txt", "github.com/vzsxytsxs",
        "YCbCr 4:4:4", "YCbCr 4:2:2", "60–123 Hz", "game.exe",
        "KOS Governor", "Gamemode", "CPU", "GPU", "FPS", "Codec", "Mbit/s", "Windows", "Thread", "Threads", "CPU Sets:", "Layout", "Engine", // names Windows pt-BR keeps too
        "FFFFFF", // a color passed in Tag
    };

    /// <summary>A shown attribute, or a style setter of one (<c>&lt;Setter Property="Text" Value="..."/&gt;</c>), with a literal value (not a <c>{binding}</c>).</summary>
    static readonly Regex Shown = new(@"(?<![\w.])(?:(?:Text|Content|Header|ToolTip|Title|Tag|Watermark|PlaceholderText)=|Property=""(?:Text|Content|Header|ToolTip|Title)""\s+Value=)""([^""{][^""]*)""",
        RegexOptions.CultureInvariant);

    [Fact]
    public void NoWindowWritesAShownTextAsALiteral()
    {
        var root = Path.GetDirectoryName(ImageImportTests.ImageRoot())!;
        var found = new List<string>();
        foreach (var dir in new[] { "toolbox", "governor", "builder" })
            foreach (var f in Directory.EnumerateFiles(Path.Combine(root, dir, "src"), "*.xaml", SearchOption.AllDirectories))
            {
                if (f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") || f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
                var lines = File.ReadAllLines(f);
                for (var i = 0; i < lines.Length; i++)
                    foreach (Match m in Shown.Matches(lines[i]))
                    {
                        var v = Regex.Replace(m.Groups[1].Value, "&#x?[0-9A-Fa-f]+;", ""); // an icon glyph (&#xE70D;) is no text
                        if (!Regex.IsMatch(v, "[A-Za-z]{2}") || SameInBoth.Contains(v) || v.StartsWith("http", StringComparison.Ordinal)) continue; // symbols and numbers only, a listed name, a link
                        found.Add($"{Path.GetRelativePath(root, f)}:{i + 1}: {m.Value}");
                    }
            }
        Assert.True(found.Count == 0, $"{found.Count} shown texts written as XAML literals (move them to Txt as a pair, or list a real name in SameInBoth):\n  " + string.Join("\n  ", found.Take(80)));
    }
}
