using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace KosGovernor.Core;

/// <summary>
/// KOS Shell's dark mode for Windows' own programs, one switch on the toolbox's Tweaks › Visuals page
/// (HKCU\Software\TheKOS\Shell: DarkWindows = 1; DarkModern = 1 with it: the Modern style, otherwise Classic), and a second one for the
/// Open and Save windows of other programs (DarkFileDialogs = 1, only with the first).
/// <list type="bullet">
/// <item>While the switch is on, an out-of-context window event hook (it loads nothing anywhere) tells the tray thread when a top-level
/// window is shown. A window of one of Windows' own programs gets KosShell.dll through a hook on that window's thread only (DarkHook),
/// removed after one message. Which programs those are is one rule, the DLL's (its DarkTarget export, shell\DarkTarget.h): in the
/// Windows folder, owned by TrustedInstaller, not on its list of exceptions; the DLL asks it again inside the process.</item>
/// <item>Never a process of another user or SYSTEM, a protected one, a 32-bit one (<see cref="Ordinary"/>), nor a console window.</item>
/// <item>File Explorer only once it shows a dialog (#32770) or a folder window (CabinetWClass): the DLL then darkens only dialogs and Control
/// Panel's pages there. rundll32 only while it runs a
/// Control Panel applet.</item>
/// <item>No game KOS knows gets the DLL, and no program outside the Windows folder but for the second switch: there only when it shows Windows'
/// Open or Save window (FileDialogHook), never while gamemode is on, never a game nor an anti-cheat (<see cref="FileDialogs"/>).</item>
/// <item>Off, and the other style, reach the windows already open: each thread that has one gets the hook and the message once more
/// (<see cref="TellAll"/>). Another program's Open or Save window stays as it is until it's closed.</item>
/// <item>A second instance does the same for KOS Shell's folder fix (NoBlankFolders = 1, shell\KosFolders.cpp): File Explorer gets the DLL
/// through FolderHook once it shows a folder window (CabinetWClass). A third one, for the context menu icons (MenuIcons = 1,
/// shell\KosMenus.cpp), through MenuHook as soon as Explorer shows its taskbar (Shell_TrayWnd), so the first menu already has icons.</item>
/// </list>
/// Runs on the tray thread (the window events arrive there).
/// </summary>
internal sealed unsafe class DarkApps
{
    /// <summary>Dark mode's switches, as <see cref="Wanted"/> gives them to <see cref="Sync"/>.</summary>
    internal const string Windows = "DarkWindows", Modern = "DarkModern", OtherDialogs = "DarkFileDialogs";

    /// <summary>The folder fix's switch: File Explorer only.</summary>
    internal static readonly (string Value, string[] Paths)[] FolderApps = [("NoBlankFolders", ["explorer.exe"])];

    /// <summary>The context menu icons' switch: File Explorer only, started when its taskbar shows (Shell_TrayWnd).</summary>
    internal static readonly (string Value, string[] Paths)[] MenuApps = [("MenuIcons", ["explorer.exe"])];

    /// <summary>The full paths whose switch is 1 (any thread); without a table, dark mode's switches that are on.</summary>
    public static string[] Wanted((string Value, string[] Paths)[]? table = null)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\TheKOS\Shell");
            return table is null ? Switches(name => key?.GetValue(name)) : Paths(table, name => key?.GetValue(name), Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        }
        catch { return []; }
    }

    /// <summary>The style and the file dialogs' switch count only with dark mode itself.</summary>
    internal static string[] Switches(Func<string, object?> value)
    {
        if (value(Windows) is not 1) return [];
        return [Windows, .. new[] { Modern, OtherDialogs }.Where(name => value(name) is 1)];
    }

    internal static string[] Paths((string Value, string[] Paths)[] table, Func<string, object?> value, string windows) =>
        table.Where(a => value(a.Value) is int v && v == 1).SelectMany(a => a.Paths).Select(p => Path.Combine(windows, p)).ToArray();

    /// <summary>
    /// Whether this window's process gets the DLL for the folder fix or the menu icons: true yes, false no; null not yet (File Explorer
    /// before a window of the trigger class: asked again at its next window).
    /// </summary>
    internal static bool? Wants(string[] wanted, string exe, string windowClass, string explorerTrigger) =>
        !wanted.Contains(exe, StringComparer.OrdinalIgnoreCase) ? false : windowClass == explorerTrigger ? true : null;

    /// <summary>What a window gets: nothing ever, nothing yet (asked again at the process's next dialog), dark mode, or dark mode for its Open or Save window only.</summary>
    internal enum Verdict { Never, NotYet, Program, FileDialog }

    /// <summary>Dark mode's answer for a window. <paramref name="target"/>: the DLL's rule for this exe (0 no, 1 one of Windows' programs, 2 File Explorer).</summary>
    internal static Verdict Dark(string[] wanted, int target, string windowClass, Func<bool> ordinary, Func<bool> otherProgram, Func<bool> fileDialog)
    {
        if (!wanted.Contains(Windows)) return Verdict.Never;
        if (target is 1 or 2)
        {
            // A console's window says it belongs to the program running in it, but conhost draws it.
            if (windowClass is "ConsoleWindowClass" or "PseudoConsoleWindow" || (target == 2 && windowClass is not (Dialog or FolderWindow))) return Verdict.NotYet;
            return ordinary() ? Verdict.Program : Verdict.Never;
        }
        if (!wanted.Contains(OtherDialogs)) return Verdict.Never;
        if (windowClass != Dialog) return Verdict.NotYet;
        if (!ordinary()) return Verdict.Never;
        return otherProgram() && fileDialog() ? Verdict.FileDialog : Verdict.NotYet;
    }

    const string Dialog = "#32770", FolderWindow = "CabinetWClass";
    /// <summary>In the WM_NULL that starts the DLL, so it can tell it from another program's (the same value in shell\KosDark.cpp).</summary>
    static readonly IntPtr Mark = 0x4B4F53;
    /// <summary>In the same message: what the DLL does there (the same values in shell\KosDark.cpp).</summary>
    internal enum Style { Classic = 1, Modern = 2, Off = 3 }
    internal static Style StyleOf(string[] wanted) => !wanted.Contains(Windows) ? Style.Off : wanted.Contains(Modern) ? Style.Modern : Style.Classic;

    // ---------- File Explorer's crash guard ----------
    SafeProcessHandle? _explorer;
    long _explorerCreated, _explorerLoaded;
    bool _explorerRefused;
    int _explorerCrashes;

    /// <summary>
    /// File Explorer gets the DLL, unless the one before it ended within 30 s of getting it: then no other does until the switch is
    /// turned off and on. So too from the second one that ended with an error, however long after: the DLL may have had nothing to do until a
    /// page of Control Panel was opened. shortcut: kept in memory, so the engine's next start tries once more; a journal as ShellHost's if that isn't enough.
    /// </summary>
    internal bool GuardExplorer(int pid, long created)
    {
        if (created == _explorerCreated) return true;
        if (_explorer is { } last && Native.GetProcessTimes(last, out _, out var ended, out _, out _) && ended != 0 && GetExitCodeProcess(last, out var code) && Failed(_explorerLoaded, ended, code, ref _explorerCrashes))
        {
            if (!_explorerRefused) Log.Warn($"{_label}: File Explorer ended right after KOS Shell went into it, or with an error twice; its dialogs and Control Panel's pages stay as Windows draws them until the switch is turned off and on.");
            _explorerRefused = true;
        }
        if (_explorerRefused) return false;
        _explorer?.Dispose();
        _explorer = ProcessControl.Open(pid, Native.ProcessQueryLimited);
        (_explorerCreated, _explorerLoaded) = (created, DateTime.UtcNow.ToFileTimeUtc());
        return true;
    }

    static bool IsExplorer(string exe) => Path.GetFileName(exe).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether that File Explorer's end counts against the DLL: not when it closed normally (code 0: a folder window's own process, when
    /// Windows is set to use one). shortcut: one File Explorer is remembered, so with such processes the desktop's own may not be; a record
    /// for each if that is ever seen. An exit code of 0xC0000000 and up is an error of Windows' own.</summary>
    internal static bool Failed(long loaded, long ended, uint code, ref int crashes)
    {
        if (code >= 0xC0000000) crashes++;
        return (code != 0 && EndedSoon(loaded, ended)) || crashes >= 2;
    }

    /// <summary>File times; <paramref name="ended"/> 0: still running.</summary>
    internal static bool EndedSoon(long loaded, long ended) => ended != 0 && ended - loaded < TimeSpan.FromSeconds(30).Ticks;

    /// <summary>
    /// A program outside Windows whose Open and Save windows may go dark: not while gamemode is on, not in the Windows folder (the rule
    /// already said no there), not a game (the game list, a library game's folder, a store's games folder) nor an anti-cheat.
    /// </summary>
    internal static bool FileDialogs(string exe, string windows, bool gamemode, Func<string, bool> isGame, IReadOnlyList<LibraryGame> library)
    {
        var name = Path.GetFileName(exe);
        return !gamemode && !GameLibrary.InFolder(exe, windows) && !GamemodeSystem.IsAntiCheat(name) && !isGame(name) && GameLibrary.Owner(library, exe) is null
            && !StoreFolders.Any(f => exe.Contains(f, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Where the stores put games, for one the library doesn't know yet.</summary>
    static readonly string[] StoreFolders = [@"\steamapps\", @"\Epic Games\", @"\Riot Games\", @"\XboxGames\", @"\WindowsApps\", @"\GOG Galaxy\Games\", @"\GOG Games\", @"\EA Games\", @"\Origin Games\",
        @"\Ubisoft Game Launcher\games\", @"\Rockstar Games\", @"\Battle.net\", @"\EasyAntiCheat", @"\BattlEye\"];

    /// <summary>What dark mode asks about other programs (tray thread); null: never into one.</summary>
    public Func<string, bool>? OtherProgram { get; set; }

    readonly WinEventProc _callback;
    /// <summary>Processes (id and start time) already decided; true: waiting for a window of the trigger class.</summary>
    readonly Dictionary<(int Pid, long Created), bool> _seen = new();
    /// <summary>Programs that didn't answer in time (starting, most often) and how often they were asked; their windows, for the next try.</summary>
    readonly Dictionary<(int Pid, long Created), int> _asked = new();
    readonly List<IntPtr> _busy = new();
    /// <summary>The File Explorers told about a folder window: the DLL sees the next ones by itself (dialogs come on threads of their own).</summary>
    readonly HashSet<(int Pid, long Created)> _inFolders = new();
    const int MaxAsked = 8;
    string[] _wanted = [];
    IntPtr _hook, _module, _proc, _dialogProc;
    delegate* unmanaged<char*, char*, int> _target;
    bool _refusalLogged;

    /// <summary>The DLL's hook export this instance loads with, its log prefix, and the window class that loads it into File Explorer.</summary>
    readonly string _export, _label, _trigger;

    public DarkApps(string export = "DarkHook", string label = "Dark mode", string explorerTrigger = "#32770")
    {
        (_export, _label, _trigger) = (export, label, explorerTrigger);
        _callback = OnEvent; // reference kept: Windows calls it while the hook exists
    }

    /// <summary>The switches changed (tray thread).</summary>
    public void Sync(string[] wanted)
    {
        var was = _wanted;
        _wanted = wanted;
        if (_target != null && News(was, wanted) is { } news) TellAll(news);
        if (wanted.Length == 0)
        {
            _explorerRefused = false;
            _explorerCrashes = 0;
            _explorer?.Dispose();
            _explorer = null;
            _explorerCreated = 0;
            if (_hook != IntPtr.Zero) { UnhookWinEvent(_hook); _hook = IntPtr.Zero; }
            return;
        }
        if (!LoadDll()) return;
        if (_hook == IntPtr.Zero)
            _hook = SetWinEventHook(EventObjectShow, EventObjectShow, IntPtr.Zero, _callback, 0, 0, WineventOutOfContext | WineventSkipOwnProcess);
        // Apps a switch now covers may be open already (a process that's dark already gets the hook again; the DLL starts once).
        _seen.Clear();
        _asked.Clear(); _busy.Clear(); _inFolders.Clear();
        EnumWindows((h, _) =>
        {
            try { if (IsWindowVisible(h)) Consider(h); }
            catch (Exception ex) { Log.Error($"{_label} check failed", ex); } // never through Windows' own code
            return true;
        }, IntPtr.Zero);
    }

    /// <summary>What the programs that already have the DLL must be told when the switches change: off or the other style; null: nothing.</summary>
    internal static Style? News(string[] was, string[] wanted) => was.Contains(Windows) && StyleOf(was) != StyleOf(wanted) ? StyleOf(wanted) : null;

    /// <summary>Each thread with a window, in the programs that have the DLL, is told once: off, or the other style. One that doesn't answer keeps
    /// its look until it's closed, and so do that program's other threads and, after 3 s in all (the tray thread waits), the rest.</summary>
    void TellAll(Style style)
    {
        var threads = new HashSet<uint>();
        var programs = new Dictionary<uint, SafeProcessHandle?>(); // held to the end: a process id isn't another program's meanwhile. Null: not one of them
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            EnumWindows((hwnd, _) =>
            {
                try
                {
                    if (clock.ElapsedMilliseconds > 3000) { Log.Warn($"{_label}: not every open program could be told in time; the rest change when they're opened again."); return false; }
                    var thread = GetWindowThreadProcessId(hwnd, out var pid);
                    if (thread == 0 || !threads.Add(thread)) return true;
                    if (!programs.TryGetValue(pid, out var program)) programs[pid] = program = Having((int)pid, style);
                    if (program is null || Tell(hwnd, thread, pid, _proc, style, 200) == true) return true;
                    Log.Warn($"{_label}: pid {pid} didn't answer; its windows keep their look until they're closed.");
                    program.Dispose();
                    programs[pid] = null;
                }
                catch (Exception ex) { Log.Error($"{_label}: an open program couldn't be told", ex); } // never through Windows' own code
                return true;
            }, IntPtr.Zero);
        }
        finally { foreach (var program in programs.Values) program?.Dispose(); }
    }

    /// <summary>The process, held open, when it's a program dark mode goes into that has this build of the DLL. File Explorer may have it for
    /// KOS Start or the taskbar alone: it's told a style only when the crash guard let dark mode into it.</summary>
    SafeProcessHandle? Having(int pid, Style style)
    {
        var process = ProcessControl.Open(pid, Native.ProcessQueryLimited);
        if (process is null) return null;
        var keep = false;
        try
        {
            var name = new StringBuilder(1024);
            var size = name.Capacity;
            keep = Native.QueryFullProcessImageName(process, 0, name, ref size) && Target(name.ToString(), process) is 1 or 2 && Ordinary(process) && LoadedBuild(pid) is true
                && (style == Style.Off || !IsExplorer(name.ToString()) || (!_explorerRefused && Native.GetProcessTimes(process, out var created, out _, out _, out _) && created == _explorerCreated));
            return keep ? process : null;
        }
        finally { if (!keep) process.Dispose(); }
    }

    /// <summary>The DLL's hook on that one thread, one message to its window, the hook gone. Null: no hook; false: no answer in time.</summary>
    bool? Tell(IntPtr hwnd, uint thread, uint pid, IntPtr proc, Style style, uint wait)
    {
        // The thread is held open and checked to be that process's: a thread id reused by another process never gets the hook.
        using var owner = ThreadControl.Open((int)thread, Native.ThreadQueryLimited);
        if (owner is null || GetProcessIdOfThread(owner) != pid) return null;
        var hook = SetWindowsHookEx(4, proc, _module, thread); // WH_CALLWNDPROC
        if (hook == IntPtr.Zero) { Log.Warn($"{_label}: pid {pid} couldn't be hooked (error {Marshal.GetLastWin32Error()})."); return null; }
        // WM_NULL, SMTO_ABORTIFHUNG: the hook runs in the app. Short: the tray thread waits (the killswitch hotkey arrives there too).
        try { return SendMessageTimeout(hwnd, 0, Mark, (IntPtr)(int)style, 2, wait, out _) != IntPtr.Zero; }
        finally { UnhookWindowsHookEx(hook); }
    }

    void OnEvent(IntPtr hook, uint e, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero || GetAncestor(hwnd, 2) != hwnd) return; // OBJID_WINDOW, CHILDID_SELF, GA_ROOT
        try { using (TaskMeter.Measure(EngineTask.Shell)) Consider(hwnd); }
        catch (Exception ex) { Log.Error($"{_label} check failed", ex); }
    }

    /// <summary>Asks again the programs that were busy (every engine tick, on the tray thread): shorter waits than the first one.</summary>
    public void TryAgain()
    {
        if (_busy.Count == 0) return;
        var windows = _busy.ToArray();
        _busy.Clear();
        foreach (var hwnd in windows) OnEvent(IntPtr.Zero, 0, hwnd, 0, 0, 0, 0);
    }

    /// <summary>Once per process (its id and start time): KosShell.dll into it when it's one of the wanted apps.</summary>
    void Consider(IntPtr hwnd)
    {
        var thread = GetWindowThreadProcessId(hwnd, out var pid);
        if (thread == 0 || _wanted.Length == 0) return;
        var cls = new StringBuilder(16);
        GetClassName(hwnd, cls, cls.Capacity);
        var windowClass = cls.ToString();
        using var process = ProcessControl.Open((int)pid, Native.ProcessQueryLimited);
        if (process is null || !Native.GetProcessTimes(process, out var created, out _, out _, out _)) return;
        var key = ((int)pid, created);
        if (_seen.TryGetValue(key, out var waiting) && (!waiting || (windowClass != _trigger && (windowClass != FolderWindow || _inFolders.Contains(key))))) return;
        if (_seen.Count > 4096) { _seen.Clear(); _asked.Clear(); _busy.Clear(); } // shortcut: forgets exited processes in bulk; open apps are only checked again
        var name = new StringBuilder(1024);
        var size = name.Capacity;
        if (!Native.QueryFullProcessImageName(process, 0, name, ref size)) return;
        var exe = name.ToString();
        var proc = _proc;
        if (_target == null)
        {
            var wants = Wants(_wanted, exe, windowClass, _trigger);
            _seen[key] = wants is null;
            if (wants != true) return;
        }
        else
        {
            var target = Target(exe, process);
            var verdict = Dark(_wanted, target, windowClass, () => Ordinary(process), () => OtherProgram?.Invoke(exe) == true, () => IsFileDialog(hwnd));
            _seen[key] = verdict is Verdict.NotYet or Verdict.FileDialog || target == 2; // each Open or Save window, and each of File Explorer's dialogs (on a thread of its own)
            if (verdict is Verdict.Never or Verdict.NotYet) return;
            if (IsExplorer(exe) && !GuardExplorer((int)pid, created)) { _seen[key] = false; return; }
            if (verdict == Verdict.FileDialog) proc = _dialogProc;
        }
        var app = Path.GetFileName(exe);
        // Already there: the same build gets the hook again (the DLL starts once); an older one renamed by an update would run this
        // build's offset in its old code, so that process waits for its restart.
        var loaded = LoadedBuild((int)pid);
        if (loaded is false) { Log.Warn($"{_label}: {app} (pid {pid}) has another KOS Shell build loaded (or its modules can't be read); loaded from its next start."); return; }
        // Not there yet: the app loads the file at the DLL's path, which a copy made while the engine runs could have replaced.
        if (loaded is null && !FileIsOwnBuild()) { Log.Warn($"{_label}: {ShellHost.DllPath} isn't the build KOS Engine loaded; {app} (pid {pid}) is left as it is until the engine restarts."); return; }
        // Painted over from here until it answers.
        using var coat = _target != null && proc == _proc && Coated(windowClass, loaded, DateTime.UtcNow.ToFileTimeUtc() - created) && !HighContrast() ? new Coat(hwnd) : null;
        if (Tell(hwnd, thread, pid, proc, StyleOf(_wanted), _asked.ContainsKey(key) ? 200u : 1000u) is not { } answered) return;
        coat?.Dispose(); // now, before what follows
        if (answered && windowClass == FolderWindow && _target != null) _inFolders.Add(key);
        if (answered && LoadedBuild((int)pid) is true) { var waited = _asked.Remove(key); if (loaded is null || waited) Log.Info($"{_label}: KOS Shell in {app} (pid {pid})."); }
        // Busy (a console still loading): asked again at the next ticks or its next window, a few times; each holds the tray thread for its wait.
        else if (!answered)
        {
            var asked = _asked[key] = _asked.GetValueOrDefault(key) + 1;
            if (asked < MaxAsked) { _seen.Remove(key); _busy.Add(hwnd); }
            else { _seen[key] = false; Log.Warn($"{_label}: {app} (pid {pid}) didn't answer {asked} times; left as it is."); }
        }
        else Log.Warn($"{_label}: KOS Shell didn't load into {app} (pid {pid}).");
    }

    /// <summary>
    /// Dark mode's background over another process's window, again and again while that process doesn't answer (a timer thread: the tray
    /// thread is waiting). It ends by asking the window to paint itself, so nothing of the coat stays once the program answers, whether dark
    /// mode got in or not. A program that answers in the first moment is never touched.
    /// </summary>
    internal sealed class Coat : IDisposable
    {
        const int Every = 40; // ms
        const uint Background = 0x202020; // dark::Back (shell\DarkColor.h)
        readonly IntPtr _hwnd;
        readonly object _gate = new();
        readonly Timer _timer;
        bool _done;

        public Coat(IntPtr hwnd)
        {
            _hwnd = hwnd;
            _timer = new Timer(_ => Paint(), null, Every, Every);
        }

        internal int Times { get; private set; }

        void Paint()
        {
            lock (_gate)
            {
                if (_done || !NativeUi.GetClientRect(_hwnd, out var client)) return;
                var dc = GetDCEx(_hwnd, IntPtr.Zero, 2); // DCX_CACHE: over its children too, they share one picture
                if (dc == IntPtr.Zero) return;
                Fill(dc, client);
                ReleaseDC(_hwnd, dc);
                Times++;
            }
        }

        internal static void Fill(IntPtr dc, NativeUi.Rect area)
        {
            SetDCBrushColor(dc, Background);
            NativeUi.FillRect(dc, ref area, GetStockObject(18)); // DC_BRUSH
        }

        public void Dispose()
        {
            _timer.Dispose();
            lock (_gate)
            {
                if (_done) return;
                _done = true;
                if (Times > 0) RedrawWindow(_hwnd, IntPtr.Zero, IntPtr.Zero, 0x85); // RDW_INVALIDATE, RDW_ERASE, RDW_ALLCHILDREN
            }
        }
    }

    /// <summary>The coat is for a program of Windows that has just started (a console shows itself white, then loads for a while): a dialog
    /// answers at once, one that has the DLL paints itself, and one open for longer has something to show.</summary>
    internal static bool Coated(string windowClass, bool? loaded, long age) => windowClass != Dialog && loaded is null && age < 30 * TimeSpan.TicksPerSecond;

    static bool HighContrast()
    {
        var contrast = new HighContrastInfo { Size = Marshal.SizeOf<HighContrastInfo>() };
        return SystemParametersInfo(0x42, contrast.Size, ref contrast, 0) && (contrast.Flags & 1) != 0; // SPI_GETHIGHCONTRAST, HCF_HIGHCONTRASTON
    }

    /// <summary>The DLL's rule for this exe (the command line is read only for rundll32).</summary>
    int Target(string exe, SafeProcessHandle process)
    {
        var line = exe.EndsWith(@"\rundll32.exe", StringComparison.OrdinalIgnoreCase) ? CommandLine(process) : null;
        fixed (char* path = exe, command = line) return _target(path, command);
    }

    /// <summary>A 64-bit process of this user, not protected. Anything that can't be read: no.</summary>
    internal static bool Ordinary(SafeProcessHandle process)
    {
        var protection = new byte[1];
        if (NtQueryInformationProcess(process, 61, protection, 1, out _) != 0 || protection[0] != 0) return false; // ProcessProtectionInformation
        if (!IsWow64Process2(process, out var machine, out _) || machine != 0) return false; // IMAGE_FILE_MACHINE_UNKNOWN: not under WOW64
        if (!OpenProcessToken(process, 8, out var token)) return false; // TOKEN_QUERY
        using (token)
        using (var theirs = new System.Security.Principal.WindowsIdentity(token.DangerousGetHandle()))
        using (var own = System.Security.Principal.WindowsIdentity.GetCurrent())
            return theirs.User is { } user && user.Equals(own.User) && !user.IsWellKnown(System.Security.Principal.WellKnownSidType.LocalSystemSid);
    }

    /// <summary>Windows' Open or Save window: the common item dialog's view, or the older one's folder view.</summary>
    static bool IsFileDialog(IntPtr dialog) =>
        FindWindowEx(dialog, IntPtr.Zero, "DUIViewWndClassName", null) != IntPtr.Zero || FindWindowEx(dialog, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero;

    /// <summary>KosShell.dll in that process: null when it isn't, true when it's the build the engine has (the same link time and size
    /// in its header), false for another one.</summary>
    bool? LoadedBuild(int pid)
    {
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(pid);
            foreach (System.Diagnostics.ProcessModule m in p.Modules)
                using (m)
                    if (string.Equals(m.ModuleName, "KosShell.dll", StringComparison.OrdinalIgnoreCase))
                    {
                        using var process = ProcessControl.Open(pid, Native.ProcessQueryLimited | Native.ProcessVmRead);
                        var header = new byte[0x200];
                        if (process is null || !ReadProcessMemory(process, m.BaseAddress, header, header.Length, out var read) || read != header.Length) return false;
                        // shortcut: header bytes compared, not the whole image; a rebuild always gets a new link time (no /Brepro)
                        var own = new byte[header.Length];
                        Marshal.Copy(_module, own, 0, own.Length);
                        return Stamp(header) is { } theirs && theirs == Stamp(own);
                    }
        }
        catch (Exception ex) { Log.Warn($"{_label}: the modules of pid {pid} can't be read: {ex.Message}"); return false; }
        return null;
    }

    /// <summary>The DLL file on disk is the build the engine has loaded (the same link time and size in its header).</summary>
    bool FileIsOwnBuild()
    {
        try
        {
            var header = new byte[0x200];
            using (var file = File.OpenRead(ShellHost.DllPath)) file.ReadExactly(header);
            var own = new byte[header.Length];
            Marshal.Copy(_module, own, 0, own.Length);
            return Stamp(header) is { } onDisk && onDisk == Stamp(own);
        }
        catch (Exception) { return false; }
    }

    /// <summary>A PE header's link time and image size; null when it isn't one.</summary>
    internal static (uint Time, uint Size)? Stamp(byte[] header)
    {
        if (header.Length < 0x40 || header[0] != 'M' || header[1] != 'Z') return null;
        var pe = BitConverter.ToInt32(header, 0x3C);
        if (pe < 0x40 || pe > header.Length - 0x54 || BitConverter.ToUInt32(header, pe) != 0x4550) return null; // "PE\0\0"
        return (BitConverter.ToUInt32(header, pe + 8), BitConverter.ToUInt32(header, pe + 0x50)); // TimeDateStamp, SizeOfImage
    }

    /// <summary>The process's command line (ProcessCommandLineInformation); null when it can't be read.</summary>
    static string? CommandLine(SafeProcessHandle process)
    {
        var buffer = new byte[2048];
        var status = NtQueryInformationProcess(process, 60, buffer, buffer.Length, out var needed);
        if (status == unchecked((int)0xC0000004) && needed > buffer.Length && needed < 0x20000) // STATUS_INFO_LENGTH_MISMATCH
        {
            buffer = new byte[needed];
            status = NtQueryInformationProcess(process, 60, buffer, buffer.Length, out _);
        }
        if (status != 0) return null;
        // UNICODE_STRING (Length, MaximumLength, Buffer) whose text follows it in the same buffer.
        var length = BitConverter.ToUInt16(buffer, 0);
        var start = IntPtr.Size == 8 ? 16 : 8;
        return start + length <= buffer.Length ? Encoding.Unicode.GetString(buffer, start, length) : null;
    }

    /// <summary>KosShell.dll in the engine, for its hook procedure: only a file a standard user can't have replaced.</summary>
    bool LoadDll()
    {
        if (_module != IntPtr.Zero) return true;
        var dll = ShellHost.DllPath;
        var problem = !File.Exists(dll) ? $"{dll} is missing." : KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(dll);
        if (problem is null)
            try
            {
                _module = NativeLibrary.Load(dll);
                _proc = NativeLibrary.GetExport(_module, _export);
                if (_export == "DarkHook")
                {
                    _dialogProc = NativeLibrary.GetExport(_module, "FileDialogHook");
                    _target = (delegate* unmanaged<char*, char*, int>)NativeLibrary.GetExport(_module, "DarkTarget");
                }
                return true;
            }
            catch (Exception ex)
            {
                problem = ex.Message;
                if (_module != IntPtr.Zero) { NativeLibrary.Free(_module); _module = IntPtr.Zero; }
            }
        if (!_refusalLogged) { Log.Warn($"{_label}: {problem}"); _refusalLogged = true; }
        return false;
    }

    const uint EventObjectShow = 0x8002, WineventOutOfContext = 0, WineventSkipOwnProcess = 2;
    delegate void WinEventProc(IntPtr hook, uint e, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    delegate bool EnumProc(IntPtr hwnd, IntPtr l);

    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, IntPtr proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [StructLayout(LayoutKind.Sequential)] struct HighContrastInfo { public int Size, Flags; public IntPtr Scheme; }
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, int size, ref HighContrastInfo info, uint change);
    [DllImport("user32.dll")] static extern IntPtr GetDCEx(IntPtr hwnd, IntPtr region, uint flags);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, uint flags);
    [DllImport("gdi32.dll")] static extern uint SetDCBrushColor(IntPtr dc, uint color);
    [DllImport("gdi32.dll")] static extern IntPtr GetStockObject(int index);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
    [DllImport("kernel32.dll")] static extern uint GetProcessIdOfThread(SafeAccessTokenHandle thread);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(SafeProcessHandle process, IntPtr address, byte[] buffer, nint size, out nint read);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint code);
    [DllImport("kernel32.dll")] static extern bool IsWow64Process2(SafeProcessHandle process, out ushort machine, out ushort native);
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(SafeProcessHandle process, int infoClass, byte[] info, int size, out int returned);
}
