// KOS's thread director on one process until it ends, without the engine: the same class, one tick a second, the settings as KOS ships them.
//   kos-director interrupts <file>                       the 2 s interrupt trace the engine takes before a game (administrator)
//   kos-director <pid> <threads 0-4> <file> [frame]      frame = with the option for the thread that delivers the frames
using System.Diagnostics;
using System.Text.Json;
using KosGovernor.Core;
using KosToolbox.Core.Persistence;
using Snapshot = KosGovernor.Core.Snapshot;

if (args is ["interrupts", var to])
{
    var load = EtwDriverTrace.Sample(TimeSpan.FromSeconds(2));
    File.WriteAllText(to, JsonSerializer.Serialize(new Saved(new(load.CpuMs), [.. load.InputCpus ?? new HashSet<int>()])));
    Console.WriteLine($"interrupts: {load.Busiest()}");
    return 0;
}
if (args.Length < 3 || !int.TryParse(args[0], out var pid) || !int.TryParse(args[1], out var threads) || threads is < 0 or > 4) { Console.WriteLine("see the top of Program.cs"); return 2; }
var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(args[2]))!;
var interrupts = new InterruptLoad(saved.CpuMs, [], TimeSpan.FromSeconds(2), saved.InputCpus.ToHashSet());

// A folder of its own: the journal and the log of the engine on this PC are never touched.
var root = Directory.CreateTempSubdirectory("kos-director-").FullName;
AppPaths.TheKosRoot = ConfigStore.Root = Path.Combine(root, "TheKOS");
AppPaths.DataRoot = Path.Combine(root, "data");
var settings = new GamemodeSystemSettings { ThreadDirector = true, HeavyThreads = threads, FrameThread = args.Contains("frame") };
var director = new ThreadDirector(CpuTopology.Current);
var state = new GamemodeSystemState();
var session = Process.GetCurrentProcess().SessionId;
var clock = Stopwatch.StartNew();
try
{
    while (Snapshot.Take() is var all && all.Find(p => p.Pid == pid) is { } game)
    {
        // As the engine: other sessions, and what the game opened or what opened it, stay as they are.
        director.Tick(state, settings, all, game, p => p.SessionId != session || p.ParentPid == pid || p.Pid == game.ParentPid, (_, _) => false, interrupts, clock.ElapsedMilliseconds);
        Thread.Sleep(1000);
    }
    foreach (var e in director.Snapshot(state).History.AsEnumerable().Reverse()) Console.WriteLine($"{e.Time:T} {e.Text}");
}
finally
{
    director.Stop(state); // the other programs get their cores back
    try { Directory.Delete(root, true); } catch (IOException) { /* temp cleanup: left to Windows */ }
}
return 0;

sealed record Saved(Dictionary<int, double> CpuMs, int[] InputCpus);
