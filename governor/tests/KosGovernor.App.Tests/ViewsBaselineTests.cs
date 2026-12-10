using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace KosGovernor.App.Tests;

/// <summary>
/// "No function disappears" (Phase 18), checked from the source: the lists in Baseline/ are what the Governor's views bound and
/// said before the redesign (commands, event handlers, binding paths, texts). Each entry is still there, or it is in
/// <see cref="Gone"/> with where it went. An entry in <see cref="Gone"/> that is still there fails too, so the list stays true.
/// </summary>
public sealed class ViewsBaselineTests
{
    /// <summary>"kind:name" (kind = command, handler, binding or text) and where it went or why it is not needed.</summary>
    static readonly Dictionary<string, string> Gone = new()
    {
    };

    internal static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "governor", "src", "KosGovernor"))) return Path.Combine(dir.FullName, "governor");
        throw new DirectoryNotFoundException("governor/src/KosGovernor was not found above " + AppContext.BaseDirectory);
    }

    /// <summary>The text of every file of the app with that extension (build output left out).</summary>
    internal static string Sources(string extension) => string.Concat(
        Directory.EnumerateFiles(Path.Combine(Root(), "src", "KosGovernor"), "*" + extension, SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
            .OrderBy(f => f, StringComparer.Ordinal).Select(File.ReadAllText));

    static string[] Baseline(string name) =>
        File.ReadAllLines(Path.Combine(Root(), "tests", "KosGovernor.App.Tests", "Baseline", name + ".txt")).Where(l => l.Length > 0).ToArray();

    static readonly Dictionary<string, Func<string, string>> Patterns = new()
    {
        ["command"] = n => @"Command=""\{Binding (?:[A-Za-z]+\.)*" + n + @"\b",
        ["handler"] = n => @"\b[A-Z][A-Za-z]*=""" + n + @"""",
        ["binding"] = n => @"\{Binding (?:Path=)?" + Regex.Escape(n) + @"(?![A-Za-z0-9_.])",
        ["text"] = n => @"Txt\." + n + @"\b",
    };

    [Theory]
    [InlineData("command", "commands", 42)]
    [InlineData("handler", "handlers", 24)]
    [InlineData("binding", "bindings", 276)]
    [InlineData("text", "texts", 693)]
    public void What_the_views_bound_and_said_before_the_redesign_is_still_there_or_listed_with_where_it_went(string kind, string file, int count)
    {
        var names = Baseline(file);
        Assert.Equal(count, names.Length); // the baseline itself is not edited
        var source = kind == "text" ? Sources(".xaml") + Sources(".cs") : Sources(".xaml");
        var missing = names.Where(n => !Gone.ContainsKey(kind + ":" + n) && !Regex.IsMatch(source, Patterns[kind](n))).ToArray();
        Assert.True(missing.Length == 0, $"Gone without a line in Gone ({kind}): {string.Join(", ", missing)}");
        var back = names.Where(n => Gone.ContainsKey(kind + ":" + n) && Regex.IsMatch(source, Patterns[kind](n))).ToArray();
        Assert.True(back.Length == 0, $"Listed in Gone but still there ({kind}): {string.Join(", ", back)}");
    }

    [Fact]
    public void Every_line_of_Gone_names_something_of_the_baseline_and_says_where_it_went()
    {
        var known = new[] { ("command", "commands"), ("handler", "handlers"), ("binding", "bindings"), ("text", "texts") }
            .SelectMany(k => Baseline(k.Item2).Select(n => k.Item1 + ":" + n)).ToHashSet();
        Assert.All(Gone, g => { Assert.Contains(g.Key, known); Assert.True(g.Value.Length >= 10, g.Key); });
    }
}
