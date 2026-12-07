namespace KosToolbox.Core.Text;

public static partial class Txt
{
    // ---------- Settings › Profiles (.kosprofile) ----------
    public const string ProfileHeader = "Profiles (.kosprofile)";
    public const string ProfileNote = "Carry this setup to another PC or keep it: the tweak choices, these preferences, the KOS Governor profiles and the GPU overclock profiles in one file. Importing shows what would change first; nothing is applied until you press Apply, and High-risk entries still ask.";
    public const string ProfileExport = "Export…", ProfileImport = "Import…", ProfileApply = "Apply the profile", ProfileCancel = "Cancel";
    public const string ProfileExporting = "Reading every tweak for the export…", ProfileReading = "Reading what the profile would change…", ProfileApplying = "Applying the profile…";
    public const string ProfileTooBig = "That file is too big for a .kosprofile (over 1 MB).";
    public const string ProfileNotAProfile = "That file isn't a .kosprofile.";
    public static string ProfileNotJson(string error) => $"That file isn't valid JSON: {error}";
    public static string ProfileNewer(int version) => $"That profile was made by a newer KOS (format {version}): update KOS first.";
    public static string ProfileBadSection(string section) => $"The profile's \"{section}\" section isn't in the expected form: nothing was read from the file.";
    public const string ProfileSkipNotHere = "not in this PC's catalog (another GPU, or another KOS version)";
    public static string ProfileSkipOption(string option) => $"unknown option \"{option}\"";
    public static string ProfileExported(string path, int tweaks, int governor, int gpu) => $"Exported {tweaks} tweak choices, {governor} Governor profiles and {gpu} GPU profiles to {path}.";
    public static string ProfileExportFailed(string error) => $"The export failed: {error}";
    public static string ProfileImportFailed(string error) => $"The profile can't be imported: {error}";

    public const string ProfileTweaksHeader = "Tweaks", ProfileSettingsHeader = "Preferences", ProfileGovernorHeader = "KOS Governor profiles", ProfileGpuHeader = "GPU overclock profiles", ProfileSkippedHeader = "Not imported";
    public static string ProfileTweakRow(string name, string from, string to, bool highRisk) => $"{name}: {from} → {to}{(highRisk ? " (High risk: asks before applying)" : "")}";
    public static string ProfileAlreadySet(int n) => n == 1 ? "1 tweak is already as in the profile." : $"{n} tweaks are already as in the profile.";
    public static string ProfileSettingName(string key) => key switch
    {
        "EnableAnimations" => PrefAnimations,
        "ReadMemoryOnStart" => PrefMemoryRead,
        "NavCollapsed" => "Sidebar with icons only",
        "SaveFramesAutomatically" => "Save frame captures automatically",
        _ => key,
    };
    public static string ProfileSettingRow(string name, bool from, bool to) => $"{name}: {(from ? "on" : "off")} → {(to ? "on" : "off")}";
    public static string ProfileGovernorRow(string name, int rules, int masks) => $"{name}: added as a new profile ({rules} rules{(masks > 0 ? $", {masks} masks" : "")})";
    public static string ProfileGovernorTerminates(string name, string exes) => $"{name} ends or pauses these programs while it applies: {exes}";
    public static string ProfileGovernorStartsDropped(string name, string programs) => $"{name}: the programs it would open ({programs}) are left out: a profile from a file never starts programs";
    public static string ProfileGovernorSystem(string name, string changes) => $"{name}, when you choose it in KOS Governor, changes Windows while gamemode is on: {changes}";
    public static string ProfileRepeated(string section) => $"That file isn't a valid .kosprofile: \"{section}\" appears more than once.";
    public const string ProfileGovernorEmpty = "The profile is empty.";
    public static string ProfileGovernorNull(string part) => $"{part} is empty (null) in the file.";
    public const string GovSysPowerPlan = "power plan", GovSysStopWindowsUpdate = "stops Windows Update", GovSysStopSearch = "stops Windows Search",
        GovSysTransparencyOff = "transparency off", GovSysCStatesOff = "processor idle states disabled (more power and heat)", GovSysCleanMemory = "cleans memory",
        GovSysPurgeStandby = "purges the standby list", GovSysKeepAwake = "keeps the PC awake", GovSysWifi = "Wi-Fi without background scans",
        GovSysAudio = "low-latency audio", GovSysDwm = "desktop compositor in MMCSS", GovSysBackgroundEfficiency = "background programs in efficiency mode",
        GovSysRestrainBackground = "busy background programs lowered", GovSysThreadDirector = "thread director (moves other programs' threads)",
        GovSysGameCores = "cores reserved for the game", GovSysRtssOsd = "RTSS overlay", GovSysRtssLimits = "RTSS frame limits",
        GovSysRulePowerPlan = "a program's own power plan", GovSysRuleCpuLimit = "CPU limits on programs", GovSysRuleDisplayMode = "a display mode";
    public const string GpuProfileItem = "GPU profile", GpuProfileEmpty = "empty", GpuProfileTooManyPoints = "too many points",
        GpuProfileBadName = "no name, or a name over 60 characters";
    public static string GpuProfileNotNumber(string value) => $"\"{value}\" isn't a number";
    public static string GpuProfileBadFanMode(string? mode) => $"unknown fan mode \"{mode}\"";
    public const string ProfileGovernorNeedsAdmin = "Governor profiles need the toolbox as administrator: they are left out now.";
    public static string ProfileGpuRow(string name) => $"{name}: added to the list (not applied: choose it on the GPU page)";
    public const string ProfileNothing = "Nothing in this profile would change anything here.";
    public static string ProfileUnknownSections(string names) => $"Sections this KOS doesn't know were ignored: {names}.";
    public static string ProfileApplied(int applied, int failed, int declined) =>
        $"Profile applied: {applied} changes read back as the profile{(failed > 0 ? $", {failed} didn't (see the list)" : "")}{(declined > 0 ? $", {declined} High-risk ones declined" : "")}.";
}
