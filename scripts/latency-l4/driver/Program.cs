using KosToolbox.Core.Gpu;

// KosLatencyDriver read|on|default: the game page's own code (GameLowLatency), always on the test's own program and never on another.
// Prints the mode read back; exit 0 = as asked, 1 = the reason on the output.
const string Program = "KosBenchLatencia.exe";
try
{
    if (args is not [("read" or "on" or "default") and var what]) { Console.WriteLine("read, on or default"); return 1; }
    if (GpuTuner.List().Count == 0) { Console.WriteLine("no NVIDIA card"); return 1; }
    if (what != "read") KosToolbox.Core.Tests.TestTokenOwner.Apply();
    if (what != "read") GameLowLatency.Set(Program, what == "on" ? LowLatency.On : LowLatency.Default);
    Console.WriteLine(GameLowLatency.Read(Program));
    return 0;
}
catch (Exception ex) { Console.WriteLine(ex.Message); return 1; }
