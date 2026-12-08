using System.Security;
using System.Text;
using System.Text.Json;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using Microsoft.Win32;

namespace KosToolbox.Core.Safety;

/// <summary>
/// What the last undo did: automatic after boots without a confirmation, from the recovery prompt, or an undo that failed; and what
/// the boot task held instead of putting back (its option before is the less secure one).
/// </summary>
public sealed record GuardUndone(string Reason, IReadOnlyList<GuardChange> Changes, IReadOnlyList<GuardChange> Held, DateTime At);

/// <summary>
/// Boot safety net for catalog changes that need a restart (BCD, memory integrity, VBS…). Before such a change KOS records it and the
/// option it was before (<see cref="Arm"/>); a SYSTEM task counts the boots (<see cref="RunAtBoot"/>); the KOS Engine confirms a good boot
/// (<see cref="GuardFiles.Confirm"/>); after <see cref="GuardState.Limit"/> boots without a confirmation the task puts the options back,
/// records why and restarts once. kos-undo.cmd, written next to the state, does the same from a recovery command prompt when Windows
/// doesn't start at all. Everything is by catalog ids: the files never carry a command, a key or a value (decision 0028).
/// </summary>
public static class BootGuard
{
    public const string TaskName = @"TheKOS\Boot safety net";
    const string EngineTaskName = "KOS Engine";

    /// <summary>Lines the undo can write from a recovery prompt too: a registry path, value name or string value with only these characters.</summary>
    static bool PlainText(string s) => s.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '\\' or '.' or '_' or '-');

    /// <summary>
    /// The undo of <paramref name="tweak"/> back to <paramref name="option"/> as recovery-prompt lines (bcdedit and reg on %SYS% / %SOFT%), or null
    /// when one of its writes can't be expressed there (then the change isn't protected).
    /// </summary>
    internal static List<string>? UndoLines(Tweak tweak, string option, string entry)
    {
        var lines = new List<string>();
        foreach (var (setting, value) in ElevatedJob.MachineWrites(tweak, option))
        {
            switch (setting)
            {
                case BcdSetting bcd when GuardState.IsGuid(entry) && bcd.AcceptsSavedValue(value) && PlainText(bcd.Element):
                    lines.Add(value is null
                        ? $"bcdedit /deletevalue {entry} {bcd.Element} >nul 2>&1"
                        : $"bcdedit /set {entry} {bcd.Element} {value} || set FAIL=1");
                    break;
                // DWORDs only: AcceptsSavedValue makes the value plain digits
                case RegistrySetting reg when reg.Hive == Hive.LocalMachine && reg.Kind == RegistryValueKind.DWord
                                              && PlainText(reg.Path) && reg.Name.Length > 0 && PlainText(reg.Name) && reg.AcceptsSavedValue(value):
                    var root = reg.Path.StartsWith(@"SYSTEM\CurrentControlSet\", StringComparison.OrdinalIgnoreCase) ? "%SYS%" + reg.Path[@"SYSTEM\CurrentControlSet".Length..]
                        : reg.Path.StartsWith(@"SOFTWARE\", StringComparison.OrdinalIgnoreCase) ? "%SOFT%" + reg.Path[@"SOFTWARE".Length..] : null;
                    if (root is null) return null;
                    lines.Add(value is null
                        ? $"reg delete \"{root}\" /v \"{reg.Name}\" /f >nul 2>&1"
                        : $"reg add \"{root}\" /v \"{reg.Name}\" /t REG_DWORD /d \"{value}\" /f >nul || set FAIL=1");
                    break;
                default: return null;
            }
        }
        return lines.Count > 0 ? lines : null;
    }

    /// <summary>Changes the net can protect: they need a restart, run no script and write only what the recovery prompt can put back.</summary>
    public static bool Guarded(Tweak tweak) =>
        tweak.RequiresReboot && tweak.Scripts.Count == 0 && tweak.Specs.Count > 0 && tweak.Specs.All(s => s.Setting.MachineWide)
        && tweak.Options.All(o => GuardState.IsId(o.Key) && UndoLines(tweak, o.Key, "{00000000-0000-0000-0000-000000000000}") is not null);

    /// <summary>
    /// kos-undo.cmd for <paramref name="s"/>: run from WinRE's or the KOS USB's command prompt (the offline hives of the Windows on the
    /// script's own drive) or from Windows (the live ones). Fixed lines from the catalog, then it clears the pending state and leaves
    /// undone.txt for the Toolbox. Null when a change can't be undone there.
    /// </summary>
    public static string? Script(GuardState s)
    {
        if (s.Entry is null) return null;
        var body = new List<string>();
        foreach (var c in s.Changes.Reverse())
        {
            if (KosCatalog.Find(c.Tweak) is not { } tweak || UndoLines(tweak, c.Undo, s.Entry) is not { } lines) return null;
            body.Add($"echo Putting back: {PlainName(tweak.Name)}");
            body.AddRange(lines);
        }
        var sb = new StringBuilder();
        foreach (var line in new[]
        {
            "@echo off", "setlocal",
            "rem KOS boot safety net: puts back what KOS changed before the restart. Written by KOS from its catalog; don't edit.",
            "set \"G=%~dp0\"", "set \"D=%~d0\"", "set FAIL=0", "set OFFLINE=0",
            "reg query \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\MiniNT\" >nul 2>&1 && set OFFLINE=1",
            "if \"%OFFLINE%\"==\"0\" goto live",
            "reg load HKLM\\KOS_SYS \"%D%\\Windows\\System32\\config\\SYSTEM\" >nul || (echo Could not open the Windows on %D%. & exit /b 2)",
            "reg load HKLM\\KOS_SOFT \"%D%\\Windows\\System32\\config\\SOFTWARE\" >nul || (reg unload HKLM\\KOS_SYS >nul & echo Could not open the Windows on %D%. & exit /b 2)",
            "set CS=1",
            "for /f \"tokens=3\" %%a in ('reg query HKLM\\KOS_SYS\\Select /v Current 2^>nul') do set /a CS=%%a",
            "set \"N=00%CS%\"", "set \"SYS=HKLM\\KOS_SYS\\ControlSet%N:~-3%\"", "set \"SOFT=HKLM\\KOS_SOFT\"", "goto undo",
            ":live", "set \"SYS=HKLM\\SYSTEM\\CurrentControlSet\"", "set \"SOFT=HKLM\\SOFTWARE\"",
            ":undo",
        }.Concat(body).Concat(new[]
        {
            "if \"%OFFLINE%\"==\"1\" (reg unload HKLM\\KOS_SYS >nul & reg unload HKLM\\KOS_SOFT >nul)",
            "if \"%FAIL%\"==\"1\" (echo Some steps failed: nothing was marked as undone. & exit /b 1)",
            "del \"%G%pending.txt\" >nul 2>&1",
            "> \"%G%undone.txt\" echo reason=recovery",
        }).Concat(s.Changes.Select(c => $">> \"%G%undone.txt\" echo change={c.Tweak} {c.Option} {c.Undo}")).Concat(new[]
        {
            "echo Done. Close this window and restart the PC.",
            "exit /b 0",
        }))
            sb.Append(line).Append("\r\n");
        return sb.ToString();
    }

    static string PlainName(string name) => new(name.Select(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '.' or '-' or '(' or ')' ? c : ' ').ToArray());

    // ---------- arming, before a change is written (administrator) ----------

    /// <summary>The confirm time from the Toolbox settings (a number, clamped: the file is the user's).</summary>
    internal static int ConfirmSeconds()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(AppPaths.Settings));
            if (doc.RootElement.TryGetProperty("BootGuardConfirmSeconds", out var v) && v.TryGetInt32(out var n))
                return Math.Clamp(n, GuardState.MinConfirm, GuardState.MaxConfirm);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { /* no or bad settings file: the default time */ }
        return GuardState.DefaultConfirm;
    }

    /// <summary>
    /// Before <paramref name="tweak"/> is set to <paramref name="option"/> (already elevated): records it so a boot that doesn't come up
    /// well puts <paramref name="before"/>'s option back. Null when armed or nothing to do; otherwise why the change isn't protected.
    /// Never throws: the change goes on either way and the reason is logged.
    /// </summary>
    public static string? Arm(Tweak tweak, string option, TweakState before)
    {
        if (!Guarded(tweak)) return null;
        try
        {
            if (before is not { Status: TweakStatus.Matched, Option: { } undo } || !tweak.Options.Any(o => o.Key == undo))
                return NotArmed(tweak, "its state before the change matched none of its options");
            if (undo == option) return null;
            var exe = Environment.ProcessPath;
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + Path.DirectorySeparatorChar;
            if (exe is null || !exe.StartsWith(programFiles, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(exe).Equals("KosToolbox.exe", StringComparison.OrdinalIgnoreCase))
                return NotArmed(tweak, "the Toolbox isn't running from its Program Files folder");
            // the SYSTEM task will run this file at every boot: only one only SYSTEM and the Administrators can change, in such a folder
            if ((AdminFolder.TrustProblem(exe) ?? AdminFolder.TrustProblem(Path.GetDirectoryName(exe)!)) is { } untrusted) return NotArmed(tweak, untrusted);
            if (!TaskExists(EngineTaskName)) return NotArmed(tweak, "the KOS Engine doesn't start at sign-in, so nothing could confirm a good boot");
            var state = GuardState.Add(GuardFiles.Load(), new GuardChange(tweak.Id, option, undo), ConfirmSeconds(), CurrentEntry());
            if (state?.Changes.Count > GuardState.MaxChanges) return NotArmed(tweak, $"{GuardState.MaxChanges} changes are already waiting for a restart");
            var script = state is null ? null : Script(state);
            if (state is not null && script is null) return NotArmed(tweak, "its undo can't be written for the recovery prompt");
            Commit(state, script, () => RegisterTask(exe), s => { if (s is null) File.Delete(GuardFiles.UndoScript); else GuardFiles.Write(GuardFiles.UndoScript, s); }, GuardFiles.Save);
            Log.Info($"Boot safety net: {tweak.Id} {undo} -> {option} armed ({state?.Changes.Count ?? 0} change(s) pending).");
            return null;
        }
        catch (Exception ex) { return NotArmed(tweak, ex.Message); }
    }

    /// <summary>The task first: when it can't be registered nothing is written, so no pending state is left without the task that counts the boots.</summary>
    internal static void Commit(GuardState? state, string? script, Action register, Action<string?> writeScript, Action<GuardState?> save)
    {
        if (state is not null) register();
        writeScript(script);
        save(state);
    }

    static string NotArmed(Tweak tweak, string why)
    {
        Log.Warn($"Boot safety net: {tweak.Id} not protected: {why}.");
        return why;
    }

    /// <summary>The identifier of the BCD entry Windows booted from ("identifier {guid}" in bcdedit /enum {current} /v).</summary>
    static string? CurrentEntry()
    {
        var r = ProcessRunner.Run(Path.Combine(Environment.SystemDirectory, "bcdedit.exe"), "/enum {current} /v");
        if (r.ExitCode != 0) throw new InvalidOperationException($"bcdedit /enum failed ({r.ExitCode})");
        var id = Bcd.Parse(r.Output).GetValueOrDefault("identifier");
        return id is not null && GuardState.IsGuid(id) ? id : throw new InvalidOperationException("The boot entry's identifier wasn't found.");
    }

    static string Schtasks => Path.Combine(Environment.SystemDirectory, "schtasks.exe");
    static bool TaskExists(string name) => ProcessRunner.Run(Schtasks, $"/Query /TN \"{name}\"").ExitCode == 0;

    /// <summary>The SYSTEM task that runs <c>KosToolbox.exe --boot-guard</c> at every boot (from Program Files only; XML in the protected folder).</summary>
    static void RegisterTask(string exe)
    {
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>KOS boot safety net: puts back a KOS change when Windows doesn't come up well after it.</Description></RegistrationInfo>
              <Triggers><BootTrigger><Enabled>true</Enabled></BootTrigger></Triggers>
              <Principals><Principal id="Author"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>false</StartWhenAvailable>
                <Enabled>true</Enabled>
                <ExecutionTimeLimit>PT10M</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>--boot-guard</Arguments></Exec></Actions>
            </Task>
            """;
        var file = Path.Combine(GuardFiles.Folder, $"task-{Guid.NewGuid():N}.xml");
        GuardFiles.Write(file, xml, Encoding.Unicode); // as the KOS Engine's sign-in task: schtasks reads the UTF-16 it declares
        try
        {
            var r = ProcessRunner.Run(Schtasks, $"/Create /TN \"{TaskName}\" /XML \"{file}\" /F");
            if (r.ExitCode != 0) throw new InvalidOperationException($"schtasks /Create failed ({r.ExitCode}): {r.Output.Trim()}");
        }
        finally { File.Delete(file); }
    }

    // ---------- at boot (SYSTEM task) ----------

    /// <summary>
    /// <c>--boot-guard</c>: one more boot; past the limit, every pending change goes back to its option before (newest first), undone.txt
    /// says what and why, the pending state goes and Windows restarts once. A change whose option before is less secure (one the catalog
    /// asks to confirm) is never put back from here: power cycles at the sign-in screen must not turn memory integrity or DEP off; it is
    /// held, kos-undo.cmd stays and Home says so. A failed undo never restarts (kos-undo.cmd stays for the user).
    /// </summary>
    public static int RunAtBoot()
    {
        if (!Directory.Exists(GuardFiles.Folder)) return 0;
        if (Gpu.GpuTuner.FolderProblem(AppPaths.TheKosRoot, GuardFiles.Folder) is { } problem)
        {
            Log.Warn($"Boot safety net: {GuardFiles.Folder} ignored ({problem})");
            return 2;
        }
        // kos-undo.cmd run from a recovery prompt clears the pending state but can't delete itself while it runs: gone at the next start
        if (!File.Exists(GuardFiles.Pending) && File.Exists(GuardFiles.UndoScript) && LastUndone() is { Reason: "recovery" })
            try { File.Delete(GuardFiles.UndoScript); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* tried again at the next start */ }
        return RunAtBoot(GuardFiles.Load, GuardFiles.Save, UndoOne, LowersSecurity, Restart);
    }

    /// <summary>
    /// <paramref name="c"/>'s option before is the catalog's less secure one (LSA protection off, UAC off…) or one it asks to confirm:
    /// never put back by the boot task.
    /// </summary>
    internal static bool LowersSecurity(GuardChange c) =>
        KosCatalog.Find(c.Tweak) is not { } t || c.Undo == t.LessSecureOption || t.ConfirmationFor(c.Undo) is not null;

    internal static int RunAtBoot(Func<GuardState?> load, Action<GuardState?> save, Func<GuardChange, bool> undo, Func<GuardChange, bool> lowersSecurity, Action restart)
    {
        var (step, next) = GuardState.OnBoot(load());
        switch (step)
        {
            case BootStep.Nothing: return 0;
            case BootStep.Count:
                save(next);
                Log.Info($"Boot safety net: boot {next!.Boots} of {GuardState.Limit} since the change, waiting for the KOS Engine.");
                return 0;
        }
        var held = next!.Changes.Where(lowersSecurity).ToList();
        var auto = next.Changes.Except(held).ToList();
        Log.Warn($"Boot safety net: {next.Boots - 1} boots without the KOS Engine confirming: putting back {string.Join(", ", auto.Select(c => $"{c.Tweak}={c.Undo}"))}"
                 + (held.Count > 0 ? $"; held (less secure, only kos-undo or its page): {string.Join(", ", held.Select(c => $"{c.Tweak}={c.Undo}"))}." : "."));
        var ok = auto.AsEnumerable().Reverse().Select(c => (c, done: SafeUndo(undo, c))).ToList();
        var allOk = ok.All(x => x.done);
        WriteUndone(allOk ? "boots" : "failed", auto, held);
        save(null);
        if (!allOk)
        {
            Log.Error($"Boot safety net: the undo failed for {string.Join(", ", ok.Where(x => !x.done).Select(x => x.c.Tweak))}; no restart (kos-undo.cmd stays).", null);
            return 1;
        }
        if (held.Count == 0)
            try { File.Delete(GuardFiles.UndoScript); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* only a stale script: nothing is pending */ }
        if (auto.Count > 0) restart();
        return 0;
    }

    static bool SafeUndo(Func<GuardChange, bool> undo, GuardChange c)
    {
        try { return undo(c); }
        catch (Exception ex) { Log.Error($"Boot safety net: undoing {c.Tweak} failed", ex); return false; }
    }

    /// <summary>The catalog's writes of the option before, then read back. Only a protected tweak and one of its own options.</summary>
    internal static bool UndoOne(GuardChange c)
    {
        if (KosCatalog.Find(c.Tweak) is not { } tweak || !Guarded(tweak) || !tweak.Options.Any(o => o.Key == c.Undo)) return false;
        var writes = ElevatedJob.MachineWrites(tweak, c.Undo);
        foreach (var (s, v) in writes)
        {
            s.Write(v);
            Log.Info($"Boot safety net: {s.Display} = {v ?? "(deleted)"}");
        }
        return writes.All(w => w.Setting.ValueEquals(w.Setting.Read(), w.Value));
    }

    static void WriteUndone(string reason, IEnumerable<GuardChange> changes, IEnumerable<GuardChange> held)
    {
        try
        {
            GuardFiles.Write(GuardFiles.Undone, $"reason={reason}\r\n" + string.Concat(changes.Select(c => $"change={c.Tweak} {c.Option} {c.Undo}\r\n"))
                                                 + string.Concat(held.Select(c => $"held={c.Tweak} {c.Option} {c.Undo}\r\n")));
        }
        catch (Exception ex) { Log.Error("Boot safety net: undone.txt couldn't be written", ex); }
    }

    static void Restart()
    {
        Log.Info("Boot safety net: restarting Windows.");
        ProcessRunner.Run(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 15 /c \"KOS put back a change after Windows didn't start well twice.\" /d p:2:4");
    }

    // ---------- for the Toolbox ----------

    /// <summary>The last undo (undone.txt), when the folder is trusted; null otherwise.</summary>
    public static GuardUndone? LastUndone()
    {
        var path = GuardFiles.Undone;
        if (!File.Exists(path)) return null;
        if ((Gpu.GpuTuner.FolderProblem(AppPaths.TheKosRoot, GuardFiles.Folder) ?? Tools.ToolDiscovery.OwnerProblem(path)) is not null) return null;
        try { return ParseUndone(File.ReadAllText(path), File.GetLastWriteTime(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static GuardUndone? ParseUndone(string text, DateTime at)
    {
        string? reason = null;
        var changes = new List<GuardChange>();
        var held = new List<GuardChange>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("reason=") && line[7..] is "boots" or "recovery" or "failed") reason = line[7..];
            else if (line.Split('=', 2) is [var key and ("change" or "held"), var rest] && rest.Split(' ') is [var t, var o, var u] && new[] { t, o, u }.All(GuardState.IsId))
                (key == "held" ? held : changes).Add(new(t, o, u));
        }
        return reason is null || changes.Count + held.Count == 0 ? null : new GuardUndone(reason, changes, held, at);
    }
}
