using System.Diagnostics;
using System.Runtime.InteropServices;
using KosToolbox.Core.SystemInfo;

namespace KosGovernor.Core;

/// <summary>
/// The desktop compositor's health (Phase 19), every <see cref="IntervalMs"/> while gamemode is on or the Stability page is open, and
/// nothing otherwise: the frames DWM completed since the last reading (DirectComposition frame statistics, flat dcomp.dll exports: no COM,
/// no driver, nothing injected), dwm.exe's CPU, busiest thread and private memory from the engine's process list, and whether the main
/// monitor has hardware overlay planes (D3DKMT, read once). <see cref="CompositorHealth"/> judges it; the engine publishes it.
/// </summary>
public sealed class CompositorMonitor
{
    public const long IntervalMs = 3_000;
    /// <summary>At most this many of DWM's last frames per reading (it keeps about 300; one read is about 25 µs).</summary>
    const int MaxFrames = 120;
    const int Created = 0, Completed = 2;

    long _lastMs;
    ulong _lastId;
    (int Pid, long Create, long Cpu, Dictionary<(int, long), long> Threads)? _dwm;
    double _busySeconds;
    CompositorState _previousJudged = CompositorState.Good;
    bool? _mpo;
    bool _mpoRead, _noFrames;

    /// <summary>Whether a dwm.exe is Windows' own (System32): a program of the user renamed dwm.exe never stands in for it. The tests let stand-ins pass.</summary>
    internal Func<int, bool> IsCompositor { get; init; } = pid => ThreadDirector.IsWindowsCompositor(ProcessControl.ImagePath(pid));
    (int Pid, long Create, bool Own)? _checked; // the last dwm.exe whose path was read

    /// <summary>The last reading; null while nobody looks and gamemode is off.</summary>
    public CompositorReading? Last { get; private set; }

    /// <summary>
    /// Takes a reading when due and wanted; returns it (null when nothing new). Not wanted: forgets everything, costs nothing.
    /// <paramref name="gamemode"/> goes into the reading: the restart button is refused while it says gamemode is on.
    /// </summary>
    public CompositorReading? Tick(IReadOnlyList<ProcessEntry> snapshot, int session, bool wanted, long nowMs, bool gamemode = false)
    {
        if (!wanted)
        {
            (_dwm, Last, _lastId, _busySeconds, _previousJudged) = (null, null, 0, 0, CompositorState.Good);
            return null;
        }
        if (_dwm is not null && nowMs - _lastMs < IntervalMs) return null;
        var seconds = (nowMs - _lastMs) / 1000.0;
        _lastMs = nowMs;
        // exactly one: a second System32\dwm.exe the user started in this session makes it impossible to tell which is Windows'
        var found = snapshot.Where(p => p.SessionId == session && p.Name.Equals("dwm.exe", StringComparison.OrdinalIgnoreCase) && Windows(p)).Take(2).ToList();
        var dwm = found.Count == 1 ? found[0] : null;
        if (dwm is null) { _dwm = null; return null; }
        var threads = dwm.Threads.ToDictionary(t => (t.Tid, t.CreateTime), t => t.CpuTime);
        double cpu = 0, busiest = 0;
        var known = _dwm is { } before && before.Pid == dwm.Pid && before.Create == dwm.CreateTime;
        if (known && seconds > 0)
        {
            var b = _dwm!.Value;
            cpu = Share(dwm.CpuTime - b.Cpu, seconds);
            foreach (var (key, time) in threads)
                if (b.Threads.TryGetValue(key, out var was)) busiest = Math.Max(busiest, Share(time - was, seconds));
        }
        _dwm = (dwm.Pid, dwm.CreateTime, dwm.CpuTime, threads);
        if (!known) { _lastId = 0; _busySeconds = 0; return null; } // the first reading is the starting point of the CPU numbers

        var frames = new List<CompositorFrame>();
        double stuck = 0;
        var available = !_noFrames && ReadFrames(frames, ref stuck);
        var r = CompositorHealth.Judge(frames, available, Math.Round(cpu, 3), Math.Round(busiest, 3), stuck);
        var judged = r.State;
        CompositorHealth.Settle(r, _previousJudged);
        _previousJudged = judged;
        _busySeconds = cpu >= CompositorHealth.LeakCpu ? _busySeconds + seconds : 0;
        (r.At, r.Pid, r.PrivateBytes, r.Gamemode) = (DateTime.Now, dwm.Pid, dwm.PrivateBytes, gamemode);
        r.Leak = CompositorHealth.Leaking(dwm.PrivateBytes, _busySeconds);
        if (!_mpoRead) (_mpo, _mpoRead) = (MainMonitorMpo(), true);
        r.Mpo = _mpo;
        return Last = r;
    }

    bool Windows(ProcessEntry p)
    {
        if (_checked is { } c && c.Pid == p.Pid && c.Create == p.CreateTime) return c.Own;
        var own = IsCompositor(p.Pid);
        _checked = (p.Pid, p.CreateTime, own);
        return own;
    }

    static double Share(long cpu100ns, double seconds) => Math.Max(0, cpu100ns / (seconds * 10_000_000));

    /// <summary>
    /// The frames completed since the last reading (at most <see cref="MaxFrames"/>, newest first), and how long frames have been backed
    /// up: DWM reports the newest frame complete only once the next one starts, so one frame in flight is normal; three or more
    /// started without one completing, the oldest of them started <paramref name="stuck"/> seconds ago.
    /// </summary>
    bool ReadFrames(List<CompositorFrame> frames, ref double stuck)
    {
        try
        {
            if (Dcomp.DCompositionGetFrameId(Created, out var created) != 0 || Dcomp.DCompositionGetFrameId(Completed, out var completed) != 0) return false;
            var ids = new Dcomp.TargetId[8];
            if (created >= completed + 3 && Dcomp.DCompositionGetStatistics(completed + 1, out var oldest, 0, null, out _) == 0)
                stuck = Math.Max(0, (Stopwatch.GetTimestamp() - (long)oldest.StartTime) / (double)Stopwatch.Frequency);
            var qpcMs = 1000.0 / Stopwatch.Frequency;
            for (var id = completed; id > _lastId && completed - id < MaxFrames; id--)
            {
                if (Dcomp.DCompositionGetStatistics(id, out var f, (uint)ids.Length, ids, out var count) != 0) break; // older than DWM keeps
                for (var t = 0; t < Math.Min(count, (uint)ids.Length); t++)
                {
                    if (Dcomp.DCompositionGetTargetStatistics(id, ref ids[t], out var s) != 0 || s.PresentTime == 0 || s.Completed.Time == 0) continue;
                    frames.Add(new CompositorFrame((int)ids[t].UniqueId, s.Presented.RefreshCount, s.Completed.RefreshCount, (s.PresentTime - f.StartTime) * qpcMs,
                        s.VblankDuration * qpcMs, ((long)s.Completed.Time - (long)f.TargetTime) * qpcMs));
                }
            }
            _lastId = completed;
            return true;
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            _noFrames = true; // a Windows without them: only the CPU parts count
            Log.Info($"Compositor health: frame statistics aren't available here ({ex.Message}); judging by dwm.exe's CPU only.");
            return false;
        }
    }

    /// <summary>Overlay planes on the main monitor: more than one plane, and not turned off by DWM's OverlayTestMode = 5. Null = unknown.</summary>
    static unsafe bool? MainMonitorMpo()
    {
        try
        {
            var info = new Dcomp.MonitorInfoEx { Size = Marshal.SizeOf<Dcomp.MonitorInfoEx>() };
            if (!Dcomp.GetMonitorInfo(Dcomp.MonitorFromPoint(0, 1), ref info)) return null;
            var open = new Dcomp.OpenFromGdi();
            unsafe { for (var i = 0; i < 32; i++) open.DeviceName[i] = info.Device[i]; }
            if (Dcomp.D3DKMTOpenAdapterFromGdiDisplayName(ref open) != 0) return null;
            try
            {
                var caps = new Dcomp.MpoCaps { Adapter = open.Adapter, Source = open.Source };
                if (Dcomp.D3DKMTGetMultiPlaneOverlayCaps(ref caps) != 0) return null;
                using var dwm = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\Dwm");
                return caps.MaxPlanes > 1 && dwm?.GetValue("OverlayTestMode") is not 5;
            }
            finally { Dcomp.D3DKMTCloseAdapter(ref open.Adapter); }
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { return null; }
    }

    static class Dcomp
    {
        [StructLayout(LayoutKind.Sequential)] internal struct FrameStats { public ulong StartTime, TargetTime, FramePeriod; }
        // LUIDs as two 4-byte halves: the native struct is 28 bytes with 4-byte alignment (an array of them is read back).
        [StructLayout(LayoutKind.Sequential)] internal struct TargetId { public uint DisplayLo, DisplayHi, RenderLo, RenderHi, VidPnSource, VidPnTarget, UniqueId; }
        [StructLayout(LayoutKind.Sequential)] internal struct Stats { public uint PresentCount, RefreshCount, VirtualRefreshCount; public ulong Time; }
        [StructLayout(LayoutKind.Sequential)] internal struct TargetStats { public uint OutstandingPresents; public ulong PresentTime, VblankDuration; public Stats Presented, Completed; }
        [DllImport("dcomp.dll")] internal static extern int DCompositionGetFrameId(int type, out ulong id);
        [DllImport("dcomp.dll")] internal static extern int DCompositionGetStatistics(ulong id, out FrameStats stats, uint count, [Out] TargetId[]? ids, out uint actual);
        [DllImport("dcomp.dll")] internal static extern int DCompositionGetTargetStatistics(ulong id, ref TargetId target, out TargetStats stats);

        // Blittable (fixed buffers), so the AOT engine needs no marshalling stub.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct MonitorInfoEx
        {
            public int Size;
            public int L, T, R, B, WL, WT, WR, WB;
            public uint Flags;
            public fixed ushort Device[32]; // ushort, not char: a char field would be marshalled as ANSI
        }
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct OpenFromGdi { public fixed ushort DeviceName[32]; public uint Adapter, LuidLo, LuidHi, Source; }
        [StructLayout(LayoutKind.Sequential)] internal struct MpoCaps { public uint Adapter, Source, MaxPlanes, MaxRgbPlanes, MaxYuvPlanes, Caps; public float MaxStretch, MaxShrink; }
        [DllImport("user32.dll")] internal static extern IntPtr MonitorFromPoint(long point, uint flags); // POINT by value: one 64-bit argument (0,0 = the main monitor's corner)
        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] internal static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);
        [DllImport("gdi32.dll")] internal static extern int D3DKMTOpenAdapterFromGdiDisplayName(ref OpenFromGdi open);
        [DllImport("gdi32.dll")] internal static extern int D3DKMTGetMultiPlaneOverlayCaps(ref MpoCaps caps);
        [DllImport("gdi32.dll")] internal static extern int D3DKMTCloseAdapter(ref uint adapter);
    }
}
