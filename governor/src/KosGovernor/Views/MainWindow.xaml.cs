using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KosGovernor.Core;
using KosGovernor.ViewModels;

namespace KosGovernor.Views;

public partial class MainWindow : Window
{
    static readonly ColumnDef[] Defs =
    {
        new("Name", Txt.ColName, 240, "DisplayName", Center: false, Fill: true, TemplateKey: "NameCell"),
        new("PID", "PID", 64, "PidText"),
        new("CPU %", "CPU %", 60, "CpuUseText"),
        new("Memory", Txt.GcMemory, 84, "MemUseText"),
        new("Director", Txt.EngDirSection, 150, "DirectorText", Center: false),
        new("GPU %", "GPU %", 60, "GpuText"),
        new("VRAM", "VRAM", 80, "VramText"),
        new("CPU Priority", "CPU", 86, "CpuText"),
        new("I/O Priority", "I/O", 70, "IoText"),
        new("Memory Priority", Txt.GcMemPriShort, 76, "MemText"),
        new("Threads", "Thrd", 52, "ThreadsText"),
        new("Status", Txt.ColStatus, 95, "StatusText"), // fits "Em execução" too
        new("Boost", "Boost", 54, "BoostText"),
        new("Eco", "Eco", 48, "EcoText"),
        new("Affinity", Txt.GcAffinity, 84, "AffinityText"),
        new("CPU Sets", "CpuSets", 84, "CpuSetsText"),
    };

    readonly MainViewModel _vm;
    readonly GridColumns _columns;
    ThreadsView? _threads;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = _vm = vm;
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        FocusRelease.Attach(this);
        // The 500 ms reading stops while the window is minimized or hidden, as the toolbox's periodic reads do.
        void Shown()
        {
            var visible = IsVisible && WindowState != WindowState.Minimized;
            _vm.OnShown(visible);
            _threads?.Pause(!visible);
        }
        StateChanged += (_, _) => Shown();
        IsVisibleChanged += (_, _) => Shown();
        _columns = new GridColumns(List, Defs, key => { _vm.Sort(key); ShowColumns(); });
        ShowColumns();
        _vm.Config.ColumnsChanged += ShowColumns;
        // The Threads page belongs to Processes: leaving the section closes it (and ends its reading).
        _vm.Nav.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Nav.Page) && _vm.ShowConfig) CloseThreads(); };
        Closed += (_, _) => CloseThreads();
        // Gamemode › Games is built the first time its tab shows (it reads the whole game list).
        GamesHost.IsVisibleChanged += (_, _) => { if (GamesHost.IsVisible) GamesHost.Content ??= new GamesView(_vm); };
        // The forms that were dialogs: the one on top shows in the drawer. Another section, another profile or closing the window cancels them.
        DrawerStack.Window.Changed += ShowDrawer;
        var profile = (_vm.Config.Config.ActiveProfile, _vm.Config.ProfileName);
        _vm.Nav.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Nav.Page)) DrawerStack.Window.CancelAll(); };
        _vm.Config.PropertyChanged += (_, e) =>
        {
            // Every save and every reload says the profile's name again: only another profile cancels.
            if (e.PropertyName != nameof(ConfigViewModel.ProfileName) || profile == (_vm.Config.Config.ActiveProfile, _vm.Config.ProfileName)) return;
            profile = (_vm.Config.Config.ActiveProfile, _vm.Config.ProfileName);
            DrawerStack.Window.CancelAll();
        };
        Closing += (_, _) => DrawerStack.Window.CancelAll();
        Closed += (_, _) => DrawerStack.Window.Changed -= ShowDrawer;
    }

    void ShowDrawer()
    {
        var form = DrawerStack.Window.Top;
        DrawerSlot.Content = form;
        DrawerLayer.Visibility = form is null ? Visibility.Collapsed : Visibility.Visible;
        // A form that takes the focus by itself does it when loaded; for the others, and when a covered form is back, the first field.
        if (form is not null) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => { if (!DrawerSlot.IsKeyboardFocusWithin) DrawerSlot.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); });
    }

    void ShowColumns()
    {
        var (column, ascending) = _vm.SortColumn;
        _columns.Show(_vm.Config.Config.General.HiddenProcessColumns, column, ascending);
    }

    IList<ProcessRow> Selected => List.SelectedItems.OfType<ProcessRow>().ToList();

    void OnMenu(object sender, ContextMenuEventArgs e)
    {
        var rows = Selected;
        if (rows.Count == 0) { e.Handled = true; return; }
        List.ContextMenu = Menus.ForProcesses(_vm, rows, OpenThreads);
    }

    void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Double-clicking the expand arrow doesn't open the threads.
        if (e.OriginalSource is DependencyObject d && FindParent<System.Windows.Controls.Primitives.ToggleButton>(d) is not null) return;
        if (List.SelectedItem is ProcessRow row) OpenThreads(row.Parent ?? row);
    }

    /// <summary>A process's threads take the place of the table and of the page's title (the page has its own, with the way back).</summary>
    void OpenThreads(ProcessRow row)
    {
        CloseThreads();
        ThreadsHost.Content = _threads = new ThreadsView(_vm, row, CloseThreads);
        ThreadsHost.Visibility = Visibility.Visible;
        ProcessesBody.Visibility = Header.Visibility = Visibility.Collapsed;
    }

    void CloseThreads()
    {
        if (_threads is null) return;
        _threads.Close();
        _threads = null;
        ThreadsHost.Content = null;
        ThreadsHost.Visibility = Visibility.Collapsed;
        ProcessesBody.Visibility = Visibility.Visible;
        Header.ClearValue(VisibilityProperty); // back to what its style says (Gamemode draws its own title)
    }

    // The details panel follows the list's selection; closing it unselects.
    void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => _vm.Panel.Show(Selected);
    void OnClosePanel(object sender, RoutedEventArgs e) => List.UnselectAll();
    void OnPanelThreads(object sender, RoutedEventArgs e) { if (_vm.Panel.Owner is { } row) OpenThreads(row); }

    // More: the right-click menu of the selected rows, opened from the drawer (what the drawer doesn't draw is there).
    void OnPanelMore(object sender, RoutedEventArgs e)
    {
        var rows = Selected;
        if (rows.Count == 0) return;
        var menu = Menus.ForProcesses(_vm, rows, OpenThreads);
        menu.PlacementTarget = (UIElement)sender;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    // The menu's Suspend > Apply now and Terminate > Apply now: the same call on the same processes, which asks before it acts.
    void OnPanelSuspend(object sender, RoutedEventArgs e) => _vm.ApplyNow(Menus.Owners(Selected), r => r.Action = RuleAction.Suspend);
    void OnPanelEnd(object sender, RoutedEventArgs e) => _vm.ApplyNow(Menus.Owners(Selected), r => r.Action = RuleAction.Terminate);

    // A tick is saved at once, as the check boxes of Settings were.
    void OnColumns(object sender, RoutedEventArgs e) => Menus.OpenColumns(ColumnsButton, _vm.Config.ProcessColumnOptions);

    static T? FindParent<T>(DependencyObject d) where T : DependencyObject
    {
        for (var p = d; p is not null; p = System.Windows.Media.VisualTreeHelper.GetParent(p))
            if (p is T t) return t;
        return null;
    }

    void OnProfileMenu(object sender, RoutedEventArgs e)
    {
        var config = _vm.Config;
        var menu = new ContextMenu { PlacementTarget = ProfileButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Top }; // the button sits at the bottom of the sidebar
        for (var i = 0; i < config.Config.Profiles.Count; i++)
        {
            var index = i;
            var item = new MenuItem { Header = config.Config.Profiles[i].Name, IsChecked = i == config.Config.ActiveProfile };
            item.Click += (_, _) => config.SwitchProfile(index);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        void Add(string header, Action action) { var item = new MenuItem { Header = header }; item.Click += (_, _) => action(); menu.Items.Add(item); }
        Add(Txt.GcNewProfileMenu, () => config.NewProfile(copy: false));
        Add(Txt.GcDuplicateMenu, () => config.NewProfile(copy: true));
        Add(Txt.GcRenameMenu, config.RenameProfile);
        Add(Txt.GcDelete, config.DeleteProfile);
        menu.IsOpen = true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // A form is open in the drawer: the page's keys do nothing. Esc goes to the form (it closes an open list first, then cancels).
        if (DrawerStack.Window.Top is not null) { base.OnPreviewKeyDown(e); return; }
        if (_vm.Config.CapturingHotkey)
        {
            _vm.Config.CaptureHotkey(Keyboard.Modifiers, e.Key == Key.System ? e.SystemKey : e.Key);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && !_vm.ShowConfig)
        {
            if (_threads is not null) _threads.FocusSearch();
            else { Search.Focus(); Search.SelectAll(); }
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _threads is not null && !_vm.ShowConfig && e.OriginalSource is not TextBox { Text.Length: > 0 })
        {
            CloseThreads();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _vm.ShowConfig && _vm.Nav.Page == "GmGames" && e.OriginalSource is not TextBox { Text.Length: > 0 } && GamesHost.Content is GamesView games && games.Back())
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && Search.IsKeyboardFocused && Search.Text.Length > 0)
        {
            Search.Clear();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _vm.Panel.IsOpen && !_vm.ShowConfig)
        {
            List.UnselectAll();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }
}
