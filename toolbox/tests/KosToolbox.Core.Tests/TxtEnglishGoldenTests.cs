using System.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The English of every <see cref="Text.Txt"/> member (<see cref="TxtDump"/>), compared with <c>Golden/txt-en.txt</c>, taken before the texts became English/Portuguese pairs
/// (Phase 16): turning a constant into a pair must leave its English exactly as it was. A deliberate change of an English text changes the file on purpose, in the same commit
/// (<c>KOS_WRITE_GOLDEN=1 dotnet test ... --filter TxtEnglishGoldenTests</c> rewrites it).
/// </summary>
public class TxtEnglishGoldenTests
{
    static string GoldenPath() => Path.Combine(Path.GetDirectoryName(CatalogGoldenTests.GoldenPath())!, "txt-en.txt");

    [Fact]
    public void EveryEnglishTextIsAsInTheGoldenFile()
    {
        var actual = TxtDump.Text(TxtDump.Lines());
        if (Environment.GetEnvironmentVariable("KOS_WRITE_GOLDEN") == "1") File.WriteAllText(GoldenPath(), actual, new UTF8Encoding(false));
        var golden = File.ReadAllText(GoldenPath()).Replace("\r\n", "\n");
        if (actual == golden) return;
        var a = actual.Split('\n').ToHashSet(); var g = golden.Split('\n').ToHashSet();
        var gone = g.Except(a).Take(20).ToList(); var added = a.Except(g).Take(20).ToList();
        Assert.Fail($"The English texts differ from Golden/txt-en.txt.\n  in the golden file only:\n    {string.Join("\n    ", gone)}\n  now only:\n    {string.Join("\n    ", added)}");
    }
}
