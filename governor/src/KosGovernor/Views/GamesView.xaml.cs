using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using KosGovernor.Core;
using KosGovernor.ViewModels;
using KosToolbox.Core.Settings;
using KosToolbox.Wpf;

namespace KosGovernor.Views;

/// <summary>A row of the automatic gamemode game list.</summary>
public sealed record GameListRow(string Program, string Game, string Status, string Source, bool IsGame, bool IsMine, string Profile = "", bool FromSteam = false)
{
    /// <summary>A game with a program: its page in KOS Toolbox › Games can be opened.</summary>
    public bool HasPage => IsGame && Program.Length > 0;
}

/// <summary>
/// Gamemode › Games (it was a window): the full list for automatic gamemode (the built-in one with the user's changes), with search by
/// program or game name, filters and the same Gamemode menu as the process list to change a row. The chosen row shows in a drawer
/// that holds what its right-click menu does, and the program's Windows settings; Windows settings for every program is a page
/// inside this one (<see cref="GameSettingsView"/>). The list is read when the tab shows, never while it is hidden.
/// </summary>
public partial class GamesView : UserControl
{
    static readonly ColumnDef[] Defs =
    {
        new("Program", Txt.FwColProgram, 240, "Program", Center: false),
        new("Game", Txt.GcGame, 220, "Game", Center: false, Fill: true),
        new("Profile", Txt.GameColumnProfile, 120, "Profile", Center: false),
        new("Status", Txt.ColStatus, 110, "Status"),
        new("Source", Txt.ColSource, 100, "Source"),
        new("Games", "", 170, "Program", Center: false, TemplateKey: "GamesLinkCell"), // fits "Configurações em Jogos"
    };

    /// <summary>The tab's view (one, built the first time the tab shows) and a wish for its Windows settings page made before it showed.</summary>
    static GamesView? _live;
    static bool _wantWindows;

    readonly MainViewModel _main;
    readonly GridColumns _columns;
    readonly PanelOption _game, _never;
    List<GameListRow> _rows = new();
    ICollectionView? _view;
    string _sort = "Program";
    bool _ascending = true;
    /// <summary>The config changed since the list was read (true at first: it is read when the tab shows).</summary>
    bool _stale = true;
    /// <summary>The rows are being built again: the selection that goes and comes back is not the user's.</summary>
    bool _loading;
    /// <summary>The Steam games read when the user asked (null = not asked yet).</summary>
    List<SteamSuggestion>? _steam;
    GameSettingsView? _windows;

    public GamesView(MainViewModel main)
    {
        InitializeComponent();
        _main = main;
        _live = this;
        DataContext = main.Config; // Add game and Windows settings are the tab's commands
        _columns = new GridColumns(List, Defs, Sort);
        SteamButton.Content = Steam.Content = Txt.SteamSuggest;
        var builtIn = GameList.BuiltIn;
        Info.ToolTip = Txt.GcGameListText(builtIn.Count(g => !g.IsBlacklisted), builtIn.Count(g => g.IsBlacklisted));
        System.Windows.Automation.AutomationProperties.SetHelpText(Info, (string)Info.ToolTip);
        GameOption.DataContext = _game = new PanelOption(Txt.GcGame, new RelayCommand(() => SetGame(true)));
        NeverOption.DataContext = _never = new PanelOption(Txt.GcNeverAGame, new RelayCommand(() => SetGame(false)));
        _main.Config.Changed += OnConfigChanged;
        _main.Nav.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Nav.Page) && _main.Nav.Page != "GmGames") CloseWindows(); };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) return;
            if (_stale) Load();
            if (_wantWindows) OpenWindows();
        };
    }

    /// <summary>Gamemode › Games with the Windows settings page open (the tab's button, and "All programs" of a process's menu).</summary>
    public static void ShowWindowsSettings(MainViewModel main)
    {
        _wantWindows = true;
        main.Nav.Show("GmGames");               // a tab that was hidden opens the page as it shows
        if (_wantWindows) _live?.OpenWindows(); // it was showing already
    }

    void OnConfigChanged()
    {
        if (IsVisible) Load();
        else _stale = true; // hidden: read when it shows again, not at every save made elsewhere
    }

    /// <summary>The list's rows: the built-in list with the user's changes, then the Steam games it doesn't know by name.</summary>
    internal static List<GameListRow> Rows(GovernorConfig config, IReadOnlyList<SteamSuggestion>? steam)
    {
        var builtIn = GameList.BuiltIn.ToDictionary(g => GameList.Key(g.Name), StringComparer.OrdinalIgnoreCase);
        var auto = config.AutoGamemode;
        var list = new GameList(auto.Games);
        var inSteam = steam is null ? null : new HashSet<string>(steam.Where(s => s.Program is not null).Select(s => GameList.Key(s.Program!)), StringComparer.OrdinalIgnoreCase);
        var rows = list.Entries.Select(e =>
        {
            var mine = list.IsUserEntry(e.Name);
            var source = !mine ? Txt.GcSourceBuiltIn : builtIn.ContainsKey(GameList.Key(e.Name)) ? Txt.GcSourceChanged : Txt.GcSourceAdded;
            var own = auto.SettingsFor(e.Name);
            var profile = own is null ? "" : Txt.GameProfileCell(own.Profile, own.HasExtras);
            return new GameListRow(GameList.Key(e.Name) + ".exe", e.DisplayName ?? "", e.IsBlacklisted ? Txt.GcNeverAGame : Txt.GcGame, source, !e.IsBlacklisted, mine, profile,
                inSteam?.Contains(GameList.Key(e.Name)) == true);
        }).ToList();
        // Steam games the list doesn't know by name: shown so they can be added with their program name
        foreach (var s in steam?.Where(s => s.Program is null) ?? [])
            rows.Add(new GameListRow("", s.Game.Name, Txt.SteamStatusUnknown, "Steam", false, false, "", true));
        return rows;
    }

    /// <summary>Whether a row shows under the chosen filter and the search (a Steam game the list doesn't know shows only under Steam).</summary>
    internal static bool Shows(GameListRow r, bool games, bool never, bool mine, bool steam, string search)
    {
        if (games && !r.IsGame || never && r.IsGame || mine && !r.IsMine || steam && !r.FromSteam) return false;
        if (r.FromSteam && r.Program.Length == 0 && !steam) return false;
        var q = search.Trim();
        return q.Length == 0 || r.Program.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Game.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The row that was chosen, among rows built again: the same program, or the same game for a Steam game with no program yet.</summary>
    internal static GameListRow? Again(IEnumerable<GameListRow> rows, GameListRow? was) => was is null ? null
        : rows.FirstOrDefault(r => was.Program.Length > 0 ? r.Program.Equals(was.Program, StringComparison.OrdinalIgnoreCase) : r.Program.Length == 0 && r.Game == was.Game);

    /// <summary>The program's entries among Windows' (one per folder Windows has a setting for), by file name.</summary>
    internal static List<GameWindowsSettings> OfProgram(IEnumerable<GameWindowsSettings> all, string program) =>
        all.Where(s => Path.GetFileName(s.Path).Equals(program, StringComparison.OrdinalIgnoreCase)).ToList();

    void Load()
    {
        _stale = false;
        var was = Chosen;
        _loading = true;
        try
        {
            _rows = Rows(_main.Config.Config, _steam);
            _view = CollectionViewSource.GetDefaultView(_rows);
            _view.Filter = o => o is GameListRow r && Shows(r, Games.IsChecked == true, Never.IsChecked == true, Mine.IsChecked == true, Steam.IsChecked == true, Search.Text);
            List.ItemsSource = _view;
            Sort(_sort, keep: true);
            // Every change made here is a save, and every save builds the rows again: the chosen row stays chosen and in sight.
            if (Again(_rows, was) is { } row && _view.Contains(row))
            {
                List.SelectedItem = row;
                List.ScrollIntoView(row);
            }
        }
        finally { _loading = false; }
        Fill();
    }

    void Sort(string column) => Sort(column, keep: false);

    void Sort(string column, bool keep)
    {
        if (!keep) _ascending = column != _sort || !_ascending;
        _sort = column;
        if (_view is null) return;
        using (_view.DeferRefresh())
        {
            _view.SortDescriptions.Clear();
            _view.SortDescriptions.Add(new SortDescription(column, _ascending ? ListSortDirection.Ascending : ListSortDirection.Descending));
            if (column != "Program") _view.SortDescriptions.Add(new SortDescription("Program", ListSortDirection.Ascending));
        }
        _columns.Show(Array.Empty<string>(), _sort, _ascending);
        UpdateStatus();
    }

    void OnSearch(object sender, TextChangedEventArgs e) => Refresh();
    void OnFilter(object sender, RoutedEventArgs e) => Refresh();

    void Refresh()
    {
        if (_view is null) return;
        _view.Refresh();
        UpdateStatus();
    }

    void UpdateStatus()
    {
        var shown = _view?.Cast<object>().Count() ?? 0;
        Status.Text = Txt.GcGameListStatus(shown, _rows.Count, _rows.Count(r => r.IsGame), _rows.Count(r => !r.IsGame), _rows.Count(r => r.IsMine));
    }

    // ---------- the chosen row's drawer ----------

    GameListRow? Chosen => List.SelectedItem as GameListRow;

    void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) Fill();
    }

    void OnCloseDrawer(object sender, RoutedEventArgs e) => List.UnselectAll();

    /// <summary>
    /// Shows the chosen row in the drawer, or closes it. It only reads (the config, and Windows for the program's three settings):
    /// choosing a row, or the rows being built again, changes nothing.
    /// </summary>
    void Fill()
    {
        var row = Chosen;
        Motion.SetRevealWhen(Drawer, row is not null);
        if (row is null) return;
        var named = row.Program.Length > 0;
        DrawerTitle.Text = named ? row.Program : row.Game;
        DrawerSub.Text = named ? row.Game : row.Status;
        Named.Visibility = named ? Visibility.Visible : Visibility.Collapsed;
        AddAs.Visibility = named ? Visibility.Collapsed : Visibility.Visible;
        if (!named) return;
        var auto = _main.Config.Config.AutoGamemode;
        var list = new GameList(auto.Games);
        var entry = list.Find(row.Program);
        _game.IsSelected = entry is { IsBlacklisted: false };
        _never.IsSelected = entry is { IsBlacklisted: true };
        BuiltIn.IsEnabled = list.IsUserEntry(row.Program);
        ProfileName.Text = auto.SettingsFor(row.Program)?.Profile ?? Txt.GameActiveProfile;
        ProfileButton.ContextMenu = new ContextMenu { ItemsSource = ProfileItems(row.Program) };
        InGames.Visibility = row.HasPage ? Visibility.Visible : Visibility.Collapsed;
        Clear.IsEnabled = auto.SettingsFor(row.Program) is not null;
        // No setting in any folder yet: the program by its name alone, where the network priority can be set (the others need its file: the Windows settings page adds it).
        var found = new List<GameWindowsSettings>();
        try
        {
            found = OfProgram(GameSettings.List(), row.Program);
            if (found.Count == 0) found.Add(GameSettings.Read(row.Program));
        }
        catch (Exception ex) { _main.Report(Txt.GcGsUnreadable(ex.Message), true); }
        Windows.ItemsSource = found.Select(s => new GameSettingsRow(s, Change)).ToList();
    }

    GameWindowsSettings? Change(GameSettingsRow row, GameSetting what, bool on)
    {
        var (now, error) = GameSettingsView.Apply(row.FullPath, what, on);
        _main.Report(error ?? GameSettingsView.Done(row.FullPath, what, on), error is not null);
        return now;
    }

    void SetGame(bool? game)
    {
        if (Chosen is { Program.Length: > 0 } row) _main.Config.SetGame(row.Program, game);
    }

    void OnBuiltIn(object sender, RoutedEventArgs e) => SetGame(null);

    void OnClear(object sender, RoutedEventArgs e)
    {
        if (Chosen is { Program.Length: > 0 } row) ClearSettings(row.Program);
    }

    void OnDrawerInGames(object sender, RoutedEventArgs e)
    {
        if (Chosen is { HasPage: true } row) OpenInGames(row.Program);
    }

    void OnAddAs(object sender, RoutedEventArgs e)
    {
        if (Chosen is { Program.Length: 0 } row) AddAsGame(row);
    }

    /// <summary>A Steam game the list doesn't know: Steam's files don't name its program, so the user does.</summary>
    void AddAsGame(GameListRow row)
    {
        var (ok, exe) = Dialog.Prompt(Txt.SteamAddAs, Txt.SteamAskProgram(row.Game), "", n => Validation.GameNameProblem(n));
        if (ok) _main.Config.SetGame(exe, true);
    }

    /// <summary>The profile the game uses: the Governor's (process rules, cores, timer, power plan); everything else is on its page in the Toolbox.</summary>
    List<MenuItem> ProfileItems(string program)
    {
        var config = _main.Config.Config;
        var current = config.AutoGamemode.SettingsFor(program)?.Profile;
        var items = new List<MenuItem>();
        foreach (var (name, header) in new[] { ((string?)null, Txt.GameActiveProfile) }.Concat(config.Profiles.Select(p => ((string?)p.Name, p.Name))))
        {
            var item = new MenuItem { Header = header, IsCheckable = true, IsChecked = current == name };
            item.Click += (_, _) => _main.Config.SetGameProfile(program, name);
            items.Add(item);
        }
        return items;
    }

    void ClearSettings(string program) => _main.Config.SetGameSettings(new PerGameSettings { Name = program });

    void OnMenu(object sender, ContextMenuEventArgs e)
    {
        if (Chosen is not { } row) { e.Handled = true; return; }
        var menu = new ContextMenu();
        if (row.Program.Length == 0)
        {
            var add = new MenuItem { Header = Txt.SteamAddAs };
            add.Click += (_, _) => AddAsGame(row);
            menu.Items.Add(add);
            List.ContextMenu = menu;
            return;
        }
        foreach (var item in Menus.GameItems(_main, row.Program, _main.Config.Config)) menu.Items.Add(item);
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = Txt.GameColumnProfile, ItemsSource = ProfileItems(row.Program) });
        var edit = new MenuItem { Header = Txt.GameSettingsMenu, IsEnabled = row.HasPage };
        edit.Click += (_, _) => OpenInGames(row.Program);
        menu.Items.Add(edit);
        var clear = new MenuItem { Header = Txt.GameSettingsClear, IsEnabled = _main.Config.Config.AutoGamemode.SettingsFor(row.Program) is not null };
        clear.Click += (_, _) => ClearSettings(row.Program);
        menu.Items.Add(clear);
        List.ContextMenu = menu;
    }

    void OnOpenInGames(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is GameListRow { HasPage: true } row) OpenInGames(row.Program);
    }

    /// <summary>The game's page in KOS Toolbox › Games (started with it; a Toolbox already open comes to the front as it is).</summary>
    void OpenInGames(string program)
    {
        try { KosToolbox.Core.Execution.KosApps.Start("toolbox", "KosToolbox.exe", "--game", GameList.Key(program)); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { _main.Report(ex.Message, true); }
    }

    /// <summary>Reads Steam's library files (only now, on the click) and shows its installed games against the list.</summary>
    async void OnSteam(object sender, RoutedEventArgs e)
    {
        SteamButton.IsEnabled = false;
        try
        {
            var games = _main.Config.Config.AutoGamemode.Games;
            var found = await Task.Run(() => SteamLibrary.SteamPath() is { } path ? SteamLibrary.Suggest(SteamLibrary.Installed(path), new GameList(games)) : null);
            if (found is null) { Status.Text = Txt.SteamNotFound; return; }
            _steam = found;
            Steam.Visibility = Visibility.Visible;
            Load();
            Steam.IsChecked = true;
            Status.Text = Txt.SteamFound(found.Count, found.Count(s => s.InList), found.Count(s => s.Program is not null));
        }
        finally { SteamButton.IsEnabled = true; }
    }

    // ---------- Windows settings for games: a page inside this one ----------

    /// <summary>Opens the page, with its list read again each time.</summary>
    void OpenWindows()
    {
        _wantWindows = false;
        WindowsHost.Content = _windows = new GameSettingsView(CloseWindows);
        WindowsHost.Visibility = Visibility.Visible;
        Body.Visibility = Visibility.Collapsed;
    }

    void CloseWindows()
    {
        if (_windows is null) return;
        _windows = null;
        WindowsHost.Content = null;
        WindowsHost.Visibility = Visibility.Collapsed;
        Body.Visibility = Visibility.Visible;
        Fill(); // the chosen program's settings may have been changed on that page
    }

    /// <summary>Esc: the Windows settings page goes back to the list; else the drawer closes. False = there was nothing to leave.</summary>
    public bool Back()
    {
        if (_windows is not null) { CloseWindows(); return true; }
        if (Chosen is null) return false;
        List.UnselectAll();
        return true;
    }
}
