using System.Net;
using System.Net.NetworkInformation;
using System.Windows;
using KosToolbox.Core.Latency;
using KosToolbox.Views;

namespace KosToolbox.ViewModels;

/// <summary>A running kernel trace: how many drivers could be named, and its totals so far. Disposing it stops it.</summary>
internal interface ILatencyTrace : IDisposable
{
    int Modules { get; }
    LatencyReport Report();
}

/// <summary>Raw mouse reports while it exists (timestamp in Stopwatch ticks, X and Y counts, button flags) and the F2 key.</summary>
internal interface IRawMouseSource : IDisposable
{
    event Action<long, int, int, ushort>? Report;
    event Action? F2;
}

/// <summary>A controller's reports while it exists (from its reading thread), and why it stopped answering.</summary>
internal interface IPadSource : IDisposable
{
    event Action<PadSample>? Sample;
    event Action<string>? Failed;
}

/// <summary>One ICMP echo sender; one per ping run.</summary>
internal interface IPingProbe : IDisposable
{
    Task<double?> ProbeAsync(IPAddress address);
}

/// <summary>
/// What the Latency page and its tabs (DPC/ISR trace, Mouse, Timer, Frames, Ping) ask of the system: the kernel trace, raw input, game controllers, the timer
/// benchmark, PresentMon and the network. <see cref="RealLatencyService"/> is the one in the app (each member is one call to the Core class
/// named in it); tests give the view models a fake.
/// </summary>
internal interface ILatencyService
{
    ILatencyTrace StartTrace();
    /// <summary>A trace of this toolbox is running (the DPC/ISR tab or an A/B run); only one can.</summary>
    bool TraceRunning { get; }
    IRawMouseSource StartRawMouse();
    /// <summary>The game controllers connected now.</summary>
    IReadOnlyList<PadDevice> Gamepads();
    IPadSource StartPad(PadDevice device);
    (double CoarsestMs, double FinestMs, double CurrentMs)? QueryTimer();
    SleepRun RunTimer(uint requested, int count, CancellationToken ct);
    /// <summary>Thread wake latency on every processor (<see cref="WakeLatency"/>); blocks until done.</summary>
    WakeRun RunWake(int wakesPerCpu, CancellationToken ct);
    /// <summary>PresentMon's path, or null when it isn't in the KOS folder.</summary>
    string? FrameCaptureExe();
    Task<FrameReport> CaptureFramesAsync(string program, int seconds, CancellationToken ct = default);
    /// <summary>Names (name.exe) of the programs that have a window in this session.</summary>
    IReadOnlyList<string> WindowedPrograms();
    IReadOnlyList<IPAddress> Gateways();
    Task<IPAddress> ResolveAsync(string host, CancellationToken ct);
    IPingProbe CreateProbe();
    /// <summary>Bytes received and sent so far by the network adapters (the bufferbloat test checks the link was loaded).</summary>
    (long Received, long Sent) Traffic();
}

/// <summary>The real system: <see cref="LatencyTrace"/>, <see cref="RawMouse"/>, <see cref="TimerBench"/>, <see cref="FrameCapture"/>, processes and <see cref="PingTest"/>.</summary>
internal sealed class RealLatencyService : ILatencyService
{
    sealed class Trace(LatencyTrace trace) : ILatencyTrace
    {
        public int Modules => trace.Modules;
        public LatencyReport Report() => trace.Report();
        public void Dispose() => trace.Dispose();
    }

    sealed class Mouse : IRawMouseSource
    {
        readonly RawMouse _raw;
        public Mouse(RawMouse raw)
        {
            _raw = raw;
            raw.Report += (stamp, dx, dy, buttons) => Report?.Invoke(stamp, dx, dy, buttons);
            raw.F2 += () => F2?.Invoke();
        }
        public event Action<long, int, int, ushort>? Report;
        public event Action? F2;
        public void Dispose() => _raw.Dispose();
    }

    sealed class Pad : IPadSource
    {
        readonly PadReader _reader;
        public Pad(PadDevice device) => _reader = new PadReader(device, s => Sample?.Invoke(s), e => Failed?.Invoke(e));
        public event Action<PadSample>? Sample;
        public event Action<string>? Failed;
        public void Dispose() => _reader.Dispose();
    }

    sealed class Probe : IPingProbe
    {
        readonly Ping _ping = new();
        public Task<double?> ProbeAsync(IPAddress address) => PingTest.ProbeAsync(_ping, address);
        public void Dispose() => _ping.Dispose();
    }

    public ILatencyTrace StartTrace() => new Trace(LatencyTrace.Start());
    public bool TraceRunning => LatencyTrace.Running;
    public IRawMouseSource StartRawMouse() => new Mouse(new RawMouse(Application.Current.MainWindow!));
    public IReadOnlyList<PadDevice> Gamepads() => KosToolbox.Core.Latency.Gamepads.List();
    public IPadSource StartPad(PadDevice device) => new Pad(device);
    public (double CoarsestMs, double FinestMs, double CurrentMs)? QueryTimer() => TimerBench.Query();
    public SleepRun RunTimer(uint requested, int count, CancellationToken ct) => TimerBench.Run(requested, count, ct);
    public WakeRun RunWake(int wakesPerCpu, CancellationToken ct) => WakeLatency.Run(wakesPerCpu, ct);
    public string? FrameCaptureExe() => FrameCapture.Exe;
    public Task<FrameReport> CaptureFramesAsync(string program, int seconds, CancellationToken ct = default) => FrameCapture.CaptureAsync(program, seconds, ct);

    public IReadOnlyList<string> WindowedPrograms()
    {
        var names = new List<string>();
        foreach (var p in System.Diagnostics.Process.GetProcesses())
            using (p)
                try { if (p.MainWindowHandle != IntPtr.Zero && p.SessionId != 0) names.Add(p.ProcessName + ".exe"); }
                catch (InvalidOperationException) { } // the process exited while it was being read: not a candidate
        return names;
    }

    public IReadOnlyList<IPAddress> Gateways() => PingTest.Gateways();
    public Task<IPAddress> ResolveAsync(string host, CancellationToken ct) => PingTest.ResolveAsync(host, ct);
    public IPingProbe CreateProbe() => new Probe();
    public (long Received, long Sent) Traffic() => Bufferbloat.Traffic();
}
