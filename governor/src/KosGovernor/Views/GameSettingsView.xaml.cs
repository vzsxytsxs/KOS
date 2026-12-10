using System.IO;
using System.Windows;
using System.Windows.Controls;
using KosGovernor.Core;
using KosGovernor.ViewModels;
using KosToolbox.Core.Settings;

namespace KosGovernor.Views;

/// <summary>One program in the list; changing a box applies it and shows what Windows reads back.</summary>
public sealed class GameSettingsRow : ObservableObject
{
    readonly Func<GameSettingsRow, GameSetting, bool, GameWindowsSettings?> _apply;
    bool _dscp, _fse, _gpu;

    public GameSettingsRow(GameWindowsSettings s, Func<GameSettingsRow, GameSetting, bool, GameWindowsSettings?> apply)
    {
        _apply = apply;
        FullPath = s.Path;
        HasFullPath = s.HasFullPath;
        (_dscp, _fse, _gpu) = (s.Dscp, s.FullscreenOptimizationsOff, s.HighPerformanceGpu);
    }

    public string FullPath { get; }
    public bool HasFullPath { get; }
    public string Program => Path.GetFileName(FullPath);
    public string Folder => HasFullPath ? Path.GetDirectoryName(FullPath) ?? "" : Txt.GcAnyFolder;
    public bool Dscp { get => _dscp; set => Change(GameSetting.Dscp, value); }
    public bool Fse { get => _fse; set => Change(GameSetting.FullscreenOptimizationsOff, value); }
    public bool Gpu { get => _gpu; set => Change(GameSetting.HighPerformanceGpu, value); }

    void Change(GameSetting what, bool on)
    {
        if (_apply(this, what, on) is { } now) Update(now);
        else { Raise(nameof(Dscp)); Raise(nameof(Fse)); Raise(nameof(Gpu)); } // the box goes back to what it was
    }

    internal void Update(GameWindowsSettings s)
    {
        Set(ref _dscp, s.Dscp, nameof(Dscp));
        Set(ref _fse, s.FullscreenOptimizationsOff, nameof(Fse));
        Set(ref _gpu, s.HighPerformanceGpu, nameof(Gpu));
    }
}

public enum GameSetting { Dscp, FullscreenOptimizationsOff, HighPerformanceGpu }

/// <summary>
/// Per-program Windows settings for games (what the KOS "Auto DSCP &amp; FSE" script set): network priority, fullscreen optimizations
/// and GPU choice, listed from the registry, changed one box at a time and read back. A page inside Gamemode › Games (it was a
/// window): built, and its list read, each time it is asked for.
/// </summary>
public partial class GameSettingsView : UserControl
{
    static readonly ColumnDef[] Defs =
    {
        new("Program", Txt.FwColProgram, 190, "Program", Center: false),
        new("Folder", Txt.GcFolder, 330, "Folder", Center: false, Fill: true),
        new("Dscp", Txt.GcNetworkPriority, 120, "Dscp", TemplateKey: "DscpCell"),
        new("Fse", Txt.GcFullscreenOptOff, 130, "Fse", TemplateKey: "FseCell"),
        new("Gpu", Txt.GcHighPerfGpu, 140, "Gpu", TemplateKey: "GpuCell"), // fits "GPU de alto desemp."
        new("Remove", "", 90, "", TemplateKey: "RemoveCell"),
    };

    readonly Action _back;
    List<GameSettingsRow> _rows = new();

    public GameSettingsView(Action back)
    {
        InitializeComponent();
        _back = back;
        new GridColumns(List, Defs, _ => { }).Show(Array.Empty<string>(), "", true);
        Load();
    }

    void OnBack(object sender, RoutedEventArgs e) => _back();

    void Load()
    {
        try { _rows = GameSettings.List().Select(s => new GameSettingsRow(s, Change)).ToList(); }
        catch (Exception ex) { Status.Text = Txt.GcGsUnreadable(ex.Message); return; }
        List.ItemsSource = _rows;
        Status.Text = _rows.Count == 0 ? Txt.GcGsNone : Txt.GcProgramCount(_rows.Count);
    }

    GameWindowsSettings? Change(GameSettingsRow row, GameSetting what, bool on)
    {
        var (now, error) = Apply(row.FullPath, what, on);
        Status.Text = error ?? Done(row.FullPath, what, on);
        return now;
    }

    /// <summary>Writes one setting and reads the program back: (what Windows has now, null) or (null, why it failed or wasn't kept).</summary>
    internal static (GameWindowsSettings? Now, string? Error) Apply(string path, GameSetting what, bool on)
    {
        try
        {
            switch (what)
            {
                case GameSetting.Dscp: GameSettings.SetDscp(path, on); break;
                case GameSetting.FullscreenOptimizationsOff: GameSettings.SetFullscreenOptimizationsOff(path, on); break;
                default: GameSettings.SetHighPerformanceGpu(path, on); break;
            }
            var now = GameSettings.Read(path);
            var kept = what switch { GameSetting.Dscp => now.Dscp, GameSetting.FullscreenOptimizationsOff => now.FullscreenOptimizationsOff, _ => now.HighPerformanceGpu } == on;
            Log.Info($"Game settings: {Name(what)} {(on ? "on" : "off")} for {path}{(kept ? "" : " (not confirmed by reading back)")}.");
            return kept ? (now, null) : (null, Txt.GcGsReadBack(Path.GetFileName(path), Name(what), on));
        }
        catch (Exception ex)
        {
            Log.Warn($"Game settings: {Name(what)} for {path} failed: {ex.Message}");
            return (null, Txt.GcGsNotChanged(Path.GetFileName(path), Name(what), ex.Message));
        }
    }

    internal static string Name(GameSetting what) => what switch
    {
        GameSetting.Dscp => Txt.GcGsDscp,
        GameSetting.FullscreenOptimizationsOff => Txt.GcGsFse,
        _ => Txt.GcGsGpu,
    };

    /// <summary>A setting's name as a label (the drawer's switches, the process menu's items).</summary>
    internal static string Label(GameSetting what) => char.ToUpper(Name(what)[0]) + Name(what)[1..];
    public static string DscpLabel => Label(GameSetting.Dscp);
    public static string FseLabel => Label(GameSetting.FullscreenOptimizationsOff);
    public static string GpuLabel => Label(GameSetting.HighPerformanceGpu);

    internal static string Done(string path, GameSetting what, bool on) => Txt.GcGsDone(Path.GetFileName(path), Name(what), on, what != GameSetting.Dscp);

    void OnAdd(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Txt.GcChooseGameProgram, Filter = Txt.GcExeFilter };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        var path = dialog.FileName;
        if (_rows.FirstOrDefault(r => r.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase)) is { } existing) { List.SelectedItem = existing; List.ScrollIntoView(existing); return; }
        var row = new GameSettingsRow(GameSettings.Read(path), Change);
        _rows.Insert(0, row);
        List.ItemsSource = null;
        List.ItemsSource = _rows;
        List.SelectedItem = row;
        Status.Text = Txt.GcTickWhat(row.Program);
    }

    void OnRemove(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not GameSettingsRow row) return;
        var errors = new List<string>();
        foreach (var what in Enum.GetValues<GameSetting>())
        {
            var on = what switch { GameSetting.Dscp => row.Dscp, GameSetting.FullscreenOptimizationsOff => row.Fse, _ => row.Gpu };
            if (!on) continue;
            if (Apply(row.FullPath, what, false).Error is { } error) errors.Add(error);
        }
        Load();
        Status.Text = errors.Count == 0 ? Txt.GcAllThreeOff(row.Program) : string.Join(" ", errors);
    }
}
