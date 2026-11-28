using KosToolbox.Core.Devices;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.SystemInfo;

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
public sealed record GovernorUse(bool Rtss, bool Director, bool CleanMemory);

/// <summary>What the check reads from the system. Every method may throw; the check turns that into an "unknown" finding.</summary>
public interface ISystemReader
{
    /// <summary>A DWORD under HKLM; null when absent or not a DWORD.</summary>
    int? MachineDword(string path, string name);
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
}

public sealed record AntiCheatReport(IReadOnlyList<string> Installed, IReadOnlyList<AntiCheatFinding> Findings, bool SwitchOn, bool SwitchSet)
{
    public AntiCheatSeverity Worst => Findings.Count == 0 ? AntiCheatSeverity.Info : Findings.Max(f => f.Severity);
    public int Count(AntiCheatSeverity s) => Findings.Count(f => f.Severity == s);
}

/// <summary>
/// Anti-cheat compatibility: a read-only check of what this PC shows that an anti-cheat may object to, and the machine-wide switch
/// (<c>HKLM\SOFTWARE\TheKOS\AntiCheatCompat</c>: 1 on, 0 off, absent = the profile's default, Basic on and Advanced off) that makes KOS skip what
/// could conflict. The check does not say that an anti-cheat will accept or refuse the PC, and it only knows the anti-cheats of
/// <see cref="AntiCheats"/> (Riot Vanguard and FACEIT, by their services); with none of those installed every finding is Info.
/// </summary>
public static class AntiCheatCompat
{
    public const string KeyPath = @"SOFTWARE\TheKOS", ValueName = "AntiCheatCompat", TweakId = "anticheat-compat";

    /// <summary>Tests replace the answer of <see cref="IsOn()"/>; nothing in the product sets it.</summary>
    internal static Func<bool>? OnOverride { get; set; }

    /// <summary>
    /// The switch as KOS programs read it. A DWORD 1 is on and 0 is off; absent (or anything else) follows the profile: on in Basic, off in
    /// Advanced; a profile that couldn't be read counts as Basic, and so does a registry that couldn't be read (skipping features is the cautious side).
    /// </summary>
    public static bool IsOn()
    {
        if (OnOverride is { } forced) return forced();
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(KeyPath);
            return Effective(key?.GetValue(ValueName) as int?, KosProfiles.Current);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return true; // unreadable: the cautious side, as the RW check treats what it can't read as blocked
        }
    }

    /// <summary>The value (null when absent or not a DWORD) and the profile (null when unknown) as the switch.</summary>
    internal static bool Effective(int? value, KosProfile? profile) => value switch { 1 => true, 0 => false, _ => profile != KosProfile.Advanced };

    // Where each statement comes from. "GENERIC" marks a caution that names no vendor and has no source in the project's own text.
    const string SrcVbs = "KosCatalog entries vbs and hvci; Txt.AntiCheatVanguard, Txt.AntiCheatFaceitVbs, Txt.AntiCheatFaceitHvci; docs/security-profiles.md",
        SrcBlocklist = "GENERIC: kernel anti-cheats may refuse a vulnerable driver (no anti-cheat is named in the project's text); KosCatalog entry driver-blocklist describes the blocklist",
        SrcSigning = "GENERIC: kernel anti-cheats may refuse unsigned drivers (no anti-cheat is named in the project's text)",
        SrcRw = "GENERIC: kernel anti-cheats may refuse a vulnerable driver; Txt.RwRiskNote says RW's driver is on Microsoft's vulnerable driver blocklist",
        SrcRtss = "governor/README.md (RTSS: \"RTSS hooks into the game to draw and limit, which some anti-cheats refuse\"); Rtss.cs; the Governor window's RTSS text",
        SrcDirector = "GENERIC for the director as a whole; governor/README.md known limits (\"A game whose anti-cheat refuses thread access gets no isolated threads\") and ThreadDirector.cs (\"an anti-cheat may protect them\")",
        SrcMemory = "GENERIC: trimming other programs' memory around a kernel anti-cheat; GamemodeSystem.IsAntiCheat says emptying an anti-cheat's own memory while the game loads can make it end the game (those processes are always skipped)",
        SrcShell = "governor DarkApps.cs (\"No other process gets the DLL, games included\"); a state report only, nothing in the project's text says an anti-cheat objects",
        SrcFirewall = "GENERIC for anti-cheats; KosCatalog entry firewall (KOS Firewall \"blocks everything its own rules do not allow: programs and services can lose network access until you allow them\")",
        SrcSecureBoot = "GENERIC: Windows registry (SecureBoot\\State); nothing in the project's text says an anti-cheat requires Secure Boot",
        SrcInstalled = "AntiCheats.Known: services vgc and vgk (Riot Vanguard), FACEIT and FACEITService (FACEIT)";

    const string CiConfig = @"SYSTEM\CurrentControlSet\Control\CI\Config", SecureBootState = @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", ShellKey = @"Software\TheKOS\Shell";

    /// <summary>KOS Shell's switches (HKCU\Software\TheKOS\Shell): the taskbar style is 1 to 3, the others 1.</summary>
    static readonly string[] ShellSwitches = { "DarkRegedit", "DarkConsoles", "DarkNotepad", "DarkDialogs", "DarkTools", "NoBlankFolders", "MenuIcons" };

    static readonly string[] VbsAnticheats = { AntiCheats.Vanguard, AntiCheats.Faceit };

    /// <summary>For a finding that only reports state: it makes no claim about any anti-cheat, so it applies to none.</summary>
    static readonly string[] NoOne = Array.Empty<string>();

    /// <summary>Runs every check against <paramref name="r"/>. Never throws: what can't be read becomes an Info finding.</summary>
    public static AntiCheatReport Check(ISystemReader r)
    {
        var findings = new List<AntiCheatFinding>();
        IReadOnlyList<string> installed = Array.Empty<string>();
        var (on, set) = (true, false);

        void Unknown(string id, string text) => findings.Add(new(id, AntiCheatSeverity.Info, text, Array.Empty<string>(), null, "not read", false));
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

        Guard("installed", "The installed anti-cheats", () => installed = AntiCheats.Installed(r.ServiceExists));
        Guard("switch", "The compatibility switch", () => { var raw = r.MachineDword(KeyPath, ValueName); (on, set) = (Effective(raw, r.Profile()), raw is 0 or 1); });
        Add(installed.Count == 0 ? "none-installed" : "installed", AntiCheatSeverity.Info, installed.Count == 0 ? Txt.AntiCheatNoneInstalled : Txt.AntiCheatInstalledList(installed), NoOne, null, SrcInstalled);

        Guard("vbs", "The state of VBS and memory integrity", () =>
        {
            if (r.IsolationFlags() is not { } flags) { Unknown("vbs-unknown", Txt.AntiCheatIsolationUnknown); return; }
            var names = installed.Where(i => VbsAnticheats.Contains(i)).ToArray();
            string Text(string head, bool memoryIntegrity) => AntiCheats.Note(names, memoryIntegrity) is { } note ? head + " " + note : head;
            if ((flags & 1) == 0) Add("vbs-off", AntiCheatSeverity.MayBlock, Text(Txt.AntiCheatVbsOff, false), VbsAnticheats, Fix(Txt.AntiCheatVbsFix, "vbs", Tweaks.Tweak.On), SrcVbs);
            else if ((flags & 2) == 0) Add("hvci-off", AntiCheatSeverity.MayBlock, Text(Txt.AntiCheatHvciOff, true), VbsAnticheats, Fix(Txt.AntiCheatHvciFix, "hvci", Tweaks.Tweak.On), SrcVbs);
        });

        Guard("blocklist", "The vulnerable driver blocklist", () =>
        {
            if (r.MachineDword(CiConfig, "VulnerableDriverBlocklistEnable") == 0)
                Add("blocklist-off", AntiCheatSeverity.MayBlock, Txt.AntiCheatBlocklistOff, null, Fix(Txt.AntiCheatBlocklistFix, "driver-blocklist", Tweaks.Tweak.On), SrcBlocklist, generic: true);
        });

        Guard("signing", "Test signing", () =>
        {
            var unsigned = IsYes(r.Bcd("testsigning")) || IsYes(r.Bcd("nointegritychecks"))
                || r.Bcd("loadoptions")?.Contains("DISABLE_INTEGRITY_CHECKS", StringComparison.OrdinalIgnoreCase) == true;
            if (unsigned) Add("signing-off", AntiCheatSeverity.MayBlock, Txt.AntiCheatSigningOn, null, new(Txt.AntiCheatSigningFix), SrcSigning, generic: true);
        }, why => Txt.AntiCheatSigningUnknown(why));

        Guard("rw", "RW", () =>
        {
            if (r.FileExists(RwPackage.InstalledPath) || r.FileExists(XhciImodSetting.LegacyRwExe) || r.MachineDword(KeyPath, "XhciImod") == 1)
                Add("rw-installed", AntiCheatSeverity.MayBlock, Txt.AntiCheatRwInstalled, null, Fix(Txt.AntiCheatRwFix, "xhci-imod", Tweaks.Tweak.Off), SrcRw, generic: true);
        });

        Guard("rtss-running", "Whether RTSS is running", () =>
        {
            if (r.ProcessRunning("RTSS")) Add("rtss-running", AntiCheatSeverity.MayBlock, Txt.AntiCheatRtssRunning, null, new(Txt.AntiCheatRtssRunningFix), SrcRtss);
        });

        Guard("governor", "KOS Governor's settings", () =>
        {
            if (r.Governor() is not { } g) return;
            // With the switch on, KOS skips these: they are reported as skipped, not as a problem.
            var level = on ? AntiCheatSeverity.Info : AntiCheatSeverity.MayBlock;
            if (g.Rtss) Add("rtss-governor", level, on ? Txt.AntiCheatRtssGovernorSkipped : Txt.AntiCheatRtssGovernor, null, on ? null : new(Txt.AntiCheatRtssFix, TweakId, Tweaks.Tweak.On), SrcRtss);
            if (g.Director) Add("director", level, on ? Txt.AntiCheatDirectorSkipped : Txt.AntiCheatDirector, null, on ? null : new(Txt.AntiCheatDirectorFix, TweakId, Tweaks.Tweak.On), SrcDirector, generic: true);
            if (g.CleanMemory) Add("clean-memory", level, on ? Txt.AntiCheatMemorySkipped : Txt.AntiCheatMemory, null, on ? null : new(Txt.AntiCheatMemoryFix, TweakId, Tweaks.Tweak.On), SrcMemory, generic: true);
        });

        Guard("shell", "KOS Shell's switches", () =>
        {
            var style = r.UserDword(ShellKey, "TransparentTaskbar");
            if (style is >= 1 and <= 3 || ShellSwitches.Any(s => r.UserDword(ShellKey, s) == 1))
                Add("kos-shell", AntiCheatSeverity.Info, Txt.AntiCheatShell, NoOne, new(Txt.AntiCheatShellFix), SrcShell);
        });

        Guard("firewall", "KOS Firewall's state", () =>
        {
            if (r.KosFirewallOn()) Add("kos-firewall", AntiCheatSeverity.MayBlock, Txt.AntiCheatFirewall, null, new(Txt.AntiCheatFirewallFix), SrcFirewall, generic: true);
        });

        Guard("secure-boot", "Secure Boot", () =>
        {
            if (r.MachineDword(SecureBootState, "UEFISecureBootEnabled") != 1) Add("secure-boot-off", AntiCheatSeverity.Info, Txt.AntiCheatSecureBootOff, NoOne, null, SrcSecureBoot, generic: true);
        });

        // Worst first; the order inside a level is the order above.
        return new AntiCheatReport(installed, findings.OrderByDescending(f => f.Severity).ToList(), on, set);
    }

    static bool IsYes(string? value) => string.Equals(value, "Yes", StringComparison.OrdinalIgnoreCase);
}
