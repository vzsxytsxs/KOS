using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Tweaks;

public sealed record OperationResult(bool Success, string Message, TweakState State);

public enum RestoreTarget { Previous, Original }

/// <summary>
/// Queries, applies, verifies and reverts tweaks. One system operation at a time (avoids
/// conflicts between tweaks that touch the same keys or services).
/// </summary>
public sealed class TweakEngine
{
    public static TweakEngine Instance { get; } = new();

    readonly SemaphoreSlim _gate = new(1, 1);
    public BackupStore Backups { get; } = new();
    public ChangeHistory History { get; } = new();
    public PendingRebootStore Pending { get; } = new();

    /// <summary>Delegate for running elevated jobs; replaceable in tests.</summary>
    public Func<ElevatedJob, CancellationToken, Task<int>> RunElevated { get; set; } = ElevatedRunner.RunAsync;
    /// <summary>Whether this process is elevated; replaceable in tests (the machine-wide paths need it).</summary>
    public Func<bool> IsAdmin { get; set; } = () => Elevation.IsAdmin;
    /// <summary>Wait between checks; replaceable in tests.</summary>
    public TimeSpan VerifyDelay { get; set; } = TimeSpan.FromSeconds(1);
    public bool IsBusy => _gate.CurrentCount == 0;

    public TweakState Query(Tweak tweak)
    {
        try { return TweakEvaluator.Evaluate(tweak); }
        catch (Exception ex)
        {
            Log.Error($"Query {tweak.Id} failed", ex);
            return TweakState.ReadError(ex.Message);
        }
    }

    public bool IsRebootPending(string tweakId) => Pending.Current().ContainsKey(tweakId);

    /// <summary>A system change outside the catalog (BIOS): goes through the same queue, and closing the window in the middle of it warns.</summary>
    public async Task<T> RunExclusiveAsync<T>(Func<Task<T>> op)
    {
        await _gate.WaitAsync();
        try { return await op(); }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// <paramref name="ct"/> only cancels while the operation waits in the queue: interrupting a script or a
    /// write midway would leave the system half-configured. <paramref name="started"/> signals when it leaves the queue.
    /// </summary>
    /// <remarks>
    /// <paramref name="confirmed"/> is the caller saying the user accepted the consequence of a risky option (<see cref="Tweak.ConfirmationFor"/>):
    /// without it the risky option is refused here, whoever calls, so no path can skip the question.
    /// </remarks>
    public async Task<OperationResult> ApplyAsync(Tweak tweak, string option, CancellationToken ct = default, Action? started = null, bool confirmed = false)
    {
        if (tweak.Options.All(o => o.Key != option)) throw new ArgumentException($"Invalid option: {option}");
        if (!confirmed && tweak.ConfirmationFor(option) is { } consequence)
            return new(false, Txt.ConfirmationRequired(consequence), Query(tweak));
        await _gate.WaitAsync(ct);
        started?.Invoke();
        ct = CancellationToken.None;
        try
        {
            var label = tweak.Options.First(o => o.Key == option).Label;
            var before = Query(tweak);
            if (before.Status == TweakStatus.Unavailable)
                return new(false, before.Detail ?? Txt.Unavailable, before);
            if (before.Status == TweakStatus.ReadError)
                return new(false, Txt.CantApplyReadError(before.Detail), before);
            if (tweak.Refuse?.Invoke(option) is { } refused)
                return new(false, refused, before);
            if (before.Status == TweakStatus.Matched && before.Option == option)
                return new(true, Txt.AlreadySet(label), before);

            var snapshot = TakeSnapshot(tweak, before);
            string? notProtected = null;
            Log.Info($"Apply {tweak.Id} -> {option}: started (before: {before.Status} {before.Option})");
            try
            {
                if (tweak.Scripts.TryGetValue(option, out var script))
                {
                    var problem = script.Problem();
                    if (problem is not null) return new(false, problem, before);
                    if (script.RequiresAdmin && !IsAdmin())
                        await RunElevated(new ElevatedJob { TweakId = tweak.Id, Option = option, Confirmed = confirmed }, ct); // prepares there
                    else
                    {
                        if (tweak.Prepare?.Invoke(option) is { } notReady) return new(false, notReady, before);
                        await script.RunAsync(ct);
                    }
                }
                else
                {
                    var machine = ElevatedJob.MachineWrites(tweak, option);
                    if (machine.Count > 0 && !IsAdmin())
                        await RunElevated(new ElevatedJob { TweakId = tweak.Id, Option = option, Confirmed = confirmed }, ct);
                    else
                    {
                        if (tweak.Prepare?.Invoke(option) is { } notReady) return new(false, notReady, before);
                        if (machine.Count > 0) notProtected = Safety.BootGuard.Arm(tweak, option, before); // a restart change: put back if Windows doesn't come up well
                        foreach (var (s, v) in machine) Write(s, v);
                    }
                    foreach (var (s, v) in UserWrites(tweak, option)) Write(s, v);
                }
            }
            catch (ElevationCancelledException) { throw; } // nothing changed: the saved previous state still holds
            catch { Backups.Record(tweak.Id, snapshot); Remember(tweak, snapshot, option, null); throw; }
            Backups.Record(tweak.Id, snapshot);

            var result = await VerifyAsync(tweak, option, label);
            Remember(tweak, snapshot, option, result.State);
            return notProtected is null ? result : result with { Message = $"{result.Message} {Txt.BootGuardNotProtected(notProtected)}" };
        }
        catch (ElevationCancelledException ex) { return Fail(tweak, ex.Message); }
        catch (Exception ex) { Log.Error($"Apply {tweak.Id} -> {option}: failed", ex); return Fail(tweak, ex.Message); }
        finally { _gate.Release(); }
    }

    public async Task<OperationResult> RestoreAsync(Tweak tweak, RestoreTarget target, CancellationToken ct = default, Action? started = null, bool confirmed = false)
    {
        var snap = SavedState(tweak, target);
        if (snap is null) return new(false, Txt.NoSavedState, Query(tweak));
        return await RestoreAsync(tweak, snap, target.ToString(), ct, started, confirmed);
    }

    Snapshot? SavedState(Tweak tweak, RestoreTarget target)
    {
        var entry = Backups.Get(tweak.Id);
        return target == RestoreTarget.Original ? entry?.Original : entry?.Previous;
    }

    /// <summary>What to confirm before <see cref="RestoreAsync(Tweak, RestoreTarget, CancellationToken, Action?, bool)"/>, or null when it puts back nothing risky.</summary>
    public string? ConfirmationFor(Tweak tweak, RestoreTarget target) =>
        SavedState(tweak, target) is { } snap ? tweak.ConfirmationForSaved(snap.Option) : null;

    /// <summary>
    /// Restoring services from a snapshot writes their Start values outside the catalog: when a service belongs to a High-risk entry
    /// (Windows Update, the firewall, Defender), what that entry warns about, for the page to confirm first. Empty when none does.
    /// </summary>
    public static IReadOnlyList<string> HighRiskNotesForServices(IEnumerable<string> serviceNames, IEnumerable<Tweak>? catalog = null)
    {
        var names = serviceNames.ToList();
        var keys = names.Select(n => RegistrySetting.ServiceStart(n).Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // The Defender entry only reads WinDefend's Start, but the script turns the whole family off and on: any of them counts.
        var defender = names.Any(n => DefenderMode.Services.Contains(n, StringComparer.OrdinalIgnoreCase));
        return (catalog ?? Catalog.KosCatalog.Tweaks)
            .Where(t => t.Risk == TweakRisk.High && (t.Specs.Any(s => keys.Contains(s.Setting.Key)) || (defender && t.Id == "defender")))
            .Select(t => $"{t.Name}: {t.RiskNote}").ToList();
    }

    /// <summary>What to confirm before <see cref="UndoAsync"/>, or null when it puts back nothing risky.</summary>
    public static string? ConfirmationFor(Tweak tweak, HistoryEntry change) => tweak.ConfirmationForSaved(change.Before.Option);

    /// <summary>
    /// Undoes a change from the history: puts back the state before it, only if the setting is still as that change left it (the
    /// same option, or the same values when it matched none).
    /// </summary>
    public async Task<OperationResult> UndoAsync(Tweak tweak, HistoryEntry change, CancellationToken ct = default, Action? started = null, bool confirmed = false)
    {
        var now = Query(tweak);
        if (!StillAsLeft(tweak, change, now)) return new(false, Txt.HistoryChangedSince, now);
        return await RestoreAsync(tweak, change.Before, "undo", ct, started, confirmed);
    }

    /// <summary>
    /// A saved state that matched an option is put back by its values (not by applying the option) when an absent value made it match, or when a setting that the option leaves alone
    /// (<see cref="Target.Ignore"/>) was changed by another option since (the taskbar style's blur turns Windows transparency on; Windows' own look does not turn it off), and no script applies the tweak.
    /// </summary>
    internal static bool RestoresByValues(Tweak tweak, Snapshot snap) =>
        tweak.Scripts.Count == 0 && (SavedAbsentMatchedTheOption(tweak, snap) || SavedIgnoredValueChanged(tweak, snap));

    /// <summary>A setting the saved option ignores holds something other than what was saved (a failed read counts as unchanged: nothing is written on a guess).</summary>
    internal static bool SavedIgnoredValueChanged(Tweak tweak, Snapshot snap) =>
        snap.Option is { } option && tweak.Specs.Any(s =>
        {
            if (s.Targets.TryGetValue(option, out var t) && !t.Ignore) return false;
            if (!snap.Values.TryGetValue(s.Setting.Key, out var saved)) return false;
            try { return !s.Setting.ValueEquals(s.Setting.Read(), saved); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return false; } // not readable now: nothing to compare, nothing is written on a guess
        });

    /// <summary>The saved state matched <see cref="Snapshot.Option"/> only because a value was absent and that option's target says absent counts as it.</summary>
    internal static bool SavedAbsentMatchedTheOption(Tweak tweak, Snapshot snap) =>
        snap.Option is { } option && tweak.Specs.Any(s =>
            s.Targets.TryGetValue(option, out var t) && !t.Ignore && t.AbsentAlsoMatches && t.Value is not null
            && snap.Values.TryGetValue(s.Setting.Key, out var saved) && saved is null);

    /// <summary>The setting is still as <paramref name="change"/> left it: the same option, or the same values when it matched none.</summary>
    internal static bool StillAsLeft(Tweak tweak, HistoryEntry change, TweakState now)
    {
        if (change.After is { } after) return now is { Status: TweakStatus.Matched } && now.Option == after;
        var compared = tweak.Specs.Where(s => change.AfterValues.ContainsKey(s.Setting.Key)).ToList();
        return compared.Count > 0 && compared.All(s => SafeEquals(s.Setting, change.AfterValues[s.Setting.Key]));
    }

    async Task<OperationResult> RestoreAsync(Tweak tweak, Snapshot snap, string what, CancellationToken ct, Action? started, bool confirmed)
    {
        // If the saved state was a known option, re-applies the option (includes the scripts and their side effects), unless the option only matched because the catalog
        // counts an ABSENT value as it (Target.AbsentAlsoMatches): re-applying would write the option's value where nothing was (the Windows default of gpu-tdr is 2 s, the
        // option's value is 8 s), so the values themselves are put back, and an absent value is deleted again. Not for a tweak applied by a script (its values are not enough).
        if (snap.Option is not null && !RestoresByValues(tweak, snap))
            return await ApplyAsync(tweak, snap.Option, ct, started, confirmed);

        // A state put back by its values (a custom one, or one that matched an option only through an absent value) on a High entry may hold the risky values, and the option named in
        // the saved file is only a label an unelevated program can write: it asks like a custom state does, whatever the label says.
        if (!confirmed && tweak.ConfirmationForSaved(null) is { } consequence)
            return new(false, Txt.ConfirmationRequired(consequence), Query(tweak));

        if (!tweak.Restorable || tweak.Scripts.Count > 0)
            return new(false, Txt.CustomStateScriptRestore, Query(tweak));

        await _gate.WaitAsync(ct);
        started?.Invoke();
        ct = CancellationToken.None;
        try
        {
            if ((tweak.Refuse?.Invoke(snap.Option) ?? tweak.Refuse?.Invoke(null)) is { } refused) return new(false, refused, Query(tweak));
            var wanted = tweak.Specs.Where(s => snap.Values.ContainsKey(s.Setting.Key))
                .Select(s => (Spec: s, Value: snap.Values[s.Setting.Key])).ToList();
            var writes = wanted.Where(w => Restorable(w.Spec, w.Value)).Select(w => (w.Spec.Setting, w.Value)).ToList();
            // The elevated process only writes catalog values; custom values require the toolbox to already be elevated.
            if (!IsAdmin() && writes.Any(w => w.Setting.MachineWide))
                return new(false, Txt.CustomStateNeedsAdmin, Query(tweak));
            Log.Info($"Restore {tweak.Id} ({what}): started");
            var before = TakeSnapshot(tweak, Query(tweak));
            try { foreach (var (s, v) in writes) Write(s, v); }
            finally { Remember(tweak, before, null, null); }
            var after = Query(tweak);
            var mismatched = wanted.Where(w => !SafeEquals(w.Spec.Setting, w.Value)).Select(w => w.Spec.Setting.Display).ToList();
            if (tweak.RequiresReboot) Pending.Mark(tweak.Id);
            return mismatched.Count == 0
                ? new(true, Txt.ValuesRestored, after)
                : new(false, Txt.SomeValuesNotRestored(string.Join("; ", mismatched)), after);
        }
        catch (ElevationCancelledException ex) { return Fail(tweak, ex.Message); }
        catch (Exception ex) { Log.Error($"Restore {tweak.Id}: failed", ex); return Fail(tweak, ex.Message); }
        finally { _gate.Release(); }
    }

    public async Task<string> RunActionAsync(ActionItem action, CancellationToken ct = default, Action? started = null)
    {
        await _gate.WaitAsync(ct);
        started?.Invoke();
        ct = CancellationToken.None;
        try
        {
            Log.Info($"Action {action.Id}: started");
            if (action.Run is not null)
            {
                if (!action.RunElevated || Elevation.IsAdmin) return await action.Run(ct);
                await RunElevated(new ElevatedJob { ActionId = action.Id }, ct);
                if (action.RequiresReboot) Pending.Mark(action.Id);
                Log.Info($"Action {action.Id}: finished (elevated)");
                return action.RequiresReboot ? Txt.DoneRestart : Txt.Done;
            }
            var script = action.Script ?? throw new InvalidOperationException(Txt.ActionNotImplemented);
            var problem = script.Problem();
            if (problem is not null) throw new InvalidOperationException(problem);
            bool nonZero;
            if (script.RequiresAdmin && !Elevation.IsAdmin)
                nonZero = await RunElevated(new ElevatedJob { ActionId = action.Id }, ct) == ElevatedJob.ExitScriptCode;
            else
                nonZero = (await script.RunAsync(ct)).ExitCode != 0;
            if (action.RequiresReboot) Pending.Mark(action.Id);
            var text = action.RequiresReboot ? Txt.DoneRestart : Txt.Done;
            Log.Info($"Action {action.Id}: finished{(nonZero ? " (script returned a nonzero exit code)" : "")}");
            return nonZero ? text + " " + Txt.ScriptNonZero : text;
        }
        finally { _gate.Release(); }
    }

    static IEnumerable<(ISetting Setting, string? Value)> UserWrites(Tweak tweak, string option) =>
        tweak.Specs
            .Where(s => !s.Setting.MachineWide && s.Targets.TryGetValue(option, out var t) && !t.Ignore && s.Setting.Unavailable() is null)
            .Select(s => (s.Setting, s.Targets[option].Value));

    static void Write(ISetting s, string? v)
    {
        s.Write(v);
        Log.Info($"{s.Display} = {v ?? "(deleted)"}");
    }

    /// <summary>Adds the change to the history with what is read now (<paramref name="after"/> when already read). Never fails the change.</summary>
    void Remember(Tweak tweak, Snapshot before, string? option, TweakState? after)
    {
        try
        {
            after ??= Query(tweak);
            History.Add(new HistoryEntry
            {
                At = DateTime.Now, TweakId = tweak.Id, Before = before, Option = option,
                After = after.Status == TweakStatus.Matched ? after.Option : null,
                AfterValues = TakeSnapshot(tweak, after).Values,
                Confirmed = option is null || after.Status == TweakStatus.Matched && after.Option == option,
            });
        }
        catch (Exception ex) { Log.Warn($"History: {tweak.Id} wasn't recorded: {ex.Message}"); }
    }

    internal static Snapshot TakeSnapshot(Tweak tweak, TweakState current)
    {
        var snap = new Snapshot { TakenAt = DateTime.Now, Option = current.Status == TweakStatus.Matched ? current.Option : null };
        // a repair (ISetting.OnlyRepairs) is not saved: putting the state from before back would break the system again
        foreach (var spec in tweak.Specs.Where(s => !s.Setting.OnlyRepairs && s.Setting.Unavailable() is null))
        {
            try { snap.Values[spec.Setting.Key] = spec.Setting.Read(); }
            catch (Exception ex) { Log.Warn($"Backup skipped {spec.Setting.Display}: {ex.Message}"); }
        }
        return snap;
    }

    /// <summary>
    /// Re-reads the system until the option is confirmed: a script's TrustedInstaller steps are done when it ends (superUser waits), but some
    /// changes settle a moment later (a service stopping, Windows reacting to a value).
    /// </summary>
    async Task<OperationResult> VerifyAsync(Tweak tweak, string option, string label)
    {
        TweakState state = Query(tweak);
        for (var i = 0; i < 10 && !(state.Status == TweakStatus.Matched && state.Option == option); i++)
        {
            await Task.Delay(VerifyDelay);
            state = Query(tweak);
        }
        if (state.Status == TweakStatus.Matched && state.Option == option)
        {
            if (tweak.RequiresReboot) Pending.Mark(tweak.Id);
            var msg = tweak.RequiresReboot ? Txt.AppliedRestart(label) : Txt.AppliedVerified(label);
            Log.Info($"Apply {tweak.Id} -> {option}: verified");
            return new(true, msg, state);
        }
        var detail = state.Detail is null ? "" : $"\n{state.Detail}";
        Log.Warn($"Apply {tweak.Id} -> {option}: not confirmed ({state.Status}).{detail}");
        return new(false, Txt.NotConfirmed(Txt.StatusName(state.Status, tweak.Options.FirstOrDefault(o => o.Key == state.Option)?.Label)), state);
    }

    OperationResult Fail(Tweak tweak, string message) => new(false, message, Query(tweak));

    /// <summary>
    /// Saved values come from backups.json and history.json, which the user's unelevated programs can change. A machine-wide setting gets back a value one of its own options
    /// writes, or what the setting itself accepts as a saved value (<see cref="ISetting.AcceptsSavedValue"/>: absent, which deletes the value, or a well-formed value of its kind):
    /// only the settings the tweak itself writes, never another key, and never a value of the wrong shape (reported as not restored). The restore is read back afterwards.
    /// </summary>
    internal static bool Restorable(SettingSpec spec, string? value) =>
        !spec.Setting.MachineWide || spec.Targets.Values.Any(t => !t.Ignore && spec.Setting.ValueEquals(t.Value, value)) || spec.Setting.AcceptsSavedValue(value);

    static bool SafeEquals(ISetting s, string? expected)
    {
        try { return s.ValueEquals(s.Read(), expected); } catch { return false; }
    }
}
