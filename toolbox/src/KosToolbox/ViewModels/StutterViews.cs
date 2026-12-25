using System.Windows.Input;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>One stutter as the report shows it: when, how long, what was happening, what to try and the page that helps.</summary>
public sealed class StutterRow
{
    public StutterRow(SessionStutter s)
    {
        Time = s.Time.ToString("T");
        Length = $"{s.Ms} ms";
        What = s.Reasons.Count == 0 ? Txt.GameStutterUnknown : string.Join(" ", s.Reasons.Select(Txt.GameStutterWhat));
        if (s.Reasons.Count == 0) return;
        var cause = s.Reasons[0].Cause;
        Try = Txt.GameStutterTry(cause);
        var (key, title) = PageOf(cause);
        Link = Txt.GameStutterOpen(title);
        OpenCommand = new RelayCommand(() => StutterReportView.OpenPage?.Invoke(key));
    }

    public string Time { get; }
    public string Length { get; }
    public string What { get; }
    public string Try { get; } = "";
    public string Link { get; } = "";
    public ICommand? OpenCommand { get; }

    /// <summary>The page that helps with a cause: its key (MainViewModel's) and title.</summary>
    internal static (string Key, string Title) PageOf(StutterCause cause) => cause switch
    {
        StutterCause.Interrupts or StutterCause.Network => ("latency", Txt.PageLatency),
        StutterCause.GpuLimit or StutterCause.DriverReset => ("gpu", Txt.PageGpu),
        StutterCause.CpuLimit => ("power", Txt.PagePower),
        StutterCause.Device => ("devices", Txt.PageDevices),
        _ => ("slow", Txt.PageSlow),
    };
}

/// <summary>A session's stutters on the Stability page: the summary, the rows and what couldn't be watched.</summary>
public sealed class StutterReportView(SessionStutters report)
{
    /// <summary>Opens a page by its key; set by the main window.</summary>
    public static Action<string>? OpenPage { get; set; }

    public string Summary { get; } = Txt.GameStutterSummary(report);
    public IReadOnlyList<StutterRow> Rows { get; } = report.List.Select(s => new StutterRow(s)).ToList();
    public string Note { get; } = string.Join(" ", new[]
    {
        report.Count > report.List.Count ? Txt.GameStutterListed(report.List.Count, report.Count) : "",
        report.NotWatched.Count > 0 ? Txt.GameStutterNotWatched(string.Join(", ", report.NotWatched.Select(Txt.GameStutterCauseName))) : "",
        report.Count == 0 ? "" : report.Ping switch { StutterPing.Failed => Txt.GameStutterPingFailed, StutterPing.Off => Txt.GameStutterPingOff, _ => "" },
    }.Where(t => t.Length > 0));
}
