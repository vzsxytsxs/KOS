using System.Text.Json;
using System.Text.Json.Nodes;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>
/// Which Start menu is active. The KOS script turns off the Windows one by renaming StartMenuExperienceHost.exe to .old;
/// Open-Shell starts with Explorer unless the "Start automatically for this user" option (AutoStart) is 0.
/// </summary>
public static class StartMenus
{
    public static string HostFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        @"SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy");
    public static string HostExe => Path.Combine(HostFolder, "StartMenuExperienceHost.exe");
    public static string HostOld => Path.Combine(HostFolder, "StartMenuExperienceHost.old");
    public static string OpenShellExe => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Open-Shell\StartMenu.exe");
    internal const string OpenShellSettings = @"Software\OpenShell\StartMenu\Settings";
    internal const string ExplorerPolicies = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    internal const string ExplorerAdvanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    /// <summary>
    /// Windows keeps a list of recent files, read as KOS Start reads it (shell\start\KosStart.cpp, RecentOff): off when the NoRecentDocsHistory
    /// policy is 1 for the user or the machine, or the user's Start_TrackDocs is 0 (absent = on). B3 hides its recent files then.
    /// </summary>
    public static bool RecentFilesOn(int? userPolicy, int? machinePolicy, int? trackDocs) => userPolicy != 1 && machinePolicy != 1 && trackDocs != 0;
    public static bool RecentFilesOn() => RecentFilesOn(Dword(Registry.CurrentUser, ExplorerPolicies, "NoRecentDocsHistory"),
        Dword(Registry.LocalMachine, ExplorerPolicies, "NoRecentDocsHistory"), Dword(Registry.CurrentUser, ExplorerAdvanced, "Start_TrackDocs"));
    static int? Dword(RegistryKey hive, string path, string name)
    {
        using var key = hive.OpenSubKey(path);
        return key?.GetValue(name) as int?;
    }

    /// <summary>"on" = .exe in place; "off" = renamed to .old; null = neither. Both together say nothing.</summary>
    internal static string? HostState(bool exe, bool old) => (exe, old) switch
    {
        (true, false) => "on",
        (false, true) => "off",
        (false, false) => null,
        _ => throw new InvalidOperationException(Txt.StartMenuHostBoth),
    };

    // shortcut: ignores the Open-Shell policies (HKLM/HKCU\Software\Policies\OpenShell), which KOS doesn't use; read them if they start being used.
    /// <summary>Open-Shell AutoStart: only the DWORD 0 turns it off; absent is its default (start).</summary>
    internal static string AutoStart(object? raw) => raw is int v && v == 0 ? "off" : "on";

    internal static object? ReadAutoStart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(OpenShellSettings);
        return key?.GetValue("AutoStart");
    }

    /// <summary>
    /// Reason the Start menu search doesn't apply (Open-Shell is the menu, or the Windows one is turned off by hand); null = applies. With KOS Start
    /// the Windows menu is off too, but the entry still governs the taskbar's Search button and Win+S, so it stays available.
    /// </summary>
    internal static string? SearchUnavailable(bool hostExe, bool openShellStarts, bool kosStart) =>
        openShellStarts ? Txt.StartSearchOpenShell : !hostExe && !kosStart ? Txt.StartSearchNoWindowsMenu : null;

    public static string? SearchUnavailable() =>
        SearchUnavailable(File.Exists(HostExe), File.Exists(OpenShellExe) && AutoStart(ReadAutoStart()) == "on", KosStartChosen());

    public static bool KosStartChosen()
    {
        using var key = Registry.CurrentUser.OpenSubKey(StartKey);
        return key?.GetValue(KosStartValue) is int v && v == 1;
    }

    /// <summary>
    /// Why KOS Start can't be the menu here; null = it can. KOS Start turns the Windows Start menu off, so without KosStart.exe, without superUser
    /// (the Start menu script renames Windows' menu app, which belongs to TrustedInstaller, through it) or without KOS Engine starting at sign-in
    /// (nothing would start KOS Start after a restart) there would be no menu.
    /// </summary>
    internal static string? KosStartProblem(bool kosStartExe, bool superUser, bool engineAtSignIn) =>
        !kosStartExe ? Txt.KosStartMissing : !superUser ? Txt.KosStartNoSuperUser : !engineAtSignIn ? Txt.KosStartNoSignIn : null;

    /// <summary>KOS Engine's sign-in task ("KOS Engine", made by the installer or by KOS Governor's Settings) exists. Read only.</summary>
    static bool EngineStartsAtSignIn()
    {
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), "/Query /TN \"KOS Engine\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
            if (p is null) return false;
            p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
            return p.WaitForExit(10000) && p.ExitCode == 0;
        }
        catch (Exception) { return false; } // can't tell: refused, as without the task
    }

    /// <summary>KOS Start is the chosen menu: HKCU\Software\TheKOS\Start → Enabled = 1 (KOS Engine starts KosStart.exe while it is). Its own key, not KOS Shell's:
    /// KOS Shell stays off by default, and KOS Start only borrows KosShell.dll for the Start button (no KOS Shell feature turns on with it).</summary>
    internal const string StartKey = @"Software\TheKOS\Start", KosStartValue = "Enabled";

    /// <summary>KosStart.exe, which KOS Engine starts: installed beside the engine (KOS\engine).</summary>
    public static string KosStartExe => Execution.KosApps.Installed("engine", "KosStart.exe");

    /// <summary>KOS Start's settings file (written by KOS Start's pin and quick-button menus and by the layout setting here).</summary>
    public static string KosStartConfig => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KOS", "Start", "start.json");

    /// <summary>
    /// Rewrites KOS Start's settings file through a temporary file (KOS Start never reads half a file). The toolbox may run elevated and the
    /// folder is the user's, so a link anywhere from %LocalAppData%\KOS down to the file is refused: nothing is written through it.
    /// shortcut: checked before writing, not held open, so a link swapped in between the check and the write is not caught; upgrade to
    /// handle-based writes if this file ever gets a more sensitive writer.
    /// </summary>
    public static void ChangeConfig(string path, Func<string?, string> change)
    {
        var start = Path.GetDirectoryName(path)!;
        foreach (var part in new[] { Path.GetDirectoryName(start)!, start, path, path + ".tmp" })
            if (AdminFolder.IsLink(part)) throw new InvalidOperationException(Txt.FolderIsLink(part));
        Directory.CreateDirectory(start);
        var text = change(File.Exists(path) ? File.ReadAllText(path) : null);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }

    internal static void SetKosStart(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(StartKey);
        if (on) key.SetValue(KosStartValue, 1, RegistryValueKind.DWord);
        else key.DeleteValue(KosStartValue, throwOnMissingValue: false);
    }

    /// <summary>
    /// Runs before the start-menu option's script. KOS Start: refused without KosStart.exe, else chosen (the engine starts it); the
    /// script then renames Windows' own menu to .old (when an update or SFC puts it back, the entry reads as partly KOS Start and
    /// applying it again renames it again). Windows and Open-Shell: KOS Start
    /// is no longer the menu (the engine closes it). Open-Shell is installed first when it isn't (<see cref="OpenShellPackage"/>: the pinned setup only).
    /// </summary>
    public static string? Prepare(string option)
    {
        if (option == "kosstart" && KosStartProblem(File.Exists(KosStartExe), File.Exists(TrustedInstaller.Exe), EngineStartsAtSignIn()) is { } problem) return problem;
        if (option == "openshell" && OpenShellPackage.Install() is { } why) return why;
        SetKosStart(option == "kosstart");
        return null;
    }

    /// <summary>The layout in KOS Start's settings ("B5c", "B1", "B3"); a missing or unreadable file, or an unknown layout, is KOS Start's default, B5c (as KOS Start reads it).</summary>
    internal static string ReadLayout(string? json)
    {
        try
        {
            if (json is not null && JsonNode.Parse(json) is JsonObject o && o["version"] is JsonValue v && v.TryGetValue<double>(out var version) && version == 1
                && o["layout"] is JsonValue l && l.TryGetValue<string>(out var layout) && layout is "B1" or "B3")
                return layout;
        }
        catch (JsonException) { } // a broken file is KOS Start's defaults: B5c
        return "B5c";
    }

    /// <summary>
    /// KOS Start's settings with this layout: the other parts (quick buttons, pins) are kept as they are. A file KOS Start can't read
    /// (broken, another version) would be its defaults anyway: it is replaced by one with only the version and the layout.
    /// </summary>
    internal static string WithLayout(string? json, string layout)
    {
        if (layout is not ("B5c" or "B1" or "B3")) throw new ArgumentException($"Unknown KOS Start layout: {layout}");
        JsonObject? o = null;
        try
        {
            if (json is not null && JsonNode.Parse(json) is JsonObject parsed && parsed["version"] is JsonValue v && v.TryGetValue<double>(out var version) && version == 1) o = parsed;
        }
        catch (JsonException) { } // a broken file is replaced by a new one
        o ??= new JsonObject { ["version"] = 1 };
        o["layout"] = layout;
        return o.ToJsonString();
    }

    /// <summary>KOS Start's animations choice ("kos": as KOS Toolbox's animations setting, "on", "off"); anything else, or a file KOS Start can't read, is "kos" (as KOS Start reads it).</summary>
    internal static string ReadAnimations(string? json)
    {
        try
        {
            if (json is not null && JsonNode.Parse(json) is JsonObject o && o["version"] is JsonValue v && v.TryGetValue<double>(out var version) && version == 1
                && o["animations"] is JsonValue a && a.TryGetValue<string>(out var animations) && animations is "on" or "off")
                return animations;
        }
        catch (JsonException) { } // a broken file is KOS Start's defaults
        return "kos";
    }

    /// <summary>KOS Start's settings with this animations choice; the rest is kept, and a file KOS Start can't read is replaced (as <see cref="WithLayout"/> does).</summary>
    internal static string WithAnimations(string? json, string animations)
    {
        if (animations is not ("kos" or "on" or "off")) throw new ArgumentException($"Unknown KOS Start animations choice: {animations}");
        JsonObject? o = null;
        try
        {
            if (json is not null && JsonNode.Parse(json) is JsonObject parsed && parsed["version"] is JsonValue v && v.TryGetValue<double>(out var version) && version == 1) o = parsed;
        }
        catch (JsonException) { } // a broken file is replaced by a new one
        o ??= new JsonObject { ["version"] = 1 };
        o["animations"] = animations;
        return o.ToJsonString();
    }

    /// <summary>The frames of KOS Start's and the quick panel's animations: "60" a second, or "monitor" (its own refresh rate: absent, anything else, or a file KOS Start can't read).</summary>
    internal static string ReadFrames(string? json)
    {
        try
        {
            if (json is not null && JsonNode.Parse(json) is JsonObject o && o["version"] is JsonValue v && v.TryGetValue<double>(out var version) && version == 1
                && o["frames"] is JsonValue f && f.TryGetValue<string>(out var frames) && frames == "60")
                return "60";
        }
        catch (JsonException) { } // a broken file is KOS Start's defaults
        return "monitor";
    }

    /// <summary>What KOS Start draws with: "cpu", or "gpu" (absent, anything else, or a file KOS Start can't read). KOS Engine reads it too,
    /// so no file makes it throw (a key written twice is an ArgumentException).</summary>
    internal static string ReadDrawing(string? json)
    {
        try
        {
            if (json is not null && JsonNode.Parse(json) is JsonObject o && o["version"] is JsonValue v && v.TryGetValue<double>(out var version) && version == 1
                && o["drawing"] is JsonValue d && d.TryGetValue<string>(out var drawing) && drawing == "cpu")
                return "cpu";
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { } // a broken file is KOS Start's defaults
        return "gpu";
    }

    /// <summary>The quick panel's blocks: "columns" (absent, anything else, or a file KOS Start can't read), "plain" (no boxes) or "list" (with switches).</summary>
    internal static string ReadPanel(string? json)
    {
        try
        {
            if (json is not null && JsonNode.Parse(json) is JsonObject o && o["version"] is JsonValue v && v.TryGetValue<double>(out var version) && version == 1
                && o["panel"] is JsonValue p && p.TryGetValue<string>(out var panel) && panel is "plain" or "list")
                return panel;
        }
        catch (JsonException) { } // a broken file is KOS Start's defaults
        return "columns";
    }

    /// <summary>KOS Start's settings with this look of the quick panel's blocks ("columns" is written as nothing, as KOS Start does); the rest is kept, as <see cref="WithAnimations"/>.</summary>
    internal static string WithPanel(string? json, string panel)
    {
        if (panel is not ("columns" or "plain" or "list")) throw new ArgumentException($"Unknown quick panel look: {panel}");
        JsonObject? o = null;
        try
        {
            if (json is not null && JsonNode.Parse(json) is JsonObject parsed && parsed["version"] is JsonValue v && v.TryGetValue<double>(out var version) && version == 1) o = parsed;
        }
        catch (JsonException) { } // a broken file is replaced by a new one
        o ??= new JsonObject { ["version"] = 1 };
        if (panel == "columns") o.Remove("panel"); else o["panel"] = panel;
        return o.ToJsonString();
    }

    /// <summary>KOS Start's settings with this choice of frames ("monitor" is written as nothing, as KOS Start does); the rest is kept, as <see cref="WithAnimations"/>.</summary>
    internal static string WithFrames(string? json, string frames)
    {
        if (frames is not ("monitor" or "60")) throw new ArgumentException($"Unknown KOS Start frames choice: {frames}");
        JsonObject? o = null;
        try
        {
            if (json is not null && JsonNode.Parse(json) is JsonObject parsed && parsed["version"] is JsonValue v && v.TryGetValue<double>(out var version) && version == 1) o = parsed;
        }
        catch (JsonException) { } // a broken file is replaced by a new one
        o ??= new JsonObject { ["version"] = 1 };
        if (frames == "60") o["frames"] = "60"; else o.Remove("frames");
        return o.ToJsonString();
    }

    /// <summary>KOS Start's settings with this drawing choice ("gpu" is written as nothing, as KOS Start does); the rest is kept, as <see cref="WithAnimations"/>.</summary>
    internal static string WithDrawing(string? json, string drawing)
    {
        if (drawing is not ("gpu" or "cpu")) throw new ArgumentException($"Unknown KOS Start drawing choice: {drawing}");
        JsonObject? o = null;
        try
        {
            if (json is not null && JsonNode.Parse(json) is JsonObject parsed && parsed["version"] is JsonValue v && v.TryGetValue<double>(out var version) && version == 1) o = parsed;
        }
        catch (JsonException) { } // a broken file is replaced by a new one
        o ??= new JsonObject { ["version"] = 1 };
        if (drawing == "cpu") o["drawing"] = "cpu"; else o.Remove("drawing");
        return o.ToJsonString();
    }
}

/// <summary>Windows Start menu on ("on") or renamed to .old ("off"); read-only, the KOS script does the switching.</summary>
public sealed class StartMenuHostSetting : ISetting
{
    public string Key => "file:start-menu-host";
    public string Display => @"SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\StartMenuExperienceHost.exe (.old = off)";
    public bool MachineWide => true;
    public string? Unavailable() => File.Exists(StartMenus.HostExe) || File.Exists(StartMenus.HostOld) ? null : Txt.StartMenuHostMissing;
    public string? Read() => StartMenus.HostState(File.Exists(StartMenus.HostExe), File.Exists(StartMenus.HostOld));
    public void Write(string? value) => throw new NotSupportedException("The Windows Start menu is switched by the reviewed KOS script.");
}

/// <summary>KOS Start chosen as the menu ("on") or not ("off"); written by the start-menu entry's Prepare, before its script.</summary>
public sealed class KosStartSetting : ISetting
{
    public string Key => "kosstart:menu";
    public string Display => @"HKCU\" + StartMenus.StartKey + @"\" + StartMenus.KosStartValue + " (1 = KOS Start is the menu)";
    public bool MachineWide => false;
    public string? Unavailable() => null;
    public string? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(StartMenus.StartKey);
        return key?.GetValue(StartMenus.KosStartValue) is int v && v == 1 ? "on" : "off";
    }
    public void Write(string? value) => StartMenus.SetKosStart(value == "on");
}

/// <summary>KOS Start's layout ("B5c", "B1", "B3") in its settings file; the rest of the file is kept.</summary>
public sealed class KosStartLayoutSetting : ISetting
{
    public string Key => "kosstart:layout";
    public string Display => @"%LocalAppData%\KOS\Start\start.json → layout";
    public bool MachineWide => false;
    public string? Unavailable() => null;
    public string? Read() => StartMenus.ReadLayout(File.Exists(StartMenus.KosStartConfig) ? File.ReadAllText(StartMenus.KosStartConfig) : null);
    public void Write(string? value) => StartMenus.ChangeConfig(StartMenus.KosStartConfig, text => StartMenus.WithLayout(text, value ?? "B5c"));
}

/// <summary>KOS Start's animations in its settings file: as KOS Toolbox's own animations setting ("kos"), or always on or off.</summary>
public sealed class KosStartAnimationsSetting : ISetting
{
    public string Key => "kosstart:animations";
    public string Display => @"%LocalAppData%\KOS\Start\start.json → animations";
    public bool MachineWide => false;
    public string? Unavailable() => null;
    public string? Read() => StartMenus.ReadAnimations(File.Exists(StartMenus.KosStartConfig) ? File.ReadAllText(StartMenus.KosStartConfig) : null);
    public void Write(string? value) => StartMenus.ChangeConfig(StartMenus.KosStartConfig, text => StartMenus.WithAnimations(text, value ?? "kos"));
}

/// <summary>The look of the quick panel's blocks, in KOS Start's settings file: two columns, no boxes, or a list with switches.</summary>
public sealed class KosStartPanelSetting : ISetting
{
    public string Key => "kosstart:panel";
    public string Display => @"%LocalAppData%\KOS\Start\start.json → panel";
    public bool MachineWide => false;
    public string? Unavailable() => null;
    public string? Read() => StartMenus.ReadPanel(File.Exists(StartMenus.KosStartConfig) ? File.ReadAllText(StartMenus.KosStartConfig) : null);
    public void Write(string? value) => StartMenus.ChangeConfig(StartMenus.KosStartConfig, text => StartMenus.WithPanel(text, value ?? "columns"));
}

/// <summary>The frames a second of KOS Start's and the quick panel's animations, in KOS Start's settings file: the monitor's refresh rate, or 60.</summary>
public sealed class KosStartFramesSetting : ISetting
{
    public string Key => "kosstart:frames";
    public string Display => @"%LocalAppData%\KOS\Start\start.json → frames";
    public bool MachineWide => false;
    public string? Unavailable() => null;
    public string? Read() => StartMenus.ReadFrames(File.Exists(StartMenus.KosStartConfig) ? File.ReadAllText(StartMenus.KosStartConfig) : null);
    public void Write(string? value) => StartMenus.ChangeConfig(StartMenus.KosStartConfig, text => StartMenus.WithFrames(text, value ?? "monitor"));
}

/// <summary>What KOS Start draws with, in its settings file: the GPU ("gpu") or the processor ("cpu"). KOS Engine starts KosStart.exe again when it changes.</summary>
public sealed class KosStartDrawingSetting : ISetting
{
    public string Key => "kosstart:drawing";
    public string Display => @"%LocalAppData%\KOS\Start\start.json → drawing";
    public bool MachineWide => false;
    public string? Unavailable() => null;
    public string? Read() => StartMenus.ReadDrawing(File.Exists(StartMenus.KosStartConfig) ? File.ReadAllText(StartMenus.KosStartConfig) : null);
    public void Write(string? value) => StartMenus.ChangeConfig(StartMenus.KosStartConfig, text => StartMenus.WithDrawing(text, value ?? "gpu"));
}

/// <summary>Open-Shell starting with Windows for this user ("on"/"off"); read-only, the KOS script does the switching.</summary>
public sealed class OpenShellAutoStartSetting : ISetting
{
    public string Key => "openshell:autostart";
    public string Display => @"HKCU\" + StartMenus.OpenShellSettings + " → AutoStart (Open-Shell starts at sign-in)";
    public bool MachineWide => false;
    public string? Unavailable() => File.Exists(StartMenus.OpenShellExe) ? null : Txt.OpenShellMissing;
    public string? Read() => StartMenus.AutoStart(StartMenus.ReadAutoStart());
    public void Write(string? value) => throw new NotSupportedException("Open-Shell is switched by the reviewed KOS script.");
}
