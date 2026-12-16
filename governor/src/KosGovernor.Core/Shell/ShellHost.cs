using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>
/// KOS Shell's taskbar style, chosen on the toolbox's Tweaks › Visuals page (HKCU\Software\TheKOS\Shell: TransparentTaskbar 1
/// transparent, 2 blur, 3 acrylic; TaskbarColor "#AARRGGBB" or "accent", a tint).
/// <list type="bullet">
/// <item>Every taskbar window gets that accent (SetWindowCompositionAttribute) at each engine tick and shortly after a color,
/// theme or display change, when Explorer puts its own look back. That is all the Windows 10 taskbar needs. Blur and acrylic need
/// Windows' Transparency effects (DWM draws them black without it): while that's off the taskbar is transparent with the tint.</item>
/// <item>The Windows 11 taskbar draws its background in XAML: KosShell.dll, beside the engine, is loaded into Explorer through XAML
/// diagnostics ("rundll32 KosShell.dll,Inject pid", run with Explorer's own token) and keeps the background rectangles transparent, so the accent shows through.
/// It creates Local\KosShell.&lt;pid&gt;.On and .Changed, through which it's turned off and on again.</item>
/// <item>KOS Start, when it is the Start menu, has the DLL take the Start button's press (with the style switch off when no style is wanted).
/// A Win32 (Windows 10-style) taskbar has no XAML to load through: "rundll32 KosShell.dll,InjectClassic pid thread" sets a message hook on the
/// taskbar window's thread, so Windows loads the DLL there; the style needs no DLL on that taskbar, only KOS Start does.</item>
/// <item>Turning it off asks each taskbar to redo its own look (WM_SETTINGCHANGE "ImmersiveColorSet") and the DLL to put the
/// rectangles' own brushes back.</item>
/// <item>Crash guard: before loading the DLL, the Explorer it goes into is written to shell-guard.txt. If that Explorer ends within 30 seconds
/// (the DLL works right when it loads), the DLL isn't loaded again until nothing needs it for a moment (the taskbar style set to Windows and, while KOS Start is the Start menu, the Start menu set to Windows, then both back).</item>
/// </list>
/// </summary>
internal sealed class ShellHost
{
    const string KeyPath = @"Software\TheKOS\Shell";
    static readonly TimeSpan GuardWindow = TimeSpan.FromSeconds(30);
    static string GuardPath => Path.Combine(ConfigStore.Directory, "shell-guard.txt");
    internal static string DllPath => Path.Combine(AppContext.BaseDirectory, "KosShell.dll");
    /// <summary>The accent is on the taskbars (read by the tray's re-apply).</summary>
    static volatile bool _applied;
    /// <summary>The accent wanted, as last read (by the tray's re-apply too).</summary>
    static volatile Look _look = new(2, 2, 0, "Transparent");
    bool? _transparency; // Windows' Transparency effects, as last seen while on
    uint[]? _parts; // the DLL's Look, as last read
    /// <summary>The status window's line: null when off.</summary>
    public static volatile string? State;

    readonly Action<string> _warn;
    int _loadedInto, _failedInto; // the Explorer that has KosShell.dll (its switch as last set), and one it didn't load into
    Retry? _retry; // an Explorer whose taskbar XAML wasn't up yet, and when it's tried again
    bool _dllOn, _refusalLogged;

    /// <param name="warn">A notice for the user (the crash guard tripped).</param>
    public ShellHost(Action<string> warn) => _warn = warn;

    /// <summary>An accent: its state (2 transparent gradient, 4 acrylic blur), flags and ABGR tint.</summary>
    internal sealed record Look(int State, int Flags, uint Color, string Name);

    /// <summary>
    /// The accent for the user's values (registry data: anything unexpected is off, or no tint). Measured on the Windows 10 taskbar:
    /// state 4 with flag 1 is a blur under the tint at its alpha (a clear tint: plain blur), with flag 2 the tint at the strength of
    /// Windows' own acrylic whatever its alpha; state 2 honors the alpha too.
    /// </summary>
    /// <param name="accent">Windows' accent color (DWM AccentColor, ABGR).</param>
    internal static Look? LookFor(object? style, object? color, uint accent, bool transparency)
    {
        if (style is not int s || s is < 1 or > 3) return null;
        var tint = color is "accent" ? 0x80000000 | (accent & 0xFFFFFF) : color is string c ? Argb(c) is { } argb ? Abgr(argb) : 0 : 0;
        if (s == 1) return new(2, 2, tint, KosToolbox.Core.Text.Txt.EngLookTransparent);
        if (!transparency) return new(2, 2, tint, KosToolbox.Core.Text.Txt.EngLookNeedsTransparency(s == 2 ? KosToolbox.Core.Text.Txt.EngLookBlur : KosToolbox.Core.Text.Txt.EngLookAcrylic));
        return s == 2 ? new(4, 1, tint, KosToolbox.Core.Text.Txt.EngLookBlur) : new(4, 2, tint == 0 ? 0xFF202020 : tint, KosToolbox.Core.Text.Txt.EngLookAcrylic);
    }

    /// <summary>"#AARRGGBB", or null.</summary>
    static uint? Argb(string text) =>
        text.Length == 9 && text[0] == '#' && uint.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier, null, out var v) ? v : null;

    /// <summary>Swaps red and blue: ARGB to ABGR and back.</summary>
    static uint Abgr(uint argb) => (argb & 0xFF00FF00) | ((argb >> 16) & 0xFF) | ((argb & 0xFF) << 16);

    /// <summary>
    /// What KosShell.dll is told besides on/off (its Look mapping, 4 x 32 bits): version 1; the color of the Windows 11 taskbar's
    /// button backgrounds and running-app indicators, 0xFFRRGGBB (TaskbarButtons 1 white, 2 Windows' accent; else 0: Windows' own);
    /// with the transparent accent, 1 and the tint (ARGB) for the hidden icons flyout's background, else 0 0 (Windows' own acrylic,
    /// which goes with blur and acrylic).
    /// </summary>
    internal static uint[] PartsFor(Look look, object? buttons, uint accent) =>
    [
        1,
        buttons is 1 ? 0xFFFFFFFF : buttons is 2 ? 0xFF000000 | (Abgr(accent) & 0xFFFFFF) : 0,
        look.State == 2 ? 1u : 0,
        look.State == 2 ? Abgr(look.Color) : 0,
    ];

    static object? ReadCurrentUser(string path, string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key?.GetValue(name);
    }

    /// <summary>
    /// The taskbar style the user chose. No <c>TransparentTaskbar</c> value means no style: KOS Shell stays off by default, and the
    /// engine does nothing to Explorer. <paramref name="read"/> reads a value of HKCU (key path, value name); tests replace it.
    /// </summary>
    internal static (Look? Look, bool Transparency, uint[]? Parts) Wanted(Func<string, string, object?>? read = null)
    {
        read ??= ReadCurrentUser;
        try
        {
            var transparency = read(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency") is int t && t == 1;
            if (read(KeyPath, "TransparentTaskbar") is not { } style) return (null, transparency, null);
            var accent = read(@"Software\Microsoft\Windows\DWM", "AccentColor") is int a ? unchecked((uint)a) : 0xFFD47800;
            var look = LookFor(style, read(KeyPath, "TaskbarColor"), accent, transparency);
            return (look, transparency, look is null ? null : PartsFor(look, read(KeyPath, "TaskbarButtons"), accent));
        }
        catch { return (null, false, null); }
    }

    /// <summary>Every engine tick. <paramref name="startMenu"/>: KOS Start is the chosen menu, so KosShell.dll is wanted in Explorer for
    /// the Start button even with no taskbar style (loaded with its style switch off).</summary>
    public void Sync(bool startMenu = false)
    {
        var (look, transparency, parts) = Wanted();
        _parts = parts;
        if (look is null)
        {
            TurnOff();
            (State, _transparency) = (null, transparency); // so Windows → Blur, which turns it on in the same apply, is announced
            if (GuardClears(styleWanted: false, kosStart: startMenu))
            {
                if (File.Exists(GuardPath) && Guard() is { Crashed: true }) { File.Delete(GuardPath); Log.Info("Taskbar style and KOS Start off: KOS Shell may load into Explorer again."); }
                (_refusalLogged, _failedInto, _retry) = (false, 0, null);
                return;
            }
            LoadFor(FindWindow("Shell_TrayWnd", null), styleWanted: false, startMenu);
            return;
        }
        _look = look;
        // The toolbox turns Transparency effects on with blur and acrylic, but writes no notice: DWM and Explorer read it on this one.
        if (_transparency is { } was && was != transparency) Announce();
        _transparency = transparency;
        var tray = FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) { State = KosToolbox.Core.Text.Txt.EngShellNoTaskbar(look.Name); return; }
        Reapply(force: true);
        var (pid, xaml) = LoadFor(tray, styleWanted: true, startMenu);
        State = !xaml ? KosToolbox.Core.Text.Txt.EngShellWin10(look.Name) : _dllOn && _loadedInto == pid ? KosToolbox.Core.Text.Txt.EngShellWin11Loaded(look.Name) : KosToolbox.Core.Text.Txt.EngShellWin11NotLoaded(look.Name);
    }

    static int _announcing;

    /// <summary>
    /// WM_SETTINGCHANGE "ImmersiveColorSet" to every window, off the engine tick: a broadcast waits on each window, and anyone can
    /// flip the value and own windows that take their time. One at a time.
    /// </summary>
    static void Announce()
    {
        if (Interlocked.Exchange(ref _announcing, 1) == 1) return; // shortcut: a flip during a broadcast in flight isn't announced again
        new Thread(() => { try { Native.BroadcastSettingChange("ImmersiveColorSet"); } finally { Volatile.Write(ref _announcing, 0); } }) { IsBackground = true, Name = "Taskbar style notice" }.Start();
    }

    /// <summary>The wanted accent on every taskbar (any thread); after Explorer may have put its own back.</summary>
    public static void Reapply(bool force = false)
    {
        if (!force && !_applied) return;
        var any = false;
        var look = _look;
        foreach (var bar in Taskbars()) any |= SetAccent(bar, look.State, look.Flags, look.Color);
        _applied = any;
    }

    /// <summary>Every tick while off: the DLL is switched off even when an earlier engine left it on.</summary>
    void TurnOff()
    {
        if (_applied)
        {
            _applied = false;
            foreach (var bar in Taskbars()) SendMessageTimeout(bar, 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 2000, out _); // SMTO_ABORTIFHUNG
            Log.Info("Taskbar style off: the taskbar's own look is back.");
        }
        if (FindWindow("Shell_TrayWnd", null) is var tray && tray != IntPtr.Zero && GetWindowThreadProcessId(tray, out var pid) != 0 && Switch((int)pid, false)) _dllOn = false;
    }

    /// <summary>The way KosShell.dll goes into Explorer for this taskbar, or null when nothing there wants it: XAML diagnostics on the
    /// Windows 11 taskbar (the style or KOS Start), a message hook on a Win32 one (KOS Start only: that taskbar's style needs no DLL). A
    /// taskbar that is neither yet (<see cref="IsWin32Taskbar"/>) gets nothing until it is.</summary>
    internal static string? ExportFor(bool xaml, bool win32, bool styleWanted, bool kosStart) =>
        xaml ? (styleWanted || kosStart ? "Inject" : null) : win32 && kosStart ? "InjectClassic" : null;

    /// <summary>
    /// A Win32 (Windows 10-style) taskbar: no XAML in its window, and an Explorer without the Windows 11 taskbar (Taskbar.dll) that has
    /// had time to load it (the taskbar window comes up before its XAML). Anything unread (null) is not one: the hook on a Windows 11
    /// taskbar would be loaded instead of the XAML way and never see the button.
    /// </summary>
    internal static bool IsWin32Taskbar(bool xaml, TimeSpan explorerAge, bool? windows11Taskbar) =>
        !xaml && explorerAge >= TimeSpan.FromSeconds(10) && windows11Taskbar == false;

    int _win32Pid, _windows11Pid; // the Explorers whose taskbar was found to be a Win32 one, or a Windows 11 one (their modules aren't read again)

    bool IsWin32Taskbar(uint pid, bool xaml)
    {
        if (xaml) return false;
        if (_win32Pid == pid) return true;
        if (_windows11Pid == pid) return false;
        var (age, windows11) = (TimeSpan.Zero, (bool?)null);
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            age = DateTime.Now - p.StartTime;
            if (age >= TimeSpan.FromSeconds(10))
            {
                windows11 = false;
                foreach (System.Diagnostics.ProcessModule m in p.Modules)
                    using (m) windows11 |= string.Equals(m.ModuleName, "Taskbar.dll", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception) { windows11 = null; }
        if (windows11 == true) _windows11Pid = (int)pid;
        if (!IsWin32Taskbar(xaml, age, windows11)) return false;
        _win32Pid = (int)pid;
        return true;
    }

    /// <summary>KosShell.dll in this taskbar's Explorer when <see cref="ExportFor"/> says so. Its Explorer (0 without one) and whether the taskbar is XAML.</summary>
    (uint Pid, bool Xaml) LoadFor(IntPtr tray, bool styleWanted, bool kosStart)
    {
        if (tray == IntPtr.Zero || GetWindowThreadProcessId(tray, out var pid) is var thread && thread == 0) return (0, false);
        var xaml = IsXaml(tray);
        if (ExportFor(xaml, kosStart && IsWin32Taskbar(pid, xaml), styleWanted, kosStart) is { } export)
            Load(pid, on: styleWanted && xaml, export == "Inject" ? $"Inject {pid}" : $"InjectClassic {pid} {thread}");
        return (pid, xaml);
    }

    /// <summary>KosShell.dll in this Explorer through <paramref name="entry"/> (the export and its arguments), its style switched on or
    /// off (loaded once per Explorer; not tried again in one it didn't load into).</summary>
    void Load(uint pid, bool on, string entry)
    {
        if (Switch((int)pid, on, _parts)) // its events are there
        {
            if (_loadedInto != pid)
            {
                // Anyone can create the names: the status believes the module list
                _dllOn = HasModule((int)pid, "KosShell.dll");
                if (_dllOn) Log.Info($"KOS Shell in Explorer (pid {pid}): taskbar background clear.");
                else Log.Warn($"Taskbar style: KOS Shell's switch exists in Explorer (pid {pid}) but the DLL isn't loaded there.");
                _loadedInto = (int)pid;
            }
            CheckGuard();
            return;
        }
        if (pid == _failedInto || Waiting(_retry, (int)pid, Environment.TickCount64)) return;
        if (CheckGuard() is { } refused)
        {
            if (!_refusalLogged) { Log.Warn(refused); _refusalLogged = true; }
            return;
        }
        if (!File.Exists(DllPath)) { if (!_refusalLogged) { Log.Warn($"Taskbar style: {DllPath} is missing."); _refusalLogged = true; } return; }
        // Explorer runs it from here: only a file a standard user can't have replaced.
        if (KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(DllPath) is { } owner) { if (!_refusalLogged) { Log.Warn($"Taskbar style: {owner}"); _refusalLogged = true; } return; }
        try
        {
            ConfigStore.PrepareDirectory();
            KosToolbox.Core.Persistence.AdminFolder.ReplaceFile(GuardPath, FormatGuard(new GuardState((int)pid, DateTime.UtcNow, Crashed: false)));
            var rundll = Path.Combine(Environment.SystemDirectory, "rundll32.exe");
            var code = UserLaunch.Run(rundll, $"\"{rundll}\" \"{DllPath}\",{entry}", 15000);
            // XAML diagnostics can answer before the DLL has made its switch: a second at most for it.
            var there = false;
            for (var i = 0; code == 0 && i < 10 && !(there = Switch((int)pid, on, _parts)); i++) Thread.Sleep(100);
            if (there && HasModule((int)pid, "KosShell.dll")) { (_loadedInto, _dllOn) = ((int)pid, true); Log.Info($"KOS Shell loaded into Explorer (pid {pid}){(on ? ": taskbar background clear" : " for KOS Start's Start button")}."); }
            else if (NextRetry(_retry, (int)pid, code, entry.StartsWith("Inject ", StringComparison.Ordinal), Environment.TickCount64) is { } next)
            {
                _retry = next;
                // Nothing went in this way (its events aren't there): that Explorer ending before the next try isn't KOS Shell's doing.
                if (!Switch((int)pid, on, _parts)) File.Delete(GuardPath);
                Log.Info($"Taskbar style: Explorer (pid {pid}) has no taskbar XAML to load KOS Shell through yet; trying again in {(next.At - Environment.TickCount64 + 500) / 1000} s (try {next.Tries + 1}).");
            }
            else { Log.Warn($"Taskbar style: KOS Shell didn't load into Explorer (pid {pid}, {(code is { } c ? $"0x{c:X8}" : "no answer")}); not tried again in this Explorer."); _failedInto = (int)pid; }
        }
        catch (Exception ex) { Log.Warn($"Taskbar style: loading KOS Shell failed: {ex.Message}; not tried again in this Explorer."); _failedInto = (int)pid; }
    }

    internal const int MaxRetries = 7;

    /// <summary>XAML diagnostics answers ERROR_NOT_FOUND while a new Explorer's taskbar XAML isn't up yet, though its window already has
    /// the XAML bridge (about 2 s in on a fast PC): tried again after 1, 2, 4 … 30 s, about 1.5 min in all. Anything else, and the Win32
    /// taskbar's hook, isn't retried. Null: given up.</summary>
    internal static TimeSpan? RetryAfter(uint? code, int tries, bool xaml) =>
        xaml && code == 0x80070490 && tries < MaxRetries ? TimeSpan.FromSeconds(Math.Min(1 << tries, 30)) : null;

    /// <summary>The Explorer to try again, how many tries it has had, and when (<see cref="Environment.TickCount64"/>, which a clock change doesn't move).</summary>
    internal readonly record struct Retry(int Pid, int Tries, long At);

    /// <summary>After a load into <paramref name="pid"/> answered <paramref name="code"/> at <paramref name="now"/>: its next try, counted on from
    /// <paramref name="last"/> when that was the same Explorer (a new one starts over), or null when it's given up.</summary>
    internal static Retry? NextRetry(Retry? last, int pid, uint? code, bool xaml, long now)
    {
        var tries = last is { } r && r.Pid == pid ? r.Tries : 0;
        return RetryAfter(code, tries, xaml) is { } wait ? new Retry(pid, tries + 1, now + (long)wait.TotalMilliseconds) : null;
    }

    /// <summary>That Explorer isn't tried before its next try is due.</summary>
    internal static bool Waiting(Retry? retry, int pid, long now) => retry is { } r && r.Pid == pid && now < r.At;

    internal static bool HasModule(int pid, string name)
    {
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(pid);
            foreach (System.Diagnostics.ProcessModule m in p.Modules)
                using (m) if (string.Equals(m.ModuleName, name, StringComparison.OrdinalIgnoreCase)) return true;
        }
        catch (Exception ex) { Log.Warn($"KOS Shell: the modules of pid {pid} can't be read: {ex.Message}"); }
        return false;
    }

    /// <summary>
    /// Sets the DLL's switch in that Explorer, and its Look when given and different (Changed is set for either); false when the
    /// DLL isn't there. Opened as Explorer's user (see <see cref="UserLaunch.AsShellUser"/>).
    /// </summary>
    static bool Switch(int pid, bool on, uint[]? parts = null)
    {
        try
        {
            return UserLaunch.AsShellUser(() =>
            {
                if (!EventWaitHandle.TryOpenExisting($@"Local\KosShell.{pid}.On", out var onEvent)) return false;
                using (onEvent)
                {
                    if (!EventWaitHandle.TryOpenExisting($@"Local\KosShell.{pid}.Changed", out var changed)) return false;
                    using (changed)
                    {
                        var wrote = parts is not null && WriteParts(pid, parts);
                        if (onEvent.WaitOne(0) == on && !wrote) return true;
                        if (on) onEvent.Set(); else onEvent.Reset();
                        changed.Set();
                        return true;
                    }
                }
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or IOException) { return false; }
    }

    /// <summary>The DLL's Look, written when it differs (true). A DLL without one (an older build in this Explorer) keeps only the clear background.</summary>
    static bool WriteParts(int pid, uint[] parts)
    {
        try
        {
            using var map = System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting($@"Local\KosShell.{pid}.Look", System.IO.MemoryMappedFiles.MemoryMappedFileRights.ReadWrite);
            using var view = map.CreateViewAccessor(0, parts.Length * 4);
            var same = true;
            for (var i = 0; i < parts.Length; i++) same &= view.ReadUInt32(i * 4) == parts[i];
            if (same) return false;
            for (var i = 0; i < parts.Length; i++) view.Write(i * 4, parts[i]);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>A tripped guard is cleared only while nothing wants KosShell.dll: no taskbar style, and KOS Start isn't the Start menu.</summary>
    internal static bool GuardClears(bool styleWanted, bool kosStart) => !styleWanted && !kosStart;

    /// <summary>What a tripped guard says: the steps that make <see cref="GuardClears"/> true.</summary>
    internal const string GuardTripped = "it isn't loaded again until nothing needs it for a moment: in the toolbox, set the taskbar style to Windows and, " +
        "if KOS Start is the Start menu, the Start menu to Windows, then set them back.";

    /// <summary>The notice a tripped guard shows (KOS Start alone loads the DLL too, so it doesn't blame the taskbar style).</summary>
    internal static string GuardBalloon => KosToolbox.Core.Text.Txt.EngShellGuardBalloon; // in English: "Explorer closed right after KOS Shell loaded, so " + GuardTripped + " Both are in Tweaks › Visuals."

    internal sealed record GuardState(int Pid, DateTime Loaded, bool Crashed);
    internal enum GuardVerdict { Wait, Clear, Trip, Tripped }

    /// <summary>Its Explorer outlived the window: cleared; ended inside it: tripped (a later end isn't KOS Shell's doing). A load dated
    /// after now (the clock was set back) or before <paramref name="boot"/> (that Explorer ended with the PC) is cleared too: neither is a crash.</summary>
    internal static GuardVerdict Judge(GuardState g, bool alive, DateTime now, DateTime boot) =>
        g.Crashed ? GuardVerdict.Tripped
        : now - g.Loaded > GuardWindow || g.Loaded > now || g.Loaded < boot ? GuardVerdict.Clear
        : alive ? GuardVerdict.Wait : GuardVerdict.Trip;

    static GuardState? Guard()
    {
        // The elevated engine reads, rewrites and deletes it: the same folder and owner checks as the other state files here.
        if ((ConfigStore.FolderProblem() ?? ConfigStore.OwnerProblem(GuardPath)) is { } problem) { Log.Warn($"Taskbar style: {problem}"); return null; }
        try
        {
            return ParseGuard(File.ReadAllText(GuardPath));
        }
        catch { return null; }
    }

    /// <summary>"pid ticks", with " tripped" once tripped. Engines before this one wrote " crashed", also for a clock set back or a
    /// restart (<see cref="Judge"/>): that mark isn't kept, so the load is judged again (and cleared, its window being long past).</summary>
    internal static GuardState? ParseGuard(string text)
    {
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && int.TryParse(parts[0], out var pid) && long.TryParse(parts[1], out var ticks) && ticks >= 0 && ticks <= DateTime.MaxValue.Ticks
            ? new GuardState(pid, new DateTime(ticks, DateTimeKind.Utc), parts.Length > 2 && parts[2] == "tripped") : null;
    }

    internal static string FormatGuard(GuardState g) => $"{g.Pid} {g.Loaded.Ticks}{(g.Crashed ? " tripped" : "")}";

    /// <summary>Clears the guard once its Explorer outlived the window; trips it when that Explorer ended inside it. The refusal, or null.</summary>
    string? CheckGuard()
    {
        if (!File.Exists(GuardPath) || Guard() is not { } g) return null;
        var now = DateTime.UtcNow;
        switch (Judge(g, ProcessControl.Open(g.Pid, Native.ProcessQueryLimited) is { } h && Alive(h), now, now - TimeSpan.FromMilliseconds(Environment.TickCount64)))
        {
            case GuardVerdict.Tripped: return "Taskbar style: Explorer closed right after KOS Shell loaded, so " + GuardTripped;
            case GuardVerdict.Clear: File.Delete(GuardPath); return null;
            case GuardVerdict.Wait: return null;
        }
        KosToolbox.Core.Persistence.AdminFolder.ReplaceFile(GuardPath, FormatGuard(g with { Crashed = true }));
        Log.Warn($"Taskbar style: Explorer (pid {g.Pid}) ended within {GuardWindow.TotalSeconds:0} s of loading KOS Shell; " + GuardTripped);
        _warn(GuardBalloon);
        return "Taskbar style: refused after Explorer closed.";
    }

    static bool Alive(Microsoft.Win32.SafeHandles.SafeProcessHandle h)
    {
        using (h) return GetExitCodeProcess(h, out var code) && code == 259; // STILL_ACTIVE
    }

    /// <summary>Explorer's taskbars: the main one and the secondary ones of the same process (anyone can create a window of those classes).</summary>
    static List<IntPtr> Taskbars()
    {
        var list = new List<IntPtr>();
        var main = FindWindow("Shell_TrayWnd", null);
        if (main == IntPtr.Zero || GetWindowThreadProcessId(main, out var shell) == 0) return list;
        list.Add(main);
        for (var s = IntPtr.Zero; (s = FindWindowEx(IntPtr.Zero, s, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero;)
            if (GetWindowThreadProcessId(s, out var pid) != 0 && pid == shell) list.Add(s);
        return list;
    }

    /// <summary>The Windows 11 taskbar: XAML content inside the taskbar window (the Windows 10 one is plain Win32 controls).</summary>
    static bool IsXaml(IntPtr tray)
    {
        var found = false;
        var name = new StringBuilder(64);
        EnumChildWindows(tray, (h, _) =>
        {
            name.Clear();
            GetClassName(h, name, name.Capacity);
            found = name.ToString() == "Windows.UI.Composition.DesktopWindowContentBridge";
            return !found;
        }, IntPtr.Zero);
        return found;
    }

    static bool SetAccent(IntPtr hwnd, int state, int flags, uint color)
    {
        var accent = new Accent { State = state, Flags = flags, Color = color };
        var size = Marshal.SizeOf<Accent>();
        var p = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, p, false);
            var data = new CompositionData { Attribute = 19, Data = p, Size = size }; // WCA_ACCENT_POLICY
            return SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally { Marshal.FreeHGlobal(p); }
    }

    [StructLayout(LayoutKind.Sequential)] struct Accent { public int State, Flags; public uint Color; public int Animation; }
    [StructLayout(LayoutKind.Sequential)] struct CompositionData { public int Attribute; public IntPtr Data; public int Size; }
    delegate bool EnumProc(IntPtr hwnd, IntPtr l);

    [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(IntPtr hwnd, ref CompositionData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(Microsoft.Win32.SafeHandles.SafeProcessHandle h, out uint code);
}
