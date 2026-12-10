using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using KosGovernor.Core;
using KosGovernor.ViewModels;
using KosGovernor.Views;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.App.Tests;

/// <summary>
/// Gamemode › Games (Phase 18 item 4): the game list is the tab's table (it was a window), the chosen row shows in a drawer, and
/// Windows settings for games is a page inside the tab (it was a window). What builds the rows, filters them and finds the chosen
/// row again runs here on a config made in the test; a switch of the drawer runs on a real check box with a stand-in for Windows.
/// The view itself is read from its source: building it needs the app's resources and the real config.
/// </summary>
public sealed class GamesPageTests
{
    static string View(string name) => ProcessesPageTests.View(name);
    static string Between(string text, string from, string to) => ProcessesPageTests.Between(text, from, to);

    static GameListRow Row(string program, string game = "", bool isGame = true, bool mine = false, bool steam = false) =>
        new(program, game, "", "", isGame, mine, "", steam);

    [Fact]
    public void The_rows_are_the_built_in_list_with_the_user_s_changes_and_the_Steam_games_it_does_not_know()
    {
        var builtIn = GameList.BuiltIn.First(g => !g.IsBlacklisted);
        var other = GameList.BuiltIn.First(g => !g.IsBlacklisted && g != builtIn);
        var config = new GovernorConfig();
        config.AutoGamemode.Games.Add(new GameEntry("mygame", "My game", false));
        config.AutoGamemode.Games.Add(builtIn with { IsBlacklisted = true });
        config.AutoGamemode.SetProfile("mygame", "Profile 2");
        var steam = new[] { new SteamSuggestion(new SteamGame(1, "Known", "known"), other.Name + ".exe", true), new SteamSuggestion(new SteamGame(2, "Unknown game", "unknown"), null, false) };

        var rows = GamesView.Rows(config, steam);

        Assert.Equal(GameList.BuiltIn.Select(g => GameList.Key(g.Name)).Distinct(StringComparer.OrdinalIgnoreCase).Count() + 2, rows.Count);
        var mine = Assert.Single(rows, r => r.Program == "mygame.exe");
        Assert.Equal(("My game", true, true, Txt.GcSourceAdded, Txt.GcGame, "Profile 2", false), (mine.Game, mine.IsGame, mine.IsMine, mine.Source, mine.Status, mine.Profile, mine.FromSteam));
        var changed = Assert.Single(rows, r => r.Program == GameList.Key(builtIn.Name) + ".exe");
        Assert.Equal((false, true, Txt.GcSourceChanged, Txt.GcNeverAGame, false), (changed.IsGame, changed.IsMine, changed.Source, changed.Status, changed.HasPage));
        var untouched = Assert.Single(rows, r => r.Program == GameList.Key(other.Name) + ".exe");
        Assert.Equal((true, false, Txt.GcSourceBuiltIn, "", true, true), (untouched.IsGame, untouched.IsMine, untouched.Source, untouched.Profile, untouched.FromSteam, untouched.HasPage));
        // A Steam game the list doesn't know has no program yet: the last row, by its game name.
        Assert.Equal(new GameListRow("", "Unknown game", Txt.SteamStatusUnknown, "Steam", false, false, "", true), rows[^1]);
        Assert.False(rows[^1].HasPage);
        // Steam not asked: no row is marked and none is added.
        var plain = GamesView.Rows(config, null);
        Assert.Equal(rows.Count - 1, plain.Count);
        Assert.DoesNotContain(plain, r => r.FromSteam);
    }

    [Fact]
    public void A_row_shows_under_its_filter_and_the_search()
    {
        var game = Row("cs2.exe", "Counter-Strike 2");
        var never = Row("steam.exe", "Steam", isGame: false, mine: true);
        var known = Row("dota2.exe", "Dota 2", steam: true);
        var unknown = Row("", "Unknown game", isGame: false, steam: true);
        bool Shows(GameListRow r, string filter = "", string search = "") =>
            GamesView.Shows(r, filter == "games", filter == "never", filter == "mine", filter == "steam", search);

        Assert.True(Shows(game) && Shows(never) && Shows(known));
        Assert.False(Shows(unknown));                               // a Steam game with no program: only under Steam
        Assert.True(Shows(unknown, "steam") && Shows(known, "steam"));
        Assert.False(Shows(game, "steam"));
        Assert.True(Shows(game, "games") && !Shows(never, "games"));
        Assert.True(Shows(never, "never") && !Shows(game, "never"));
        Assert.True(Shows(never, "mine") && !Shows(game, "mine"));
        Assert.True(Shows(game, search: " CS2 ") && Shows(game, search: "strike") && !Shows(game, search: "dota"));
        Assert.False(Shows(game, "never", "cs2"));                  // the filter and the search both count
    }

    [Fact]
    public void The_chosen_row_is_found_again_among_rows_built_again()
    {
        var rows = new[] { Row("cs2.exe", "Counter-Strike 2"), Row("", "Unknown game", steam: true), Row("", "Another", steam: true), Row("dota2.exe", "Dota 2") };
        Assert.Same(rows[0], GamesView.Again(rows, Row("CS2.exe", "an older name", isGame: false)));   // by its program, whatever else changed
        Assert.Same(rows[2], GamesView.Again(rows, Row("", "Another", steam: true)));                   // no program: by its game
        Assert.Null(GamesView.Again(rows, Row("gone.exe")));
        Assert.Null(GamesView.Again(rows, Row("", "cs2.exe")));
        Assert.Null(GamesView.Again(rows, null));
    }

    [Fact]
    public void The_drawer_s_Windows_settings_are_the_program_s_entries_by_file_name()
    {
        var all = new[]
        {
            new GameWindowsSettings(@"C:\Games\A\cs2.exe", true, true, false),
            new GameWindowsSettings(@"D:\Other\CS2.EXE", false, false, true),
            new GameWindowsSettings("dota2.exe", true, false, false),          // a network priority alone: by name, any folder
            new GameWindowsSettings(@"C:\Games\notcs2.exe", false, true, false),
        };
        Assert.Equal(new[] { all[0], all[1] }, GamesView.OfProgram(all, "cs2.exe"));
        Assert.Equal(new[] { all[2] }, GamesView.OfProgram(all, "Dota2.exe"));
        Assert.Empty(GamesView.OfProgram(all, "valorant.exe"));
    }

    [Fact]
    public void A_switch_of_the_drawer_writes_only_when_it_is_flipped_and_goes_back_when_Windows_refuses() => NavTests.OnSta(() =>
    {
        var calls = new List<string>();
        GameWindowsSettings? answer = null;
        GameSettingsRow NewRow(string path, bool dscp) => new(new GameWindowsSettings(path, dscp, false, false), (row, what, on) =>
        {
            calls.Add($"{Path.GetFileName(row.FullPath)} {what} {on}");
            return answer;
        });
        // The binding the drawer's switches have (the source check below holds the view to it).
        var box = new CheckBox();
        box.SetBinding(ToggleButton.IsCheckedProperty, new Binding("Dscp") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });

        // Choosing a row, another one, and the rows built again (every save does that): the box shows each, and nothing is written.
        void Choose(GameSettingsRow? shown)
        {
            box.DataContext = shown;
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);   // the binding follows the row on the loop
        }
        Choose(NewRow(@"C:\a\cs2.exe", false));
        Assert.False(box.IsChecked);
        Choose(NewRow(@"C:\b\dota2.exe", true));
        Assert.True(box.IsChecked);
        Choose(NewRow(@"C:\a\cs2.exe", false));
        Assert.False(box.IsChecked);
        Choose(null);
        var row = NewRow(@"C:\a\cs2.exe", false);
        Choose(row);
        Assert.Empty(calls);

        // Flipped, and Windows refuses (the stand-in answers null): one write, and the box is back off.
        box.IsChecked = true;
        Assert.Equal(new[] { "cs2.exe Dscp True" }, calls);
        Assert.False(row.Dscp);
        Assert.False(box.IsChecked);

        // Flipped, and Windows has it: the box stays on, with what Windows read back.
        answer = new GameWindowsSettings(@"C:\a\cs2.exe", true, false, false);
        box.IsChecked = true;
        Assert.Equal(2, calls.Count);
        Assert.True(row.Dscp);
        Assert.True(box.IsChecked);
    });

    [Fact]
    public void Showing_a_row_in_the_drawer_writes_nothing()
    {
        var xaml = View("GamesView.xaml");
        var drawer = Between(xaml, "<ContentControl x:Name=\"Drawer\"", "</ContentControl>");
        // The only two-way bindings are the three Windows switches (tested above on a real box): no list to choose from, no text to type.
        Assert.Equal(new[] { "Dscp", "Fse", "Gpu" }, Regex.Matches(drawer, @"IsChecked=""\{Binding (\w+), Mode=TwoWay, UpdateSourceTrigger=PropertyChanged\}""").Select(m => m.Groups[1].Value));
        Assert.Equal(new[] { "Folder", "FullPath", "Dscp", "HasFullPath", "Fse", "HasFullPath", "Gpu" }, Regex.Matches(drawer, @"\{Binding (\w+)").Select(m => m.Groups[1].Value));
        Assert.DoesNotContain("<ComboBox", xaml);
        Assert.DoesNotContain("<TextBox", drawer);
        Assert.DoesNotContain("Selected", drawer);
        // Everything else in it acts on a click.
        foreach (var click in new[] { "OnCloseDrawer", "OnAddAs", "OnDrawerInGames", "OnClear", "OnBuiltIn" }) Assert.Contains("Click=\"" + click + "\"", drawer);
        Assert.Contains("<Button x:Name=\"GameOption\" Style=\"{StaticResource OptionButton}\" />", drawer);
        Assert.Contains("<Button x:Name=\"NeverOption\" Style=\"{StaticResource OptionButton}\" />", drawer);
        Assert.Contains("<Button x:Name=\"ProfileButton\" DockPanel.Dock=\"Right\" Style=\"{StaticResource Small}\" v:ClickMenu.Open=\"True\"", drawer);

        // Fill (a row chosen, the rows built again, back from the Windows settings page) reads and shows: it calls nothing that saves.
        var code = View("GamesView.xaml.cs");
        var fill = Between(code, "    void Fill()", "    GameWindowsSettings? Change(");
        foreach (var write in new[] { "_main.Config.Set", "SetGame(", "ClearSettings(", "GameSettingsView.Apply", "GameSettings.Set", ".Execute(" }) Assert.DoesNotContain(write, fill);
        Assert.Contains("found = OfProgram(GameSettings.List(), row.Program);", fill);
        Assert.Contains("if (found.Count == 0) found.Add(GameSettings.Read(row.Program));", fill);
        Assert.Contains("Windows.ItemsSource = found.Select(s => new GameSettingsRow(s, Change)).ToList();", fill);
        // The option buttons are filled from the config, never by the click itself: a save that fails leaves them as they were.
        Assert.Contains("_game.IsSelected = entry is { IsBlacklisted: false };", fill);
        Assert.Contains("_never.IsSelected = entry is { IsBlacklisted: true };", fill);
        Assert.Contains("BuiltIn.IsEnabled = list.IsUserEntry(row.Program);", fill);
        // What the drawer does is what the row's menu does.
        Assert.Contains("GameOption.DataContext = _game = new PanelOption(Txt.GcGame, new RelayCommand(() => SetGame(true)));", code);
        Assert.Contains("NeverOption.DataContext = _never = new PanelOption(Txt.GcNeverAGame, new RelayCommand(() => SetGame(false)));", code);
        Assert.Contains("void OnBuiltIn(object sender, RoutedEventArgs e) => SetGame(null);", code);
        Assert.Contains("if (Chosen is { Program.Length: > 0 } row) _main.Config.SetGame(row.Program, game);", code);
        Assert.Contains("ProfileButton.ContextMenu = new ContextMenu { ItemsSource = ProfileItems(row.Program) };", code);
        Assert.Contains("menu.Items.Add(new MenuItem { Header = Txt.GameColumnProfile, ItemsSource = ProfileItems(row.Program) });", code);
        Assert.Contains("item.Click += (_, _) => _main.Config.SetGameProfile(program, name);", code);
        Assert.Contains("foreach (var item in Menus.GameItems(_main, row.Program, _main.Config.Config)) menu.Items.Add(item);", code);
    }

    [Fact]
    public void The_list_is_read_when_the_tab_shows_and_keeps_its_chosen_row_over_a_save()
    {
        var code = View("GamesView.xaml.cs");
        // Built the first time the tab shows; read then, and after a save only if it shows (hidden: at its next showing).
        Assert.Contains("GamesHost.IsVisibleChanged += (_, _) => { if (GamesHost.IsVisible) GamesHost.Content ??= new GamesView(_vm); };", View("MainWindow.xaml.cs"));
        Assert.Contains("<ContentControl x:Name=\"GamesHost\" Focusable=\"False\" Visibility=\"{Binding Nav.Page, Converter={StaticResource IsPage}, ConverterParameter=GmGames}\" />", View("MainWindow.xaml"));
        Assert.Contains("bool _stale = true;", code);
        Assert.Contains("            if (_stale) Load();", code);
        var changed = Between(code, "    void OnConfigChanged()", "    /// <summary>The list's rows");
        Assert.Contains("if (IsVisible) Load();", changed);
        Assert.Contains("else _stale = true;", changed);
        Assert.Contains("_main.Config.Changed += OnConfigChanged;", code);
        var model = ProcessesPageTests.Model("ConfigViewModel.cs");
        Assert.Contains("        ColumnsChanged?.Invoke();\r\n        Changed?.Invoke();", Between(model, "    void RaiseAll()", "    /// <summary>Rereads the file"));
        Assert.DoesNotContain("Timer", code);

        var load = Between(code, "    void Load()", "    void Sort(string column) =>");
        Assert.Contains("_stale = false;", load);
        Assert.Contains("var was = Chosen;", load);
        Assert.Contains("_rows = Rows(_main.Config.Config, _steam);", load);
        Assert.Contains("_view.Filter = o => o is GameListRow r && Shows(r, Games.IsChecked == true, Never.IsChecked == true, Mine.IsChecked == true, Steam.IsChecked == true, Search.Text);", load);
        Assert.Contains("if (Again(_rows, was) is { } row && _view.Contains(row))", load);
        Assert.Contains("List.SelectedItem = row;", load);
        Assert.Contains("List.ScrollIntoView(row);", load);
        // The selection that goes and comes back while the rows are built is not shown as two changes: the drawer is filled once, after.
        Assert.Contains("if (!_loading) Fill();", code);
        Assert.Matches(@"finally \{ _loading = false; \}\s+Fill\(\);", load);
    }

    [Fact]
    public void The_tab_holds_what_the_card_and_the_two_windows_held()
    {
        var xaml = View("GamesView.xaml");
        Assert.StartsWith("<UserControl x:Class=\"KosGovernor.Views.GamesView\"", xaml);
        // The list window: its filters, Steam, the search, the status line, the table with its menu and the link to the game's page.
        foreach (var name in new[] { "All", "Games", "Never", "Mine", "Steam" }) Assert.Contains("<RadioButton x:Name=\"" + name + "\" Style=\"{StaticResource Tab}\"", xaml);
        Assert.Equal(5, Regex.Matches(xaml, "GroupName=\"GameFilter\"").Count);
        Assert.Contains("<Button x:Name=\"SteamButton\" Style=\"{StaticResource Small}\" Margin=\"6,0,0,0\" MinHeight=\"30\" Click=\"OnSteam\" />", xaml);
        Assert.Contains("<TextBox x:Name=\"Search\" Grid.Column=\"2\" Width=\"220\" Tag=\"{x:Static t:Txt.GvSearchProgramOrGame}\" MinHeight=\"30\" Margin=\"0,0,8,0\" TextChanged=\"OnSearch\" />", xaml);
        Assert.Contains("<TextBlock x:Name=\"Status\"", xaml);
        Assert.Contains("<ListView x:Name=\"List\" Style=\"{StaticResource GridList}\" SelectionMode=\"Single\" ContextMenuOpening=\"OnMenu\" SelectionChanged=\"OnSelected\"", xaml);
        Assert.Contains("Click=\"OnOpenInGames\"", xaml);
        // The card: Add game and Windows settings (its chips are the Your changes filter; its opening line is behind the (i)).
        Assert.Contains("Content=\"{x:Static t:Txt.GvAddGame}\" Command=\"{Binding AddGameCommand}\"", xaml);
        Assert.Contains("Content=\"{x:Static t:Txt.GvWindowsSettings}\" Command=\"{Binding ShowGameSettingsCommand}\"", xaml);
        var code = View("GamesView.xaml.cs");
        Assert.Contains("DataContext = main.Config;", code);
        Assert.Contains("Info.ToolTip = Txt.GcGameListText(builtIn.Count(g => !g.IsBlacklisted), builtIn.Count(g => g.IsBlacklisted));", code);

        // Windows settings for games: a page inside the tab, asked for by the tab's button and by a process's menu; built (and read) each time.
        Assert.Contains("ShowGameSettingsCommand = new RelayCommand(() => GamesView.ShowWindowsSettings(_main));", ProcessesPageTests.Model("ConfigViewModel.cs"));
        Assert.Contains("items.Add(Item(Txt.GcAllPrograms, () => GamesView.ShowWindowsSettings(vm)));", View("Menus.cs"));
        var show = Between(code, "    public static void ShowWindowsSettings(MainViewModel main)", "    void OnConfigChanged()");
        Assert.Matches(@"_wantWindows = true;\s+main\.Nav\.Show\(""GmGames""\);[^\n]*\s+if \(_wantWindows\) _live\?\.OpenWindows\(\);", show);
        Assert.Contains("            if (_wantWindows) OpenWindows();", code);
        Assert.Contains("WindowsHost.Content = _windows = new GameSettingsView(CloseWindows);", code);
        Assert.Contains("_main.Nav.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Nav.Page) && _main.Nav.Page != \"GmGames\") CloseWindows(); };", code);
        var nav = new Nav();
        nav.Show("GmGames");
        Assert.Equal(("Gamemode", "GmGames"), (nav.Section.Key, nav.Page));
        // Esc: the page goes back to the list, else the drawer closes; the window asks the view.
        var back = Between(code, "    public bool Back()", "\r\n}");
        Assert.Matches(@"if \(_windows is not null\) \{ CloseWindows\(\); return true; \}\s+if \(Chosen is null\) return false;\s+List\.UnselectAll\(\);\s+return true;", back);
        Assert.Contains("else if (e.Key == Key.Escape && _vm.ShowConfig && _vm.Nav.Page == \"GmGames\" && e.OriginalSource is not TextBox { Text.Length: > 0 } && GamesHost.Content is GamesView games && games.Back())", View("MainWindow.xaml.cs"));

        var page = View("GameSettingsView.xaml");
        var pageCode = View("GameSettingsView.xaml.cs");
        Assert.StartsWith("<UserControl x:Class=\"KosGovernor.Views.GameSettingsView\"", page);
        Assert.Contains("public partial class GameSettingsView : UserControl", pageCode);
        Assert.Contains("Content=\"{x:Static t:Txt.PageGames}\" Click=\"OnBack\"", page);
        Assert.Contains("Content=\"{x:Static t:Txt.GvAddProgramEllipsis}\" Click=\"OnAdd\"", page);
        Assert.Contains("Click=\"OnRemove\"", page);
        foreach (var cell in new[] { "Dscp", "Fse", "Gpu" }) Assert.Contains("<CheckBox IsChecked=\"{Binding " + cell + ", Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}\"", page);
        Assert.Contains("AutomationProperties.HelpText=\"{x:Static t:Txt.GvGsHelp}\"", page);   // the paragraph over the table is behind an (i)
        Assert.Contains("try { _rows = GameSettings.List().Select(s => new GameSettingsRow(s, Change)).ToList(); }", pageCode);
        Assert.DoesNotContain("<Window", page);
        Assert.DoesNotContain(" Show()", pageCode);
    }

    [Fact]
    public void A_setting_s_label_is_its_name_with_a_capital()
    {
        foreach (var what in Enum.GetValues<GameSetting>())
        {
            var name = GameSettingsView.Name(what);
            Assert.Equal(char.ToUpper(name[0]) + name[1..], GameSettingsView.Label(what));
        }
        Assert.Equal(GameSettingsView.Label(GameSetting.Dscp), GameSettingsView.DscpLabel);
        Assert.Equal(GameSettingsView.Label(GameSetting.FullscreenOptimizationsOff), GameSettingsView.FseLabel);
        Assert.Equal(GameSettingsView.Label(GameSetting.HighPerformanceGpu), GameSettingsView.GpuLabel);
        Assert.Equal(3, new[] { GameSettingsView.DscpLabel, GameSettingsView.FseLabel, GameSettingsView.GpuLabel }.Distinct().Count());
        Assert.Contains("Item(GameSettingsView.Label(what), () =>", View("Menus.cs"));
    }
}
