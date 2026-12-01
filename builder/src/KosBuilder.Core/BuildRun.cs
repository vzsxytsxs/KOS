using System.Text.RegularExpressions;
using KosToolbox.Core.Text;

namespace KosBuilder.Core;

public enum StageStatus { Running, Done, Skipped, Failed }

/// <summary>A stage of a whole build as the engine marks it ("##kos stage &lt;id&gt; start|done|skip|fail").</summary>
public sealed record StageState(string Id, StageStatus Status, string? LogFile);

/// <summary>
/// Splits a build's output by the engine's stage marks: every line goes to build.log, and each stage's lines also to its own file
/// (NN-id.log, numbered in the order the stages came). It never decides anything about the build; it only records what the engine said.
/// stdout and stderr are read on separate threads, so a stderr line's place against the marks isn't kept: it always reaches build.log,
/// and the engine sends native output through Invoke-Native onto stdout so a stage's lines stay in its file.
/// </summary>
public sealed partial class BuildLog : IDisposable
{
    [GeneratedRegex(@"^##kos stage (?<id>\S+) (?<what>start|done|skip|fail)\s*$")]
    private static partial Regex Mark();

    readonly string _folder;
    readonly StreamWriter _all;
    StreamWriter? _stage;
    string? _current;
    readonly List<StageState> _stages = [];

    public BuildLog(string folder)
    {
        _folder = Directory.CreateDirectory(folder).FullName;
        _all = new StreamWriter(Path.Combine(_folder, "build.log"), append: true) { AutoFlush = true };
    }

    public string Folder => _folder;
    public IReadOnlyList<StageState> Stages { get { lock (_stages) return [.. _stages]; } }
    /// <summary>A stage changed (started, finished, skipped, failed).</summary>
    public event Action<StageState>? StageChanged;

    /// <summary>A file name for a stage id ("install:10-copy-src.ps1" → "03-install-10-copy-src.ps1.log").</summary>
    internal static string FileName(int number, string id) =>
        $"{number:00}-{string.Concat(id.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '-'))}.log";

    public void Feed(string line)
    {
        StageState? changed = null;
        lock (_stages)
        {
            _all.WriteLine(line);
            var m = Mark().Match(line);
            if (!m.Success) { _stage?.WriteLine(line); return; }
            var (id, what) = (m.Groups["id"].Value, m.Groups["what"].Value);
            if (what == "start")
            {
                CloseStage();
                var file = Path.Combine(_folder, FileName(_stages.Count + 1, id));
                _stage = new StreamWriter(file, append: false) { AutoFlush = true };
                _current = id;
                changed = Set(new StageState(id, StageStatus.Running, file));
            }
            else
            {
                var status = what switch { "done" => StageStatus.Done, "skip" => StageStatus.Skipped, _ => StageStatus.Failed };
                var file = _stages.FirstOrDefault(s => s.Id == id)?.LogFile;
                if (_current == id) CloseStage();
                changed = Set(new StageState(id, status, file));
            }
        }
        StageChanged?.Invoke(changed);
    }

    StageState Set(StageState s)
    {
        var i = _stages.FindIndex(x => x.Id == s.Id);
        if (i < 0) _stages.Add(s); else _stages[i] = s;
        return s;
    }

    void CloseStage()
    {
        _stage?.Dispose();
        (_stage, _current) = (null, null);
    }

    public void Dispose()
    {
        lock (_stages) { CloseStage(); _all.Dispose(); }
    }
}

/// <summary>
/// The build options recorded in the image (build-lib.ps1 holds the same closed lists and checks them again): the security profile
/// ("ask" keeps RunOnce's question) and the anticheat compatibility mode ("default" follows the profile).
/// </summary>
public sealed record BuildOptions(string Profile = "ask", string AntiCheat = "default", string Defender = "removed", string Utilman = "off")
{
    public static readonly IReadOnlyList<string> Profiles = ["ask", "basic", "advanced"];
    public static readonly IReadOnlyList<string> AntiCheats = ["default", "on", "off"];
    /// <summary>Defender and SmartScreen together: removed (irreversible, the default for now: decision 0010) or disabled (installed and off).</summary>
    public static readonly IReadOnlyList<string> Defenders = ["removed", "disabled"];
    /// <summary>Utilman at the sign-in screen replaced by cmd (High risk).</summary>
    public static readonly IReadOnlyList<string> Utilmans = ["off", "on"];

    /// <summary>build.ps1's -Options value; a value outside the lists is refused before anything runs.</summary>
    public string ToArgument()
    {
        if (!Profiles.Contains(Profile) || !AntiCheats.Contains(AntiCheat) || !Defenders.Contains(Defender) || !Utilmans.Contains(Utilman))
            throw new ArgumentException($"Not a build option: profile={Profile}, anticheat={AntiCheat}, defender={Defender}, utilman={Utilman}");
        return $"profile={Profile},anticheat={AntiCheat},defender={Defender},utilman={Utilman}";
    }
}

/// <summary>What a whole build was asked to do. A resume keeps the stopped build's extras; its options are passed again and the engine refuses others.</summary>
public sealed record BuildRequest(BuildPaths Paths, bool Release, IReadOnlyList<string> Extras, bool Resume, BuildOptions? Options = null);

public sealed record BuildResult(int ExitCode, bool TimedOut, string LogFolder)
{
    public bool Succeeded => ExitCode == 0 && !TimedOut;
}

/// <summary>Runs build.ps1 for a whole build (T or R, or -Resume) and keeps its log split by stage.</summary>
public static class BuildRun
{
    /// <summary>
    /// The state a stopped build leaves, passed to build.ps1 as -StateFile: in the admin-only work folder (BuilderFolders), one per set of
    /// paths, so no unelevated program can edit what a resume reads (its stages, extras or options). When it exists, the build can be resumed.
    /// </summary>
    public static string StateFile(BuildPaths paths)
    {
        var key = string.Join("|", new[] { paths.IsoDir, paths.MountDir, paths.OutIso }.Select(p => Path.GetFullPath(p).TrimEnd('\\').ToLowerInvariant()));
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)))[..16].ToLowerInvariant();
        return Path.Combine(BuilderFolders.Work, $"build-state-{hash}.json");
    }

    internal static IReadOnlyList<string> Arguments(BuildRequest r)
    {
        foreach (var e in r.Extras)
            if (e.Length == 0 || !e.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')) throw new ArgumentException($"Not an extra: {e}");
        var a = new List<string> { "-IsoDir", r.Paths.IsoDir, "-MountDir", r.Paths.MountDir, "-OutIso", r.Paths.OutIso, "-Run", r.Release ? "r" : "t", "-StateFile", StateFile(r.Paths) };
        // The options go with a resume too: the engine refuses any that differ from what the stopped build recorded.
        if (r.Resume) a.Add("-Resume");
        else a.AddRange(["-Extras", string.Join(",", r.Extras)]);
        a.AddRange(["-Options", (r.Options ?? new BuildOptions()).ToArgument()]);
        return a;
    }

    /// <summary>A new log folder for a build: kos-build-logs\yyyyMMdd-HHmmss next to the ISO.</summary>
    public static string NewLogFolder(BuildPaths paths, DateTime now) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(paths.OutIso))!, "kos-build-logs", now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));

    public static async Task<BuildResult> RunAsync(Engine engine, BuildRequest request, IScriptRunner runner, BuildLog log, CancellationToken ct = default)
    {
        if (request.Paths.Problem() is { } problem) throw new ArgumentException(problem);
        var args = Arguments(request);
        log.Feed($"KOS Builder: {engine.BuildScript} {string.Join(" ", args)}");
        // A whole build with ESD compression takes hours; the engine itself stops on errors.
        var r = await runner.RunAsync(engine.BuildScript, args, log.Feed, TimeSpan.FromHours(8), ct).ConfigureAwait(false);
        log.Feed(r.TimedOut ? Txt.BuilderBuildTimedOut : $"KOS Builder: build.ps1 exited with code {r.ExitCode}.");
        return new BuildResult(r.ExitCode, r.TimedOut, log.Folder);
    }
}
