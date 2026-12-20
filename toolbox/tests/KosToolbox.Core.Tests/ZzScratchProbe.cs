using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;
using Xunit.Sdk;

[assembly: KosToolbox.Core.Tests.ZzTracker]

namespace KosToolbox.Core.Tests;

// DIAGNOSTIC ONLY (never merged): which test is running when this process holds a timer-resolution request?
[AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Method)]
public sealed class ZzTracker : BeforeAfterTestAttribute
{
    static readonly ConcurrentDictionary<string, int> Running = new();
    public static readonly string Log = Environment.GetEnvironmentVariable("ZZ_LOG") ?? Path.Combine(Path.GetTempPath(), "zz-timer.log");
    static readonly DateTime Start = DateTime.Now;
    static int _started, _lines;
    [DllImport("ntdll.dll")] static extern int NtSetTimerResolution(uint desired, [MarshalAs(UnmanagedType.U1)] bool set, out uint current);

    public static void Write(string line)
    {
        if (Interlocked.Increment(ref _lines) > 400) return;
        lock (Log) File.AppendAllText(Log, $"{(DateTime.Now - Start).TotalSeconds,8:0.000} {line}\n");
    }

    public override void Before(MethodInfo m)
    {
        if (Interlocked.Exchange(ref _started, 1) == 0)
            new Thread(() =>
            {
                Write("watcher started");
                while (true)
                {
                    Thread.Sleep(10);
                    if (NtSetTimerResolution(0, false, out _) == 0) Write("HELD while: " + string.Join(" | ", Running.Keys.Order()));
                }
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
        Running[m.DeclaringType!.Name + "." + m.Name] = 0;
    }

    public override void After(MethodInfo m) => Running.TryRemove(m.DeclaringType!.Name + "." + m.Name, out _);
}
