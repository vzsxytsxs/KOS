using KosToolbox.Core.Devices;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.SystemInfo;

/// <summary>The switch's three options, by the DWORD that stores each: a KOS from before <see cref="Auto"/> reads its 2 as on.</summary>
public enum AntiCheatMode { Off = 0, On = 1, Auto = 2 }

/// <summary>How much a finding matters. Info is state worth knowing; MayBlock is what the project's text (or a stated general caution) says an anti-cheat may refuse; Blocks is for a state the project knows stops one.</summary>
public enum AntiCheatSeverity { Info = 0, MayBlock = 1, Blocks = 2 }

/// <summary>What KOS can do about a finding: <see cref="TweakId"/> and <see cref="Option"/> name a catalog entry, else <see cref="Text"/> is all there is.</summary>
public sealed record AntiCheatFix(string Text, string? TweakId = null, string? Option = null);

/// <summary>
/// One thing the check found. <see cref="AppliesTo"/>: the installed anti-cheats it concerns, or "any kernel anti-cheat" for a general caution, or empty
/// when no anti-cheat KOS knows is installed (then the severity is Info). <see cref="Generic"/>: the claim is a general caution that names no vendor
/// and has no source in the project's own text; <see cref="Source"/> says where the statement comes from.
/// </summary>
public sealed record AntiCheatFinding(string Id, AntiCheatSeverity Severity, string Text, IReadOnlyList<string> AppliesTo, AntiCheatFix? Fix, string Source, bool Generic);

/// <summary>What the active profile of KOS Governor is set to use: RTSS (start, on-screen display or limits), the thread director, gamemode's memory clean.</summary>
public sealed record GovernorUse(bool Rtss, bool Director, bool CleanMemory, bool Replay = false);

/// <summary>What the check reads from the system. Every method may throw; the check turns that into an "unknown" finding.</summary>
public interface ISystemReader
{
    /// <summary>A DWORD under HKLM; null when absent or not a DWORD.</summary>
    int? MachineDword(string path, string name);
    /// <summary>A value under HKLM as stored (null when absent).</summary>
    object? MachineRaw(string path, string name);
    /// <summary>A DWORD under HKCU; null when absent or not a DWORD.</summary>
    int? UserDword(string path, string name);
    bool ServiceExists(string name);
    /// <summary>An element of the current boot entry; null when absent. Throws when the boot configuration can't be read (it needs administrator).</summary>
    string? Bcd(string element);
    bool FileExists(string path);
    bool ProcessRunning(string name);
    /// <summary>First byte of SYSTEM_ISOLATED_USER_MODE_INFORMATION (bit 0 VBS running, bit 1 memory integrity running); null when Windows doesn't say.</summary>
    byte? IsolationFlags();
    /// <summary>The Governor's active profile; null when there is no config file (nothing is set then).</summary>
    GovernorUse? Governor();
    bool KosFirewallOn();
    /// <summary>The KOS security profile; null when it couldn't be read.</summary>
    KosProfile? Profile();
    /// <summary>The TPM's spec version as Windows sees it (TPM Base Services): 2 for TPM 2.0, 1 for 1.2, 0 when Windows sees no TPM.</summary>
    int TpmVersion();
    /// <summary>The signatures of the ACPI tables the firmware publishes.</summary>
    IReadOnlyList<string> AcpiTables();
    /// <summary>Kernel DMA protection on; null when Windows doesn't say.</summary>
    bool? KernelDmaProtection();
    /// <summary>A UEFI variable's content; null when absent. Throws when it can't be read (it needs administrator).</summary>
    byte[]? UefiVariable(string name, string guid);
}

/// <summary><see cref="Platform"/> and <see cref="Checklists"/>: what this PC shows and each known anti-cheat's checklist (<see cref="AntiCheatRequirements"/>).</summary>
public sealed record AntiCheatReport(IReadOnlyList<string> Installed, IReadOnlyList<AntiCheatFinding> Findings, bool SwitchOn, bool SwitchSet,
    IReadOnlyList<PlatformCheck>? Platform = null, IReadOnlyList<AntiCheatChecklist>? Checklists = null, AntiCheatMode Mode = AntiCheatMode.On)
{
    public AntiCheatSeverity Worst => Findings.Count == 0 ? AntiCheatSeverity.Info : Findings.Max(f => f.Severity);
    public int Count(AntiCheatSeverity s) => Findings.Count(f => f.Severity == s);
}

/// <summary>
/// Anti-cheat compatibility: a read-only check of what this PC shows that an anti-cheat may object to, and the machine-wide switch
/// (<c>HKLM\SOFTWARE\TheKOS\AntiCheatCompat</c>: 2 automatic, 1 on, 0 off, absent = the profile's default, Basic automatic and Advanced off) that makes KOS skip what
/// could conflict. The check does not say that an anti-cheat will accept or refuse the PC, and it only knows the anti-cheats of
/// <see cref="AntiCheats"/> (Riot Vanguard and FACEIT, by their services); with none of those installed every finding is Info.
/// </summary>
public static class AntiCheatCompat
{
    public const string KeyPath = @"SOFTWARE\TheKOS", ValueName = "AntiCheatCompat", TweakId = "anticheat-compat";

    /// <summary>Tests replace the answer of <see cref="IsOn()"/>; nothing in the product sets it.</summary>
    internal static Func<bool>? OnOverride { get; set; }

    /// <summary>
    /// The switch as what looks at the whole PC reads it (the RW option, Home's check): automatic counts as on. As KOS programs read it (docs/anticheat.md lists every case). Fails closed: anything that goes wrong reading the value or the profile, whatever the
    /// exception, counts as on (skipping features is the cautious side, as the RW check treats what it can't read as blocked).
    /// </summary>
    public static bool IsOn() => IsOn(ReadValue, () => KosProfiles.Current);

    /// <summary>The option in force, for KOS Governor: with <see cref="AntiCheatMode.Auto"/> it decides per game. Fails closed like <see cref="IsOn()"/>.</summary>
    public static AntiCheatMode Mode() => Mode(ReadValue, () => KosProfiles.Current);

    internal static AntiCheatMode Mode(Func<object?> readValue, Func<KosProfile?> profile)
    {
        try { return OnOverride is { } forced ? forced() ? AntiCheatMode.On : AntiCheatMode.Off : ModeOf(readValue(), profile()); }
        catch (Exception) { return AntiCheatMode.On; } // fail closed, not only for the registry's own exceptions
    }

    /// <summary>The same with the two reads supplied, so a test can make either fail.</summary>
    internal static bool IsOn(Func<object?> readValue, Func<KosProfile?> profile) => Mode(readValue, profile) != AntiCheatMode.Off;

    /// <summary>The registry value as it is stored (null when the key or the value is absent).</summary>
    internal static object? ReadValue()
    {
        using var key = Registry.LocalMachine.OpenSubKey(KeyPath);
        return key?.GetValue(ValueName);
    }

    /// <summary>
    /// <paramref name="raw"/>: the registry value as stored. Absent follows the profile (automatic in Basic, off in Advanced, on when the profile couldn't be read); a DWORD 0 is off, 2 automatic;
    /// any other value that is present (a DWORD 1 or 3, a text "1" or "0", a QWORD, binary) is on: a value somebody wrote is never read like an absent one.
    /// </summary>
    internal static AntiCheatMode ModeOf(object? raw, KosProfile? profile) => raw switch
    {
        null => profile switch { KosProfile.Advanced => AntiCheatMode.Off, KosProfile.Basic => AntiCheatMode.Auto, _ => AntiCheatMode.On },
        0 => AntiCheatMode.Off,
        2 => AntiCheatMode.Auto,
        _ => AntiCheatMode.On,
    };

    internal static bool Effective(object? raw, KosProfile? profile) => ModeOf(raw, profile) != AntiCheatMode.Off;

    // Where each statement comes from. "GENERIC" marks a caution that names no vendor and has no source in the project's own text.
    const string SrcVbs = "KosCatalog entries vbs and hvci; Txt.AntiCheatVanguard, Txt.AntiCheatFaceitVbs, Txt.AntiCheatFaceitHvci; docs/security-profiles.md",
        SrcBlocklist = "GENERIC: kernel anti-cheats may refuse a vulnerable driver (no anti-cheat is named in the project's text); KosCatalog entry driver-blocklist describes the blocklist",
        SrcSigning = "GENERIC: kernel anti-cheats may refuse unsigned drivers (no anti-cheat is named in the project's text)",
        SrcRw = "GENERIC: kernel anti-cheats may refuse a vulnerable driver; Txt.RwRiskNote says RW's driver is on Microsoft's vulnerable driver blocklist",
        SrcRtss = "governor/README.md (RTSS: \"RTSS hooks into the game to draw and limit, which some anti-cheats refuse\"); Rtss.cs; the Governor window's RTSS text",
        SrcDirector = "GENERIC for the director as a whole; governor/README.md known limits (\"A game whose anti-cheat refuses thread access gets no isolated threads\") and ThreadDirector.cs (\"an anti-cheat may protect them\")",
        SrcMemory = "GENERIC: trimming other programs' memory around a kernel anti-cheat; GamemodeSystem.IsAntiCheat says emptying an anti-cheat's own memory while the game loads can make it end the game (those processes are always skipped)",
        SrcShell = "governor DarkApps.cs (\"No game gets the DLL\"); a state report only, nothing in the project's text says an anti-cheat objects",
        SrcReplay = "governor Replay/ReplayHost.cs and shell/replay/KosReplay.cpp (Windows.Graphics.Capture and the GPU's hardware encoder through Media Foundation, in KosReplay.exe; nothing is injected); the phase 14 brief: the anticheat check lists the replay as information",
        SrcKosStart = "governor StartHost.cs and shell/KosStartHook.cpp (KosShell.dll in Explorer, KosStart.exe's keyboard hook); the user's decision (Phase 10): KOS Start stays on in anticheat mode and is listed as information only",
        SrcKosBar = "governor BarHost.cs and shell/bar (KosBar.exe: windows of its own on the taskbar, started by the engine with Explorer's token; from its own process it reads where the taskbar's buttons are (its windows' rectangles; MSAA on a Win32 taskbar with centred icons) and on a Win32 taskbar resizes the buttons' window and, to make it lay out again, the rebar that holds it; no KOS code is loaded into Explorer or a game for it); phase 19 item 12: the widget can stay on in anticheat mode and is listed as information only",
        SrcKosClip = "governor ClipHost.cs and shell/clip (KosClip.exe: a clipboard format listener and a window of its own, started by the engine with Explorer's token; RegisterHotKey, no keyboard hook; SendInput of Ctrl+V to the window that was in front, only when an item is chosen)",
        SrcKosCouch = "governor Couch/CouchHost.cs and shell/couch (KosCouch.exe: a full-screen window of its own, started hidden by the engine without administrator rights; the engine reads the controllers through XInput and, for a DualShock 4 or a DualSense, their HID reports, writes nothing to a controller, sends the buttons to that window only while it is in front, and to bring it in front joins the input queue of the window in front for that one call; a game is started as the toolbox starts it and closed only when asked: its windows get a close message, its processes are ended only after Force; no KOS code is loaded into a game for it); phase 26 item 5: couch mode is listed as information only",
        SrcFirewall = "GENERIC for anti-cheats; KosCatalog entry firewall (KOS Firewall \"blocks everything its own rules do not allow: programs and services can lose network access until you allow them\")",
        SrcSecureBoot = "Windows registry (SecureBoot\\State); which anti-cheats require it: the checklists (AntiCheatRequirements, official support pages)",
        SrcInstalled = "AntiCheats.Known: services vgc and vgk (Riot Vanguard), FACEIT and FACEITService (FACEIT)";

    const string CiConfig = @"SYSTEM\CurrentControlSet\Control\CI\Config", SecureBootState = @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", ShellKey = @"Software\TheKOS\Shell",
        CouchKey = @"Software\TheKOS\Couch"; // the engine's CouchSettings.Path (the toolbox can't reference the governor)

    /// <summary>KOS Shell's switches (HKCU\Software\TheKOS\Shell): the taskbar style is 1 to 3, the others 1.</summary>
    static readonly string[] ShellSwitches = { "DarkWindows", "DarkFileDialogs", "NoBlankFolders", "MenuIcons" };

    static readonly string[] VbsAnticheats = { AntiCheats.Vanguard, AntiCheats.Faceit };

    /// <summary>For a finding that only reports state: it makes no claim about any anti-cheat, so it applies to none.</summary>
    static readonly string[] NoOne = Array.Empty<string>();

    /// <summary>Runs every check against <paramref name="r"/>. Never throws: what can't be read becomes an Info finding.</summary>
    public static AntiCheatReport Check(ISystemReader r)
    {
        var findings = new List<AntiCheatFinding>();
        IReadOnlyList<string> installed = Array.Empty<string>();
        var (mode, set) = (AntiCheatMode.On, false);

        void Unknown(string id, string text) => findings.Add(new(id, AntiCheatSeverity.Info, text, Array.Empty<string>(), null, Txt.AntiCheatSrcNotRead, false));
        void Guard(string id, string what, Action check, Func<string, string>? text = null)
        {
            try { check(); }
            catch (Exception ex) { Unknown(id + "-unknown", text?.Invoke(ex.Message) ?? Txt.AntiCheatUnknown(what, ex.Message)); }
        }
        // names: the anti-cheats the statement is documented for; null = a general caution that applies to any of them.
        void Add(string id, AntiCheatSeverity severity, string text, string[]? names, AntiCheatFix? fix, string source, bool generic = false)
        {
            var applies = names is null ? (installed.Count > 0 ? new[] { Txt.AntiCheatAnyKernel } : Array.Empty<string>()) : installed.Where(i => names.Contains(i)).ToArray();
            findings.Add(new(id, severity == AntiCheatSeverity.Info || applies.Length == 0 ? AntiCheatSeverity.Info : severity, text, applies, fix, source, generic));
        }
        static AntiCheatFix Fix(string text, string id, string option) => new(text, id, option);

        Guard("installed", Txt.AntiCheatWhatInstalled, () => installed = AntiCheats.Installed(r.ServiceExists));
        Guard("switch", Txt.AntiCheatWhatSwitch, () => { var raw = r.MachineRaw(KeyPath, ValueName); (mode, set) = (ModeOf(raw, r.Profile()), raw is not null); });
        var (on, auto) = (mode != AntiCheatMode.Off, mode == AntiCheatMode.Auto);
        Add(installed.Count == 0 ? "none-installed" : "installed", AntiCheatSeverity.Info, installed.Count == 0 ? Txt.AntiCheatNoneInstalled : Txt.AntiCheatInstalledList(installed), NoOne, null, SrcInstalled);

        Guard("vbs", Txt.AntiCheatWhatVbs, () =>
        {
            if (r.IsolationFlags() is not { } flags) { Unknown("vbs-unknown", Txt.AntiCheatIsolationUnknown); return; }
            var names = installed.Where(i => VbsAnticheats.Contains(i)).ToArray();
            string Text(string head, bool memoryIntegrity) => AntiCheats.Note(names, memoryIntegrity) is { } note ? head + " " + note : head;
            if ((flags & 1) == 0) Add("vbs-off", AntiCheatSeverity.MayBlock, Text(Txt.AntiCheatVbsOff, false), VbsAnticheats, Fix(Txt.AntiCheatVbsFix, "vbs", Tweaks.Tweak.On), SrcVbs);
            else if ((flags & 2) == 0) Add("hvci-off", AntiCheatSeverity.MayBlock, Text(Txt.AntiCheatHvciOff, true), VbsAnticheats, Fix(Txt.AntiCheatHvciFix, "hvci", Tweaks.Tweak.On), SrcVbs);
        });

        Guard("blocklist", Txt.AntiCheatWhatBlocklist, () =>
        {
            if (r.MachineDword(CiConfig, "VulnerableDriverBlocklistEnable") == 0)
                Add("blocklist-off", AntiCheatSeverity.MayBlock, Txt.AntiCheatBlocklistOff, null, Fix(Txt.AntiCheatBlocklistFix, "driver-blocklist", Tweaks.Tweak.On), SrcBlocklist, generic: true);
        });

        Guard("signing", Txt.AntiCheatWhatSigning, () =>
        {
            var unsigned = IsYes(r.Bcd("testsigning")) || IsYes(r.Bcd("nointegritychecks"))
                || r.Bcd("loadoptions")?.Contains("DISABLE_INTEGRITY_CHECKS", StringComparison.OrdinalIgnoreCase) == true;
            if (unsigned) Add("signing-off", AntiCheatSeverity.MayBlock, Txt.AntiCheatSigningOn, null, new(Txt.AntiCheatSigningFix), SrcSigning, generic: true);
        }, why => Txt.AntiCheatSigningUnknown(why));

        Guard("rw", Txt.AntiCheatWhatRw, () =>
        {
            if (r.FileExists(RwPackage.InstalledPath) || r.FileExists(XhciImodSetting.LegacyRwExe) || r.MachineDword(KeyPath, "XhciImod") == 1)
                Add("rw-installed", AntiCheatSeverity.MayBlock, Txt.AntiCheatRwInstalled, null, Fix(Txt.AntiCheatRwFix, "xhci-imod", Tweaks.Tweak.Off), SrcRw, generic: true);
        });

        Guard("rtss-running", Txt.AntiCheatWhatRtss, () =>
        {
            if (r.ProcessRunning("RTSS")) Add("rtss-running", AntiCheatSeverity.MayBlock, Txt.AntiCheatRtssRunning, null, new(Txt.AntiCheatRtssRunningFix), SrcRtss);
        });

        Guard("governor", Txt.AntiCheatWhatGovernor, () =>
        {
            if (r.Governor() is not { } g) return;
            // With the switch on (automatic counts as on), KOS skips these: they are reported as skipped, not as a problem.
            var level = on ? AntiCheatSeverity.Info : AntiCheatSeverity.MayBlock;
            if (g.Rtss) Add("rtss-governor", level, auto ? Txt.AntiCheatRtssGovernorAuto : on ? Txt.AntiCheatRtssGovernorSkipped : Txt.AntiCheatRtssGovernor, null, on ? null : new(Txt.AntiCheatRtssFix, TweakId, Tweaks.Tweak.On), SrcRtss);
            if (g.Director) Add("director", level, auto ? Txt.AntiCheatDirectorAuto : on ? Txt.AntiCheatDirectorSkipped : Txt.AntiCheatDirector, null, on ? null : new(Txt.AntiCheatDirectorFix, TweakId, Tweaks.Tweak.On), SrcDirector, generic: true);
            // Information only: KosReplay.exe reads the screen through Windows' capture API and the GPU's encoder, never inside a game.
            if (g.Replay) Add("kos-replay", AntiCheatSeverity.Info, Txt.AntiCheatReplay, NoOne, null, SrcReplay);
            if (g.CleanMemory) Add("clean-memory", level, auto ? Txt.AntiCheatMemoryAuto : on ? Txt.AntiCheatMemorySkipped : Txt.AntiCheatMemory, null, on ? null : new(Txt.AntiCheatMemoryFix, TweakId, Tweaks.Tweak.On), SrcMemory, generic: true);
        });

        Guard("shell", Txt.AntiCheatWhatShell, () =>
        {
            var style = r.UserDword(ShellKey, "TransparentTaskbar");
            if (style is >= 1 and <= 3 || ShellSwitches.Any(s => r.UserDword(ShellKey, s) == 1))
                Add("kos-shell", AntiCheatSeverity.Info, Txt.AntiCheatShell, NoOne, new(Txt.AntiCheatShellFix), SrcShell);
        });

        Guard("kos-bar", Txt.AntiCheatWhatKosBar, () =>
        {
            if (r.UserDword(Settings.BarPartSetting.Path, "Enabled") == 1) Add("kos-bar", AntiCheatSeverity.Info, Txt.AntiCheatKosBar, NoOne, null, SrcKosBar);
        });

        Guard("kos-clip", Txt.AntiCheatWhatKosClip, () =>
        {
            if (r.UserDword(Settings.ClipSettings.Path, "Enabled") == 1) Add("kos-clip", AntiCheatSeverity.Info, Txt.AntiCheatKosClip, NoOne, null, SrcKosClip);
        });

        Guard("kos-couch", Txt.AntiCheatWhatKosCouch, () =>
        {
            if (r.UserDword(CouchKey, "Enabled") is 1 or 2) Add("kos-couch", AntiCheatSeverity.Info, Txt.AntiCheatKosCouch, NoOne, null, SrcKosCouch);
        });

        Guard("kos-start", Txt.AntiCheatWhatKosStart, () =>
        {
            if (r.UserDword(Settings.StartMenus.StartKey, Settings.StartMenus.KosStartValue) == 1) Add("kos-start", AntiCheatSeverity.Info, Txt.AntiCheatKosStart, NoOne, null, SrcKosStart);
        });

        Guard("firewall", Txt.AntiCheatWhatFirewall, () =>
        {
            if (r.KosFirewallOn()) Add("kos-firewall", AntiCheatSeverity.MayBlock, Txt.AntiCheatFirewall, null, new(Txt.AntiCheatFirewallFix), SrcFirewall, generic: true);
        });

        Guard("secure-boot", Txt.AntiCheatWhatSecureBoot, () =>
        {
            if (r.MachineDword(SecureBootState, "UEFISecureBootEnabled") != 1) Add("secure-boot-off", AntiCheatSeverity.Info, Txt.AntiCheatSecureBootOff, NoOne, null, SrcSecureBoot);
        });

        // The checklists: an installed anti-cheat that requires (for everyone) what this PC fails is a Blocks finding; the rest shows in its checklist only.
        var platform = AntiCheatRequirements.Read(r);
        var checklists = AntiCheatRequirements.Evaluate(platform, installed);
        foreach (var c in checklists.Where(c => c.Installed == true))
        {
            var failed = c.Items.Where(i => i.Need == Requirement.Required && i.Result == CheckResult.Fail).ToList();
            if (failed.Count > 0)
                Add("requires-" + c.Name.ToLowerInvariant().Replace(' ', '-'), AntiCheatSeverity.Blocks, Txt.AcReqFailed(c.Name, failed.Select(i => Txt.AcReqItem(i.Item))),
                    new[] { c.Name }, new(string.Join(" ", failed.Select(i => Txt.AcReqFix(i.Item)))), string.Join("; ", failed.Select(i => i.Source).Distinct()));
        }

        // Worst first; the order inside a level is the order above.
        return new AntiCheatReport(installed, findings.OrderByDescending(f => f.Severity).ToList(), on, set, platform, checklists, mode);
    }

    static bool IsYes(string? value) => string.Equals(value, "Yes", StringComparison.OrdinalIgnoreCase);
}
