using System.Text.Json;
using KosToolbox.Core.Persistence;

namespace KosGovernor.Core;

/// <summary>The update services that ran before a game opened and are owed a start. Saved before the first one is stopped.</summary>
public sealed class UpdateHoldState
{
    public List<string> WereRunning { get; set; } = new();
}

/// <summary>
/// No updates while a game is open or gamemode is on (<see cref="GovernorConfig.HoldUpdates"/>, for every profile): Windows Update, its orchestrator,
/// Delivery Optimization and the Microsoft Store's installer are stopped, and stopped again when Windows starts them. The startup type is never touched.
/// When the last game closes, the ones that were running start again; the journal does the same after a crash.
/// </summary>
public sealed class UpdateHold
{
    public static readonly string[] Names = [.. GamemodeSystem.UpdateServices, "InstallService"];
    /// <summary>A service that doesn't start (disabled meanwhile) is let go after this many tries.</summary>
    const int MaxTries = 5;

    internal Func<string, bool> Running { get; init; } = GamemodeSystem.Scm.IsRunning; // false when this Windows doesn't have it
    internal Action<string> Stop { get; init; } = GamemodeSystem.Scm.Stop;
    internal Action<string> Start { get; init; } = GamemodeSystem.Scm.Start;

    static string StatePath => Path.Combine(ConfigStore.Directory, "updates-state.json");

    UpdateHoldState? _state;
    int _tries;
    readonly HashSet<string> _said = new(StringComparer.OrdinalIgnoreCase);
    public bool Holding { get; private set; }

    /// <summary>Every tick: holds while <paramref name="hold"/>, gives back once it is over.</summary>
    public void Sync(bool hold)
    {
        if (hold) Hold();
        else if (_state is not null) GiveBack();
    }

    void Hold()
    {
        if (!Holding)
        {
            // What an earlier hold still owes (a start that failed) stays owed.
            var state = _state ?? new UpdateHoldState();
            foreach (var name in Names) if (Try(name, "reading", () => Running(name)) && !state.WereRunning.Contains(name)) state.WereRunning.Add(name);
            Save(state); // throws: nothing is stopped without a journal, and the next tick tries again
            (_state, Holding, _tries) = (state, true, 0);
            _said.Clear();
            Log.Info($"Updates held while a game is open or gamemode is on (running before: {(state.WereRunning.Count == 0 ? "none" : string.Join(", ", state.WereRunning))}).");
        }
        foreach (var name in Names)
            Try(name, "stopping", () =>
            {
                if (!Running(name)) return false;
                Stop(name);
                return true;
            });
    }

    void GiveBack()
    {
        if (Holding) _said.Clear();
        Holding = false;
        var state = _state!;
        foreach (var name in state.WereRunning.ToList())
        {
            if (!Names.Contains(name)) { state.WereRunning.Remove(name); continue; } // the journal is the administrators', but only these are ever started
            if (Try(name, "starting", () => { if (!Running(name)) Start(name); return true; })) state.WereRunning.Remove(name);
        }
        if (state.WereRunning.Count > 0 && ++_tries < MaxTries) { Save(state); return; }
        if (state.WereRunning.Count > 0) Log.Warn($"Updates: {string.Join(", ", state.WereRunning)} didn't start again.");
        else Log.Info("Updates no longer held.");
        _state = null;
        if (ConfigStore.FolderProblem() is { } problem) Log.Warn($"Updates: {StatePath} wasn't deleted: {problem}");
        else File.Delete(StatePath);
    }

    /// <summary>Engine starting: a journal left means the last engine ended while it held them. They start now; a game still open holds them again at the first tick.</summary>
    public void RecoverAtStart()
    {
        try
        {
            if (!File.Exists(StatePath)) return;
            if ((ConfigStore.FolderProblem() ?? ConfigStore.OwnerProblem(StatePath)) is { } problem) { Log.Warn($"Updates: {problem}"); return; }
            Log.Warn("Updates: the last engine ended while holding them; starting what was running.");
            _state = JsonSerializer.Deserialize(File.ReadAllText(StatePath), GovernorJson.Default.UpdateHoldState) ?? new();
            _state.WereRunning ??= new();
            GiveBack();
        }
        catch (Exception ex) { Log.Error("Updates: giving back what the last engine held failed", ex); }
    }

    /// <summary>One service's step: a failure is logged once per hold and never stops the others.</summary>
    bool Try(string name, string what, Func<bool> step)
    {
        try { return step(); }
        catch (Exception ex) { if (_said.Add(name + what)) Log.Warn($"Updates: {what} service {name} failed: {ex.Message}"); return false; }
    }

    static void Save(UpdateHoldState state)
    {
        ConfigStore.PrepareDirectory();
        AdminFolder.ReplaceFile(StatePath, JsonSerializer.Serialize(state, GovernorJson.Default.UpdateHoldState));
    }
}
