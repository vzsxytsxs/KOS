using System.Runtime.InteropServices;
using Xunit;
using static KosGovernor.Core.DarkApps;

namespace KosGovernor.Core.Tests;

/// <summary>
/// Which programs KOS Shell's dark mode goes into: the DLL's own rule (shell\DarkTarget.h, asked through shell\bin\KosShell.dll, built by
/// shell\build.cmd) against the files of this Windows, and what the engine adds to it (DarkApps). Then its color rule (shell\DarkColor.h).
/// </summary>
public class DarkModeTests
{
    const string D = "KosShell.dll";

    static DarkModeTests()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "shell", "DarkTarget.h"))) { Dll = NativeLibrary.Load(Path.Combine(dir.FullName, "shell", "bin", D)); return; }
        throw new DirectoryNotFoundException("the repository's shell folder");
    }

    static readonly IntPtr Dll;

    static unsafe int Target(string exe, string? commandLine = null)
    {
        var f = (delegate* unmanaged<char*, char*, int>)NativeLibrary.GetExport(Dll, "DarkTarget");
        fixed (char* path = exe, command = commandLine) return f(path, command);
    }

    static unsafe string Color(int kind, string rgb)
    {
        var f = (delegate* unmanaged<int, uint, uint>)NativeLibrary.GetExport(Dll, "DarkColorOf");
        var v = Convert.ToUInt32(rgb, 16);
        var to = f(kind, (v >> 16) | (v & 0xFF00) | ((v & 0xFF) << 16));
        return $"{to & 0xFF:X2}{(to >> 8) & 0xFF:X2}{(to >> 16) & 0xFF:X2}";
    }

    static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    [Fact]
    public void WindowsOwnProgramsAreTaken_ByFolderAndOwner()
    {
        Assert.Equal(1, Target(Path.Combine(Win, "regedit.exe")));
        Assert.Equal(1, Target(Path.Combine(Win, @"System32\mmc.exe")));
        Assert.Equal(1, Target(Path.Combine(Win, @"system32\CHARMAP.exe"))); // whatever the case
        Assert.Equal(2, Target(Path.Combine(Win, "explorer.exe")));
    }

    [Fact]
    public void AFileWindowsDidNotInstallIsNot_EvenInTheWindowsFolder()
    {
        var copy = Path.Combine(Win, "Temp", $"kos-dark-{Guid.NewGuid():N}.exe");
        File.Copy(Path.Combine(Win, @"System32\charmap.exe"), copy);
        try { Assert.Equal(0, Target(copy)); } finally { File.Delete(copy); }
        Assert.Equal(0, Target(Path.Combine(Win, @"System32\kos-no-such-file.exe")));
        Assert.Equal(0, Target(@"C:\Games\game.exe"));
        Assert.Equal(0, Target(Win + @"2\regedit.exe")); // a folder whose name only starts the same
        Assert.Equal(0, Target("regedit.exe"));
        Assert.Equal(0, Target(""));
    }

    [Theory]
    [InlineData(@"System32\winlogon.exe")]
    [InlineData(@"System32\LogonUI.exe")]
    [InlineData(@"System32\consent.exe")]
    [InlineData(@"System32\csrss.exe")]
    [InlineData(@"System32\lsass.exe")]
    [InlineData(@"System32\services.exe")]
    [InlineData(@"System32\smss.exe")]
    [InlineData(@"System32\wininit.exe")]
    [InlineData(@"System32\dwm.exe")]
    [InlineData(@"System32\fontdrvhost.exe")]
    [InlineData(@"System32\conhost.exe")]
    [InlineData(@"System32\dllhost.exe")]
    [InlineData(@"System32\mshta.exe")]
    [InlineData(@"System32\cscript.exe")]
    [InlineData(@"System32\WindowsPowerShell\v1.0\powershell.exe")]
    [InlineData(@"Microsoft.NET\Framework64\v4.0.30319\InstallUtil.exe")]
    [InlineData(@"System32\wscript.exe")]
    [InlineData(@"System32\taskhostw.exe")]
    [InlineData(@"System32\svchost.exe")]
    [InlineData(@"System32\userinit.exe")]
    [InlineData(@"System32\sihost.exe")]
    [InlineData(@"System32\ApplicationFrameHost.exe")]
    [InlineData(@"System32\RuntimeBroker.exe")]
    [InlineData(@"System32\ctfmon.exe")]
    [InlineData(@"System32\Taskmgr.exe")]
    [InlineData(@"System32\OpenWith.exe")]
    [InlineData(@"System32\msiexec.exe")]
    [InlineData(@"System32\regsvr32.exe")]
    [InlineData(@"System32\WerFault.exe")]
    [InlineData(@"SysWOW64\regedit.exe")]
    [InlineData(@"ImmersiveControlPanel\SystemSettings.exe")]
    public void TheExceptionsAreNeverTaken(string exe) => Assert.Equal(0, Target(Path.Combine(Win, exe)));

    [Fact]
    public void TheShellsXamlHostsAreNeverTaken()
    {
        var hosts = Directory.EnumerateFiles(Path.Combine(Win, "SystemApps"), "*.exe", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).ToList();
        Assert.NotEmpty(hosts);
        Assert.All(hosts, exe => Assert.Equal(0, Target(exe)));
    }

    /// <summary>This process is the user's own, 64-bit and unprotected; the system's aren't.</summary>
    [Fact]
    public void OnlyAnOrdinaryProcessOfThisUser()
    {
        using var own = ProcessControl.Open(Environment.ProcessId, Native.ProcessQueryLimited)!;
        Assert.True(Ordinary(own));
        foreach (var name in new[] { "csrss", "services", "lsass", "winlogon" })
            foreach (var p in System.Diagnostics.Process.GetProcessesByName(name))
                using (p)
                    if (ProcessControl.Open(p.Id, Native.ProcessQueryLimited) is { } h) using (h) Assert.False(Ordinary(h), name);
        var light = Path.Combine(Win, @"SysWOW64\ping.exe"); // a 32-bit program
        using var small = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(light, "-n 20 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        try { using var h = ProcessControl.Open(small.Id, Native.ProcessQueryLimited)!; Assert.False(Ordinary(h)); } finally { small.Kill(); }
    }

    [Fact]
    public void Rundll32OnlyForAControlPanelApplet()
    {
        var exe = Path.Combine(Win, @"System32\rundll32.exe");
        Assert.Equal(1, Target(exe, @"""C:\Windows\system32\rundll32.exe"" Shell32.dll,Control_RunDLL mmsys.cpl"));
        Assert.Equal(1, Target(exe, @"rundll32 C:\Windows\System32\shell32.dll,Control_RunDLLAsUser timedate.cpl"));
        Assert.Equal(0, Target(exe, "rundll32 other.dll,Entry"));
        Assert.Equal(0, Target(exe, "rundll32 other.dll,Entry shell32.dll,Control_RunDLL")); // only as what it runs
        Assert.Equal(0, Target(exe, @"rundll32 C:\other\shell32.dll,Control_RunDLL"));
        Assert.Equal(0, Target(exe, @"rundll32 other.dll Entry \x\shell32.dll,Control_RunDLL"));
        Assert.Equal(0, Target(exe, "shell32.dll,Control_RunDLL"));
        Assert.Equal(0, Target(exe)); // a command line that can't be read
    }

    [Fact]
    public void FileExplorerEndingWithin30SecondsOfGettingItIsACrash()
    {
        var loaded = new DateTime(2026, 12, 28).ToFileTimeUtc();
        Assert.False(EndedSoon(loaded, 0)); // still running
        Assert.True(EndedSoon(loaded, loaded + TimeSpan.FromSeconds(29).Ticks));
        Assert.False(EndedSoon(loaded, loaded + TimeSpan.FromSeconds(31).Ticks));
    }

    /// <summary>A process standing in for File Explorer ends right after it got the DLL: the next one doesn't get it, until the switch goes off and on.</summary>
    [Fact]
    public void AfterSuchACrashTheNextFileExplorerIsLeftAlone()
    {
        System.Diagnostics.Process Start() => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Win, @"System32\ping.exe"), "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        var dark = new DarkApps();
        using var first = Start();
        using var second = Start();
        try
        {
            Assert.True(dark.GuardExplorer(first.Id, first.StartTime.ToFileTimeUtc()));
            Assert.True(dark.GuardExplorer(first.Id, first.StartTime.ToFileTimeUtc())); // the same one, its next dialog
            first.Kill();
            first.WaitForExit();
            Assert.False(dark.GuardExplorer(second.Id, second.StartTime.ToFileTimeUtc()));
            Assert.False(dark.GuardExplorer(second.Id, second.StartTime.ToFileTimeUtc()));
            dark.Sync([]); // the switch off
            Assert.True(dark.GuardExplorer(second.Id, second.StartTime.ToFileTimeUtc()));
        }
        finally
        {
            if (!first.HasExited) first.Kill();
            second.Kill();
            dark.Sync([]);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string? title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr module, IntPtr data);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);

    /// <summary>A program that answers in the first moment is never painted over; one that doesn't is, only until it answers.</summary>
    [Fact]
    public void TheCoatIsOnlyForAProgramThatDoesNotAnswer_AndEndsWithIt()
    {
        var window = CreateWindowEx(0, "STATIC", null, 0x80000000, 0, 0, 100, 100, 0, 0, 0, 0); // WS_POPUP, never shown
        Assert.NotEqual(IntPtr.Zero, window);
        try
        {
            var quick = new Coat(window);
            quick.Dispose();
            Thread.Sleep(120);
            Assert.Equal(0, quick.Times);

            var slow = new Coat(window);
            Assert.True(SpinWait.SpinUntil(() => slow.Times >= 2, 5000));
            slow.Dispose();
            var painted = slow.Times;
            Thread.Sleep(120);
            Assert.Equal(painted, slow.Times);
        }
        finally { DestroyWindow(window); }
    }

    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bits, IntPtr data);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr what);
    [DllImport("gdi32.dll")] static extern bool PatBlt(IntPtr dc, int x, int y, int w, int h, uint how);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr what);

    /// <summary>What it paints is dark mode's background, over all of the window and nothing else.</summary>
    [Fact]
    public void TheCoatIsDarkModesBackground()
    {
        IntPtr dc = CreateCompatibleDC(0), bitmap = CreateBitmap(8, 8, 1, 32, 0);
        var old = SelectObject(dc, bitmap);
        try
        {
            Assert.True(PatBlt(dc, 0, 0, 8, 8, 0xFF0062)); // WHITENESS
            Coat.Fill(dc, new NativeUi.Rect { Right = 6, Bottom = 6 });
            var dark = Convert.ToUInt32(Color(0, "FFFFFF"), 16); // what white becomes in the DLL: a gray, the same in either order
            Assert.Equal((dark, dark, 0xFFFFFFu), (GetPixel(dc, 0, 0), GetPixel(dc, 5, 5), GetPixel(dc, 6, 6)));
        }
        finally { SelectObject(dc, old); DeleteObject(bitmap); DeleteDC(dc); }
    }

    [Theory]
    [InlineData("MMCMainFrame", null, 1, true)]
    [InlineData("MMCMainFrame", null, 31, false)] // open for a while: what it shows stays
    [InlineData("MMCMainFrame", true, 1, false)] // has the DLL already
    [InlineData("#32770", null, 1, false)]
    public void TheCoatIsForAWindowsProgramThatHasJustStarted(string windowClass, bool? loaded, int seconds, bool coated) =>
        Assert.Equal(coated, DarkApps.Coated(windowClass, loaded, seconds * TimeSpan.TicksPerSecond));

    /// <summary>
    /// Another program's DLL in the same process that patches import tables too: KosShell.dll's own imports lead to its replacements, and
    /// those come back to KOS's. Here they lead straight there. Each replacement must still end in Windows' function (File Explorer's
    /// stack ran out, 2026-12-30). In a PowerShell of its own: a failure ends the process.
    /// </summary>
    [Fact]
    public async Task AnotherDllPatchingItsImportsDoesNotSendAReplacementBackToItself()
    {
        var script = Path.Combine(Path.GetTempPath(), $"kos-dark-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(script, "$code = @'\n" + ImportLoop + "\n'@\nAdd-Type -TypeDefinition $code -ReferencedAssemblies System\n[Loop]::Run($args[0])\n");
        var dll = new System.Text.StringBuilder(1024);
        GetModuleFileName(Dll, dll, dll.Capacity);
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Win, @"System32\WindowsPowerShell\v1.0\powershell.exe"),
                $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\" \"{dll}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;
            var output = p.StandardOutput.ReadToEndAsync();
            var error = p.StandardError.ReadToEndAsync();
            using var minute = new CancellationTokenSource(60_000);
            try { await p.WaitForExitAsync(minute.Token); } catch (OperationCanceledException) { p.Kill(); Assert.Fail("still running after a minute"); }
            Assert.True(p.ExitCode == 0 && (await output).Contains("all returned"), $"exit {p.ExitCode:X8}: {await output} {await error}");
        }
        finally { File.Delete(script); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetModuleFileNameW")] static extern int GetModuleFileName(IntPtr module, System.Text.StringBuilder path, int size);

    /// <summary>C# 5 (Windows PowerShell's compiler).</summary>
    const string ImportLoop = """
        using System;
        using System.Collections.Generic;
        using System.Diagnostics;
        using System.Runtime.InteropServices;
        public static class Loop
        {
            [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryW(string path);
            [DllImport("kernel32", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr module, string name);
            [DllImport("kernel32")] static extern bool VirtualProtect(IntPtr at, IntPtr size, int protect, out int old);
            [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, IntPtr cls, string text, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr p);
            delegate IntPtr Hook(int code, IntPtr w, ref Message m);
            delegate IntPtr Any(IntPtr a, IntPtr b, IntPtr c, IntPtr d, IntPtr e, IntPtr f, IntPtr g, IntPtr h, IntPtr i, IntPtr j, IntPtr k);
            [StructLayout(LayoutKind.Sequential)] struct Message { public IntPtr L, W; public int M; public IntPtr Window; } // CWPSTRUCT

            // The named imports of a loaded module: name, slot.
            static List<KeyValuePair<string, long>> Imports(long module)
            {
                var found = new List<KeyValuePair<string, long>>();
                long nt = module + Marshal.ReadInt32((IntPtr)(module + 60));
                int table = Marshal.ReadInt32((IntPtr)(nt + 24 + 112 + 8));
                if (table == 0 || Marshal.ReadInt16((IntPtr)(nt + 24)) != 0x20B) return found;
                for (long d = module + table; Marshal.ReadInt32((IntPtr)(d + 12)) != 0; d += 20)
                {
                    int names = Marshal.ReadInt32((IntPtr)d), slots = Marshal.ReadInt32((IntPtr)(d + 16));
                    if (names == 0) continue;
                    for (int i = 0; Marshal.ReadInt64((IntPtr)(module + names + 8 * i)) != 0; i++)
                    {
                        long name = Marshal.ReadInt64((IntPtr)(module + names + 8 * i));
                        if (name > 0) found.Add(new KeyValuePair<string, long>(Marshal.PtrToStringAnsi((IntPtr)(module + name + 2)), module + slots + 8 * i));
                    }
                }
                return found;
            }

            public static void Run(string path)
            {
                foreach (var dll in new[] { "comctl32", "comdlg32", "shell32", "uxtheme", "oleacc" }) LoadLibraryW(dll + ".dll");
                long kos = (long)LoadLibraryW(path);
                var start = (Hook)Marshal.GetDelegateForFunctionPointer(GetProcAddress((IntPtr)kos, "FileDialogHook"), typeof(Hook));
                var m = new Message { W = (IntPtr)0x4B4F53, Window = CreateWindowExW(0, (IntPtr)32770, "", 0, 0, 0, 100, 100, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) };
                start(0, IntPtr.Zero, ref m);

                int size = Marshal.ReadInt32((IntPtr)(kos + Marshal.ReadInt32((IntPtr)(kos + 60)) + 24 + 56));
                var ours = new Dictionary<string, long>(); // what KOS put in the other modules' tables
                foreach (ProcessModule module in Process.GetCurrentProcess().Modules)
                    foreach (var import in Imports((long)module.BaseAddress))
                    {
                        long to = Marshal.ReadInt64((IntPtr)import.Value);
                        if (to > kos && to < kos + size && (long)module.BaseAddress != kos) ours[import.Key] = to;
                    }
                var sent = new List<string>();
                foreach (var import in Imports(kos))
                {
                    long to; int old;
                    if (!ours.TryGetValue(import.Key, out to)) continue;
                    VirtualProtect((IntPtr)import.Value, (IntPtr)8, 4, out old);
                    Marshal.WriteInt64((IntPtr)import.Value, to);
                    VirtualProtect((IntPtr)import.Value, (IntPtr)8, old, out old);
                    sent.Add(import.Key);
                }
                foreach (var name in new[] { "DefWindowProcW", "FillRect", "BitBlt", "DrawTextW", "ExtTextOutW" }) if (!ours.ContainsKey(name)) throw new Exception("not replaced: " + name);
                Console.WriteLine("sent back: " + string.Join(" ", sent));
                IntPtr zero = IntPtr.Zero, empty = Marshal.AllocHGlobal(64); // no window or DC: nothing is drawn; an empty rectangle or text where one is read
                for (int i = 0; i < 64; i++) Marshal.WriteByte(empty, i, 0);
                foreach (var name in new[] { "DefWindowProcW", "DefWindowProcA", "FillRect", "FrameRect", "PatBlt", "BitBlt", "StretchBlt", "Rectangle", "RoundRect", "LineTo", "Polygon", "Polyline", "FillRgn", "ExtTextOutW", "TextOutW", "DrawTextW", "DrawTextExW", "DrawThemeBackground", "DrawThemeText" })
                {
                    if (!ours.ContainsKey(name)) continue;
                    Console.WriteLine(name);
                    ((Any)Marshal.GetDelegateForFunctionPointer((IntPtr)ours[name], typeof(Any)))(zero, empty, zero, empty, zero, zero, zero, zero, zero, zero, zero);
                }
                Console.WriteLine("all returned");
            }
        }
        """;

    static readonly string[] On = [DarkApps.Windows], Both = [DarkApps.Windows, OtherDialogs];
    static bool Yes() => true;
    static bool No() => false;
    static bool Unasked() => throw new InvalidOperationException("asked");

    [Fact]
    public void TheSwitches_TheFileDialogsOnlyWithDarkModeItself()
    {
        Assert.Equal(On, Switches(n => n == DarkApps.Windows ? 1 : null));
        Assert.Equal(Both, Switches(n => n == Modern ? null : 1));
        Assert.Equal([DarkApps.Windows, Modern, OtherDialogs], Switches(_ => 1));
        Assert.Empty(Switches(n => n == Modern ? 1 : null));
        Assert.Empty(Switches(n => n == OtherDialogs ? 1 : null));
        Assert.Empty(Switches(n => n == "DarkRegedit" ? 1 : null)); // an older switch: carried over at start, never read here
    }

    /// <summary>Whoever had dark mode on before the styles has Classic; off is told to the programs that are open.</summary>
    [Fact]
    public void TheStyle_ClassicUnlessModernIsAskedFor()
    {
        Assert.Equal(Style.Classic, StyleOf(On));
        Assert.Equal(Style.Classic, StyleOf(Both));
        Assert.Equal(Style.Modern, StyleOf([DarkApps.Windows, Modern]));
        Assert.Equal(Style.Off, StyleOf([]));
    }

    /// <summary>The programs that are open are told when dark mode goes off or changes style, and only then.</summary>
    [Fact]
    public void TheOpenProgramsAreTold_OffOrTheOtherStyle()
    {
        string[] modern = [DarkApps.Windows, Modern];
        Assert.Equal(Style.Off, News(On, []));
        Assert.Equal(Style.Off, News(modern, []));
        Assert.Equal(Style.Modern, News(On, modern));
        Assert.Equal(Style.Classic, News(modern, On));
        Assert.Null(News([], On)); // nothing has it yet: each gets it as it's seen
        Assert.Null(News(On, Both));
        Assert.Null(News(["C:\\Windows\\explorer.exe"], [])); // the folder fix's instance
    }

    [Fact]
    public void AnExplorerThatEndsWithAnErrorTwiceCounts_HoweverLongAfter()
    {
        const long hour = 3600 * TimeSpan.TicksPerSecond;
        var crashes = 0;
        Assert.False(Failed(0, hour, 1, ref crashes)); // ended by the user, or signed out
        Assert.False(Failed(0, hour, 0xC0000005, ref crashes));
        Assert.False(Failed(0, hour, 0, ref crashes));
        Assert.True(Failed(0, hour, 0xC0000409, ref crashes));
        crashes = 0;
        Assert.True(Failed(0, 10 * TimeSpan.TicksPerSecond, 1, ref crashes)); // soon after it got the DLL
        Assert.False(Failed(0, 10 * TimeSpan.TicksPerSecond, 0, ref crashes)); // closed normally: a folder window in a process of its own
    }

    static unsafe (uint[] Pixels, uint Ink) Shape(int kind, uint accent, int w, int h)
    {
        var f = (delegate* unmanaged<int, uint, int, int, uint*, uint>)NativeLibrary.GetExport(Dll, "DarkShapeOf");
        var pixels = new uint[w * h];
        fixed (uint* to = pixels) return (pixels, f(kind, accent, w, h, to));
    }

    [Fact]
    public void AModernButtonHasRoundSmoothCorners_AndTheDefaultOneTheAccentColor()
    {
        const int w = 75, h = 23;
        var (plain, _) = Shape(0, 0xFFC24C, w, h); // a COLORREF: 4CC2FF
        Assert.Equal(0u, plain[0]); // nothing at the corner: what is behind it stays
        Assert.Contains(plain, p => p >> 24 is > 0 and < 255);
        Assert.Equal(0xFF373737, plain[h / 2 * w + w / 2]);
        Assert.Equal(plain[0], plain[w * h - 1]);
        Assert.Equal(0xFF4CC2FF, Shape(1, 0xFFC24C, w, h).Pixels[h / 2 * w + w / 2]);
    }

    [Theory]
    [InlineData(0xFFC24Cu)] // light blue
    [InlineData(0x00D7FFu)] // yellow
    [InlineData(0x8A2B10u)] // dark blue
    [InlineData(0x3643F4u)] // red
    public void AModernBoxSaysWhatItIs_AndItsMarkCanBeRead(uint accent)
    {
        const int size = 13;
        uint[] empty = Shape(2, accent, size, size).Pixels, part = Shape(4, accent, size, size).Pixels, radio = Shape(5, accent, size, size).Pixels;
        var (full, ink) = Shape(3, accent, size, size);
        Assert.Equal(4, new[] { empty, full, part, radio }.Select(p => string.Join(' ', p)).Distinct().Count());
        var mark = 0xFF000000 | (ink & 0xFF) << 16 | (ink & 0xFF00) | (ink >> 16 & 0xFF);
        Assert.Contains(mark, radio);
        Assert.Contains(mark, part);
        Assert.Equal(0xFF2D2D2D, empty[size * 6 + 6]); // nothing in it
        Assert.True(Ratio(accent, ink) >= 4.5, $"{Ratio(accent, ink):0.0}:1");

        static double Ratio(uint a, uint b)
        {
            static double Part(uint v) => v / 255.0 <= 0.03928 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            static double Light(uint c) => 0.2126 * Part(c & 0xFF) + 0.7152 * Part(c >> 8 & 0xFF) + 0.0722 * Part(c >> 16 & 0xFF);
            var (x, y) = (Light(a) + 0.05, Light(b) + 0.05);
            return Math.Max(x, y) / Math.Min(x, y);
        }
    }

    /// <summary>A list's check boxes are told from its icons, and a full one from one for a part, by their pixels. A box: 13 by 13 in a
    /// 16 by 16 picture over dark mode's background.</summary>
    [Theory]
    [InlineData("white", false, 1)]
    [InlineData("white", true, 1)]
    [InlineData("dark", false, 2)]
    [InlineData("dark", true, 0)] // among a tree's own icons only what is surely a box
    [InlineData("check", false, 3)]
    [InlineData("dash", false, 4)]
    [InlineData("dark, filled", false, 0)] // never an empty box when something is inside it
    [InlineData("nothing", false, 0)]
    [InlineData("wide", false, 0)]
    public unsafe void AListsCheckBoxPicture(string what, bool own, int kind)
    {
        const int size = 16;
        var pixels = Enumerable.Repeat(0x202020u, size * size).ToArray();
        void Fill(int l, int t, int r, int b, uint color) { for (var y = t; y < b; y++) for (var x = l; x < r; x++) pixels[y * size + x] = color; }
        switch (what)
        {
            case "white": Fill(1, 1, 14, 14, 0x868686); Fill(2, 2, 13, 13, 0xFFFFFF); break;
            case "dark": Fill(1, 1, 14, 14, 0x969696); Fill(2, 2, 13, 13, 0x2D2D2D); break;
            case "dark, filled": Fill(1, 1, 14, 14, 0x969696); Fill(2, 2, 13, 13, 0x2D2D2D); Fill(6, 6, 9, 9, 0xC0C0C0); break;
            case "check": Fill(1, 1, 14, 14, 0x005FB8); for (var i = 0; i < 6; i++) Fill(5 + i, 10 - i, 6 + i, 11 - i, 0xF0F0F0); break;
            case "dash": Fill(1, 1, 14, 14, 0x005FB8); Fill(4, 7, 11, 8, 0xFFFFFF); break;
            case "wide": Fill(0, 4, 16, 12, 0x005FB8); break;
        }
        var f = (delegate* unmanaged<uint*, int, int, int, int>)NativeLibrary.GetExport(Dll, "DarkBoxOf");
        fixed (uint* from = pixels) Assert.Equal(kind, f(from, size, size, own ? 1 : 0));
    }

    [Fact]
    public void AModernFieldShowsTheFocusOnItsLowerLine()
    {
        const int w = 80, h = 21;
        var last = (h - 1) * w + w / 2;
        Assert.Equal(0xFF969696, Shape(6, 0xFFC24C, w, h).Pixels[last]);
        Assert.Equal(0xFF4CC2FF, Shape(7, 0xFFC24C, w, h).Pixels[last]);
        Assert.Equal(0xFF2D2D2D, Shape(7, 0xFFC24C, w, h).Pixels[h / 2 * w + w / 2]);
        Assert.Equal(0xFF4CC2FF, Shape(7, 0xFFC24C, w, 1).Pixels[w / 2]); // lower than the line itself
    }

    /// <summary>A field lower than its focus line never writes before its picture.</summary>
    [Fact]
    public unsafe void AModernFieldAlmostWithoutHeightStaysInItsPicture()
    {
        const int w = 40;
        var f = (delegate* unmanaged<int, uint, int, int, uint*, uint>)NativeLibrary.GetExport(Dll, "DarkShapeOf");
        var pixels = new uint[w * 4];
        fixed (uint* to = pixels) f(7, 0xFFC24C, w, 1, to + w * 2);
        Assert.All(pixels.Where((_, i) => i / w != 2), p => Assert.Equal(0u, p));
    }

    [Fact]
    public void AWindowsProgramGetsIt_UnlessTheProcessIsNotAnOrdinaryOne()
    {
        Assert.Equal(Verdict.Program, Dark(On, 1, "Notepad", Yes, Unasked, Unasked));
        Assert.Equal(Verdict.Never, Dark(On, 1, "Notepad", No, Unasked, Unasked)); // SYSTEM, another user, protected or 32-bit
        Assert.Equal(Verdict.Never, Dark([], 1, "Notepad", Unasked, Unasked, Unasked)); // off
        Assert.Equal(Verdict.NotYet, Dark(On, 1, "ConsoleWindowClass", Unasked, Unasked, Unasked));
        Assert.Equal(Verdict.NotYet, Dark(On, 2, "Progman", Unasked, Unasked, Unasked)); // File Explorer waits for a dialog or a folder window
        Assert.Equal(Verdict.Program, Dark(On, 2, "CabinetWClass", Yes, Unasked, Unasked));
        Assert.Equal(Verdict.NotYet, Dark(On, 2, "Shell_TrayWnd", Unasked, Unasked, Unasked));
        Assert.Equal(Verdict.Program, Dark(On, 2, "#32770", Yes, Unasked, Unasked));
    }

    [Fact]
    public void AnotherProgramGetsItOnlyForItsOpenOrSaveWindow_AndOnlyWithTheSecondSwitch()
    {
        Assert.Equal(Verdict.Never, Dark(On, 0, "#32770", Unasked, Unasked, Unasked));
        Assert.Equal(Verdict.NotYet, Dark(Both, 0, "AppWindow", Unasked, Unasked, Unasked));
        Assert.Equal(Verdict.NotYet, Dark(Both, 0, "#32770", Yes, Yes, No)); // some other dialog
        Assert.Equal(Verdict.NotYet, Dark(Both, 0, "#32770", Yes, No, Unasked)); // a game, an anti-cheat, or gamemode on
        Assert.Equal(Verdict.Never, Dark(Both, 0, "#32770", No, Unasked, Unasked));
        Assert.Equal(Verdict.FileDialog, Dark(Both, 0, "#32770", Yes, Yes, Yes));
    }

    [Fact]
    public void NeverAGame_AnAntiCheat_NorAnythingInGamemode()
    {
        LibraryGame[] library = [new() { Id = "added:x", Folder = @"D:\Stuff\My Game" }];
        bool Asked(string exe, bool gamemode = false) => FileDialogs(exe, @"C:\Windows", gamemode, name => name == "cs2.exe", library);
        Assert.True(Asked(@"C:\Program Files\Editor\editor.exe"));
        Assert.False(Asked(@"C:\Program Files\Editor\editor.exe", gamemode: true));
        Assert.False(Asked(@"C:\Anywhere\cs2.exe"));
        Assert.False(Asked(@"D:\Stuff\My Game\bin\tool.exe"));
        Assert.False(Asked(@"E:\SteamLibrary\steamapps\common\New\new.exe"));
        Assert.False(Asked(@"C:\Program Files\Epic Games\New\new.exe"));
        Assert.False(Asked(@"C:\Program Files\Riot Vanguard\vgtray.exe"));
        Assert.False(Asked(@"C:\Program Files (x86)\EasyAntiCheat\setup.exe"));
        Assert.False(Asked(@"C:\Windows\System32\winlogon.exe")); // an exception of the first rule isn't let in by the second
    }

    [Theory]
    // backgrounds: light and neutral becomes KOS's; light with a hue, that hue dark; the rest stays
    [InlineData(0, "FFFFFF", "202020")]
    [InlineData(0, "F0F0F0", "202020")]
    [InlineData(0, "BEBEBE", "202020")]
    [InlineData(0, "BDBDBD", "BDBDBD")]
    [InlineData(0, "0078D7", "0078D7")]
    [InlineData(0, "202020", "202020")]
    // text: dark and neutral becomes KOS's; what can be read already stays
    [InlineData(1, "000000", "F0F0F0")]
    [InlineData(1, "5A5A5A", "F0F0F0")]
    [InlineData(1, "FFFFFF", "FFFFFF")]
    [InlineData(1, "F0F0F0", "F0F0F0")]
    // lines
    [InlineData(2, "FFFFFF", "5A5A5A")]
    [InlineData(2, "000000", "5A5A5A")]
    [InlineData(2, "FF0000", "FF0000")]
    // a wide area: a header strip's middle tones too, not a strong color
    [InlineData(4, "FFFFFF", "202020")]
    [InlineData(4, "A0A0A0", "363636")]
    [InlineData(4, "99B4D1", "363C44")]
    [InlineData(4, "0078D7", "0078D7")]
    [InlineData(4, "808000", "808000")]
    // a pixel of a theme part: lightness turned around
    [InlineData(3, "FFFFFF", "202020")]
    [InlineData(3, "000000", "F0F0F0")]
    public void TheColorRule(int kind, string from, string to) => Assert.Equal(to, Color(kind, from));

    /// <summary>A small icon kept on a white square: only the white that reaches its edge goes; the drawing and the white inside it stay.</summary>
    [Theory]
    [InlineData("""
        .....
        .###.
        .#.#.
        .###.
        .....
        """, """
        -----
        -###-
        -#.#-
        -###-
        -----
        """)]
    [InlineData("""
        .....
        .###.
        .#...
        .###.
        .....
        """, """
        -----
        -###-
        -#---
        -###-
        -----
        """)] // open at one side: the ground runs in
    [InlineData("""
        #....
        .....
        .....
        """, null)] // a corner that isn't white: a picture without that ground
    public void AnIconsWhiteGroundGoes_NotTheWhiteInsideIt(string picture, string? without)
    {
        var rows = picture.ReplaceLineEndings("\n").Split('\n');
        var (w, h) = (rows[0].Length, rows.Length);
        var pixels = string.Concat(rows).Select(c => c == '#' ? 0x404040u : 0xFFFFFFu).ToArray();
        var ground = new bool[w * h];
        bool found;
        unsafe
        {
            var f = (delegate* unmanaged<uint*, int, int, bool*, int>)NativeLibrary.GetExport(Dll, "DarkGroundOf");
            fixed (uint* p = pixels) fixed (bool* g = ground) found = f(p, w, h, g) != 0;
        }
        Assert.Equal(without is not null, found);
        if (without is not null) Assert.Equal(string.Concat(without.ReplaceLineEndings("\n").Split('\n')), string.Concat(string.Concat(rows).Select((c, i) => ground[i] ? '-' : c)));
    }

    [Fact]
    public void EveryTextColorCanBeReadOnADarkField_AndEveryBackgroundTakesTheText()
    {
        double Light(string rgb)
        {
            double Part(int at) { var s = Convert.ToInt32(rgb.Substring(at, 2), 16) / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * Part(0) + 0.7152 * Part(2) + 0.0722 * Part(4);
        }
        double Contrast(string a, string b) { var (x, y) = (Light(a), Light(b)); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
        for (var r = 0; r < 256; r += 51)
            for (var g = 0; g < 256; g += 51)
                for (var b = 0; b < 256; b += 51)
                {
                    var color = $"{r:X2}{g:X2}{b:X2}";
                    Assert.True(Contrast(Color(1, color), "2D2D2D") >= 4.5, $"text {color} became {Color(1, color)}");
                    if ((r * 299 + g * 587 + b * 114) / 1000 >= 100 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 64) Assert.True(Contrast(Color(4, color), "F0F0F0") >= 4.5, $"wide area {color} became {Color(4, color)}");
                    if ((r * 299 + g * 587 + b * 114) / 1000 >= 190) Assert.True(Contrast(Color(0, color), "F0F0F0") >= 4.5, $"background {color} became {Color(0, color)}");
                    Assert.Equal(Color(0, color), Color(0, Color(0, color))); // drawn twice (a function inside another): the same
                }
    }
}
