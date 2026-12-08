using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using KosGovernor.Core;
using KosGovernor.ViewModels;
using KosToolbox.Core.Text;

namespace KosGovernor.Views;

/// <summary>A row of the automatic gamemode game list.</summary>
public sealed record GameListRow(string Program, string Game, string Status, string Source, bool IsGame, bool IsMine, string Profile = "", bool FromSteam = false)
{
    /// <summary>A game with a program: its page in KOS Toolbox › Games can be opened.</summary>
    public bool HasPage => IsGame && Program.Length > 0;
}

/// <summary>
/// Full list for automatic gamemode (the built-in one with the user's changes): search by program or game
/// name, filters and the same Gamemode menu as the process list to change a row.
/// </summary>
public partial class GameListWindow : Window
{
    static readonly ColumnDef[] Defs =
    {
        new("Program", Txt.FwColProgram, 300, "Program", Center: false),
        new("Game", Txt.GcGame, 280, "Game", Center: false, Fill: true),
        new("Profile", Txt.GameColumnProfile, 140, "Profile", Center: false),
        new("Status", Txt.ColStatus, 110, "Status"),
        new("Source", Txt.ColSource, 120, "Source"),
        new("Games", "", 150, "Program", Center: false, TemplateKey: "GamesLinkCell"),
    };

    readonly MainViewModel _main;
    readonly GridColumns _columns;
    List<GameListRow> _rows = new();
    ICollectionView? _view;
    string _sort = "Program";
    bool _ascending = true;
    /// <summary>The Steam games read when the user asked (null = not asked in this window).</summary>
    List<SteamSuggestion>? _steam;

    public GameListWindow(MainViewModel main)
    {
        InitializeComponent();
        _main = main;
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        _columns = new GridColumns(List, Defs, Sort);
        _main.Config.PropertyChanged += OnConfigChanged;
        Closed += (_, _) => _main.Config.PropertyChanged -= OnConfigChanged;
        SteamButton.Content = Steam.Content = Txt.SteamSuggest;
        Load();
        Loaded += (_, _) => Search.Focus();
    }

    void OnConfigChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConfigViewModel.GameRows)) Load();
    }

    void Load()
    {
        var builtIn = GameList.BuiltIn.ToDictionary(g => GameList.Key(g.Name), StringComparer.OrdinalIgnoreCase);
        var auto = _main.Config.Config.AutoGamemode;
        var list = new GameList(auto.Games);
        var steam = _steam is null ? null : new HashSet<string>(_steam.Where(s => s.Program is not null).Select(s => GameList.Key(s.Program!)), StringComparer.OrdinalIgnoreCase);
        _rows = list.Entries.Select(e =>
        {
            var mine = list.IsUserEntry(e.Name);
            var source = !mine ? Txt.GcSourceBuiltIn : builtIn.ContainsKey(GameList.Key(e.Name)) ? Txt.GcSourceChanged : Txt.GcSourceAdded;
            var own = auto.SettingsFor(e.Name);
            var profile = own is null ? "" : Txt.GameProfileCell(own.Profile, own.HasExtras);
            return new GameListRow(GameList.Key(e.Name) + ".exe", e.DisplayName ?? "", e.IsBlacklisted ? Txt.GcNeverAGame : Txt.GcGame, source, !e.IsBlacklisted, mine, profile,
                steam?.Contains(GameList.Key(e.Name)) == true);
        }).ToList();
        // Steam games the list doesn't know by name: shown so they can be added with their program name
        foreach (var s in _steam?.Where(s => s.Program is null) ?? [])
            _rows.Add(new GameListRow("", s.Game.Name, Txt.SteamStatusUnknown, "Steam", false, false, "", true));
        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.Filter = Visible;
        List.ItemsSource = _view;
        Sort(_sort, keep: true);
    }

    bool Visible(object o)
    {
        if (o is not GameListRow r) return false;
        if (Games.IsChecked == true && !r.IsGame || Never.IsChecked == true && r.IsGame || Mine.IsChecked == true && !r.IsMine || Steam.IsChecked == true && !r.FromSteam) return false;
        if (r.FromSteam && r.Program.Length == 0 && Steam.IsChecked != true) return false; // unknown Steam games only under Steam
        var q = Search.Text.Trim();
        return q.Length == 0 || r.Program.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Game.Contains(q, StringComparison.OrdinalIgnoreCase);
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

    void OnMenu(object sender, ContextMenuEventArgs e)
    {
        if (List.SelectedItem is not GameListRow row) { e.Handled = true; return; }
        var menu = new ContextMenu();
        if (row.Program.Length == 0)
        {
            // A Steam game the list doesn't know: Steam's files don't name its program, so the user does
            var add = new MenuItem { Header = Txt.SteamAddAs };
            add.Click += (_, _) =>
            {
                var (ok, exe) = Dialog.Prompt(Txt.SteamAddAs, Txt.SteamAskProgram(row.Game), "", n => Validation.GameNameProblem(n));
                if (ok) _main.Config.SetGame(exe, true);
            };
            menu.Items.Add(add);
            List.ContextMenu = menu;
            return;
        }
        foreach (var item in Menus.GameItems(_main, row.Program, _main.Config.Config)) menu.Items.Add(item);
        menu.Items.Add(new Separator());
        // The profile the game uses: the Governor's (process rules, cores, timer, power plan); everything else is on its page in the Toolbox
        var config = _main.Config.Config;
        var current = config.AutoGamemode.SettingsFor(row.Program)?.Profile;
        var profiles = new MenuItem { Header = Txt.GameColumnProfile };
        foreach (var (name, header) in new[] { ((string?)null, Txt.GameActiveProfile) }.Concat(config.Profiles.Select(p => ((string?)p.Name, p.Name))))
        {
            var item = new MenuItem { Header = header, IsCheckable = true, IsChecked = current == name };
            item.Click += (_, _) => _main.Config.SetGameProfile(row.Program, name);
            profiles.Items.Add(item);
        }
        menu.Items.Add(profiles);
        var edit = new MenuItem { Header = Txt.GameSettingsMenu, IsEnabled = row.HasPage };
        edit.Click += (_, _) => OpenInGames(row.Program);
        menu.Items.Add(edit);
        var clear = new MenuItem { Header = Txt.GameSettingsClear, IsEnabled = _main.Config.Config.AutoGamemode.SettingsFor(row.Program) is not null };
        clear.Click += (_, _) => _main.Config.SetGameSettings(new PerGameSettings { Name = row.Program });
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
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { _main.Report(ex.Message, true); }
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
}
