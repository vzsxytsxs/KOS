using System.Runtime.InteropServices;

namespace KosGovernor.Core;

public sealed record HostedService(string Name, string DisplayName);

/// <summary>Services running per process (EnumServicesStatusEx): shows what each svchost hosts and matches the +S rules.</summary>
public static class Services
{
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr OpenSCManager(string? machine, string? database, uint access);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool CloseServiceHandle(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool EnumServicesStatusEx(IntPtr scm, int infoLevel, uint type, uint state, IntPtr buffer, int size, out int needed, out int count, ref int resume, string? group);

    // ENUM_SERVICE_STATUS_PROCESSW x64: two pointers + SERVICE_STATUS_PROCESS (36 bytes), aligned to 56; PID at 16 + 28.
    const int Stride = 56, PidOffset = 44;

    public static Dictionary<int, List<HostedService>> ByProcess()
    {
        var result = new Dictionary<int, List<HostedService>>();
        var scm = OpenSCManager(null, null, 0x0004); // SC_MANAGER_ENUMERATE_SERVICE
        if (scm == IntPtr.Zero) return result;
        try
        {
            var resume = 0;
            EnumServicesStatusEx(scm, 0, 0x30, 1, IntPtr.Zero, 0, out var needed, out _, ref resume, null); // Win32, ativos
            if (needed <= 0) return result;
            var buffer = Marshal.AllocHGlobal(needed + 4096);
            try
            {
                resume = 0;
                if (!EnumServicesStatusEx(scm, 0, 0x30, 1, buffer, needed + 4096, out _, out var count, ref resume, null)) return result;
                for (var i = 0; i < count; i++)
                {
                    var e = buffer + i * Stride;
                    var pid = Marshal.ReadInt32(e, PidOffset);
                    if (pid == 0) continue;
                    var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e)) ?? "";
                    var display = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e, 8)) ?? name;
                    if (!result.TryGetValue(pid, out var list)) result[pid] = list = new();
                    list.Add(new HostedService(name, display));
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        finally { CloseServiceHandle(scm); }
        foreach (var list in result.Values) list.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase));
        return result;
    }
}

/// <summary>
/// <see cref="Services.ByProcess"/> for KOS Governor's list, which refreshes every 500 ms: read again only when the last reading is
/// <see cref="MaxAgeMs"/> old (or after <see cref="Invalidate"/>). A process that started after the reading gets no services from it,
/// so a reused process id never shows the services of the process it replaced. Not thread-safe: the list calls <see cref="Refresh"/> on a
/// pool thread and <see cref="For"/> after it, never at the same time (one refresh at a time).
/// </summary>
public sealed class ServiceCache(Func<Dictionary<int, List<HostedService>>> read, Func<long> clockMs, Func<long> fileTimeUtc)
{
    public const long MaxAgeMs = 2000;
    Dictionary<int, List<HostedService>>? _byPid;
    long _readMs, _readFileTime;
    bool _due = true;

    public ServiceCache() : this(Services.ByProcess, () => Environment.TickCount64, () => DateTime.UtcNow.ToFileTimeUtc()) { }

    /// <summary>The next <see cref="Refresh"/> reads again, whatever its age; until then <see cref="For"/> keeps answering from the last reading.</summary>
    public void Invalidate() => _due = true;

    /// <summary>Reads again when due; then <see cref="For"/> answers from that reading.</summary>
    public void Refresh()
    {
        if (!_due && clockMs() - _readMs < MaxAgeMs) return;
        _readFileTime = fileTimeUtc(); // before reading: a process created during the reading counts as after it
        _byPid = read();
        _readMs = clockMs();
        _due = false;
    }

    /// <summary>The services of the process with this id and creation time (FILETIME, as the snapshot gives it).</summary>
    public IReadOnlyList<HostedService> For(int pid, long createTime) =>
        _byPid is not null && createTime <= _readFileTime && _byPid.TryGetValue(pid, out var list) ? list : Array.Empty<HostedService>();
}
