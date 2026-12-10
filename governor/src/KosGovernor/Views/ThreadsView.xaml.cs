using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using KosGovernor.Core;
using KosGovernor.ViewModels;

namespace KosGovernor.Views;

/// <summary>
/// Live threads of a process, with the same "Apply Now" / "Always" adjustments (+T rules): a page inside Processes (it was a window).
/// It reads at the window's interval only while it shows: <see cref="Close"/> ends it, <see cref="Pause"/> holds it while the window is hidden.
/// </summary>
public partial class ThreadsView : UserControl
{
    static readonly ColumnDef[] Defs =
    {
        new("TID", "TID", 64, "Tid"),
        new("Description", Txt.GcDescription, 260, "Description", Center: false, Fill: true),
        new("Priority", Txt.ColPriority, 100, "PriorityText"),
        new("Base", "Base", 50, "BaseText"),
        new("I/O", "I/O", 70, "IoText"),
        new("Memory", "Mem", 70, "MemText"),
        new("Ideal CPU", Txt.GcIdealCpu, 76, "IdealText"),
        new("Status", Txt.ColStatus, 95, "StatusText"), // fits "Em execução" too
        new("Boost", "Boost", 54, "BoostText"),
        new("Module", Txt.GcModule, 170, "Module", Center: false),
    };

    readonly MainViewModel _main;
    readonly int _pid;
    readonly long _create;
    readonly string _exe;
    readonly CpuTopology _topo = CpuTopology.Current;
    readonly ObservableCollection<ThreadRow> _rows = new();
    readonly Dictionary<int, ThreadRow> _byTid = new();
    readonly ListCollectionView _view;
    readonly GridColumns _columns;
    readonly DispatcherTimer _timer = new();
    ModuleMap _modules = new();
    readonly Action _back;
    bool _refreshing, _ended;
    string _message = "";

    public ThreadsView(MainViewModel main, ProcessRow owner, Action back)
    {
        InitializeComponent();
        _main = main;
        _back = back;
        _pid = owner.Pid;
        _create = owner.CreateTime;
        _exe = owner.Name;
        Heading.Text = $"›  {_exe} ({_pid})  ›  Threads";
        _view = (ListCollectionView)CollectionViewSource.GetDefaultView(_rows);
        _view.CustomSort = new ThreadComparer("TID", true);
        _view.Filter = o => o is ThreadRow r
            && (DescriptionSearch.Text.Length == 0 || r.Description.Contains(DescriptionSearch.Text, StringComparison.OrdinalIgnoreCase))
            && (ModuleSearch.Text.Length == 0 || r.Module.Contains(ModuleSearch.Text, StringComparison.OrdinalIgnoreCase));
        List.ItemsSource = _view;
        _columns = new GridColumns(List, Defs, Sort);
        ShowColumns();
        _main.Config.ColumnsChanged += ShowColumns;
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(Config.General.GuiIntervalMs, Validation.MinGuiMs, Validation.MaxGuiMs));
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
    }

    public GovernorConfig Config => _main.Config.Config;

    /// <summary>The page is left (back, another section, another process): no more reading, and the settings let go of it.</summary>
    public void Close()
    {
        _ended = true;
        _timer.Stop();
        _main.Config.ColumnsChanged -= ShowColumns;
    }

    /// <summary>The window is minimized or hidden: the reading waits, as the process list's does.</summary>
    public void Pause(bool paused)
    {
        if (_ended) return;
        if (paused) _timer.Stop(); else { _timer.Start(); _ = RefreshAsync(); }
    }

    public void FocusSearch() { DescriptionSearch.Focus(); DescriptionSearch.SelectAll(); }

    void OnBack(object sender, RoutedEventArgs e) => _back();

    // A tick is saved at once, as the check boxes of Settings were.
    void OnColumns(object sender, RoutedEventArgs e) => Menus.OpenColumns(ColumnsButton, _main.Config.ThreadColumnOptions);

    void ShowColumns()
    {
        var sort = (ThreadComparer)_view.CustomSort;
        _columns.Show(Config.General.HiddenThreadColumns, sort.Column, sort.Ascending);
    }

    void Sort(string column)
    {
        var current = (ThreadComparer)_view.CustomSort;
        _view.CustomSort = new ThreadComparer(column, current.Column != column || !current.Ascending);
        ShowColumns();
    }

    void OnSearch(object sender, TextChangedEventArgs e) => _view.Refresh();

    void OnMenu(object sender, ContextMenuEventArgs e)
    {
        var rows = List.SelectedItems.OfType<ThreadRow>().ToList();
        if (rows.Count == 0 || _ended) { e.Handled = true; return; }
        List.ContextMenu = Menus.ForThreads(this, rows);
    }

    sealed record Reading(ProcessEntry Process, List<(ThreadEntry Thread, ThreadDetails Details, string? Module)> Threads);

    async Task RefreshAsync()
    {
        if (_refreshing || _ended) return;
        _refreshing = true;
        try
        {
            var reading = await Task.Run(() =>
            {
                var p = Snapshot.Take().FirstOrDefault(x => x.Pid == _pid && x.CreateTime == _create);
                if (p is null) return null;
                var refreshed = false;
                var list = new List<(ThreadEntry, ThreadDetails, string?)>();
                foreach (var t in p.Threads)
                {
                    var d = ThreadControl.Read(t.Tid, _topo);
                    var module = d.StartAddress == IntPtr.Zero ? null : _modules.Find(d.StartAddress);
                    if (module is null && d.StartAddress != IntPtr.Zero && !refreshed)
                    {
                        refreshed = true;
                        _modules = ModuleMap.Read(_pid);
                        module = _modules.Find(d.StartAddress);
                    }
                    list.Add((t, d, module));
                }
                return new Reading(p, list);
            });
            if (reading is null)
            {
                _ended = true;
                _timer.Stop();
                Status.Text = Txt.GcProcessEnded;
                return;
            }
            var alive = new HashSet<int>();
            foreach (var (t, d, module) in reading.Threads)
            {
                alive.Add(t.Tid);
                if (_byTid.TryGetValue(t.Tid, out var row) && row.CreateTime != t.CreateTime) { _rows.Remove(row); row = null; }
                if (row is null) { row = new ThreadRow(t); _byTid[t.Tid] = row; _rows.Add(row); }
                row.Update(t, d, reading.Process.BasePriority, module);
            }
            foreach (var gone in _byTid.Values.Where(r => !alive.Contains(r.Tid)).ToList()) { _rows.Remove(gone); _byTid.Remove(gone.Tid); }
            Status.Text = $"Threads  {reading.Threads.Count}{(_message.Length > 0 ? "     " + _message : "")}";
        }
        catch (Exception ex) { Log.Error("Refreshing the thread list failed", ex); }
        finally { _refreshing = false; }
    }

    void Report(string message, bool error = false)
    {
        _message = message;
        if (error) Log.Warn($"{_exe} threads: {message}");
        Status.Text = $"Threads  {_rows.Count}     {message}";
    }

    // ---------- actions ----------

    public void ApplyNow(IList<ThreadRow> rows, Action<ThreadRule> set)
    {
        var rule = new ThreadRule();
        set(rule);
        if (rule.Action == RuleAction.Terminate && !Dialog.Confirm(Txt.GcTerminateThread, Txt.GcEndThreadsAsk(rows.Count, _exe), Txt.GcTerminate)) return;
        var affinity = ProcessControl.Read(_pid, false, _topo).Affinity ?? 0;
        var errors = new List<string>();
        foreach (var r in rows)
            errors.AddRange(ThreadControl.Apply(r.Tid, r.CreateTime, rule, affinity, Config.Masks, _topo).Select(e => $"{r.Tid}: {e}"));
        Report(errors.Count == 0 ? Txt.GcAppliedToThreads(rows.Count) : string.Join("; ", errors.Distinct()), errors.Count > 0);
        _ = RefreshAsync();
    }

    public void Resume(IList<ThreadRow> rows)
    {
        var errors = new List<string>();
        foreach (var r in rows)
        {
            try { ThreadControl.Resume(r.Tid); }
            catch (Exception ex) { errors.Add($"{r.Tid}: {ex.Message}"); }
        }
        Report(errors.Count == 0 ? Txt.GcResumedDone : string.Join("; ", errors), errors.Count > 0);
        _ = RefreshAsync();
    }

    /// <summary>A thread matches by description; without a description, by the module where it starts.</summary>
    static (string? Description, string? Module) Key(ThreadRow r) =>
        r.Description.Length > 0 ? (r.Description, null) : (null, r.Module.Length > 0 ? r.Module : null);

    static bool Same(ThreadRule t, (string? Description, string? Module) k) =>
        string.Equals(t.Description ?? "", k.Description ?? "", StringComparison.OrdinalIgnoreCase)
        && string.Equals(t.Module ?? "", k.Module ?? "", StringComparison.OrdinalIgnoreCase);

    public ThreadRule? RuleFor(ThreadRow row) =>
        Config.Active.Rules.FirstOrDefault(r => r.Exe.Equals(_exe, StringComparison.OrdinalIgnoreCase))?.Threads.FirstOrDefault(t => Same(t, Key(row)));

    public void Always(IList<ThreadRow> rows, Action<ThreadRule> set)
    {
        var keys = rows.Select(Key).Distinct().ToList();
        if (keys.Any(k => k.Description is null && k.Module is null)) { Report(Txt.GcThreadNoKey, true); return; }
        _main.Config.Mutate(c =>
        {
            var rule = c.Active.Rules.FirstOrDefault(r => r.Exe.Equals(_exe, StringComparison.OrdinalIgnoreCase));
            if (rule is null) c.Active.Rules.Add(rule = new ProcessRule { Exe = _exe });
            foreach (var k in keys)
            {
                var t = rule.Threads.FirstOrDefault(x => Same(x, k));
                if (t is null) rule.Threads.Add(t = new ThreadRule { Description = k.Description, Module = k.Module });
                set(t);
            }
        }, Txt.GcThreadRuleSavedFor(_exe));
        Report(Txt.GcThreadRuleSavedList(string.Join(", ", keys.Select(k => k.Description ?? k.Module))));
    }

    /// <summary>Descriptions and modules of the threads of open processes with that name (suggestions for the +T editor).</summary>
    public static (IReadOnlyList<string> Descriptions, IReadOnlyList<string> Modules) KnownThreads(string exe)
    {
        var descriptions = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var modules = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Snapshot.Take().Where(p => p.Name.Equals(exe, StringComparison.OrdinalIgnoreCase)).Take(4))
        {
            var map = ModuleMap.Read(p.Pid);
            foreach (var t in p.Threads)
            {
                if (ThreadControl.Description(t.Tid) is { } d) descriptions.Add(d);
                if (map.Find(ThreadControl.StartAddress(t.Tid)) is { } m) modules.Add(m);
            }
        }
        return (descriptions.ToList(), modules.ToList());
    }
}
