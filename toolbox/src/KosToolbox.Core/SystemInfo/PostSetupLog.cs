using KosToolbox.Core.Text;
using System.Globalization;
using System.Text.RegularExpressions;

namespace KosToolbox.Core.SystemInfo;

/// <summary>A warning or error from runonce.log, with the explanation of the KOS code.</summary>
public sealed record PostSetupIssue(string Time, string Event, bool IsError, string Detail, int? NativeExit, int? KosCode, string Explanation)
{
    public override string ToString() => Detail; // what UI Automation reads for the line
    public string Meta => string.Join(" · ", new[] { Event, KosCode is { } c ? Txt.PsKosCode(c) : null, Time.Length > 0 ? Time : null }.Where(s => s is not null));
}

/// <summary>Last run of the KOS RunOnce (status.txt and runonce.log).</summary>
public sealed record PostSetupReport(string Status, int Warnings, int Errors, DateTime? Started, string Folder, IReadOnlyList<PostSetupIssue> Issues)
{
    public bool HasProblems => Issues.Count > 0 || Status != "COMPLETED";

    public string StatusText => Status switch
    {
        "COMPLETED" => Txt.PsCompleted,
        "COMPLETED_WITH_WARNINGS" => Txt.PsCompletedWarnings,
        "COMPLETED_WITH_ERRORS" => Txt.PsCompletedErrors,
        "INCOMPLETE" => Txt.PsIncomplete,
        var s => s,
    };

    public string Counts => Txt.PsCounts(Warnings, Errors) + (Started is { } t ? Txt.PsRunOn($"{t:g}") : "");
    public string Summary => $"{StatusText} · {Counts}";
}

/// <summary>
/// Post-install logs (RunOnce.cmd): one RunOnce-yyyyMMdd-HHmmss-fff folder per run in
/// %ProgramData%\TheKOS\Logs\PostSetup, with status.txt and lines "event=… status=… native_exit=… kos_code=… detail=…".
/// The codes follow KOS's Setup\3-Support\PostSetup-Logs.txt.
/// </summary>
public static class PostSetupLog
{
    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"TheKOS\Logs\PostSetup");

    public static PostSetupReport? Latest()
    {
        if (!Directory.Exists(Root)) return null;
        var folder = Directory.GetDirectories(Root, "RunOnce-*").OrderBy(d => d, StringComparer.Ordinal).LastOrDefault();
        if (folder is null) return null;
        var status = Path.Combine(folder, "status.txt");
        var log = Path.Combine(folder, "runonce.log");
        return Parse(File.Exists(status) ? File.ReadAllText(status) : "INCOMPLETE",
            File.Exists(log) ? File.ReadAllLines(log) : Array.Empty<string>(), folder);
    }

    static readonly Regex Line = new(@"^\[(?<time>[^\]]*)\]\s+event=(?<event>\S+)\s+status=(?<status>\S+)\s+native_exit=(?<native>\S*)\s+kos_code=(?<code>\S*)\s+detail=(?<detail>.*)$");
    static readonly Regex Counts = new(@"^(?<status>\S+)(?:\s+warnings=(?<w>\d+))?(?:\s+errors=(?<e>\d+))?");

    internal static PostSetupReport Parse(string status, IEnumerable<string> lines, string folder)
    {
        var c = Counts.Match(status.Trim());
        var issues = new List<PostSetupIssue>();
        foreach (var line in lines)
        {
            var m = Line.Match(line.Trim());
            if (!m.Success || m.Groups["status"].Value.ToUpperInvariant() is not ("WARN" or "FAIL" or "ERROR")) continue;
            int? Int(string g) => int.TryParse(m.Groups[g].Value, out var v) ? v : null;
            var (native, code, detail) = (Int("native"), Int("code"), m.Groups["detail"].Value.Trim());
            issues.Add(new PostSetupIssue(m.Groups["time"].Value.Trim(), m.Groups["event"].Value, m.Groups["status"].Value.ToUpperInvariant() != "WARN",
                detail, native, code, Explain(code, native, detail)));
        }
        // Folder name: RunOnce-20260927-194122-998.
        var name = Path.GetFileName(folder);
        DateTime? started = name.Length >= 23 && DateTime.TryParseExact(name.Substring(8, 15), "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var t) ? t : null;
        return new PostSetupReport(c.Success ? c.Groups["status"].Value : "INCOMPLETE",
            int.TryParse(c.Groups["w"].Value, out var w) ? w : issues.Count(i => !i.IsError),
            int.TryParse(c.Groups["e"].Value, out var e) ? e : issues.Count(i => i.IsError), started, folder, issues);
    }

    internal static string Explain(int? code, int? native, string detail)
    {
        var meaning = code switch
        {
            >= 201 and <= 207 => Txt.PsProgramFailed(detail),
            211 => Txt.PsCode211,
            212 => Txt.PsCode212,
            213 => Txt.PsCode213,
            301 => Txt.PsCode301,
            302 => Txt.PsCode302,
            303 => Txt.PsCode303,
            304 => Txt.PsCode304,
            401 => Txt.PsCode401,
            402 => Txt.PsCode402,
            403 => Txt.PsCode403,
            404 => Txt.PsCode404,
            405 => Txt.PsCode405,
            408 => Txt.PsCode408,
            501 => Txt.PsCode501,
            502 => Txt.PsCode502,
            503 => Txt.PsCode503,
            998 or 999 => Txt.PsCodeSelfTest,
            _ => detail,
        };
        var exit = native switch
        {
            null or 0 => null,
            1602 => Txt.PsExit1602,
            1603 => Txt.PsExit1603,
            1618 => Txt.PsExit1618,
            1619 => Txt.PsExit1619,
            1638 => Txt.PsExit1638,
            1641 => Txt.PsExit1641,
            3010 => Txt.PsExit3010,
            _ => "",
        };
        return exit is null ? meaning : Txt.PsWithExit(meaning, native!.Value, exit);
    }
}
