using System.Text.Json.Serialization;
using KosToolbox.Core.SystemInfo;

namespace KosGovernor.Core;

/// <summary>A program the user chose to hold back during games (pid and start time), and how.</summary>
public sealed class HeldProcess
{
    public int Pid { get; set; }
    public long Create { get; set; }
    public string Exe { get; set; } = "";
    /// <summary>True: suspended. False: in efficiency mode.</summary>
    public bool Suspended { get; set; }
    /// <summary>By an ordinary rule of the user's, while gamemode was on: it stays suspended until gamemode ends, whatever is in front.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool UntilEnd { get; set; }
}

/// <summary>
/// The gamemode rules with <see cref="ProcessRule.UndoAtEnd"/>: programs in efficiency mode while a game is open, or suspended while it is in
/// front (a suspended program's window doesn't answer, so leaving the game brings it back). Everything is journaled before it is done and undone
/// when the game closes or leaves the front, the choice changes, gamemode ends, the engine exits, or at its next start after a crash. What a
/// program is, is looked at again here: a rule can't suspend what the report wouldn't offer.
/// </summary>
internal sealed class HeldPrograms(HeldPrograms.IHold hold, Action<GamemodeSystemState> save)
{
    internal interface IHold
    {
        string? Path(ProcessEntry p);
        /// <summary>It drives other programs' windows for somebody (a screen reader): Windows gave it the right to.</summary>
        bool HelpsSomebody(ProcessEntry p);
        /// <summary>False when it refused, or it isn't the same process anymore.</summary>
        bool Suspend(ProcessEntry p);
        bool Resume(ProcessEntry p);
        /// <summary>Between automatic and efficiency mode; false when it was in neither (the program or the user chose).</summary>
        bool Efficiency(ProcessEntry p, bool on);
    }

    /// <summary>Told once: refused by Windows, or not one that may be held.</summary>
    readonly HashSet<(int Pid, long Create)> _refused = new(), _stuck = new();

    public void Tick(GamemodeSystemState state, IReadOnlyList<ProcessEntry> snapshot, IEnumerable<ProcessRule> rules, HashSet<int> tree, bool gameInFront, int session)
    {
        var wanted = new Dictionary<string, ProcessRule>(StringComparer.OrdinalIgnoreCase);
        if (tree.Count > 0) foreach (var r in rules) if (r.Action != RuleAction.Suspend || gameInFront) wanted[r.Exe] = r;
        if (wanted.Count == 0 && state.Held.Count == 0) return;
        var alive = new Dictionary<int, ProcessEntry>(snapshot.Count);
        foreach (var p in snapshot) alive[p.Pid] = p;
        _refused.RemoveWhere(r => !alive.TryGetValue(r.Pid, out var p) || p.CreateTime != r.Create);
        var changed = false;
        foreach (var h in state.Held.ToList())
        {
            var there = alive.TryGetValue(h.Pid, out var p) && p.CreateTime == h.Create;
            if (there && h.UntilEnd) continue;
            if (there && wanted.TryGetValue(h.Exe, out var r) && r.Action == RuleAction.Suspend == h.Suspended) continue;
            if (there && !Release(h, p!)) continue; // still held: tried again at the next look
            state.Held.Remove(h);
            changed = true;
        }
        foreach (var p in snapshot)
        {
            if (!wanted.TryGetValue(p.Name, out var r) || _refused.Contains((p.Pid, p.CreateTime)) || state.Held.Any(h => h.Pid == p.Pid && h.Create == p.CreateTime)) continue;
            var suspend = r.Action == RuleAction.Suspend;
            var kind = Interruptions.KindOf(p.Name, hold.Path(p), tree.Contains(p.Pid), p.SessionId == session, hold.HelpsSomebody(p));
            if (p.Pid == Environment.ProcessId || !(suspend ? Interrupter.MaySuspend(kind) : Interrupter.MayThrottle(kind))) { Refuse(p, $"it is left alone ({kind})"); continue; }
            if (suspend && p.Suspended) continue; // somebody else's: resuming it at the end would be wrong
            var held = new HeldProcess { Pid = p.Pid, Create = p.CreateTime, Exe = p.Name, Suspended = suspend };
            state.Held.Add(held);
            try { save(state); } // before it is done: a crash in between still finds it
            catch { state.Held.Remove(held); throw; } // not written down, not done
            changed = false;
            if (suspend ? hold.Suspend(p) : hold.Efficiency(p, true)) { Log.Info($"Gamemode: {p.Name} {(suspend ? "suspended" : "in efficiency mode")} while the game runs (your choice)."); continue; }
            state.Held.Remove(held);
            changed = true;
            Refuse(p, suspend ? "Windows didn't suspend it" : "it can't be changed, or has a mode of its own");
        }
        if (changed) save(state);
    }

    /// <summary>An ordinary Suspend rule applied during gamemode: journaled first, resumed when gamemode ends. Returns what failed, like the other rules.</summary>
    public List<string> SuspendUntilEnd(GamemodeSystemState state, ProcessEntry p)
    {
        // The rules are applied again when the configuration is read again, and the process list can lag: a second suspend would outlive the one resume.
        if (state.Held.Any(h => h.Suspended && h.Pid == p.Pid && h.Create == p.CreateTime)) return [];
        var held = new HeldProcess { Pid = p.Pid, Create = p.CreateTime, Exe = p.Name, Suspended = true, UntilEnd = true };
        state.Held.Add(held);
        try { save(state); }
        catch (Exception ex) { state.Held.Remove(held); return [$"not suspended, it couldn't be written down to be resumed later: {ex.Message}"]; }
        if (hold.Suspend(p)) return [];
        state.Held.Remove(held); // the journal still names it until the next save: resuming a program that runs changes nothing
        return ["suspend failed"];
    }

    void Refuse(ProcessEntry p, string why)
    {
        _refused.Add((p.Pid, p.CreateTime));
        Log.Info($"Gamemode: {p.Name} isn't held back: {why}.");
    }

    bool Release(HeldProcess h, ProcessEntry p)
    {
        // One resume for the one suspend, whatever the process list says: a thread inside the kernel only shows as suspended later, and a
        // program taken for running would stay frozen for good. On one that does run it changes nothing (Windows counts suspends).
        if (!h.Suspended) { hold.Efficiency(p, false); return true; } // refused only when it chose another mode meanwhile
        if (hold.Resume(p)) return true;
        if (_stuck.Add((h.Pid, h.Create))) Log.Warn($"Gamemode: {h.Exe} couldn't be resumed; it is tried again."); // said once, tried every time
        return false;
    }

    /// <summary>Everything back (gamemode off, the engine exiting, or what a crash left). What Windows wouldn't resume stays in the list.</summary>
    public void Restore(GamemodeSystemState state, IReadOnlyList<ProcessEntry> snapshot)
    {
        state.Held.RemoveAll(h => snapshot.FirstOrDefault(p => p.Pid == h.Pid && p.CreateTime == h.Create) is not { } p || Release(h, p));
    }

    internal sealed class Windows : IHold
    {
        public string? Path(ProcessEntry p) => ProcessControl.ImagePath(p.Pid);
        public bool HelpsSomebody(ProcessEntry p) => ProcessControl.HasUiAccess(p.Pid);
        public bool Suspend(ProcessEntry p)
        {
            var errors = ProcessControl.Apply(p.Pid, new ProcessRule { Exe = p.Name, Action = RuleAction.Suspend }, [], CpuTopology.Current, p.CreateTime);
            if (errors.Count > 0) Log.Warn($"Gamemode: {p.Name}: {string.Join("; ", errors)}");
            return errors.Count == 0;
        }
        public bool Resume(ProcessEntry p)
        {
            try { ProcessControl.Resume(p.Pid, p.CreateTime); return true; }
            catch (InvalidOperationException) { return false; } // Release says so
        }
        public bool Efficiency(ProcessEntry p, bool on) => ProcessControl.SwitchEfficiency(p.Pid, p.CreateTime, on ? Core.Efficiency.Auto : Core.Efficiency.On, on ? Core.Efficiency.On : Core.Efficiency.Auto);
    }

    public static HeldPrograms Real { get; } = new(new Windows(), GamemodeSystem.Save);
}
