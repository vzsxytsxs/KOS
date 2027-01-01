#if KOS_TESTUPDATE
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using KosGovernor.Core;
using KosToolbox.Core.Tweaks;

namespace KosToolbox;

/// <summary>
/// Test build only, in a VM: "--screenshot-harness &lt;folder&gt;" (Phase 6 item 5 L3). KOS Engine's screenshot thread as the engine
/// creates it (<see cref="ScreenshotHost"/>: its own thread, the real hotkeys, the real capture), driven with synthesized input
/// (SendInput): Win+Shift+S, a drag, Ctrl+S (the file: its size, PNG signature and owner, the user's, not Administrators'); again with
/// Ctrl+C (the clipboard's DIB and its size); Print Screen and Esc (the monitor, closed). The freeze time of each is written. Everything
/// goes to &lt;folder&gt;\screenshot.txt. It refuses to run outside a VMware test VM.
/// </summary>
static class ScreenshotHarnessEntry
{
    public static int Run(string[] args)
    {
        var folder = args[1];
        Directory.CreateDirectory(folder);
        var log = Path.Combine(folder, "screenshot.txt");
        void W(string line) => File.AppendAllText(log, line + Environment.NewLine);
        if (HarnessGuard.ProblemHere() is { } problem) { File.WriteAllText(Path.Combine(folder, "refused.txt"), problem); return 3; }
        // The user's own folder: the save runs as the user, who can't write in the agent's admin-only folder.
        var shots = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "KosShotTest-" + Guid.NewGuid().ToString("N")[..8]);
        var notes = new List<string>();
        var settings = new ScreenshotSettings { Enabled = true, Folder = shots };
        var failed = 0;
        string[] Files() => Directory.Exists(shots) ? Directory.GetFiles(shots) : [];
        void Check(bool ok, string what) { if (!ok) failed++; W($"{(ok ? "PASS" : "FAIL")} {what}"); }
        try
        {
            // Elevated like the engine: the owner check below means something only then (an unelevated process owns its files anyway),
            // and input into the elevated overlay needs an elevated sender.
            var elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            W($"elevated {elevated}");
            if (!elevated) { W("RESULT FAIL (not elevated: the owner check would prove nothing)"); return 1; }
            using var host = new ScreenshotHost(() => settings, (t, x, warn) => { lock (notes) notes.Add($"{(warn ? "warning" : "info")}: {t}: {x}"); }, (t, x) => { lock (notes) notes.Add($"private: {t}: {x}"); });
            Thread.Sleep(500);
            W($"screen {GetSystemMetrics(78)}x{GetSystemMetrics(79)} at {GetSystemMetrics(76)},{GetSystemMetrics(77)}; user {WindowsIdentity.GetCurrent().Name}; folder {shots}");

            // region, saved
            Keys(0x5B, 0x10, 0x53);                            // Win+Shift+S
            Check(Wait(() => host.IsOpen), "Win+Shift+S opened the frozen screen");
            W($"freeze {host.LastFreezeMs:F0} ms");
            Drag(100, 100, 400, 300);
            Keys(0x11, 0x53);                                  // Ctrl+S
            Check(Wait(() => !host.IsOpen), "Ctrl+S closed it");
            var files = Files();
            Check(files.Length == 1, $"one file saved ({files.Length})");
            if (files.Length == 1)
            {
                var bytes = File.ReadAllBytes(files[0]);
                var (w, h) = (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
                Check(bytes[1] == 'P' && bytes[2] == 'N' && bytes[3] == 'G', $"PNG {Path.GetFileName(files[0])}");
                Check((w, h) == (301, 201), $"its size is the drag ({w}x{h})");
                var owner = new FileInfo(files[0]).GetAccessControl().GetOwner(typeof(NTAccount))?.Value ?? "?";
                Check(!owner.EndsWith("\\Administrators", StringComparison.OrdinalIgnoreCase), $"owned by the user, not Administrators ({owner})");
                var frame = System.Windows.Media.Imaging.BitmapDecoder.Create(new MemoryStream(bytes),
                    System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
                Check(frame.PixelWidth == 301, "Windows decodes it");
            }

            // a second one in the same second: a new name, the first file untouched
            var before = files.Length == 1 ? File.ReadAllBytes(files[0]) : [];
            Keys(0x5B, 0x10, 0x53);
            Wait(() => host.IsOpen);
            Drag(50, 50, 120, 90);
            Keys(0x11, 0x53);
            Wait(() => !host.IsOpen);
            var after = Files();
            Check(after.Length == 2, $"a second file, not an overwrite ({after.Length})");
            if (files.Length == 1) Check(File.ReadAllBytes(files[0]).AsSpan().SequenceEqual(before), "the first file is unchanged");

            // region, copied
            Keys(0x5B, 0x10, 0x53);
            Check(Wait(() => host.IsOpen), "Win+Shift+S again");
            W($"freeze {host.LastFreezeMs:F0} ms");
            Drag(200, 150, 263, 190);
            Keys(0x11, 0x43);                                  // Ctrl+C
            Check(Wait(() => !host.IsOpen), "Ctrl+C closed it");
            var dib = ClipboardDib();
            Check(dib is { Length: > 40 }, "a DIB on the clipboard");
            if (dib is { Length: > 40 })
            {
                var (w, h) = (BitConverter.ToInt32(dib, 4), BitConverter.ToInt32(dib, 8));
                Check((w, h) == (64, 41) && dib.Length == 40 + 64 * 41 * 4, $"its size is the drag ({w}x{h}, {dib.Length} bytes)");
            }

            // whole monitor, closed
            Keys(0x2C);                                        // Print Screen
            Check(Wait(() => host.IsOpen), "Print Screen opened it");
            W($"freeze {host.LastFreezeMs:F0} ms");
            Keys(0x1B);                                        // Esc
            Check(Wait(() => !host.IsOpen), "Esc closed it");
            Check(Files().Length == 2, "nothing saved by Esc");

            // off: the keys do nothing
            settings.Enabled = false;
            host.Refresh();
            Thread.Sleep(500);
            Keys(0x5B, 0x10, 0x53);
            Thread.Sleep(1000);
            Check(!host.IsOpen, "off: Win+Shift+S does nothing");
            lock (notes) foreach (var n in notes) W("balloon " + n);
            W(failed == 0 ? "RESULT PASS" : $"RESULT FAIL ({failed})");
            return failed == 0 ? 0 : 1;
        }
        catch (Exception ex) { W("ERROR " + ex); return 2; }
    }

    static bool Wait(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++) Thread.Sleep(30);
        return done();
    }

    // ---------- synthesized input ----------

    static void Keys(params ushort[] vks)
    {
        var list = vks.Select(vk => Key(vk, false)).Concat(vks.Reverse().Select(vk => Key(vk, true))).ToArray();
        SendInput((uint)list.Length, list, Marshal.SizeOf<Input>());
        Thread.Sleep(300);
    }

    static Input Key(ushort vk, bool up) => new() { type = 1, ki = new KeybdInput { wVk = vk, dwFlags = up ? 2u : 0u } };

    static void Drag(int x1, int y1, int x2, int y2)
    {
        SetCursorPos(x1, y1); Thread.Sleep(100);
        Mouse(2); Thread.Sleep(100);                     // left down
        for (var i = 1; i <= 10; i++) { SetCursorPos(x1 + (x2 - x1) * i / 10, y1 + (y2 - y1) * i / 10); Thread.Sleep(20); }
        Thread.Sleep(100);
        Mouse(4); Thread.Sleep(300);                     // left up
    }

    static void Mouse(uint flags)
    {
        var i = new[] { new Input { type = 0, ki = default, mi = new MouseInput { dwFlags = flags } } };
        SendInput(1, i, Marshal.SizeOf<Input>());
    }

    static byte[]? ClipboardDib()
    {
        for (var tries = 0; tries < 20; tries++)
        {
            if (!OpenClipboard(IntPtr.Zero)) { Thread.Sleep(50); continue; }
            try
            {
                var h = GetClipboardData(8);
                if (h == IntPtr.Zero) return null;
                var p = GlobalLock(h);
                try { var b = new byte[(int)GlobalSize(h)]; Marshal.Copy(p, b, 0, b.Length); return b; }
                finally { GlobalUnlock(h); }
            }
            finally { CloseClipboard(); }
        }
        return null;
    }

    [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] struct KeybdInput { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)]
    struct Input
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public MouseInput mi;
        [FieldOffset(8)] public KeybdInput ki;
    }

    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr mem);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr mem);
    [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr mem);
}
#endif
