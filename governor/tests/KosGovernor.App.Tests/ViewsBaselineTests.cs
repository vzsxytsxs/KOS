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
        // Navigation: the sidebar's sections and each section's tabs are in Nav; a page is shown by Nav.Page.
        ["binding:Sections"] = "Nav.Sections",
        ["binding:SelectedSection"] = "Nav.Section",
        ["binding:SelectedSection.Key"] = "Nav.Section.Key",
        ["binding:SelectedSection.Title"] = "Nav.Section.Title",
        ["binding:IsRules"] = "Nav.Page is Rules (Rules, tab Programs)",
        ["binding:IsMasks"] = "Nav.Page is Masks (Rules, tab CPU masks)",
        ["binding:IsGamemode"] = "Nav.Page is Gamemode (Gamemode, tab What it changes); its header shows on every tab of the section",
        ["binding:IsRtss"] = "Nav.Page is Rtss (Gamemode, tab Overlay)",
        ["binding:IsDirector"] = "Nav.Page is Director (Director, tab Now)",
        ["binding:IsReplay"] = "Nav.Page is Replay",
        ["binding:IsPanel"] = "Nav.Page is Panel",
        ["binding:IsGeneral"] = "Nav.Page is Settings",
        // Gamemode's three inner tabs (While it is on, When it turns on, When it turns off) are the section's tabs now.
        ["binding:ShowGamemodeActions"] = "the tab What it changes (Nav.Page is Gamemode)",
        ["binding:IsEnableTab"] = "the tab Programs shows both phases, each with its own card (EnableRows)",
        ["binding:IsDisableTab"] = "the tab Programs shows both phases, each with its own card (DisableRows)",
        ["binding:GamemodeRows"] = "EnableRows and DisableRows, one list per phase",
        ["binding:PhaseHint"] = "Txt.GcPhaseHintOn and Txt.GcPhaseHintOff, each under its phase's card",
        ["text:GvWhileOn"] = "the tab is named What it changes (Txt.GvTabChanges)",
        ["text:GvEngineStopped"] = "the engine's state is in the status bar, which says Txt.GvEngineStoppedBanner when it is stopped",
        // Processes: the column check boxes left Settings for a Columns button on each table (Menus.OpenColumns).
        ["binding:ProcessColumnOptions"] = "the Columns button of the process table: MainWindow.OnColumns passes Config.ProcessColumnOptions",
        ["binding:ThreadColumnOptions"] = "the Columns button of the thread table: ThreadsView.OnColumns passes Config.ThreadColumnOptions",
        ["text:GvProcessColumns"] = "the button on the process table says Columns (Txt.GvColumns)",
        ["text:GvThreadColumns"] = "the button on the thread table says Columns (Txt.GvColumns)",
        // Gamemode > Games: the card of the user's changes and the window of the whole list are one table in the tab (GamesView).
        ["command:ShowGameListCommand"] = "the list it opened in a window is the Games tab itself (GamesView)",
        ["binding:ShowGameListCommand"] = "the list it opened in a window is the Games tab itself (GamesView)",
        ["binding:GameListText"] = "the (i) beside the list's filters says it (GamesView sets Txt.GcGameListText as its tooltip)",
        ["binding:GameRows"] = "the user's changes are the list's rows under the Your changes filter (GamesView.Rows, IsMine)",
        ["text:GvShowList"] = "the list is the tab: no link opens it",
        ["text:GvShowListTip"] = "the list is the tab: no link opens it",
        ["text:GvGamesHeader"] = "the card it titled is the Games tab, named by Txt.PageGames",
        ["text:GvGameListTitle"] = "the window it titled is the Games tab, named by Txt.PageGames",
        ["text:GcKindGame"] = "a change's chip said it; its row says it in the Status column (Txt.GcGame)",
        ["text:GcKindNever"] = "a change's chip said it; its row says it in the Status column (Txt.GcNeverAGame)",
        ["text:GvRemoveFormat"] = "the X of a change's chip is Use the built-in list in the row's drawer and menu (Txt.GcUseBuiltIn)",
        // Stage D1: a row of What it changes is one line; its click opens the long text, which says all the short one said.
        ["text:GmCStatesShort"] = "the row is one line; its click opens Txt.GmCStatesHelp, which says it in full",
        ["text:GvGameCoresShort"] = "the row is one line; its click opens Txt.GvGameCoresHelp, which says it in full",
        ["text:GmEfficiencyShort"] = "the row is one line; its click opens Txt.GmEfficiencyHelp, which says it in full",
        ["text:GmRestrainShort"] = "the row is one line; its click opens Txt.GmRestrainHelp, which says it in full",
        ["text:GmUpdateShort"] = "the row is one line; its click opens Txt.GmUpdateHelp, which says it in full",
        ["text:GmSearchShort"] = "the row is one line; its click opens Txt.GmSearchHelp, which says it in full",
        ["text:GvPlanShort"] = "the row is one line; its click opens Txt.GvPlanHelp, which says it in full",
        ["text:GmCleanShort"] = "the row is one line; its click opens Txt.GmCleanHelp, which says it in full",
        ["text:GvPurgeShort"] = "the row is one line; its click opens Txt.GvPurgeHelp, which says it in full",
        ["text:GmDwmShort"] = "the row is one line; its click opens Txt.GmDwmHelp, which says it in full",
        ["text:GmTransparencyShort"] = "the row is one line; its click opens Txt.GmTransparencyHelp, which says it in full",
        ["text:GmAwakeShort"] = "the row is one line; its click opens Txt.GmAwakeHelp, which says it in full",
        ["text:GmAudioShort"] = "the row is one line; its click opens Txt.GmAudioHelp, which says it in full",
        ["text:GmWifiShort"] = "the row is one line; its click opens Txt.GmWifiHelp, which says it in full",
        ["text:GvTimerHeader"] = "the timer is a group like the others, titled by Txt.EngStTimer",
        ["text:GvRtssShort"] = "Overlay opens with no text; Txt.GvRtssHelp, behind the (i) of its first row, says it in full",
        ["text:GvKeepRtssShort"] = "the row is one line; its click opens Txt.GvKeepRtssHelp, and Txt.GvRtssHelp says KOS never installs RTSS",
        ["text:GvOsdShort"] = "the switch is one line; its tooltip, Txt.GvOsdHelp, says it in full",
        ["text:GvHotkey"] = "the key's row is in the card Shortcuts and says whose key it is: Txt.PanelGamemode",
        ["text:GvTurningOnHeader"] = "Options is three cards; the first is titled by Txt.GmGroupTurningOn",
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
