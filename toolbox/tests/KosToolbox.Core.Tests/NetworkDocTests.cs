using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>docs/network.md lists every host the KOS programs and image scripts can contact: a host in the source that is not in the page fails the test.</summary>
public class NetworkDocTests
{
    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));

    static IEnumerable<string> Sources()
    {
        foreach (var root in new[] { "toolbox/src", "governor/src", "shell", "installer", "image", "scripts", "manifests", "phone" })
        {
            var dir = Path.Combine(Repo(), root.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(dir)) continue;
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(Repo(), f).Replace('\\', '/');
                if (!new[] { ".cs", ".ps1", ".cmd", ".bat", ".iss", ".json", ".cpp", ".h", ".py", ".vbs", ".xaml", ".kt", ".kts" }.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)) continue;
                if (Regex.IsMatch(rel, @"(^|/)(obj|bin|publish|build|\.gradle)/") || rel.Contains("/ProgramData/TheKOS/tools/") || rel.EndsWith("dependencies.json") || rel.EndsWith("kos-expected.json")) continue;
                yield return f;
            }
        }
    }

    [Fact]
    public void EveryHostInTheSourcesIsListedInTheNetworkPage()
    {
        var doc = File.ReadAllText(Path.Combine(Repo(), "docs", "network.md"));
        var missing = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Sources())
            foreach (Match m in Regex.Matches(File.ReadAllText(f), @"https?://([A-Za-z0-9][A-Za-z0-9.\-]*[A-Za-z0-9])"))
                if (!doc.Contains(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) missing.Add($"{m.Groups[1].Value} ({Path.GetFileName(f)})");
        Assert.True(missing.Count == 0, "hosts that docs/network.md does not mention: " + string.Join("; ", missing));
    }
}
