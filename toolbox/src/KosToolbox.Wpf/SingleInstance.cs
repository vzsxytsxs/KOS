using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;

namespace KosToolbox.Views;

/// <summary>
/// One window per KOS app (KOS Toolbox, KOS Firewall, KOS Builder): a second start brings the first one's window to the front and exits, as
/// KOS Governor's interface does. KOS Toolbox started with "--equalizer" (KOS Engine's tray) also asks the first one to open Audio › Equalizer:
/// a second event, which carries nothing but "open that tab". Started with something else to open ("--page stability": KOS Engine's session
/// notice; KOS Start's and KOS Bar's buttons), it hands those arguments over too, in a small shared memory: the first copy opens them as if it
/// had been started with them, so they can only choose a page it has.
/// <para>
/// Where the names live: an elevated copy keeps its mutex and events in a private namespace of this session that only an elevated
/// administrator's process can create or open (<see cref="AdminPrefix"/>), so a process without administrator rights can't make them first
/// to stop the app from starting or to signal its window. It also holds the session's plain mutex name, so a start without administrator
/// rights still finds it (and, finding no event it may use, brings its window forward by path). An unelevated copy (only KOS Toolbox runs so) uses the
/// session's plain names: whatever could make those first runs as the same user and could do as much to that copy anyway.
/// </para>
/// </summary>
public static class SingleInstance
{
    static Mutex? _running, _plain;
    static EventWaitHandle? _show, _equalizer, _open;
    static MemoryMappedFile? _request;
    const int RequestBytes = 2048;
    const string Plain = @"Local\";

    /// <summary>
    /// True for the first copy (call <see cref="ShowOnRequest"/> once its window exists). False when the app already runs: its
    /// window was asked to come to the front (and, with <paramref name="equalizer"/>, to open the Equalizer tab, or what <paramref name="open"/> names), and this start should exit.
    /// </summary>
    public static bool Claim(string app, bool equalizer = false, IReadOnlyList<string>? open = null)
    {
        var prefix = Plain;
        if (Elevation.IsAdmin)
        {
            if (AdminPrefix() is not { } admin)
            {
                Core.Persistence.Log.Warn("Single instance: Windows refused the private namespace for the names; this copy runs on its own.");
                return true; // never the plain names, which another process may have made first: at worst a second window
            }
            prefix = admin;
        }
        bool first;
        try { _running = new Mutex(false, $"{prefix}{app}.Ui", out first); }
        catch (UnauthorizedAccessException) { first = false; } // a copy runs as administrator and this one doesn't
        if (first)
        {
            _show = new EventWaitHandle(false, EventResetMode.AutoReset, $"{prefix}{app}.ShowUi");
            _equalizer = Own($"{prefix}{app}.ShowEqualizer");
            _request = OwnRequest($"{prefix}{app}.Request");
            _open = _request is null ? null : Own($"{prefix}{app}.Open");
            if (prefix != Plain) // so a start without administrator rights finds this copy (made here, only administrators may open it)
                try { _plain = new Mutex(false, $"{Plain}{app}.Ui"); }
                catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { } // another object by that name: such a start opens its own window
            return true;
        }
        AllowSetForegroundWindow(-1); // this start is in front (the user just started it): the first copy may take the focus
        Reach(app, equalizer, prefix, () => Core.Execution.KosApps.Focus(app + ".exe", Environment.ProcessPath), open);
        return false;
    }

    /// <summary>
    /// A start that found the app running asks it to come forward. When this start isn't elevated and the running copy is, that copy's
    /// events are in its private namespace (or, from before Phase 17c, the administrator's), so its window is focused from here by path:
    /// with UAC on, such a start may open the elevated copy's plain mutex (seen in the VM) and then finds no event under the plain names.
    /// </summary>
    internal static void Reach(string app, bool equalizer, string prefix, Action focus, IReadOnlyList<string>? open = null)
    {
        try { Ask(app, equalizer, prefix, open); }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { focus(); } // or it's closing: no window, nothing happens
    }

    /// <summary>
    /// An event only when this call made it: one that already exists was made by another process first. For the plain names that is how
    /// the unelevated Equalizer event stays safe (perhaps made by a process that isn't elevated, to switch an elevated window's page
    /// whenever it likes, before Phase 17c moved the elevated copy's names into the private namespace): it isn't listened to (the tray then
    /// only brings the window forward).
    /// </summary>
    internal static EventWaitHandle? Own(string name)
    {
        try
        {
            var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var made);
            if (made) return handle;
            handle.Dispose();
        }
        catch (Exception e) when (e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException) { } // another object by that name
        return null;
    }

    /// <summary>The memory a second start leaves its arguments in; null, as <see cref="Own"/>, when another process made it first.</summary>
    internal static MemoryMappedFile? OwnRequest(string name)
    {
        try { return MemoryMappedFile.CreateNew(name, RequestBytes); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The arguments left there; none when they don't read as such (nothing left, or longer than fits).</summary>
    internal static string[] Requested(MemoryMappedFile request)
    {
        using var view = request.CreateViewStream(0, RequestBytes, MemoryMappedFileAccess.Read);
        using var reader = new BinaryReader(view);
        var length = reader.ReadInt32();
        return length is <= 0 or > RequestBytes - 4 ? [] : System.Text.Encoding.UTF8.GetString(reader.ReadBytes(length)).Split('\n');
    }

    /// <summary>False, with nothing written, when there is nothing to leave or it doesn't fit.</summary>
    static bool Leave(string name, IReadOnlyList<string> args)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(string.Join('\n', args));
        if (bytes.Length is 0 or > RequestBytes - 4) return false;
        using var request = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Write);
        using var view = request.CreateViewStream(0, RequestBytes, MemoryMappedFileAccess.Write);
        using var writer = new BinaryWriter(view);
        writer.Write(bytes.Length);
        writer.Write(bytes);
        return true;
    }

    /// <summary>
    /// Asks the running copy to come to the front, first to open the Equalizer tab when <paramref name="equalizer"/>, or what <paramref name="open"/> names. A copy
    /// without those events (an older KOS Toolbox, still open during an update) only comes to the front.
    /// </summary>
    internal static void Ask(string app, bool equalizer, string prefix = Plain, IReadOnlyList<string>? open = null)
    {
        if (!equalizer && open is { Count: > 0 } && EventWaitHandle.TryOpenExisting($"{prefix}{app}.Open", out var asked))
            using (asked)
                try { if (Leave($"{prefix}{app}.Request", open)) asked.Set(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // it is closing
        if (equalizer && EventWaitHandle.TryOpenExisting($"{prefix}{app}.ShowEqualizer", out var tab))
            using (tab) tab.Set();
        using var show = EventWaitHandle.OpenExisting($"{prefix}{app}.ShowUi");
        show.Set();
    }

    /// <summary>Lets a new copy start while this one closes (restarting as administrator).</summary>
    public static void Release()
    {
        _running?.Dispose();
        _running = null;
        _plain?.Dispose();
        _plain = null;
    }

    /// <summary>Brings the window to the front whenever another start asks; <paramref name="openEqualizer"/> runs (on the window's thread) when it asks for the Equalizer tab,
    /// <paramref name="openArguments"/> when it was started with something else to open.</summary>
    public static void ShowOnRequest(Window window, Action? openEqualizer = null, Action<string[]>? openArguments = null)
    {
        if (_show is not { } show) return;
        var events = new List<WaitHandle> { show };
        var asks = new List<Action?> { null };
        if (_equalizer is { } equalizer) { events.Add(equalizer); asks.Add(openEqualizer); }
        if (_open is { } open && _request is { } request && openArguments is not null) { events.Add(open); asks.Add(() => openArguments(Requested(request))); }
        var all = events.ToArray();
        new Thread(() =>
        {
            while (true)
            {
                var which = WaitHandle.WaitAny(all);
                window.Dispatcher.BeginInvoke(() =>
                {
                    asks[which]?.Invoke();
                    if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                    window.Activate();
                });
            }
        }) { IsBackground = true, Name = "Show window" }.Start();
    }

    // ---------- the elevated copies' private namespace ----------

    const string Alias = "TheKOS.SingleInstance";
    static string? _adminPrefix;

    /// <summary>
    /// "TheKOS.SingleInstance\" for names in this session's private namespace, made or opened once and kept open for the process; null when
    /// Windows refuses it. Its boundary needs the Administrators group enabled and a high integrity level, both of which only an elevated
    /// administrator's token has, so nothing else can make it first; its security descriptor lets only Administrators and SYSTEM open it.
    /// </summary>
    internal static string? AdminPrefix()
    {
        if (_adminPrefix is not null) return _adminPrefix;
        var boundary = CreateBoundaryDescriptorW($"TheKOS.SingleInstance.{Process.GetCurrentProcess().SessionId}", 0); // one per session, as Local\ is
        if (boundary == IntPtr.Zero) return null;
        try
        {
            if (!AddSIDToBoundaryDescriptor(ref boundary, Sid(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)))
                || !AddIntegrityLabelToBoundaryDescriptor(ref boundary, Sid(new SecurityIdentifier("S-1-16-12288")))) return null; // High
            if (!ConvertStringSecurityDescriptorToSecurityDescriptorW("D:(A;;GA;;;BA)(A;;GA;;;SY)S:(ML;;NWNR;;;HI)", 1, out var sd, IntPtr.Zero)) return null;
            try
            {
                var attributes = new SecurityAttributes { Length = Marshal.SizeOf<SecurityAttributes>(), Descriptor = sd };
                for (var attempt = 0; attempt < 3; attempt++) // made by another copy, or that copy closed it between the two calls
                {
                    if (CreatePrivateNamespaceW(ref attributes, boundary, Alias) != IntPtr.Zero || OpenPrivateNamespaceW(boundary, Alias) != IntPtr.Zero)
                        return _adminPrefix = Alias + @"\";
                    if (Marshal.GetLastWin32Error() is 5) return null; // access denied: this token isn't an elevated administrator's
                }
                return null;
            }
            finally { LocalFree(sd); }
        }
        finally { DeleteBoundaryDescriptor(boundary); }
    }

    static byte[] Sid(SecurityIdentifier sid)
    {
        var bytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(bytes, 0);
        return bytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SecurityAttributes { public int Length; public IntPtr Descriptor; public int Inherit; }

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateBoundaryDescriptorW(string name, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AddSIDToBoundaryDescriptor(ref IntPtr boundary, byte[] sid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AddIntegrityLabelToBoundaryDescriptor(ref IntPtr boundary, byte[] label);
    [DllImport("kernel32.dll")] static extern void DeleteBoundaryDescriptor(IntPtr boundary);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreatePrivateNamespaceW(ref SecurityAttributes attributes, IntPtr boundary, string alias);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenPrivateNamespaceW(IntPtr boundary, string alias);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, uint revision, out IntPtr descriptor, IntPtr size);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);

    /// <summary>Starts this app again as administrator and closes this copy (refused while a change runs; UAC cancelled: stays).</summary>
    public static void RestartAsAdmin()
    {
        if (TweakEngine.Instance.IsBusy) { Toasts.Show(Txt.ChangeInProgress, ToastKind.Warning); return; }
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Release(); // the new copy may start before this one has closed
            System.Windows.Application.Current.Shutdown();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { /* UAC cancelled: stays as it is */ }
    }
}
