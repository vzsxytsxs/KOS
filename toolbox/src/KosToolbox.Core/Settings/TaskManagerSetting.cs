using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Startup;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>
/// KOS Tasks opened wherever Windows opens its Task Manager (Ctrl+Shift+Esc, the taskbar's and the Start button's menus): Windows' own redirection of a program, the
/// Debugger value of Image File Execution Options. What was there before (another program, or nothing) is kept in HKLM\SOFTWARE\TheKOS\TaskManager and put back
/// when it is turned off; no file is touched. KosTasks.exe --unregister does the same when KOS Tasks is removed (shell\tasks\Register.cpp), and KOS Engine
/// (<see cref="Heal"/>) when its file is gone, so Windows always has a task manager to open.
/// </summary>
public static class TaskManagerApp
{
    internal const string RedirectKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\taskmgr.exe";
    internal const string SavedKey = @"SOFTWARE\TheKOS\TaskManager";
    internal const string Redirect = "Debugger", Previous = "Previous";

    /// <summary>Tests: a key of HKCU instead of HKLM, and another exe, for the calls of this test alone.</summary>
    internal static readonly AsyncLocal<(string Root, string Exe)?> Elsewhere = new();
    internal static RegistryKey Machine() => Elsewhere.Value is { } e ? Registry.CurrentUser.OpenSubKey(e.Root, writable: true)! : RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

    public static string Exe => Elsewhere.Value?.Exe ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "KOS", "tasks", "KosTasks.exe");

    /// <summary>Whether the redirection leads to this exe.</summary>
    internal static bool LeadsTo(string? redirect, string exe) => string.Equals(CommandLine.Executable(redirect), exe, StringComparison.OrdinalIgnoreCase);

    internal static string? ReadRedirect(RegistryKey root)
    {
        using var key = root.OpenSubKey(RedirectKey);
        return key?.GetValue(Redirect, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
    }

    /// <summary>Keeps what is there now, then redirects to <paramref name="exe"/>.</summary>
    internal static void TurnOn(RegistryKey root, string exe)
    {
        var now = ReadRedirect(root);
        if (LeadsTo(now, exe)) return; // what was before it is already kept
        using (var saved = root.CreateSubKey(SavedKey))
            if (now is null) saved.DeleteValue(Previous, false); else saved.SetValue(Previous, now, RegistryValueKind.String);
        using var key = root.CreateSubKey(RedirectKey);
        key.SetValue(Redirect, $"\"{exe}\"", RegistryValueKind.String);
    }

    /// <summary>
    /// Puts back what was there before, or Windows' own Task Manager when that was nothing or its file is gone. A redirection made meanwhile by something else is left alone.
    /// </summary>
    internal static void TurnOff(RegistryKey root, string exe, Func<string, bool> exists)
    {
        if (LeadsTo(ReadRedirect(root), exe))
        {
            string? before;
            using (var saved = root.OpenSubKey(SavedKey)) before = saved?.GetValue(Previous) as string;
            using (var key = root.OpenSubKey(RedirectKey, writable: true)!)
                if (before is not null && !LeadsTo(before, exe) && CommandLine.Executable(before) is { } program && exists(program)) key.SetValue(Redirect, before, RegistryValueKind.String);
                else key.DeleteValue(Redirect, false);
            if (IsEmpty(root)) root.DeleteSubKey(RedirectKey, false); // a key that was made for it goes too
        }
        root.DeleteSubKey(SavedKey, false);
    }

    static bool IsEmpty(RegistryKey root) { using var key = root.OpenSubKey(RedirectKey); return key is { SubKeyCount: 0, ValueCount: 0 }; }

    /// <summary>
    /// KOS state: whether this value is the redirection and leads to KOS Tasks, the user's own choice and not something Windows put back. No name: the whole key, when
    /// nothing else is in it.
    /// </summary>
    public static bool Chose(string root, string key, string? name = null)
    {
        if (name is not null && !name.Equals(Redirect, StringComparison.OrdinalIgnoreCase)) return false;
        if (root != "HKLM" || !key.Equals(RedirectKey, StringComparison.OrdinalIgnoreCase)) return false;
        using var machine = Machine();
        return Chose(machine, Exe, wholeKey: name is null);
    }

    internal static bool Chose(RegistryKey root, string exe, bool wholeKey)
    {
        using var key = root.OpenSubKey(RedirectKey);
        return LeadsTo(ReadRedirect(root), exe) && (!wholeKey || key is { SubKeyCount: 0, ValueCount: 1 });
    }

    static long? _goneSince;

    /// <summary>
    /// KOS Engine, now and then: when KOS Tasks is the task manager and its file has been gone for a minute (an update replaces it in less), what was there before
    /// comes back. Two registry reads when there is nothing to do. True: it was put back.
    /// </summary>
    public static bool Heal(long now)
    {
        using var root = Machine();
        return Heal(root, Exe, File.Exists, now, ref _goneSince);
    }

    internal static bool Heal(RegistryKey root, string exe, Func<string, bool> exists, long now, ref long? goneSince)
    {
        if (exists(exe) || !LeadsTo(ReadRedirect(root), exe)) { goneSince = null; return false; }
        goneSince ??= now;
        if (now - goneSince < 60_000) return false;
        TurnOff(root, exe, exists);
        goneSince = null;
        return true;
    }
}

/// <summary>KOS Tasks in place of Windows' Task Manager ("on"), or whatever was there before ("off").</summary>
public sealed class TaskManagerSetting : ISetting
{
    public string Key => "kostasks:task-manager";
    public string Display => $@"HKLM\{TaskManagerApp.RedirectKey}\{TaskManagerApp.Redirect}";
    public bool MachineWide => true;
    public string? Unavailable() => File.Exists(TaskManagerApp.Exe) || Read() == "on" ? null : Txt.SetNoKosTasks;

    public string? Read()
    {
        using var root = TaskManagerApp.Machine();
        return TaskManagerApp.LeadsTo(TaskManagerApp.ReadRedirect(root), TaskManagerApp.Exe) ? "on" : "off";
    }

    public void Write(string? value)
    {
        using var root = TaskManagerApp.Machine();
        if (value != "on") { TaskManagerApp.TurnOff(root, TaskManagerApp.Exe, File.Exists); return; }
        // Windows opens it as an administrator too: never a file a program of the user could have put there
        var folder = Path.GetDirectoryName(TaskManagerApp.Exe)!;
        if ((AdminFolder.TrustProblem(Path.GetDirectoryName(folder)!) ?? AdminFolder.TrustProblem(folder) ?? AdminFolder.TrustProblem(TaskManagerApp.Exe)) is { } problem) throw new InvalidOperationException(problem);
        TaskManagerApp.TurnOn(root, TaskManagerApp.Exe);
    }

}
