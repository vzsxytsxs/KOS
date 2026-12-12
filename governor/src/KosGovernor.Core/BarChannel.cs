using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace KosGovernor.Core;

/// <summary>
/// What KOS Engine hands KosBar.exe (shell\bar\BarCore.h, one way): a block in an unnamed section that only SYSTEM and administrators
/// may open, written about once a second with a sequence (odd while writing), and a read-only duplicate of its handle posted to
/// KosBar's window. No name another program could take first, nothing KosBar can write, nothing it sends back. The engine writes
/// only what <c>Parse</c> in BarCore.cpp accepts (readings clamped, names cut and stripped of control characters): the tests read the
/// engine's blocks back with that parser.
/// </summary>
internal sealed class BarChannel : IDisposable
{
    internal const uint Magic = 0x5241424B, Version = 1; // "KBAR"
    internal const int MaxBatteries = 8, NameChars = 40, BatteryBytes = 92, BlockBytes = 40 + MaxBatteries * BatteryBytes, SectionBytes = 4096;
    /// <summary>WM_APP + 0x19; wParam = <see cref="Cookie"/>, lParam = the handle's value in KosBar's process.</summary>
    internal const uint ChannelMessage = 0x8000 + 0x19;
    internal const nint Cookie = 0x4B424152;
    const byte FlagCharging = 1, FlagAsleep = 2, FlagLow = 4;
    const string HostClass = "KosBar.Host";

    internal readonly record struct Battery(uint Id, int Percent, bool Charging, bool Asleep, bool Low, TrayGlyph Kind, int WarnAt, string Name);

    /// <summary>BarCore's Glyph order (Other first), not <see cref="TrayGlyph"/>'s.</summary>
    internal static byte Glyph(TrayGlyph g) => g switch
    {
        TrayGlyph.Mouse => 1, TrayGlyph.Headset => 2, TrayGlyph.Keyboard => 3, TrayGlyph.Controller => 4, _ => 0,
    };

    /// <summary>The block with an even <paramref name="sequence"/>, exactly as KosBar reads it (pure: the tests parse it).</summary>
    internal static byte[] Block(uint sequence, ulong written, int gpuLoad, int gpuTemp, int cpuTemp, IReadOnlyList<Battery> batteries)
    {
        var b = new byte[BlockBytes];
        var s = b.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(s, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], Version);
        BinaryPrimitives.WriteUInt32LittleEndian(s[8..], BlockBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(s[12..], sequence & ~1u);
        BinaryPrimitives.WriteUInt64LittleEndian(s[16..], written);
        BinaryPrimitives.WriteInt32LittleEndian(s[24..], Reading(gpuLoad, 100));
        BinaryPrimitives.WriteInt32LittleEndian(s[28..], Reading(gpuTemp, 150));
        BinaryPrimitives.WriteInt32LittleEndian(s[32..], Reading(cpuTemp, 150));
        var count = Math.Min(batteries.Count, MaxBatteries);
        BinaryPrimitives.WriteUInt32LittleEndian(s[36..], (uint)count);
        for (var i = 0; i < count; i++)
        {
            var d = batteries[i];
            var at = s.Slice(40 + i * BatteryBytes, BatteryBytes);
            BinaryPrimitives.WriteUInt32LittleEndian(at, d.Id);
            BinaryPrimitives.WriteInt16LittleEndian(at[4..], (short)Math.Clamp(d.Percent, 0, 100));
            at[6] = (byte)((d.Charging ? FlagCharging : 0) | (d.Asleep ? FlagAsleep : 0) | (d.Low ? FlagLow : 0));
            at[7] = Glyph(d.Kind);
            BinaryPrimitives.WriteUInt16LittleEndian(at[8..], (ushort)Math.Clamp(d.WarnAt, 0, 100));
            var name = Name(d.Name);
            for (var c = 0; c < name.Length; c++) BinaryPrimitives.WriteUInt16LittleEndian(at[(12 + c * 2)..], name[c]); // the rest stays zero
        }
        return b;
    }

    static int Reading(int value, int max) => value < 0 || value > max ? -1 : value;

    /// <summary>A device name as KosBar takes it: no control characters (C0, DEL, C1), at most <see cref="NameChars"/> - 1 characters.</summary>
    internal static string Name(string? name)
    {
        var clean = new string((name ?? "").Where(c => c >= 0x20 && !(c >= 0x7F && c < 0xA0)).ToArray()).Trim();
        if (clean.Length >= NameChars) clean = clean[..(NameChars - 1)];
        if (clean.Length > 0 && char.IsHighSurrogate(clean[^1])) clean = clean[..^1]; // never half a character
        return clean;
    }

    // ---------- the section ----------
    readonly IntPtr _section, _view;
    uint _sequence;

    /// <summary>
    /// The unnamed section, readable and writable by SYSTEM and administrators only (the engine is one), owned by Administrators: an owner
    /// may rewrite the access list, so the user's own account never is one. The engine only writes it, never reads back what is in it.
    /// </summary>
    public BarChannel()
    {
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW("O:BAD:P(A;;GA;;;SY)(A;;GA;;;BA)", 1, out var sd, IntPtr.Zero))
            throw new System.ComponentModel.Win32Exception();
        try
        {
            var sa = new SecurityAttributes { nLength = Marshal.SizeOf<SecurityAttributes>(), lpSecurityDescriptor = sd };
            _section = CreateFileMappingW(new IntPtr(-1), ref sa, 0x04, 0, SectionBytes, null); // PAGE_READWRITE
            if (_section == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        }
        finally { LocalFree(sd); }
        _view = MapViewOfFile(_section, 0x0002, 0, 0, SectionBytes); // FILE_MAP_WRITE
        if (_view == IntPtr.Zero)
        {
            var error = Marshal.GetLastWin32Error();
            CloseHandle(_section);
            throw new System.ComponentModel.Win32Exception(error);
        }
    }

    internal IntPtr Section => _section;

    /// <summary>Writes a block: the sequence goes odd, the body, then even again (KosBar keeps a copy only between two equal even ones).</summary>
    public void Write(ulong written, int gpuLoad, int gpuTemp, int cpuTemp, IReadOnlyList<Battery> batteries)
    {
        var block = Block(0, written, gpuLoad, gpuTemp, cpuTemp, batteries);
        _sequence = (_sequence + 1) | 1;
        Marshal.WriteInt32(_view, 12, (int)_sequence); // odd: being written
        Thread.MemoryBarrier();
        Marshal.Copy(block, 0, _view, 12);
        Marshal.Copy(block, 16, _view + 16, BlockBytes - 16);
        Thread.MemoryBarrier();
        Marshal.WriteInt32(_view, 12, (int)++_sequence); // even
    }

    /// <summary>
    /// Hands KosBar a read-only handle: duplicated straight into its process (<paramref name="process"/>, the handle BarHost kept since it
    /// started it, so <paramref name="pid"/> can't be another program's yet), then posted to its own window (found by class and checked to
    /// be that process's). False when its window isn't there yet (try again later).
    /// </summary>
    public bool HandTo(IntPtr process, int pid)
    {
        var window = Host(pid);
        if (window == IntPtr.Zero) return false;
        if (!DuplicateHandle(GetCurrentProcess(), _section, process, out var remote, 0x0004, false, 0)) // FILE_MAP_READ
            throw new System.ComponentModel.Win32Exception();
        if (PostMessageW(window, ChannelMessage, Cookie, remote)) return true;
        DuplicateHandle(process, remote, IntPtr.Zero, out _, 0, false, 0x1); // DUPLICATE_CLOSE_SOURCE: not left open in KosBar
        return false;
    }

    /// <summary>KosBar's own window in process <paramref name="pid"/> (a window of that class in another process is never it).</summary>
    static IntPtr Host(int pid)
    {
        var window = IntPtr.Zero;
        while ((window = FindWindowExW(IntPtr.Zero, window, HostClass, null)) != IntPtr.Zero)
            if (GetWindowThreadProcessId(window, out var owner) != 0 && owner == (uint)pid) return window;
        return IntPtr.Zero;
    }

    /// <summary>Asks KosBar to end (WM_CLOSE to its window); false when its window isn't there.</summary>
    internal static bool AskToClose(int pid) => Host(pid) is var w && w != IntPtr.Zero && PostMessageW(w, 0x0010, 0, IntPtr.Zero);

    /// <summary>WM_CLOSE to every KosBar window there is (called only while the engine has none of its own running); how many.</summary>
    internal static int AskOthersToClose()
    {
        int asked = 0;
        var window = IntPtr.Zero;
        while ((window = FindWindowExW(IntPtr.Zero, window, HostClass, null)) != IntPtr.Zero)
            if (PostMessageW(window, 0x0010, 0, IntPtr.Zero)) asked++;
        return asked;
    }

    /// <summary>
    /// KosBar's window didn't answer a WM_NULL within 1 s. Its window is a child of the taskbar, so a hung KosBar can hold the taskbar up.
    /// Windows' own hung test (IsHungAppWindow) never saw a suspended KosBar in the KOS-test VM, even with messages posted to it, so this
    /// asks; it holds only the widget's own thread, at most 1 s.
    /// </summary>
    internal static bool Hung(int pid)
    {
        var w = Host(pid);
        return w != IntPtr.Zero && NotAnswering(SendMessageTimeoutW(w, 0, 0, IntPtr.Zero, 0x0002 | 0x0001, 1000, out _), Marshal.GetLastWin32Error()); // WM_NULL, SMTO_ABORTIFHUNG | SMTO_BLOCK
    }

    /// <summary>SendMessageTimeout's answer: failed with ERROR_TIMEOUT (1460) or no error (aborted as hung). A window that just closed (1400) isn't hung.</summary>
    internal static bool NotAnswering(IntPtr result, int error) => result == IntPtr.Zero && error is 1460 or 0;

    public void Dispose()
    {
        if (_view != IntPtr.Zero) UnmapViewOfFile(_view);
        if (_section != IntPtr.Zero) CloseHandle(_section);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SecurityAttributes { public int nLength; public IntPtr lpSecurityDescriptor; public int bInheritHandle; }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, uint revision, out IntPtr sd, IntPtr size);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFileMappingW(IntPtr file, ref SecurityAttributes sa, uint protect, uint high, uint low, string? name);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern IntPtr MapViewOfFile(IntPtr section, uint access, uint high, uint low, nuint bytes);
    [DllImport("kernel32.dll")] internal static extern bool UnmapViewOfFile(IntPtr view);
    [DllImport("kernel32.dll")] internal static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] internal static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool DuplicateHandle(IntPtr sourceProcess, IntPtr source, IntPtr targetProcess, out IntPtr target, uint access, bool inherit, uint options);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SendMessageTimeoutW(IntPtr hwnd, uint msg, nint w, IntPtr l, uint flags, uint timeoutMs, out nint result);
    [DllImport("user32.dll", SetLastError = true)] static extern bool PostMessageW(IntPtr hwnd, uint msg, nint w, IntPtr l);
}
