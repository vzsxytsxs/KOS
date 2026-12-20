using System.Text;
using System.Text.Json;
using KosToolbox.Core.Settings;

namespace KosToolbox.Core.Tweaks;

/// <summary>
/// Inexact: every option applied and read back, and the restore put the tweak back to the same option; the only differences are a value the catalog says is the same as absent
/// (<see cref="Target.AbsentAlsoMatches"/>) that is written explicitly where nothing was. A value that changed to another value is a Fail, even when the state reads the same.
/// </summary>
public enum HarnessStatus { Pass, Inexact, Fail, Refused, Unavailable, Skipped, Error }

/// <summary>What happened to one option of a tweak: applied, read back.</summary>
public sealed record HarnessOption(string Option, HarnessStatus Status, string Detail);

/// <summary>The result for one tweak: read, apply every option and read back, restore the original and read again.</summary>
public sealed record HarnessRow(string Id, string Name, HarnessStatus Status, string Detail, IReadOnlyList<HarnessOption> Options, string? Restore);

/// <summary>What the harness needs from the system; the real one is the <see cref="TweakEngine"/>, a test passes fakes.</summary>
public interface ITweakHarnessOps
{
    TweakState Query(Tweak tweak);
    Task<OperationResult> ApplyAsync(Tweak tweak, string option);
    Task<OperationResult> RestoreOriginalAsync(Tweak tweak);
    /// <summary>The raw value of every setting of the tweak (key to text), as the system holds it now.</summary>
    IReadOnlyDictionary<string, string?> ReadRaw(Tweak tweak);
}

sealed class EngineHarnessOps(TweakEngine engine) : ITweakHarnessOps
{
    public TweakState Query(Tweak tweak) => engine.Query(tweak);
    // confirmed: the High-risk questions are answered yes, the harness runs only in a throwaway VM (see HarnessGuard).
    public Task<OperationResult> ApplyAsync(Tweak tweak, string option) => engine.ApplyAsync(tweak, option, confirmed: true);
    public Task<OperationResult> RestoreOriginalAsync(Tweak tweak) => engine.RestoreAsync(tweak, RestoreTarget.Original, confirmed: true);
    public IReadOnlyDictionary<string, string?> ReadRaw(Tweak tweak) => TweakHarness.ReadRawFrom(tweak);
}

/// <summary>
/// Test harness for the catalog (Phase 2 item 5): for each tweak read, apply every option, read back, restore the original state and read again. It changes the
/// system: it runs only in a test build, inside a throwaway VM (<see cref="HarnessGuard"/>). A failure is a row in the report, never an exception.
/// </summary>
public static class TweakHarness
{
    public static ITweakHarnessOps RealOps(TweakEngine? engine = null) => new EngineHarnessOps(engine ?? TweakEngine.Instance);

    /// <summary>
    /// Why a tweak is not run, or null. Anything that switches the KOS firewall cuts the VM job channel while it is on, so it is skipped unless the run says it may
    /// (<c>allow-firewall=1</c>): a dedicated run of that one tweak, which applies every option, restores the original and so lets the channel back by itself.
    /// </summary>
    public static string? SkipReason(Tweak tweak, bool allowFirewall) =>
        !allowFirewall && tweak.Specs.Any(s => s.Setting is KosToolbox.Core.Settings.KosFirewallSetting)
            ? "switches the KOS firewall: it would cut the VM job channel (a dedicated run with allow-firewall=1 and only=<id> does it)" : null;

    internal static IReadOnlyDictionary<string, string?> ReadRawFrom(Tweak tweak)
    {
        var map = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        foreach (var spec in tweak.Specs.Where(s => !s.Setting.OnlyRepairs)) // a repair stays after the restore, by design
        {
            try { map[spec.Setting.Key] = spec.Setting.Unavailable() is { } why ? $"<unavailable: {why}>" : spec.Setting.Read(); }
            catch (Exception ex) { map[spec.Setting.Key] = $"<read error: {ex.GetType().Name}: {ex.Message}>"; }
        }
        return map;
    }

    /// <summary>The settings whose raw value differs between two reads (key, before, after); empty when the restore put everything back.</summary>
    internal static IReadOnlyList<(string Key, string? Before, string? After)> DifferenceList(IReadOnlyDictionary<string, string?> before, IReadOnlyDictionary<string, string?> after)
    {
        var list = new List<(string, string?, string?)>();
        foreach (var key in before.Keys.Union(after.Keys).OrderBy(k => k, StringComparer.Ordinal))
        {
            before.TryGetValue(key, out var b);
            after.TryGetValue(key, out var a);
            if (!string.Equals(b, a, StringComparison.Ordinal)) list.Add((key, b, a));
        }
        return list;
    }

    /// <summary>The same list as text, one "key: before -> after" per difference.</summary>
    public static IReadOnlyList<string> Differences(IReadOnlyDictionary<string, string?> before, IReadOnlyDictionary<string, string?> after) =>
        DifferenceList(before, after).Select(x => $"{x.Key}: {x.Before ?? "(absent)"} -> {x.After ?? "(absent)"}").ToList();

    /// <summary>
    /// A difference that is only the form: the option the tweak was in says that absent counts as it (<see cref="Target.AbsentAlsoMatches"/>) and the value written is that option's own, or the
    /// other way round. Anything else (a value that became another value, a setting the option ignores, an option that does not treat absent as itself) is a real change.
    /// </summary>
    internal static bool IsOnlyTheForm(Tweak tweak, string? option, (string Key, string? Before, string? After) diff)
    {
        if (option is null) return false;
        var spec = tweak.Specs.FirstOrDefault(s => s.Setting.Key == diff.Key);
        if (spec is null || !spec.Targets.TryGetValue(option, out var target) || target.Ignore || !target.AbsentAlsoMatches || target.Value is null) return false;
        bool IsTarget(string? v) => v is not null && spec.Setting.ValueEquals(v, target.Value);
        return (diff.Before is null && IsTarget(diff.After)) || (IsTarget(diff.Before) && diff.After is null);
    }

    /// <summary>
    /// A setting the tweak marks optional that was unavailable before and reads a value after: one of the options installed what it needs (the Start menu's
    /// Open-Shell, installed on demand), and a restore to another option doesn't uninstall it. Only that: an optional setting that was available and
    /// changed, or one that became unavailable or unreadable, is a real change.
    /// </summary>
    internal static bool IsInstalledByAnOption(Tweak tweak, (string Key, string? Before, string? After) diff) =>
        tweak.Specs.FirstOrDefault(s => s.Setting.Key == diff.Key) is { Optional: true }
        && diff.Before?.StartsWith("<unavailable:", StringComparison.Ordinal) == true
        && diff.After is not null && !diff.After.StartsWith('<');

    public static async Task<HarnessRow> RunOneAsync(Tweak tweak, ITweakHarnessOps ops)
    {
        try
        {
            var state0 = ops.Query(tweak);
            if (state0.Status == TweakStatus.Unavailable) return new(tweak.Id, tweak.Name, HarnessStatus.Unavailable, state0.Detail ?? "unavailable", [], null);
            if (state0.Status == TweakStatus.ReadError) return new(tweak.Id, tweak.Name, HarnessStatus.Error, "read error before anything was changed: " + state0.Detail, [], null);
            var raw0 = ops.ReadRaw(tweak);

            var options = new List<HarnessOption>();
            foreach (var option in tweak.Options)
            {
                var result = await ops.ApplyAsync(tweak, option.Key);
                if (!result.Success) { options.Add(new(option.Key, HarnessStatus.Refused, result.Message)); continue; }
                var now = ops.Query(tweak);
                options.Add(now.Status == TweakStatus.Matched && now.Option == option.Key
                    ? new(option.Key, HarnessStatus.Pass, "read back matches")
                    : new(option.Key, HarnessStatus.Fail, $"applied, then read {now.Status}{(now.Option is null ? "" : " " + now.Option)}{(string.IsNullOrEmpty(now.Detail) ? "" : ": " + now.Detail)}"));
            }

            // Restore: only when something was applied (the engine kept the original state at the first apply).
            string? restore = null;
            var failed = options.Any(o => o.Status == HarnessStatus.Fail);
            var inexact = false;
            if (options.Any(o => o.Status == HarnessStatus.Pass))
            {
                var back = await ops.RestoreOriginalAsync(tweak);
                var raw1 = ops.ReadRaw(tweak);
                var diff = Differences(raw0, raw1);
                var changes = DifferenceList(raw0, raw1);
                var state1 = ops.Query(tweak);
                var sameState = state1.Status == state0.Status && state1.Option == state0.Option;
                if (!back.Success && diff.Count > 0) { restore = $"restore refused ({back.Message}); settings left changed: {string.Join("; ", diff)}"; failed = !IsKnownLimit(tweak, back.Message) || failed; }
                else if (diff.Count > 0 && sameState && changes.All(c => IsOnlyTheForm(tweak, state0.Option, c) || IsInstalledByAnOption(tweak, c)))
                {
                    restore = changes.Any(c => IsInstalledByAnOption(tweak, c))
                        ? $"inexact: back to the same option; what an option installed stays installed: {string.Join("; ", diff)}"
                        : $"inexact: back to the same option, but a value is written explicitly where it was absent: {string.Join("; ", diff)}";
                    inexact = true;
                }
                else if (diff.Count > 0 && sameState) { restore = $"the state reads the same, but a value changed to another value: {string.Join("; ", diff)}"; failed = true; }
                else if (diff.Count > 0) { restore = $"restore left settings changed: {string.Join("; ", diff)}"; failed = true; }
                else if (!sameState) { restore = $"values equal but the state reads {state1.Status} {state1.Option} instead of {state0.Status} {state0.Option}"; failed = true; }
                else restore = back.Success ? "restored: every value read as before" : $"restore refused ({back.Message}) but every value reads as before";
            }
            else restore = "nothing applied, nothing to restore";

            var status = failed ? HarnessStatus.Fail
                : options.All(o => o.Status == HarnessStatus.Refused) ? HarnessStatus.Refused
                : inexact ? HarnessStatus.Inexact
                : HarnessStatus.Pass;
            var detail = string.Join("; ", options.Where(o => o.Status != HarnessStatus.Pass).Select(o => $"{o.Option}: {o.Status}: {o.Detail}"));
            return new(tweak.Id, tweak.Name, status, detail, options, restore);
        }
        catch (Exception ex) { return new(tweak.Id, tweak.Name, HarnessStatus.Error, $"{ex.GetType().Name}: {ex.Message}", [], null); }
    }

    /// <summary>A tweak that declares it can't be restored (<see cref="Tweak.Restorable"/> false) refusing the restore is its documented limit, not a bug of the harness run; the left-changed values are still in the row.</summary>
    static bool IsKnownLimit(Tweak tweak, string _) => !tweak.Restorable;

    public static string ToJsonLine(HarnessRow row)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteString("id", row.Id);
            w.WriteString("name", row.Name);
            w.WriteString("status", row.Status.ToString());
            w.WriteString("detail", row.Detail);
            w.WriteString("restore", row.Restore);
            w.WriteStartArray("options");
            foreach (var o in row.Options)
            {
                w.WriteStartObject();
                w.WriteString("option", o.Option);
                w.WriteString("status", o.Status.ToString());
                w.WriteString("detail", o.Detail);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string Summary(IReadOnlyList<HarnessRow> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"tweaks: {rows.Count}; " + string.Join(", ", Enum.GetValues<HarnessStatus>().Select(s => $"{s} {rows.Count(r => r.Status == s)}")));
        foreach (var r in rows.Where(r => r.Status is HarnessStatus.Fail or HarnessStatus.Error))
            sb.AppendLine($"{r.Status}: {r.Id}: {r.Detail}{(r.Restore is { } x && !x.StartsWith("restored", StringComparison.Ordinal) && !x.StartsWith("nothing", StringComparison.Ordinal) ? " | " + x : "")}");
        return sb.ToString();
    }
}

/// <summary>
/// The harness applies every tweak, so it refuses to run anywhere that isn't a throwaway test VM: the BIOS says VMware and the VM job agent's folder is there.
/// The caller also has to be a test build (the entry point is compiled only with KOS_TESTUPDATE).
/// </summary>
public static class HarnessGuard
{
    /// <summary>null when it may run, otherwise why not.</summary>
    public static string? Problem(string? systemManufacturer, bool agentFolderPresent, bool isAdmin)
    {
        if (systemManufacturer is null || !systemManufacturer.Contains("VMware", StringComparison.OrdinalIgnoreCase))
            return $"this PC is not a VMware virtual machine (BIOS says '{systemManufacturer ?? "unknown"}'): the harness changes the system and never runs on a real PC";
        if (!agentFolderPresent) return @"C:\kosagent isn't there: the harness runs only in a test VM that has the job agent";
        if (!isAdmin) return "not elevated: most tweaks need administrator rights";
        return null;
    }

    /// <param name="requireAdmin">false for a read-only check that runs as a standard user (the KOS state check of a second user)</param>
    public static string? ProblemHere(bool requireAdmin = true) => Problem(
        (Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS", "SystemManufacturer", null) as string),
        Directory.Exists(@"C:\kosagent"), Execution.Elevation.IsAdmin || !requireAdmin);
}
