using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>shell\build.cmd compiles without /utf-8, so cl reads the sources in the ANSI code page: a non-ASCII character inside a wide
/// literal shows up garbled ("Game Â· Steam" in KOS Start). Such characters are written as \u escapes.</summary>
public sealed class ShellSourceTests
{
    static string Shell([CallerFilePath] string self = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", "..", "..", "shell"));

    [Fact]
    public void WideLiteralsInTheShellsSourcesAreAscii()
    {
        var files = Directory.GetFiles(Shell(), "*.cpp", SearchOption.AllDirectories).Concat(Directory.GetFiles(Shell(), "*.h", SearchOption.AllDirectories)).ToList();
        Assert.Contains(files, f => f.EndsWith("Text.h", StringComparison.Ordinal));
        var bad = files.SelectMany(f => File.ReadAllLines(f).Select((line, i) => (f, i, line)))
            .Where(x => Regex.IsMatch(x.line, "L\"[^\"]*[^\x00-\x7F][^\"]*\""))
            .Select(x => $"{Path.GetFileName(x.f)}:{x.i + 1}").ToList();
        Assert.Empty(bad);
    }
}
