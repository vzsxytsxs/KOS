namespace KosGovernor.Core;

/// <summary>What the engine does to Windows and RTSS when safe mode begins and ends (<see cref="AntiCheatGuard"/>), one method per step.</summary>
internal class SafeModeEffects
{
    public virtual long NowMs => Environment.TickCount64;
    public virtual void StopDirector(ThreadDirector director, GamemodeSystemState state) => director.Stop(state);
    public virtual void RestoreRtss(GamemodeSystemState state) => GamemodeSystem.RestoreRtss(state);
    public virtual void ApplyRtss(GamemodeSystemState state, GamemodeSystemSettings settings) => GamemodeSystem.ApplyRtss(state, settings);
    /// <summary>Gamemode turned on with nothing safe mode allows: its journal starts now.</summary>
    public virtual GamemodeSystemState? ApplyAll(GamemodeSystemSettings settings) => GamemodeSystem.Apply(settings);
    public virtual void Save(GamemodeSystemState state) => GamemodeSystem.Save(state);
    public virtual string? StartRtss(out (int Pid, long Create)? started) => Rtss.EnsureRunning(out started);
    public virtual bool CloseRtss(int pid, long created) => Rtss.Close(pid, created);
}

/// <summary>RTSS's profiles as gamemode reads and writes them ("" = the global one).</summary>
internal interface IRtssProfiles
{
    Rtss.FrameLimit ReadLimit(string profile);
    void WriteLimit(Rtss.FrameLimit limit, string profile);
    uint ReadMode();
    void WriteMode(uint mode);
    bool EnsureProfile(string exe);
    void DeleteProfile(string exe);
}

internal sealed class RtssProfiles : IRtssProfiles
{
    public static readonly RtssProfiles Real = new();
    public Rtss.FrameLimit ReadLimit(string profile) => Rtss.ReadLimit(profile);
    public void WriteLimit(Rtss.FrameLimit limit, string profile) => Rtss.WriteLimit(limit, profile);
    public uint ReadMode() => Rtss.ReadMode();
    public void WriteMode(uint mode) => Rtss.WriteMode(mode);
    public bool EnsureProfile(string exe) => Rtss.EnsureProfile(exe);
    public void DeleteProfile(string exe) => Rtss.DeleteProfile(exe);
}
