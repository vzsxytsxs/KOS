namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Settings › Profiles (.kosprofile) ----------
    public static string ProfileHeader => L("Profiles (.kosprofile)", "Profiles (.kosprofile)");
    public static string ProfileNote => L("Carry this setup to another PC or keep it: the tweak choices, these preferences, the KOS Governor profiles and the GPU overclock profiles in one file. Importing shows what would change first; nothing is applied until you press Apply, and High-risk entries still ask.", "Carry this setup to another PC or keep it: the tweak choices, these preferences, the KOS Governor profiles and the GPU overclock profiles in one file. Importing shows what would change first; nothing is applied until you press Apply, and High-risk entries still ask.");
    public static string ProfileExport => L("Export…", "Export…");
    public static string ProfileImport => L("Import…", "Import…");
    public static string ProfileApply => L("Apply the profile", "Apply the profile");
    public static string ProfileCancel => L("Cancel", "Cancel");
    public static string ProfileExporting => L("Reading every tweak for the export…", "Reading every tweak for the export…");
    public static string ProfileReading => L("Reading what the profile would change…", "Reading what the profile would change…");
    public static string ProfileApplying => L("Applying the profile…", "Applying the profile…");
    public static string ProfileTooBig => L("That file is too big for a .kosprofile (over 1 MB).", "That file is too big for a .kosprofile (over 1 MB).");
    public static string ProfileNotAProfile => L("That file isn't a .kosprofile.", "That file isn't a .kosprofile.");
    public static string ProfileNotJson(string error) => L($"That file isn't valid JSON: {error}", $"That file isn't valid JSON: {error}");
    public static string ProfileNewer(int version) => L($"That profile was made by a newer KOS (format {version}): update KOS first.", $"That profile was made by a newer KOS (format {version}): update KOS first.");
    public static string ProfileBadSection(string section) => L($"The profile's \"{section}\" section isn't in the expected form: nothing was read from the file.", $"The profile's \"{section}\" section isn't in the expected form: nothing was read from the file.");
    public static string ProfileSkipNotHere => L("not in this PC's catalog (another GPU, or another KOS version)", "not in this PC's catalog (another GPU, or another KOS version)");
    public static string ProfileSkipOption(string option) => L($"unknown option \"{option}\"", $"unknown option \"{option}\"");
    public static string ProfileExported(string path, int tweaks, int governor, int gpu) => L($"Exported {tweaks} tweak choices, {governor} Governor profiles and {gpu} GPU profiles to {path}.", $"Exported {tweaks} tweak choices, {governor} Governor profiles and {gpu} GPU profiles to {path}.");
    public static string ProfileExportFailed(string error) => L($"The export failed: {error}", $"The export failed: {error}");
    public static string ProfileImportFailed(string error) => L($"The profile can't be imported: {error}", $"The profile can't be imported: {error}");

    public static string ProfileTweaksHeader => L("Tweaks", "Tweaks");
    public static string ProfileSettingsHeader => L("Preferences", "Preferences");
    public static string ProfileGovernorHeader => L("KOS Governor profiles", "KOS Governor profiles");
    public static string ProfileGpuHeader => L("GPU overclock profiles", "GPU overclock profiles");
    public static string ProfileSkippedHeader => L("Not imported", "Not imported");
    public static string ProfileTweakRow(string name, string from, string to, bool highRisk) => L($"{name}: {from} → {to}{(highRisk ? " (High risk: asks before applying)" : "")}", $"{name}: {from} → {to}{(highRisk ? " (High risk: asks before applying)" : "")}");
    public static string ProfileAlreadySet(int n) => n == 1 ? "1 tweak is already as in the profile." : $"{n} tweaks are already as in the profile.";
    public static string ProfileSettingName(string key) => key switch
    {
        "EnableAnimations" => PrefAnimations,
        "ReadMemoryOnStart" => PrefMemoryRead,
        "NavCollapsed" => "Sidebar with icons only",
        "SaveFramesAutomatically" => "Save frame captures automatically",
        _ => key,
    };
    public static string ProfileSettingRow(string name, bool from, bool to) => L($"{name}: {(from ? "on" : "off")} → {(to ? "on" : "off")}", $"{name}: {(from ? "on" : "off")} → {(to ? "on" : "off")}");
    public static string ProfileGovernorRow(string name, int rules, int masks) => L($"{name}: added as a new profile ({rules} rules{(masks > 0 ? $", {masks} masks" : "")})", $"{name}: added as a new profile ({rules} rules{(masks > 0 ? $", {masks} masks" : "")})");
    public static string ProfileGovernorTerminates(string name, string exes) => L($"{name} ends or pauses these programs while it applies: {exes}", $"{name} ends or pauses these programs while it applies: {exes}");
    public static string ProfileGovernorStartsDropped(string name, string programs) => L($"{name}: the programs it would open ({programs}) are left out: a profile from a file never starts programs", $"{name}: the programs it would open ({programs}) are left out: a profile from a file never starts programs");
    public static string ProfileGovernorSystem(string name, string changes) => L($"{name}, when you choose it in KOS Governor, changes Windows while gamemode is on: {changes}", $"{name}, when you choose it in KOS Governor, changes Windows while gamemode is on: {changes}");
    public static string ProfileRepeated(string section) => L($"That file isn't a valid .kosprofile: \"{section}\" appears more than once.", $"That file isn't a valid .kosprofile: \"{section}\" appears more than once.");
    public static string ProfileGovernorEmpty => L("The profile is empty.", "The profile is empty.");
    public static string ProfileGovernorNull(string part) => L($"{part} is empty (null) in the file.", $"{part} is empty (null) in the file.");
    public static string GovSysPowerPlan => L("power plan", "power plan");
    public static string GovSysStopWindowsUpdate => L("stops Windows Update", "stops Windows Update");
    public static string GovSysStopSearch => L("stops Windows Search", "stops Windows Search");
    public static string GovSysTransparencyOff => L("transparency off", "transparency off");
    public static string GovSysCStatesOff => L("processor idle states disabled (more power and heat)", "processor idle states disabled (more power and heat)");
    public static string GovSysCleanMemory => L("cleans memory", "cleans memory");
    public static string GovSysPurgeStandby => L("purges the standby list", "purges the standby list");
    public static string GovSysKeepAwake => L("keeps the PC awake", "keeps the PC awake");
    public static string GovSysWifi => L("Wi-Fi without background scans", "Wi-Fi without background scans");
    public static string GovSysAudio => L("low-latency audio", "low-latency audio");
    public static string GovSysDwm => L("desktop compositor in MMCSS", "desktop compositor in MMCSS");
    public static string GovSysBackgroundEfficiency => L("background programs in efficiency mode", "background programs in efficiency mode");
    public static string GovSysRestrainBackground => L("busy background programs lowered", "busy background programs lowered");
    public static string GovSysThreadDirector => L("thread director (moves other programs' threads)", "thread director (moves other programs' threads)");
    public static string GovSysGameCores => L("cores reserved for the game", "cores reserved for the game");
    public static string GovSysRtssOsd => L("RTSS overlay", "RTSS overlay");
    public static string GovSysRtssLimits => L("RTSS frame limits", "RTSS frame limits");
    public static string GovSysRulePowerPlan => L("a program's own power plan", "a program's own power plan");
    public static string GovSysRuleCpuLimit => L("CPU limits on programs", "CPU limits on programs");
    public static string GovSysRuleDisplayMode => L("a display mode", "a display mode");
    public static string GpuProfileItem => L("GPU profile", "GPU profile");
    public static string GpuProfileEmpty => L("empty", "empty");
    public static string GpuProfileTooManyPoints => L("too many points", "too many points");
    public static string GpuProfileBadName => L("no name, or a name over 60 characters", "no name, or a name over 60 characters");
    public static string GpuProfileNotNumber(string value) => L($"\"{value}\" isn't a number", $"\"{value}\" isn't a number");
    public static string GpuProfileBadFanMode(string? mode) => L($"unknown fan mode \"{mode}\"", $"unknown fan mode \"{mode}\"");
    public static string ProfileGovernorNeedsAdmin => L("Governor profiles need the toolbox as administrator: they are left out now.", "Governor profiles need the toolbox as administrator: they are left out now.");
    public static string ProfileGpuRow(string name) => L($"{name}: added to the list (not applied: choose it on the GPU page)", $"{name}: added to the list (not applied: choose it on the GPU page)");
    public static string ProfileNothing => L("Nothing in this profile would change anything here.", "Nothing in this profile would change anything here.");
    public static string ProfileUnknownSections(string names) => L($"Sections this KOS doesn't know were ignored: {names}.", $"Sections this KOS doesn't know were ignored: {names}.");
    public static string ProfileApplied(int applied, int failed, int declined) => L($"Profile applied: {applied} changes read back as the profile{(failed > 0 ? $", {failed} didn't (see the list)" : "")}{(declined > 0 ? $", {declined} High-risk ones declined" : "")}.", $"Profile applied: {applied} changes read back as the profile{(failed > 0 ? $", {failed} didn't (see the list)" : "")}{(declined > 0 ? $", {declined} High-risk ones declined" : "")}.");
}
