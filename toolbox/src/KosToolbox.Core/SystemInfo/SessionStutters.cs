namespace KosToolbox.Core.SystemInfo;

/// <summary>What was happening while a game stuttered. "At the same time", not proof: the texts say so.</summary>
public enum StutterCause { Interrupts, Network, Disk, Memory, GpuLimit, CpuLimit, Program, Device, DriverReset }

/// <param name="Name">The driver, program or device; empty when there is none to name. Network: "" the router, else the address, with "|slow" for a late reply, or a link's name with "|down".</param>
/// <param name="Value">The number its text shows: ms (interrupts, disk), % of the CPU (program), probes lost or ms (network), MB free (memory).</param>
public sealed record StutterReason(StutterCause Cause, string Name = "", double Value = 0);

public sealed class SessionStutter
{
    public DateTime Time { get; set; }
    public int Ms { get; set; }
    /// <summary>Empty: nothing the engine watches coincided, so the report says it couldn't tell.</summary>
    public List<StutterReason> Reasons { get; set; } = new();
}

public sealed class StutterCount
{
    public StutterCause Cause { get; set; }
    public int Count { get; set; }
}

public enum StutterPing { Off, Worked, Failed }

/// <summary>The stutters of a gamemode session (the report's list) or only their counts (a game's history).</summary>
public sealed class SessionStutters
{
    /// <summary>False: the game's frame times couldn't be read, so stutters can't be found.</summary>
    public bool Measured { get; set; }
    public int Count { get; set; }
    /// <summary>Stutters per cause, most first; one with two causes counts in both.</summary>
    public List<StutterCount> Causes { get; set; } = new();
    public StutterPing Ping { get; set; }
    /// <summary>Causes that couldn't be seen in this session (no sensor, a trace Windows refused).</summary>
    public List<StutterCause> NotWatched { get; set; } = new();
    /// <summary>The longest ones, in the order they happened.</summary>
    public List<SessionStutter> List { get; set; } = new();

    public SessionStutters CountsOnly() => new() { Measured = Measured, Count = Count, Causes = Causes, Ping = Ping };
}
