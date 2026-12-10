using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// "No function disappears" (Phase 18) for KOS Firewall, KOS Builder, the window they share and the first-boot assistant, checked
/// from the source: the lists in Baseline/apps-*.txt are what their views bound and said before the redesign (commands, event
/// handlers, binding paths, texts). Each entry is still there, or it is in <see cref="Gone"/> with where it went. An entry in
/// <see cref="Gone"/> that is still there fails too, so the list stays true.
/// </summary>
public sealed class AppsBaselineTests
{
    /// <summary>"kind:name" (kind = command, handler, binding or text) and where it went or why it is not needed.</summary>
    static readonly Dictionary<string, string> Gone = new()
    {
        // KOS Firewall: the six tabs are the side bar's entries, the details panel is the drawer.
        ["binding:Tabs"] = "the six tabs are the side bar's entries (FirewallPageViewModel.Entries, AppWindow's list)",
        ["command:SelectTabCommand"] = "the side bar's list sets the page's Selected (AppWindow: SelectedItem); the command stays for the page itself",
        ["binding:DataContext.SelectTabCommand"] = "the side bar's list sets the page's Selected (AppWindow: SelectedItem)",
        ["binding:ActualWidth"] = "the details panel a wide window had beside the list is the drawer, at any width",
        ["text:FwPickRow"] = "the details are a drawer a row opens: while it is closed nothing asks to pick a row",
        ["text:FwColPath"] = "Apps: the path left the row for the drawer, under Path (FwDetailPath); it is the row's tooltip too",
        ["text:FwCustomRules"] = "Rules is a side bar entry: its name is the list's title",
        ["text:FwKosSwitch"] = "the switch is at the side bar's foot, named by the page (AppWindow's Foot)",
        // KOS Builder
        ["command:ReadDisksCommand"] = "Partitions is the side bar's second entry: it reads the disks as it opens, as a page of the toolbox does",
        ["binding:ReadDisksCommand"] = "Partitions is the side bar's second entry: it reads the disks as it opens, as a page of the toolbox does",
        ["text:BuilderReadDisks"] = "the Read disks button is gone: Partitions reads the disks as its entry opens",
        ["text:BuilderPartitionsNote"] = "the note stood over the Partitions page inside the Build page; Partitions is a side bar entry of its own now",
        ["binding:Partitions"] = "Partitions is the side bar's second entry (BuilderPageViewModel.Entries), no longer a part of the Build page",
        ["binding:ProfileChoices"] = "the profile is segments: ProfileSegments.Items, made from ProfileChoices",
        ["binding:SelectedProfile"] = "the profile is segments: ProfileSegments.ChooseCommand sets SelectedProfile",
        ["binding:AntiCheatChoices"] = "anti-cheat is segments: AntiCheatSegments.Items, made from AntiCheatChoices",
        ["binding:SelectedAntiCheat"] = "anti-cheat is segments: AntiCheatSegments.ChooseCommand sets SelectedAntiCheat",
        ["binding:UtilmanChoices"] = "the accessibility button is segments: UtilmanSegments.Items, made from UtilmanChoices",
        ["binding:SelectedUtilman"] = "the accessibility button is segments: UtilmanSegments.ChooseCommand sets SelectedUtilman",
    };

    /// <summary>The repository's folder (the tests read the views' source).</summary>
    internal static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "toolbox", "src", "KosFirewall"))) return dir.FullName;
        throw new DirectoryNotFoundException("toolbox/src/KosFirewall was not found above " + AppContext.BaseDirectory);
    }

    internal static string Read(string file) => File.ReadAllText(Path.Combine(Root(), file.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>The source of the three apps' views and view models: the two apps' folders, the window they share, the assistant.</summary>
    static IEnumerable<string> Files()
    {
        string[] single =
        [
            "toolbox/src/KosToolbox/Views/AppWindow.xaml", "toolbox/src/KosToolbox/Views/AppWindow.xaml.cs", "toolbox/src/KosToolbox/ViewModels/AppWindowViewModel.cs",
            "toolbox/src/KosToolbox/Views/FirstBootWindow.xaml", "toolbox/src/KosToolbox/Views/FirstBootWindow.xaml.cs", "toolbox/src/KosToolbox/ViewModels/FirstBootViewModel.cs",
        ];
        var sep = Path.DirectorySeparatorChar;
        return single.Select(f => Path.Combine(Root(), f.Replace('/', sep)))
            .Concat(new[] { Path.Combine("toolbox", "src", "KosFirewall"), Path.Combine("builder", "src", "KosBuilder") }
                .SelectMany(d => Directory.EnumerateFiles(Path.Combine(Root(), d), "*", SearchOption.AllDirectories))
                .Where(f => (f.EndsWith(".xaml") || f.EndsWith(".cs")) && !f.Contains(sep + "obj" + sep) && !f.Contains(sep + "bin" + sep)));
    }

    internal static string Sources(string extension) => string.Concat(Files().Where(f => f.EndsWith(extension)).OrderBy(f => f, StringComparer.Ordinal).Select(File.ReadAllText));

    static string[] Baseline(string name) =>
        File.ReadAllLines(Path.Combine(Root(), "toolbox", "tests", "KosToolbox.App.Tests", "Baseline", "apps-" + name + ".txt")).Where(l => l.Length > 0).ToArray();

    static readonly Dictionary<string, Func<string, string>> Patterns = new()
    {
        ["command"] = n => @"Command=""\{Binding (?:[A-Za-z]+\.)*" + n + @"\b",
        ["handler"] = n => @"\b[A-Z][A-Za-z]*=""" + n + @"""",
        ["binding"] = n => @"\{Binding (?:Path=)?" + Regex.Escape(n) + @"(?![A-Za-z0-9_.])",
        ["text"] = n => @"Txt\." + n + @"\b",
    };

    [Theory]
    [InlineData("command", "commands", 30)]
    [InlineData("handler", "handlers", 3)]
    [InlineData("binding", "bindings", 163)]
    [InlineData("text", "texts", 247)]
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
