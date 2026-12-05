using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosBuilder.Core;

/// <summary>
/// The image engine KOS Builder drives: the folder with build.ps1 and preflight.ps1 (image\building in a checkout). The builder
/// never does the engine's work itself; it runs these scripts and reads the files they write.
/// </summary>
public sealed record Engine(string Folder)
{
    public string BuildScript => Path.Combine(Folder, "build.ps1");
    public string PreflightScript => Path.Combine(Folder, "preflight.ps1");
    public string PrepareBaseScript => Path.Combine(Folder, "prepare-base.ps1");
    public string EsdToBaseScript => Path.Combine(Folder, "esd-to-base.ps1");

    /// <summary>
    /// The build extras the engine has (steps\extras\NN-key.ps1, the first line its text, as build.ps1's menu shows them), plus "esd"
    /// (install.esd instead of install.wim): the same keys build.ps1 -Extras accepts.
    /// </summary>
    public IReadOnlyList<BuildExtra> Extras()
    {
        var dir = Path.Combine(Folder, "steps", "extras");
        var list = new List<BuildExtra>();
        if (Directory.Exists(dir))
            foreach (var f in Directory.GetFiles(dir, "*.ps1").Order(StringComparer.OrdinalIgnoreCase))
            {
                var key = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(f), @"^\d+-", "");
                var first = File.ReadLines(f).FirstOrDefault() ?? "";
                list.Add(new BuildExtra(key, first.TrimStart('﻿').TrimStart('#').Trim()));
            }
        list.Add(new BuildExtra("esd", Txt.BuilderExtraEsd));
        return list;
    }

    /// <summary>
    /// The engine for an app in <paramref name="appDir"/>: <c>&lt;appDir&gt;\engine</c>, used only when every file and folder in it is trusted
    /// (KOS Builder runs as administrator, and build.ps1 dot-sources and runs the other scripts in that tree: one a user can change would run as
    /// administrator), or else <c>image\building</c> of the checkout whose nearest <c>builder</c> folder holds the app. That checkout is used as is
    /// when the app itself is not trusted (a developer's checkout: whoever can write it can already replace the app), and only when its whole engine
    /// tree is trusted when the app is (an admin-only app never runs scripts a user planted next to its folder). Nothing else above the app is looked
    /// at, so a folder planted at a drive root is never used. Null when neither is there or it is refused. <paramref name="trustProblem"/> is the check
    /// of one file or folder (tests); the default is <see cref="AdminFolder.TrustProblem"/>, and a tree it accepts can't be changed by a user later.
    /// </summary>
    public static Engine? Find(string appDir, Func<string, string?>? trustProblem = null)
    {
        trustProblem ??= AdminFolder.TrustProblem;
        var near = new Engine(Path.Combine(appDir, "engine"));
        if (near.HasScripts) return near.TreeProblem(trustProblem) is null ? near : null;
        for (var dir = new DirectoryInfo(appDir); dir?.Parent is not null; dir = dir.Parent)
            if (string.Equals(dir.Name, "builder", StringComparison.OrdinalIgnoreCase))
            {
                var checkout = new Engine(Path.Combine(dir.Parent.FullName, "image", "building"));
                if (!checkout.HasScripts) return null;
                return trustProblem(appDir) is not null || checkout.TreeProblem(trustProblem) is null ? checkout : null;
            }
        return null;
    }

    bool HasScripts => File.Exists(BuildScript) && File.Exists(PreflightScript);

    /// <summary>The first file or folder of the engine (itself included) the check refuses; null when none. A link is yielded before anything under it.</summary>
    internal string? TreeProblem(Func<string, string?> trustProblem)
    {
        try
        {
            return trustProblem(Folder) ?? new DirectoryInfo(Folder).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false })
                .Select(e => trustProblem(e.FullName)).FirstOrDefault(p => p is not null);
        }
        catch (Exception ex) { return $"{Folder}: {ex.Message}"; } // can't read the whole tree: not trusted
    }
}

/// <summary>A build extra: its key (build.ps1 -Extras) and what it does.</summary>
public sealed record BuildExtra(string Key, string Text);

/// <summary>The folders and file a build uses: the base ISO folder, where install.wim is mounted, and the ISO it writes.</summary>
public sealed record BuildPaths(string IsoDir, string MountDir, string OutIso)
{
    /// <summary>build.ps1's own defaults.</summary>
    public static BuildPaths Default => new(@"C:\base", Path.Combine(Path.GetTempPath(), "MOUNT_DIR"), @"C:\Final.iso");

    /// <summary>Why these paths can't be given to the engine (empty, not a full path, a character a path can't have, an ISO not named .iso); null when they can.</summary>
    public string? Problem()
    {
        foreach (var (label, value) in new[] { (Txt.BuilderIsoDir, IsoDir), (Txt.BuilderMountDir, MountDir), (Txt.BuilderOutIso, OutIso) })
        {
            if (string.IsNullOrWhiteSpace(value)) return Txt.BuilderPathEmpty(label);
            if (value.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || value.Contains('"') || value.IndexOf('*') >= 0 || value.IndexOf('?') >= 0
                || !Path.IsPathFullyQualified(value)) return Txt.BuilderPathInvalid(label, value);
        }
        return OutIso.EndsWith(".iso", StringComparison.OrdinalIgnoreCase) ? null : Txt.BuilderPathNotIso(OutIso);
    }
}

/// <summary>Runs a script of the engine and returns its exit code and output (both streams); <c>onLine</c> gets each line as it comes.</summary>
public interface IScriptRunner
{
    Task<ProcessResult> RunAsync(string script, IReadOnlyList<string> arguments, Action<string>? onLine, TimeSpan timeout, CancellationToken ct);
}

/// <summary>Windows PowerShell 5.1 from System32 (the DISM module is there), no profile, no prompts.</summary>
public sealed class PowerShellRunner : IScriptRunner
{
    public static string PowerShell => Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    public Task<ProcessResult> RunAsync(string script, IReadOnlyList<string> arguments, Action<string>? onLine, TimeSpan timeout, CancellationToken ct) =>
        ProcessRunner.RunAsync(PowerShell, CommandLine(script, arguments), timeout: timeout, ct: ct, onLine: onLine, environment: ChildEnvironment);

    /// <summary>
    /// Windows PowerShell's own module folders only: started from PowerShell 7 (as on CI) it inherits PSModulePath with 7's modules first,
    /// and 5.1 then fails to load its own cmdlets (Get-FileHash "not recognized" broke the CI runs of 74b94e4..77748c4).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> ChildEnvironment = new Dictionary<string, string>
    {
        ["PSModulePath"] = string.Join(';',
            Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles), "WindowsPowerShell", "Modules"),
            Path.Combine(System.Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "Modules")),
    };

    internal static string CommandLine(string script, IReadOnlyList<string> arguments) =>
        "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File " + string.Join(" ", new[] { script }.Concat(arguments).Select(Quote));

    /// <summary>
    /// One argument as Windows splits a command line: quoted when it has spaces (or is empty), with the backslashes before the closing
    /// quote doubled so "C:\base\" stays one argument. A quote inside is refused: no path or value the builder passes has one.
    /// </summary>
    internal static string Quote(string argument)
    {
        if (argument.Contains('"')) throw new ArgumentException($"An argument cannot contain a quote: {argument}");
        if (argument.Length > 0 && !argument.Any(char.IsWhiteSpace)) return argument;
        var trailing = argument.Length - argument.TrimEnd('\\').Length;
        return "\"" + argument + new string('\\', trailing) + "\"";
    }
}
