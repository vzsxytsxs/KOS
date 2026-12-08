using KosToolbox.Core.Gpu;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Tools;

namespace KosToolbox.Core.Safety;

/// <summary>One catalog change waiting for a good boot: the tweak, the option KOS set and the option it was before (the undo).</summary>
public sealed record GuardChange(string Tweak, string Option, string Undo);

/// <summary>What a boot does with the pending state: nothing pending, count this boot, or undo (too many boots without a confirmation).</summary>
public enum BootStep { Nothing, Count, Undo }

/// <summary>
/// The boot safety net's pending state (pending.txt in %ProgramData%\TheKOS\BootGuard): boots counted since the change, how long the
/// KOS Engine must run before it confirms, the BCD entry that was booted when the change was made, and the changes. Plain lines
/// (<c>boots=1</c>, <c>confirm=120</c>, <c>entry={guid}</c>, <c>change=tweak option undo</c>), never a command or a path: whoever reads it
/// checks every id against the catalog again. A line it doesn't know makes the whole file unreadable, so nothing is acted on by a guess.
/// </summary>
public sealed record GuardState(int Boots, int ConfirmSeconds, string? Entry, IReadOnlyList<GuardChange> Changes)
{
    /// <summary>Boots without a confirmation that are allowed: the next one undoes (the user's "2 boots pass without the Engine confirming").</summary>
    public const int Limit = 2;
    public const int MinConfirm = 30, MaxConfirm = 1800, DefaultConfirm = 120;
    /// <summary>Changes one pending state holds: <see cref="Parse"/> refuses more, so <see cref="BootGuard.Arm"/> doesn't arm past it.</summary>
    public const int MaxChanges = 32;

    public string Format() => string.Join("\r\n", new[] { $"boots={Boots}", $"confirm={ConfirmSeconds}" }
        .Concat(Entry is null ? Array.Empty<string>() : new[] { $"entry={Entry}" })
        .Concat(Changes.Select(c => $"change={c.Tweak} {c.Option} {c.Undo}"))) + "\r\n";

    public static GuardState? Parse(string? text)
    {
        if (text is null || text.Length > 16_384) return null;
        int? boots = null, confirm = null;
        string? entry = null;
        var changes = new List<GuardChange>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) return null;
            var (key, value) = (line[..eq], line[(eq + 1)..]);
            switch (key)
            {
                case "boots" when boots is null && int.TryParse(value, out var b) && b is >= 0 and <= 100: boots = b; break;
                case "confirm" when confirm is null && int.TryParse(value, out var c) && c is >= MinConfirm and <= MaxConfirm: confirm = c; break;
                case "entry" when entry is null && IsGuid(value): entry = value; break;
                case "change":
                    var parts = value.Split(' ');
                    if (parts.Length != 3 || !parts.All(IsId) || changes.Count >= MaxChanges) return null;
                    changes.Add(new GuardChange(parts[0], parts[1], parts[2]));
                    break;
                default: return null;
            }
        }
        return boots is null || confirm is null || changes.Count == 0 ? null : new GuardState(boots.Value, confirm.Value, entry, changes);
    }

    /// <summary>A catalog id or option ("disable-dynamic-tick", "Yes"): ASCII letters, digits and dashes.</summary>
    public static bool IsId(string s) => s.Length is > 0 and <= 64 && s.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-');

    /// <summary>A BCD identifier: {8-4-4-4-12 hex}.</summary>
    public static bool IsGuid(string s) => s.Length == 38 && s[0] == '{' && s[^1] == '}' && Guid.TryParseExact(s[1..^1], "D", out _);

    /// <summary>
    /// A change is added before it is written. The first "before" of a tweak wins when it changes again before a good boot; setting it
    /// back to that option removes it (nothing left to undo). Every new change counts its boots from zero again.
    /// </summary>
    public static GuardState? Add(GuardState? s, GuardChange change, int confirmSeconds, string? entry)
    {
        var list = s?.Changes.ToList() ?? new List<GuardChange>();
        var i = list.FindIndex(c => c.Tweak == change.Tweak);
        if (i >= 0)
        {
            if (change.Option == list[i].Undo) list.RemoveAt(i);
            else list[i] = list[i] with { Option = change.Option };
        }
        else if (change.Option != change.Undo) list.Add(change);
        if (list.Count == 0) return null;
        return new GuardState(0, Math.Clamp(confirmSeconds, MinConfirm, MaxConfirm), s?.Entry ?? entry, list);
    }

    /// <summary>At each boot: one more boot counted; past <see cref="Limit"/> without a confirmation, undo.</summary>
    public static (BootStep Step, GuardState? Next) OnBoot(GuardState? s)
    {
        if (s is null) return (BootStep.Nothing, null);
        var next = s with { Boots = s.Boots + 1 };
        return (next.Boots > Limit ? BootStep.Undo : BootStep.Count, next);
    }

    /// <summary>The Engine confirms only in a boot after the change (counted by the boot task) and after running long enough.</summary>
    public static bool CanConfirm(GuardState? s, TimeSpan engineUptime) =>
        s is { Boots: >= 1 } && engineUptime >= TimeSpan.FromSeconds(s.ConfirmSeconds);
}

/// <summary>The boot safety net's admin-only folder and its pending file: what the KOS Engine needs to confirm a good boot.</summary>
public static class GuardFiles
{
    /// <summary>Read each time: tests move <see cref="AppPaths.TheKosRoot"/>.</summary>
    public static string Folder => Path.Combine(AppPaths.TheKosRoot, "BootGuard");
    public static string Pending => Path.Combine(Folder, "pending.txt");
    public static string Undone => Path.Combine(Folder, "undone.txt");
    public static string UndoScript => Path.Combine(Folder, "kos-undo.cmd");

    /// <summary>Null when there is nothing pending, or when the folder or file isn't one only SYSTEM or Administrators can change (logged).</summary>
    public static GuardState? Load()
    {
        if (!File.Exists(Pending)) return null;
        if ((GpuTuner.FolderProblem(AppPaths.TheKosRoot, Folder) ?? ToolDiscovery.OwnerProblem(Pending)) is { } problem)
        {
            Log.Warn($"Boot safety net: {Pending} ignored ({problem})");
            return null;
        }
        try
        {
            var s = GuardState.Parse(File.ReadAllText(Pending));
            if (s is null) Log.Warn($"Boot safety net: {Pending} is not a pending state KOS wrote; ignored.");
            return s;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Boot safety net: {Pending} unreadable ({ex.Message})"); return null; }
    }

    /// <summary>Administrator only: into the protected folder, through a temporary file nobody else could have left there.</summary>
    public static void Save(GuardState? s)
    {
        GpuTuner.PrepareDirectory(Folder);
        if (s is null) { File.Delete(Pending); return; }
        Write(Pending, s.Format());
    }

    internal static void Write(string path, string text, System.Text.Encoding? encoding = null)
    {
        GpuTuner.PrepareDirectory(Folder);
        if (File.Exists(path) && ToolDiscovery.OwnerProblem(path) is { } problem) throw new InvalidOperationException(problem);
        var tmp = path + ".tmp";
        File.Delete(tmp);
        File.WriteAllText(tmp, text, encoding ?? new System.Text.UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>
    /// The KOS Engine, once it has run <see cref="GuardState.ConfirmSeconds"/> in a boot after the change: the boot was good, so the
    /// pending state and its recovery script go. True when it confirmed.
    /// </summary>
    public static bool Confirm(TimeSpan engineUptime)
    {
        var s = Load();
        if (!GuardState.CanConfirm(s, engineUptime)) return false;
        File.Delete(Pending);
        File.Delete(UndoScript);
        Log.Info($"Boot safety net: the KOS Engine confirmed a good boot after {s!.Boots} boot(s); {string.Join(", ", s.Changes.Select(c => c.Tweak))} kept.");
        return true;
    }
}
