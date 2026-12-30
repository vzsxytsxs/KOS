using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;

namespace KosToolbox;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AdminFolder.UseAdministratorsAsDefaultOwner(); // before anything is written (UAC off: not the launcher's owner)
        // WPF loads this assembly only when the window closes (controls telemetry). Loaded now, from inside the .exe:
        // if the .exe is replaced or renamed while the toolbox is open, closing does not crash with FileNotFoundException.
        System.Reflection.Assembly.Load("System.Diagnostics.Tracing");
        // Prepares this process's log folder (the administrators' one when elevated, %LOCALAPPDATA%\KOS\Toolbox\Logs otherwise) and applies retention; a failure is kept in Log.Problem and does not prevent startup.
        Log.Initialize();

        // Elevated child process: runs a request validated against the catalog and exits. It does not load WPF and
        // has no synchronization context, so synchronous waits (superUser, bcdedit) do not deadlock.
        if (args.Length == 2 && args[0] == "--elevated-job")
            return ElevatedJob.ExecuteFromArgumentAsync(args[1]).GetAwaiter().GetResult();

        // The process rules became KOS Governor (a separate program). The old Run value still calls
        // "--governor" at logon: it is only removed, without opening the window.
        if (args.Length == 1 && args[0] == "--governor")
        {
            using var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            run?.DeleteValue("KOS Toolbox process rules", throwOnMissingValue: false);
            return 0;
        }

#if KOS_TESTUPDATE
        // Test build for the VM only: "--update-test check <file>" or "--update-test install <version> <file>" runs the update flow without a window and
        // writes what happened to <file> (this exe has no console). A release build does not contain this.
        if (args.Length >= 3 && args[0] == "--update-test")
        {
            var outFile = args[^1];
            try
            {
                var result = Core.Update.UpdateChecker.CheckNowAsync(CancellationToken.None).GetAwaiter().GetResult();
                var lines = new List<string> { $"status={result.Status}", $"message={result.Message}", $"version={result.Release?.Version}" };
                if (result.Release is { } r) lines.AddRange(r.Notes.Select((n, i) => $"note{i + 1}={n}"));
                if (args[1] == "install" && args.Length == 4)
                {
                    Core.Update.UpdateInstaller.ExecuteAsync(new Core.Update.UpdateJob { Version = args[2] }).GetAwaiter().GetResult();
                    lines.Add("install=started");
                }
                System.IO.File.WriteAllLines(outFile, lines);
                return result.Status == Core.Update.UpdateStatus.Available || args[1] == "check" ? 0 : 1;
            }
            catch (Exception ex) { System.IO.File.WriteAllText(outFile, "error=" + ex.Message); return 2; }
        }

        // Test build for the VM only: "--tweak-harness <folder> [only=a,b] [skip=a,b] [from=N] [count=N]" reads, applies every option, reads back and restores each catalog
        // tweak (Phase 2 item 5) and writes results.jsonl, progress.txt and summary.txt into <folder>. It refuses to run outside a VMware test VM.
        if (args.Length >= 2 && args[0] == "--tweak-harness") return TweakHarnessEntry.Run(args);
        // Test build for the VM only: "--kos-check <file>" runs the KOS state page's check as the signed-in user and writes every item it reports
        // (one line each) to <file>: how a second user's KOS state is read (Phase 4b item 9). Refused outside a VMware test VM.
        if (args.Length == 2 && args[0] == "--kos-check")
        {
            if (Core.Tweaks.HarnessGuard.ProblemHere(requireAdmin: false) is { } refused) { System.IO.File.WriteAllText(args[1], "refused: " + refused); return 3; }
            var report = Core.KosState.KosCheck.Run();
            var lines = new List<string> { $"user={Environment.UserName} compared={report.Compared} unreadable={report.Unreadable} items={report.Items.Count} clean={report.Clean}" };
            lines.AddRange(report.Items.Select(i => $"{i.Section}|{i.Area}|{i.Path}|expected={i.Expected}|current={i.Current}|machine={i.Machine}"));
            System.IO.File.WriteAllLines(args[1], lines);
            return 0;
        }
        // Test build for the VM only: "--partition-harness <folder> [partition|install|pending] [<request json file>]" (Phase 5 L3), see PartitionHarness.
        if (args.Length >= 2 && args[0] == "--partition-harness") return PartitionHarness.Run(args);
        // Test build for the VM only: "--profile-harness <folder> ids=a,b" (Phase 6 item 2 L3): a .kosprofile written, read, planned, applied, read back and restored.
        if (args.Length >= 2 && args[0] == "--profile-harness") return ProfileHarnessEntry.Run(args);
        // Test build for the VM only: "--doctor-harness <folder> [mine=id:option]" (Phase 6 item 3 L3): KOS Doctor's check, plan, repair and check again.
        if (args.Length >= 2 && args[0] == "--doctor-harness") return DoctorHarnessEntry.Run(args);
        // Test build for the VM only: "--screenshot-harness <folder>" (Phase 6 item 5 L3): KOS Engine's screenshot thread driven with synthesized keys and mouse.
        if (args.Length >= 2 && args[0] == "--screenshot-harness") return ScreenshotHarnessEntry.Run(args);
#endif

        // SYSTEM task at every boot (boot safety net): counts the boot, or puts back a change Windows didn't come up well after; exits.
        if (args.Length == 1 && args[0] == "--boot-guard")
            return Core.Safety.BootGuard.RunAtBoot();

        // Logon task of the GPU page: applies the saved values (revalidated) and exits.
        if (args.Length == 1 && args[0] == "--gpu-apply")
            return Core.Gpu.GpuTuner.RunAtSignIn();

        // Startup entry of the Discord debloater: runs hidden and exits; this exe has no console and WPF isn't loaded.
        if (args.Length is 2 or 3 && args[0] == Core.Debloat.DiscordDebloat.LogonArgument)
            return Core.Debloat.DiscordDebloat.RunAtLogonAsync(args[1], args.Length == 3 ? args[2] : "").GetAwaiter().GetResult();

        // KOS Setup, before removing KOS Toolbox: the equalizer off for every device (registration included), no window. 1 = not every one.
        if (args is ["--equalizer-uninstall"])
        {
            try { return Core.Audio.EqRegistration.DeactivateAll().Count == 0 ? 0 : 1; }
            catch (Exception ex) { Log.Error("Equalizer: turning off for the uninstaller failed", ex); return 1; }
        }
        // KOS Setup, updating from KOS Equalizer (before Phase 17): its effect registered from this folder now, then the old folder can go.
        if (args is ["--equalizer-move"])
        {
            try { Core.Audio.EqRegistration.MoveFromOldFolder(); return 0; }
            catch (Exception ex) { Log.Error("Equalizer: moving the effect's registration to KOS Toolbox's folder failed", ex); return 1; }
        }

        if (!Views.SingleInstance.Claim("KosToolbox", equalizer: args is ["--equalizer"], open: args)) return 0; // already open: its window comes to the front, on the page asked for
        WarmUp();
        App.Phase("runtime");
        var app = new App();
        app.InitializeComponent(); // the theme and every page's templates
        App.Phase("resources");
        return app.Run();
    }

    /// <summary>
    /// While this thread starts WPF, a pool thread reads first what the view models read first: the preferences (the first JSON) and the
    /// catalog (its static build opens NVML). The same reads, earlier; a static constructor runs once, so the interface thread uses this
    /// result or waits for the rest of it.
    /// </summary>
    static void WarmUp() => Task.Run(() =>
    {
        try { _ = ViewModels.AppSettings.Current; _ = Core.Catalog.KosCatalog.Tweaks; }
        catch (Exception) { /* the interface thread reads them again and reports a failure there, as without this */ }
    });
}
