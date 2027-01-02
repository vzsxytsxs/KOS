using KosToolbox.Core.Devices;
using KosToolbox.Core.Settings;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The anti-cheat compatibility check over a fake reader: every condition, the severity rules (Info with no anti-cheat installed), the fixes, the sources, and
/// that a failed read never throws. Nothing here reads or changes the host.
/// </summary>
public sealed class AntiCheatCompatTests(Xunit.Abstractions.ITestOutputHelper output)
{
    sealed class Fake : ISystemReader
    {
        public Dictionary<string, int> Machine { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> User { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Services { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Bcds { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Processes { get; } = new(StringComparer.OrdinalIgnoreCase);
        public byte? Isolation { get; set; } = 3; // VBS and memory integrity running: nothing to find
        public GovernorUse? Use { get; set; }
        public bool Firewall { get; set; }
        public KosProfile? Prof { get; set; } = KosProfile.Basic;
        /// <summary>Names of the methods that throw.</summary>
        public HashSet<string> Throws { get; } = new();

        T Guard<T>(string name, Func<T> read) => Throws.Contains(name) ? throw new IOException("boom: " + name) : read();
        public int? MachineDword(string path, string name) => Guard(nameof(MachineDword), () => Machine.TryGetValue(path + "|" + name, out var v) ? v : (int?)null);
        /// <summary>Values stored as something other than a DWORD (text, QWORD, binary), by "path|name".</summary>
        public Dictionary<string, object> Raw { get; } = new(StringComparer.OrdinalIgnoreCase);
        public object? MachineRaw(string path, string name) => Guard(nameof(MachineRaw), () => Raw.TryGetValue(path + "|" + name, out var o) ? o : Machine.TryGetValue(path + "|" + name, out var v) ? v : null);
        public int? UserDword(string path, string name) => Guard(nameof(UserDword), () => User.TryGetValue(path + "|" + name, out var v) ? v : (int?)null);
        public bool ServiceExists(string name) => Guard(nameof(ServiceExists), () => Services.Contains(name));
        public string? Bcd(string element) => Guard(nameof(Bcd), () => Bcds.TryGetValue(element, out var v) ? v : null);
        public bool FileExists(string path) => Guard(nameof(FileExists), () => Files.Contains(path));
        public bool ProcessRunning(string name) => Guard(nameof(ProcessRunning), () => Processes.Contains(name));
        public byte? IsolationFlags() => Guard(nameof(IsolationFlags), () => Isolation);
        public GovernorUse? Governor() => Guard(nameof(Governor), () => Use);
        public bool KosFirewallOn() => Guard(nameof(KosFirewallOn), () => Firewall);
        public KosProfile? Profile() => Guard(nameof(Profile), () => Prof);
        // The requirements: a TPM 2.0, an Intel IOMMU table, Kernel DMA protection on, a db holding the Windows UEFI CA 2023 (nothing to find).
        public int Tpm { get; set; } = 2;
        public List<string> Acpi { get; } = ["FACP", "APIC", "DMAR"];
        public bool? Dma { get; set; } = true;
        /// <summary>UEFI variables by name; a name missing here is absent.</summary>
        public Dictionary<string, byte[]> Uefi { get; } = new() { ["db"] = Cert(AntiCheatRequirements.WindowsCa2023) };
        public int TpmVersion() => Guard(nameof(TpmVersion), () => Tpm);
        public IReadOnlyList<string> AcpiTables() => Guard(nameof(AcpiTables), () => Acpi);
        public bool? KernelDmaProtection() => Guard(nameof(KernelDmaProtection), () => Dma);
        public byte[]? UefiVariable(string name, string guid) => Guard(nameof(UefiVariable), () => Uefi.TryGetValue(name, out var v) ? v : null);
    }

    /// <summary>A made-up signature list holding certificates with these common names (the check only looks for the names).</summary>
    internal static byte[] Cert(params string[] names) => [0xA1, 0x59, 0xC0, 0xA5, .. names.SelectMany(n => new byte[] { 0x30, 0x82, 0x13 }.Concat(System.Text.Encoding.ASCII.GetBytes(n))), 0x00];

    const string Ci = @"SYSTEM\CurrentControlSet\Control\CI\Config|VulnerableDriverBlocklistEnable", Boot = @"SYSTEM\CurrentControlSet\Control\SecureBoot\State|UEFISecureBootEnabled",
        Shell = @"Software\TheKOS\Shell|", Switch = @"SOFTWARE\TheKOS|AntiCheatCompat", Imod = @"SOFTWARE\TheKOS|XhciImod";

    /// <summary>A PC with nothing to find: VBS and memory integrity running, the blocklist on, Secure Boot on.</summary>
    static Fake Clean(params string[] services)
    {
        var f = new Fake();
        f.Machine[Boot] = 1;
        foreach (var s in services) f.Services.Add(s);
        return f;
    }

    static AntiCheatFinding? Find(AntiCheatReport r, string id) => r.Findings.SingleOrDefault(x => x.Id == id);
    static AntiCheatFinding Get(AntiCheatReport r, string id) => Find(r, id) ?? throw new Xunit.Sdk.XunitException($"no finding {id}; got: {string.Join(", ", r.Findings.Select(f => f.Id))}");

    // ---------- installed anti-cheats ----------

    [Fact]
    public void ACleanPcWithNoAntiCheatSaysSoAndNothingElse()
    {
        var r = AntiCheatCompat.Check(Clean());
        Assert.Empty(r.Installed);
        Assert.Equal(["none-installed"], r.Findings.Select(f => f.Id));
        Assert.Equal(Txt.AntiCheatNoneInstalled, r.Findings[0].Text);
        Assert.Equal(AntiCheatSeverity.Info, r.Worst);
    }

    [Theory]
    [InlineData("vgc", "Riot Vanguard")]
    [InlineData("vgk", "Riot Vanguard")]
    [InlineData("FACEIT", "FACEIT")]
    [InlineData("FACEITService", "FACEIT")]
    public void InstalledAntiCheatsAreFoundByTheirServices(string service, string name)
    {
        var r = AntiCheatCompat.Check(Clean(service));
        Assert.Equal([name], r.Installed);
        Assert.Contains(name, Get(r, "installed").Text);
    }

    [Fact]
    public void WithNoAntiCheatEveryConditionIsInfoAndAppliesToNothing()
    {
        var f = Everything();
        var r = AntiCheatCompat.Check(f);
        Assert.Empty(r.Installed);
        Assert.True(r.Findings.Count >= 10, "every condition should have been reported: " + string.Join(", ", r.Findings.Select(x => x.Id)));
        Assert.All(r.Findings, x => { Assert.Equal(AntiCheatSeverity.Info, x.Severity); Assert.Empty(x.AppliesTo); });
    }

    /// <summary>Every condition the check knows, present at once (the switch off, so the Governor findings are the real ones).</summary>
    static Fake Everything(params string[] services)
    {
        var f = Clean(services);
        f.Isolation = 0;
        f.Machine[Ci] = 0;
        f.Machine[Boot] = 0;
        f.Machine[Switch] = 0;
        f.Bcds["testsigning"] = "Yes";
        f.Machine[Imod] = 1;
        f.Processes.Add("RTSS");
        f.Use = new GovernorUse(true, true, true);
        f.User[Shell + "DarkWindows"] = 1;
        f.Firewall = true;
        return f;
    }

    [Fact]
    public void WithAnAntiCheatInstalledTheConditionsAreMayBlockExceptTheStateOnes()
    {
        var r = AntiCheatCompat.Check(Everything("vgc"));
        foreach (var id in new[] { "vbs-off", "blocklist-off", "signing-off", "rw-installed", "rtss-running", "rtss-governor", "director", "clean-memory", "kos-firewall" })
            Assert.Equal(AntiCheatSeverity.MayBlock, Get(r, id).Severity);
        foreach (var id in new[] { "kos-shell", "secure-boot-off", "installed" })
            Assert.Equal(AntiCheatSeverity.Info, Get(r, id).Severity);
        // Secure Boot off: Riot's support page says Vanguard requires it (VAN 9003), so that one blocks.
        Assert.Equal(AntiCheatSeverity.Blocks, Get(r, "requires-riot-vanguard").Severity);
        Assert.Equal(AntiCheatSeverity.Blocks, r.Worst);
        // Worst first.
        Assert.Equal(r.Findings.OrderByDescending(x => x.Severity).Select(x => x.Id), r.Findings.Select(x => x.Id));
    }

    [Fact]
    public void FindingsThatOnlyReportStateApplyToNoAntiCheat()
    {
        var r = AntiCheatCompat.Check(Everything("vgc"));
        foreach (var id in new[] { "installed", "kos-shell", "secure-boot-off" }) Assert.Empty(Get(r, id).AppliesTo);
        // The ones that make a claim about anti-cheats say which.
        Assert.Equal([Txt.AntiCheatAnyKernel], Get(r, "blocklist-off").AppliesTo);
        Assert.Equal(["Riot Vanguard"], Get(r, "vbs-off").AppliesTo);
    }

    // ---------- VBS and memory integrity ----------

    [Fact]
    public void VbsOffIsReportedForVanguardAndFaceitWithTheirOwnText()
    {
        var f = Clean("vgc", "FACEIT");
        f.Isolation = 0;
        var finding = Get(AntiCheatCompat.Check(f), "vbs-off");
        Assert.Equal(AntiCheatSeverity.MayBlock, finding.Severity);
        Assert.Equal(["Riot Vanguard", "FACEIT"], finding.AppliesTo);
        Assert.Contains(Txt.AntiCheatVanguard, finding.Text);
        Assert.Contains(Txt.AntiCheatFaceitVbs, finding.Text);
        Assert.Equal(new AntiCheatFix(Txt.AntiCheatVbsFix, "vbs", "on"), finding.Fix);
        Assert.False(finding.Generic);
    }

    [Fact]
    public void VbsOffAppliesOnlyToTheInstalledOne()
    {
        var f = Clean("FACEIT");
        f.Isolation = 0;
        var finding = Get(AntiCheatCompat.Check(f), "vbs-off");
        Assert.Equal(["FACEIT"], finding.AppliesTo);
        Assert.DoesNotContain("Vanguard", finding.Text);
    }

    [Fact]
    public void MemoryIntegrityOffIsReportedOnlyWhenVbsRuns()
    {
        var f = Clean("vgk");
        f.Isolation = 1; // VBS on, memory integrity off
        var r = AntiCheatCompat.Check(f);
        Assert.Null(Find(r, "vbs-off"));
        var finding = Get(r, "hvci-off");
        Assert.Equal(new AntiCheatFix(Txt.AntiCheatHvciFix, "hvci", "on"), finding.Fix);
        Assert.Contains(Txt.AntiCheatVanguard, finding.Text);
        Assert.Equal(AntiCheatSeverity.MayBlock, finding.Severity);
    }

    [Fact]
    public void FaceitGetsTheMemoryIntegrityTextNotTheVbsOne()
    {
        var f = Clean("FACEIT");
        f.Isolation = 1;
        Assert.Contains(Txt.AntiCheatFaceitHvci, Get(AntiCheatCompat.Check(f), "hvci-off").Text);
    }

    [Fact]
    public void VbsAndMemoryIntegrityRunningIsNotAFinding()
    {
        var r = AntiCheatCompat.Check(Clean("vgc"));
        Assert.Null(Find(r, "vbs-off"));
        Assert.Null(Find(r, "hvci-off"));
        Assert.Null(Find(r, "vbs-unknown"));
    }

    [Fact]
    public void AnUnreadableIsolationStateIsAnUnknownFindingNotAVerdict()
    {
        var f = Clean("vgc");
        f.Isolation = null;
        var r = AntiCheatCompat.Check(f);
        Assert.Equal(Txt.AntiCheatIsolationUnknown, Get(r, "vbs-unknown").Text);
        Assert.Equal(AntiCheatSeverity.Info, Get(r, "vbs-unknown").Severity);
        Assert.Null(Find(r, "vbs-off"));
    }

    // ---------- the driver blocklist, test signing, RW ----------

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(null, false)] // absent = on, as in Windows
    public void TheBlocklistOffIsReportedOnlyForADwordZero(int? value, bool reported)
    {
        var f = Clean("vgc");
        if (value is { } v) f.Machine[Ci] = v;
        var finding = Find(AntiCheatCompat.Check(f), "blocklist-off");
        Assert.Equal(reported, finding is not null);
        if (finding is null) return;
        Assert.True(finding.Generic);
        Assert.Equal([Txt.AntiCheatAnyKernel], finding.AppliesTo);
        Assert.Equal(new AntiCheatFix(Txt.AntiCheatBlocklistFix, "driver-blocklist", "on"), finding.Fix);
    }

    [Theory]
    [InlineData("testsigning", "Yes", true)]
    [InlineData("testsigning", "yes", true)]
    [InlineData("testsigning", "No", false)]
    [InlineData("nointegritychecks", "Yes", true)]
    [InlineData("loadoptions", "DISABLE_INTEGRITY_CHECKS", true)]
    [InlineData("loadoptions", "DDISABLE_INTEGRITY_CHECKS", true)]
    [InlineData("loadoptions", "EXECUTE", false)]
    public void UnsignedDriversInTheBootConfigurationAreReported(string element, string value, bool reported)
    {
        var f = Clean("FACEIT");
        f.Bcds[element] = value;
        var finding = Find(AntiCheatCompat.Check(f), "signing-off");
        Assert.Equal(reported, finding is not null);
        if (finding is null) return;
        Assert.Equal(AntiCheatSeverity.MayBlock, finding.Severity);
        Assert.True(finding.Generic);
        Assert.Null(finding.Fix!.TweakId); // KOS has no switch for it: the fix is text
    }

    [Fact]
    public void AnUnreadableBootConfigurationIsAnUnknownFindingAndTheRestStillRuns()
    {
        var f = Everything("vgc");
        f.Throws.Add(nameof(Fake.Bcd));
        var r = AntiCheatCompat.Check(f);
        Assert.Equal(AntiCheatSeverity.Info, Get(r, "signing-unknown").Severity);
        Assert.Contains("Administrator", Get(r, "signing-unknown").Text, StringComparison.OrdinalIgnoreCase);
        Assert.Null(Find(r, "signing-off"));
        Assert.NotNull(Find(r, "blocklist-off"));
    }

    [Theory]
    [InlineData("installed", true)]
    [InlineData("legacy", true)]
    [InlineData("flag", true)]
    [InlineData("none", false)]
    public void RwInstalledByKosIsReported(string how, bool reported)
    {
        var f = Clean("vgc");
        if (how == "installed") f.Files.Add(RwPackage.InstalledPath);
        if (how == "legacy") f.Files.Add(XhciImodSetting.LegacyRwExe);
        if (how == "flag") f.Machine[Imod] = 1;
        var finding = Find(AntiCheatCompat.Check(f), "rw-installed");
        Assert.Equal(reported, finding is not null);
        if (finding is null) return;
        Assert.Equal(new AntiCheatFix(Txt.AntiCheatRwFix, "xhci-imod", "off"), finding.Fix);
        Assert.True(finding.Generic);
    }

    [Fact]
    public void AnXhciFlagOfZeroIsNotRw()
    {
        var f = Clean("vgc");
        f.Machine[Imod] = 0;
        Assert.Null(Find(AntiCheatCompat.Check(f), "rw-installed"));
    }

    // ---------- RTSS, the Governor, KOS Shell, KOS Firewall, Secure Boot ----------

    [Fact]
    public void RtssRunningIsMayBlockWithAnAntiCheatAndTheSwitchDoesNotChangeIt()
    {
        foreach (var switchValue in new[] { 0, 1 })
        {
            var f = Clean("vgc");
            f.Processes.Add("RTSS");
            f.Machine[Switch] = switchValue;
            var finding = Get(AntiCheatCompat.Check(f), "rtss-running");
            Assert.Equal(AntiCheatSeverity.MayBlock, finding.Severity);
            Assert.False(finding.Generic); // the project's own text says some anti-cheats refuse RTSS
            Assert.Contains("which some anti-cheats refuse", finding.Source);
        }
    }

    [Theory]
    [InlineData(true, false, false, "rtss-governor")]
    [InlineData(false, true, false, "director")]
    [InlineData(false, false, true, "clean-memory")]
    public void GovernorFeaturesAreMayBlockWhileTheSwitchIsOffAndSkippedInfoWhileItIsOn(bool rtss, bool director, bool memory, string id)
    {
        var f = Clean("vgc");
        f.Use = new GovernorUse(rtss, director, memory);
        f.Machine[Switch] = 0;
        var off = Get(AntiCheatCompat.Check(f), id);
        Assert.Equal(AntiCheatSeverity.MayBlock, off.Severity);
        Assert.Equal(AntiCheatCompat.TweakId, off.Fix!.TweakId);
        f.Machine[Switch] = 1;
        var on = Get(AntiCheatCompat.Check(f), id);
        Assert.Equal(AntiCheatSeverity.Info, on.Severity);
        Assert.Contains("skipped", on.Text);
        Assert.Null(on.Fix);
        Assert.NotEqual(off.Text, on.Text);
        f.Machine[Switch] = 2; // Automatic counts as on, and says that it goes game by game
        var auto = Get(AntiCheatCompat.Check(f), id);
        Assert.Equal((AntiCheatSeverity.Info, null), (auto.Severity, auto.Fix));
        Assert.Contains("Automatic", auto.Text);
        Assert.Contains("Vanguard", auto.Text);
        Assert.Equal((true, AntiCheatMode.Auto), (AntiCheatCompat.Check(f).SwitchOn, AntiCheatCompat.Check(f).Mode));
    }

    [Fact]
    public void TheInstantReplayIsListedAsInformationOnly()
    {
        var f = Clean("vgc"); // an anti-cheat installed: a MayBlock finding would stay MayBlock, Info stays Info
        f.Use = new GovernorUse(false, false, false, Replay: true);
        var replay = Assert.Single(AntiCheatCompat.Check(f).Findings, x => x.Id == "kos-replay");
        Assert.Equal(AntiCheatSeverity.Info, replay.Severity);
        Assert.Empty(replay.AppliesTo); // no anti-cheat is documented against it: not a caution for "any kernel anti-cheat" either
        Assert.Null(replay.Fix);
        Assert.Contains("Information only", replay.Text);
        f.Use = new GovernorUse(false, false, false);
        Assert.DoesNotContain(AntiCheatCompat.Check(f).Findings, x => x.Id == "kos-replay");
        // Read from the Governor's config: Replay.Enabled at the top level, with or without profiles.
        Assert.True(SystemReader.ParseGovernor("""{ "Replay": { "Enabled": true }, "Profiles": [] }""").Replay);
        Assert.True(SystemReader.ParseGovernor("""{ "Replay": { "Enabled": true }, "Profiles": [ { "System": { "ThreadDirector": true } } ] }""").Replay);
        // ... or a game's own "on" with the replay off; a game's "off" alone is not a use.
        Assert.True(SystemReader.ParseGovernor("""{ "Replay": { "Enabled": false }, "AutoGamemode": { "PerGame": [ { "Name": "a", "Replay": false }, { "Name": "cs2", "Replay": true } ] } }""").Replay);
        Assert.False(SystemReader.ParseGovernor("""{ "Replay": { "Enabled": false }, "AutoGamemode": { "PerGame": [ { "Name": "cs2", "Replay": false } ] } }""").Replay);
        Assert.False(SystemReader.ParseGovernor("""{ "Replay": { "Enabled": false }, "Profiles": [] }""").Replay);
        Assert.False(SystemReader.ParseGovernor("""{ "Replay": { "Enabled": 1 }, "Profiles": [] }""").Replay);
        Assert.False(SystemReader.ParseGovernor("""{ "Profiles": [] }""").Replay);
    }

    [Fact]
    public void NothingSetInGovernorOrNoConfigIsNoFinding()
    {
        var f = Clean("vgc");
        f.Use = new GovernorUse(false, false, false);
        Assert.DoesNotContain(AntiCheatCompat.Check(f).Findings, x => x.Id is "rtss-governor" or "director" or "clean-memory");
        f.Use = null;
        Assert.DoesNotContain(AntiCheatCompat.Check(f).Findings, x => x.Id is "rtss-governor" or "director" or "clean-memory");
    }

    [Theory]
    [InlineData("TransparentTaskbar", 1, true)]
    [InlineData("TransparentTaskbar", 3, true)]
    [InlineData("TransparentTaskbar", 0, false)]
    [InlineData("TransparentTaskbar", 4, false)]
    [InlineData("DarkWindows", 1, true)]
    [InlineData("DarkFileDialogs", 1, true)]
    [InlineData("NoBlankFolders", 1, true)]
    [InlineData("MenuIcons", 1, true)]
    [InlineData("MenuIcons", 0, false)]
    [InlineData("MenuIcons", 2, false)]
    public void KosShellIsAStateReportNeverMoreThanInfo(string value, int data, bool reported)
    {
        var f = Clean("vgc");
        f.User[Shell + value] = data;
        var finding = Find(AntiCheatCompat.Check(f), "kos-shell");
        Assert.Equal(reported, finding is not null);
        if (finding is not null) Assert.Equal(AntiCheatSeverity.Info, finding.Severity);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(null, false)]
    public void KosStart_IsListedAsInformationOnly_WithAnAntiCheatInstalled_AndTheSwitchOn(int? data, bool reported)
    {
        var f = Clean("vgc");
        if (data is { } d) f.User[@"Software\TheKOS\Start|Enabled"] = d;
        var report = AntiCheatCompat.Check(f);
        var finding = Find(report, "kos-start");
        Assert.Equal(reported, finding is not null);
        if (finding is null) return;
        Assert.Equal(AntiCheatSeverity.Info, finding.Severity); // the user's decision: listed, never something to fix
        Assert.Null(finding.Fix);
        Assert.Empty(finding.AppliesTo);
        Assert.Contains("injected into Explorer", finding.Text);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(null, false)]
    public void KosBar_IsListedAsInformationOnly_WhileItsSwitchIsOn(int? data, bool reported)
    {
        var f = Clean("vgc");
        if (data is { } d) f.User[@"Software\TheKOS\Bar|Enabled"] = d;
        var finding = Find(AntiCheatCompat.Check(f), "kos-bar");
        Assert.Equal(reported, finding is not null);
        if (finding is null) return;
        Assert.Equal(AntiCheatSeverity.Info, finding.Severity); // phase 19 item 12: the widget may stay on in anticheat mode, listed only
        Assert.Null(finding.Fix);
        Assert.Empty(finding.AppliesTo);
        Assert.Contains("KosBar.exe", finding.Text);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(null, false)]
    public void KosClip_IsListedAsInformationOnly_WhileItsSwitchIsOn(int? data, bool reported)
    {
        var f = Clean("vgc");
        if (data is { } d) f.User[@"Software\TheKOS\Clip|Enabled"] = d;
        var finding = Find(AntiCheatCompat.Check(f), "kos-clip");
        Assert.Equal(reported, finding is not null);
        if (finding is null) return;
        Assert.Equal(AntiCheatSeverity.Info, finding.Severity);
        Assert.Null(finding.Fix);
        Assert.Contains("KosClip.exe", finding.Text);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(2, true)] // on only with a controller connected: the engine reads the controllers then too
    [InlineData(3, false)]
    [InlineData(null, false)]
    public void CouchMode_IsListedAsInformationOnly_WhileItsSwitchIsOn(int? data, bool reported)
    {
        var f = Clean("vgc");
        if (data is { } d) f.User[@"Software\TheKOS\Couch|Enabled"] = d;
        var finding = Find(AntiCheatCompat.Check(f), "kos-couch");
        Assert.Equal(reported, finding is not null);
        if (finding is null) return;
        Assert.Equal(AntiCheatSeverity.Info, finding.Severity); // phase 26 item 5: a process of its own, listed only
        Assert.Null(finding.Fix);
        Assert.Empty(finding.AppliesTo);
        Assert.Contains("KosCouch.exe", finding.Text);
    }

    [Fact]
    public void KosFirewallOnIsMayBlockWithAnAntiCheat()
    {
        var f = Clean("FACEIT");
        f.Firewall = true;
        var finding = Get(AntiCheatCompat.Check(f), "kos-firewall");
        Assert.Equal(AntiCheatSeverity.MayBlock, finding.Severity);
        Assert.Equal([Txt.AntiCheatAnyKernel], finding.AppliesTo);
        f.Firewall = false;
        Assert.Null(Find(AntiCheatCompat.Check(f), "kos-firewall"));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(0, true)]
    [InlineData(null, true)] // legacy BIOS or no key: not on
    public void SecureBootNotOnIsInfoOnly(int? value, bool reported)
    {
        var f = Clean("vgc");
        if (value is { } v) f.Machine[Boot] = v; else f.Machine.Remove(Boot);
        var finding = Find(AntiCheatCompat.Check(f), "secure-boot-off");
        Assert.Equal(reported, finding is not null);
        if (finding is not null) Assert.Equal(AntiCheatSeverity.Info, finding.Severity);
    }

    // ---------- the switch as the check reports it ----------

    [Theory]
    [InlineData(1, KosProfile.Advanced, true, true)]
    [InlineData(0, KosProfile.Basic, false, true)]
    [InlineData(null, KosProfile.Basic, true, false)]
    [InlineData(null, KosProfile.Advanced, false, false)]
    [InlineData(null, null, true, false)]
    [InlineData(2, KosProfile.Advanced, true, true)]  // a value somebody wrote is never read like an absent one: any DWORD but 0 is on
    [InlineData(1, KosProfile.Basic, true, true)]
    [InlineData(0, KosProfile.Advanced, false, true)]
    public void TheReportCarriesTheEffectiveSwitch(int? value, KosProfile? profile, bool on, bool set)
    {
        var f = Clean();
        f.Prof = profile;
        if (value is { } v) f.Machine[Switch] = v;
        var r = AntiCheatCompat.Check(f);
        Assert.Equal(on, r.SwitchOn);
        Assert.Equal(set, r.SwitchSet);
        Assert.Equal(on, AntiCheatCompat.Effective(value, profile));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("off")]
    [InlineData("")]
    public void ATextValueIsPresentSoItIsOnWhateverTheProfileSays(string text)
    {
        var f = Clean();
        f.Prof = KosProfile.Advanced; // where an absent value would be off
        f.Raw[Switch] = text;
        var r = AntiCheatCompat.Check(f);
        Assert.True(r.SwitchOn);
        Assert.True(r.SwitchSet);
    }

    [Fact]
    public void OtherStoredKindsArePresentToo()
    {
        foreach (var raw in new object[] { 0L, 1L, new byte[] { 0 }, new[] { "0" } })
        {
            var f = Clean();
            f.Prof = KosProfile.Advanced;
            f.Raw[Switch] = raw;
            Assert.True(AntiCheatCompat.Check(f).SwitchOn, raw.GetType().Name);
        }
    }

    [Theory]
    [InlineData(null, KosProfile.Basic, true)]       // absent follows the profile
    [InlineData(null, KosProfile.Advanced, false)]
    [InlineData(null, null, true)]                   // absent and the profile couldn't be read
    [InlineData(0, KosProfile.Basic, false)]         // a DWORD 0 is off whatever the profile
    [InlineData(0, KosProfile.Advanced, false)]
    [InlineData(0, null, false)]
    [InlineData(1, KosProfile.Basic, true)]
    [InlineData(1, KosProfile.Advanced, true)]
    [InlineData(2, KosProfile.Advanced, true)]       // any other present DWORD is on
    [InlineData(-1, KosProfile.Advanced, true)]
    [InlineData("1", KosProfile.Advanced, true)]     // text is present: on
    [InlineData("0", KosProfile.Advanced, true)]
    [InlineData(0L, KosProfile.Advanced, true)]      // a QWORD 0 isn't a DWORD 0
    public void EveryCaseOfTheSwitchValue(object? raw, KosProfile? profile, bool expected) => Assert.Equal(expected, AntiCheatCompat.Effective(raw, profile));

    // ---------- never throws ----------

    [Theory]
    [InlineData(nameof(Fake.MachineDword))]
    [InlineData(nameof(Fake.MachineRaw))]
    [InlineData(nameof(Fake.UserDword))]
    [InlineData(nameof(Fake.ServiceExists))]
    [InlineData(nameof(Fake.Bcd))]
    [InlineData(nameof(Fake.FileExists))]
    [InlineData(nameof(Fake.ProcessRunning))]
    [InlineData(nameof(Fake.IsolationFlags))]
    [InlineData(nameof(Fake.Governor))]
    [InlineData(nameof(Fake.KosFirewallOn))]
    [InlineData(nameof(Fake.Profile))]
    public void ReaderFailuresNeverThrowAndBecomeUnknownFindings(string failing)
    {
        var f = Everything("vgc");
        f.Throws.Add(failing);
        var r = AntiCheatCompat.Check(f);
        Assert.Contains(r.Findings, x => x.Id.EndsWith("-unknown", StringComparison.Ordinal));
        Assert.All(r.Findings.Where(x => x.Id.EndsWith("-unknown", StringComparison.Ordinal)), x => Assert.Equal(AntiCheatSeverity.Info, x.Severity));
    }

    [Fact]
    public void EveryReaderFailingAtOnceStillReturnsAReport()
    {
        var f = Everything("vgc");
        foreach (var m in new[] { nameof(Fake.MachineDword), nameof(Fake.MachineRaw), nameof(Fake.UserDword), nameof(Fake.ServiceExists), nameof(Fake.Bcd), nameof(Fake.FileExists), nameof(Fake.ProcessRunning),
            nameof(Fake.IsolationFlags), nameof(Fake.Governor), nameof(Fake.KosFirewallOn), nameof(Fake.Profile) }) f.Throws.Add(m);
        var r = AntiCheatCompat.Check(f);
        Assert.NotEmpty(r.Findings);
        Assert.All(r.Findings, x => Assert.Equal(AntiCheatSeverity.Info, x.Severity));
        Assert.True(r.SwitchOn); // an unreadable switch counts as on
    }

    // ---------- the shape of the findings ----------

    [Fact]
    public void EveryFindingHasASourceAndGenericOnesSayGenericInIt()
    {
        var r = AntiCheatCompat.Check(Everything("vgc", "FACEIT"));
        Assert.NotEmpty(r.Findings);
        foreach (var x in r.Findings.Where(x => !x.Id.EndsWith("-unknown", StringComparison.Ordinal)))
        {
            Assert.False(string.IsNullOrWhiteSpace(x.Source), x.Id);
            Assert.False(string.IsNullOrWhiteSpace(x.Text), x.Id);
            // The claim must be sourced in the project's text, or marked as a general caution in the finding and its source.
            Assert.Equal(x.Generic, x.Source.Contains("GENERIC", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void NoFindingNamesAVendorOtherThanTheProjectsOwnVanguardAndFaceitTexts()
    {
        var r = AntiCheatCompat.Check(Everything());
        string[] vendors = ["Easy Anti", "EasyAntiCheat", "BattlEye", "Vanguard", "FACEIT", "GameGuard", "Ricochet", "Riot", "Valve"];
        foreach (var x in r.Findings.Where(x => x.Generic))
            Assert.DoesNotContain(vendors, v => x.Text.Contains(v, StringComparison.OrdinalIgnoreCase) || x.Fix?.Text.Contains(v, StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public void TheWorstSeverityAndCountsCoverBlocks()
    {
        // The aggregation is tested with made-up findings.
        AntiCheatFinding F(AntiCheatSeverity s) => new("x", s, "t", [], null, "s", false);
        var r = new AntiCheatReport([], [F(AntiCheatSeverity.Info), F(AntiCheatSeverity.Blocks), F(AntiCheatSeverity.MayBlock), F(AntiCheatSeverity.MayBlock)], true, false);
        Assert.Equal(AntiCheatSeverity.Blocks, r.Worst);
        Assert.Equal(1, r.Count(AntiCheatSeverity.Blocks));
        Assert.Equal(2, r.Count(AntiCheatSeverity.MayBlock));
        Assert.Equal(1, r.Count(AntiCheatSeverity.Info));
        Assert.Equal(AntiCheatSeverity.Info, new AntiCheatReport([], [], true, false).Worst);
    }

    // ---------- the Governor's config ----------

    [Fact]
    public void TheActiveProfilesSystemSettingsAreRead()
    {
        const string json = """
            { "Version": 3, "ActiveProfile": 1, "Profiles": [
              { "Name": "A", "System": { "ThreadDirector": true, "CleanMemory": true, "RtssKeepRunning": true } },
              { "Name": "B", "System": { "ThreadDirector": false, "CleanMemory": true, "RtssLimiterMode": "Own", "RtssFrameLimit": 0, "RtssGameLimits": [] } } ] }
            """;
        Assert.Equal(new GovernorUse(false, false, true), SystemReader.ParseGovernor(json));
        Assert.Equal(new GovernorUse(true, true, true), SystemReader.ParseGovernor(json.Replace("\"ActiveProfile\": 1", "\"ActiveProfile\": 0")));
        Assert.Equal(new GovernorUse(false, false, true), SystemReader.ParseGovernor(json.Replace("\"ActiveProfile\": 1", "\"ActiveProfile\": 9")));  // out of range counts as the last profile, as the Governor clamps it
    }

    [Theory]
    [InlineData("\"RtssOsd\": true", true)]
    [InlineData("\"RtssKeepRunning\": true", true)]
    [InlineData("\"RtssFrameLimit\": 144", true)]
    [InlineData("\"RtssFrameLimit\": 0", false)]
    [InlineData("\"RtssGameLimits\": [ { \"Exe\": \"a.exe\", \"Fps\": 60 } ]", true)]
    [InlineData("\"RtssLimiterMode\": \"Reflex\"", true)]
    [InlineData("\"RtssLimiterMode\": 2", true)]
    [InlineData("\"RtssLimiterMode\": 0", false)]
    [InlineData("\"RtssLimiterMode\": \"Own\"", false)]
    [InlineData("\"RtssOsd\": false", false)]
    public void AnyRtssSettingCountsAsUsingRtss(string setting, bool expected) =>
        Assert.Equal(expected, SystemReader.ParseGovernor("{ \"Profiles\": [ { \"System\": { " + setting + " } } ] }").Rtss);

    [Theory]
    [InlineData("{}")]
    [InlineData("{ \"Profiles\": [] }")]
    [InlineData("{ \"Profiles\": [ {} ] }")]
    [InlineData("{ \"Profiles\": [ { \"System\": 5 } ] }")]
    [InlineData("[1,2]")]
    public void AConfigWithoutProfilesOrSettingsSetsNothing(string json) => Assert.Equal(new GovernorUse(false, false, false), SystemReader.ParseGovernor(json));

    [Fact]
    public void ABrokenConfigThrowsSoTheCheckReportsItAsUnknown() => Assert.ThrowsAny<Exception>(() => SystemReader.ParseGovernor("{ nope"));

    // ---------- the requirements checklist ----------

    static AntiCheatChecklist List(AntiCheatReport r, string name) => r.Checklists!.Single(c => c.Name == name);
    static CheckResult Result(AntiCheatReport r, string name, PlatformItem item) => List(r, name).Items.Single(i => i.Item == item).Result;
    static PlatformCheck Pc(AntiCheatReport r, PlatformItem item) => r.Platform!.Single(p => p.Item == item);

    [Fact]
    public void ACleanPcPassesEveryChecklistLine()
    {
        var r = AntiCheatCompat.Check(Clean("vgc", "FACEIT"));
        Assert.All(r.Platform!, p => Assert.True(p.Ok, p.Item + ": " + p.Detail));
        Assert.All(r.Checklists!.SelectMany(c => c.Items), i => Assert.Equal(CheckResult.Pass, i.Result));
        Assert.DoesNotContain(r.Findings, f => f.Id.StartsWith("requires-", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryKnownAntiCheatHasAChecklistAndOnlyVanguardAndFaceitAreDetected()
    {
        var r = AntiCheatCompat.Check(Clean("vgc"));
        Assert.Equal(["Riot Vanguard", "FACEIT", Txt.AcReqRicochet, Txt.AcReqJavelin, Txt.AcReqBattlEye, Txt.AcReqEac, Txt.AcReqEsea, Txt.AcReqGameGuard], r.Checklists!.Select(c => c.Name));
        Assert.True(List(r, "Riot Vanguard").Installed);
        Assert.False(List(r, "FACEIT").Installed);
        Assert.Null(List(r, Txt.AcReqBattlEye).Installed);
        // Every stated requirement has an official https source; what isn't stated is listed as such, never as a requirement.
        foreach (var c in r.Checklists!)
        {
            Assert.All(c.Items, i => Assert.StartsWith("https://", i.Source));
            Assert.Equal(Enum.GetValues<PlatformItem>().Length, c.Items.Count + c.NotStated.Count);
        }
        Assert.Empty(List(r, Txt.AcReqBattlEye).Items);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)] // TPM 1.2 isn't 2.0
    [InlineData(2, true)]
    public void TpmTwoPointZeroIsWhatPasses(int version, bool ok)
    {
        var f = Clean("vgc");
        f.Tpm = version;
        var r = AntiCheatCompat.Check(f);
        Assert.Equal(ok, Pc(r, PlatformItem.Tpm2).Ok);
        Assert.Equal(ok ? CheckResult.Pass : CheckResult.Fail, Result(r, "Riot Vanguard", PlatformItem.Tpm2));
        Assert.Equal(!ok, Find(r, "requires-riot-vanguard") is { Severity: AntiCheatSeverity.Blocks });
    }

    [Fact]
    public void ARequirementForEveryoneThatFailsBlocksOnlyTheInstalledAntiCheat()
    {
        var f = Clean("FACEIT");
        f.Machine[Boot] = 0;
        f.Tpm = 0;
        var r = AntiCheatCompat.Check(f);
        var finding = Get(r, "requires-faceit");
        Assert.Equal(AntiCheatSeverity.Blocks, finding.Severity);
        Assert.Equal(["FACEIT"], finding.AppliesTo);
        Assert.Contains("TPM 2.0", finding.Text);
        Assert.Contains("Secure Boot", finding.Text);
        Assert.Contains(Txt.AcReqFix(PlatformItem.SecureBoot), finding.Fix!.Text);
        Assert.Contains("support.faceit.com", finding.Source);
        // Vanguard and Ricochet fail the same lines in their checklists, but neither is installed: no finding for them.
        Assert.Equal(CheckResult.Fail, Result(r, "Riot Vanguard", PlatformItem.SecureBoot));
        Assert.Equal(CheckResult.Fail, Result(r, Txt.AcReqRicochet, PlatformItem.Tpm2));
        Assert.Null(Find(r, "requires-riot-vanguard"));
    }

    [Fact]
    public void ARequirementForSomePlayersThatFailsIsInTheChecklistButBlocksNothing()
    {
        var f = Clean("vgc");
        f.Acpi.Remove("DMAR");
        f.Dma = false;
        var r = AntiCheatCompat.Check(f);
        Assert.False(Pc(r, PlatformItem.Iommu).Ok);
        Assert.Equal(CheckResult.Fail, Result(r, "Riot Vanguard", PlatformItem.Iommu));
        Assert.Null(Find(r, "requires-riot-vanguard"));
    }

    [Theory]
    [InlineData("DMAR", null, true)]
    [InlineData("IVRS", false, true)]
    [InlineData(null, true, true)]   // Kernel DMA protection needs the IOMMU
    [InlineData(null, false, false)]
    [InlineData(null, null, false)]
    public void TheIommuIsReadFromTheFirmwaresTablesOrKernelDmaProtection(string? table, bool? dma, bool ok)
    {
        var f = Clean();
        f.Acpi.Remove("DMAR");
        if (table is not null) f.Acpi.Add(table);
        f.Dma = dma;
        Assert.Equal(ok, Pc(AntiCheatCompat.Check(f), PlatformItem.Iommu).Ok);
    }

    // The 2023 certificate: the db when it can be read, else Windows' servicing values.

    const string Servicing = AntiCheatRequirements.Servicing;

    [Fact]
    public void ADbWithOnlyThe2011CertificatesFailsFaceitsCertificateLine()
    {
        var f = Clean("FACEIT");
        f.Uefi["db"] = Cert("Microsoft Windows Production PCA 2011", "Microsoft Corporation UEFI CA 2011");
        f.Machine[Servicing + "|WindowsUEFICA2023Capable"] = 2; // the db wins over the registry when it can be read
        var r = AntiCheatCompat.Check(f);
        Assert.False(Pc(r, PlatformItem.Ca2023).Ok);
        Assert.Equal(CheckResult.Fail, Result(r, "FACEIT", PlatformItem.Ca2023));
        Assert.Contains("Secure Boot 2023 certificate", Get(r, "requires-faceit").Text);
        // Vanguard's pages say nothing about it: it is listed as not stated, never failed.
        Assert.Contains(PlatformItem.Ca2023, List(r, "Riot Vanguard").NotStated);
        Assert.Null(Find(r, "requires-riot-vanguard"));
    }

    [Fact]
    public void TheDbDetailNamesEveryCertificateAndTheKek()
    {
        var f = Clean();
        f.Uefi["db"] = Cert(AntiCheatRequirements.WindowsCa2023, AntiCheatRequirements.OptionRomCa2023);
        f.Uefi["KEK"] = Cert(AntiCheatRequirements.Kek2023);
        var p = Pc(AntiCheatCompat.Check(f), PlatformItem.Ca2023);
        Assert.True(p.Ok);
        Assert.Equal(Txt.AcReqCertsFromDb("yes", "no", "yes", "yes"), p.Detail); // the Option ROM name doesn't count as the Microsoft UEFI CA 2023
    }

    [Fact]
    public void OnlyTheWindowsUefiCa2023CountsNotTheThirdPartyOnes()
    {
        var f = Clean("FACEIT");
        f.Uefi["db"] = Cert("Microsoft Windows Production PCA 2011", AntiCheatRequirements.UefiCa2023, AntiCheatRequirements.OptionRomCa2023);
        var r = AntiCheatCompat.Check(f);
        Assert.False(Pc(r, PlatformItem.Ca2023).Ok);
        Assert.Equal(CheckResult.Fail, Result(r, "FACEIT", PlatformItem.Ca2023));
    }

    [Fact]
    public void AnAbsentDbFails()
    {
        var f = Clean();
        f.Uefi.Clear();
        Assert.False(Pc(AntiCheatCompat.Check(f), PlatformItem.Ca2023).Ok);
    }

    [Theory]
    [InlineData(2, null, true)]
    [InlineData(1, "InProgress", true)]
    [InlineData(0, "Updated", true)] // Microsoft: the status is the value to use, Capable is for reference
    [InlineData(0, "InProgress", false)] // Microsoft: Capable 0 = not in the db
    [InlineData(null, "Updated", true)]
    [InlineData(null, "NotStarted", null)]
    [InlineData(null, null, null)]
    public void WithoutAdministratorTheServicingValuesDecide(int? capable, string? status, bool? ok)
    {
        var f = Clean("FACEIT");
        f.Throws.Add(nameof(ISystemReader.UefiVariable));
        if (capable is { } c) f.Machine[Servicing + "|WindowsUEFICA2023Capable"] = c;
        if (status is not null) f.Raw[Servicing + "|UEFICA2023Status"] = status;
        var r = AntiCheatCompat.Check(f);
        Assert.Equal(ok, Pc(r, PlatformItem.Ca2023).Ok);
        Assert.Contains("needs administrator", Pc(r, PlatformItem.Ca2023).Detail);
        Assert.Equal(ok switch { true => CheckResult.Pass, false => CheckResult.Fail, _ => CheckResult.Unknown }, Result(r, "FACEIT", PlatformItem.Ca2023));
        // Unknown is never a failure.
        Assert.Equal(ok == false, Find(r, "requires-faceit") is not null);
    }

    [Theory]
    [InlineData(nameof(ISystemReader.TpmVersion), PlatformItem.Tpm2)]
    [InlineData(nameof(ISystemReader.AcpiTables), PlatformItem.Iommu)]
    [InlineData(nameof(ISystemReader.IsolationFlags), PlatformItem.Hvci)]
    public void AReadThatFailsIsUnknownNeverAFailure(string method, PlatformItem item)
    {
        var f = Clean("vgc");
        f.Throws.Add(method);
        var r = AntiCheatCompat.Check(f);
        Assert.Null(Pc(r, item).Ok);
        Assert.Equal(CheckResult.Unknown, Result(r, "Riot Vanguard", item));
        Assert.Null(Find(r, "requires-riot-vanguard"));
    }

    [Fact]
    public void VbsAndMemoryIntegrityFollowTheIsolationFlags()
    {
        var f = Clean();
        f.Isolation = 1; // VBS running, memory integrity not
        var r = AntiCheatCompat.Check(f);
        Assert.True(Pc(r, PlatformItem.Vbs).Ok);
        Assert.False(Pc(r, PlatformItem.Hvci).Ok);
    }

    // ---------- the switch reader on the host: read only ----------

    [Fact]
    public void ReadingTheSwitchHereNeverThrows() => _ = AntiCheatCompat.IsOn();

    [Fact]
    public void TheRealReaderChecksThisPcWithoutThrowing()
    {
        var r = AntiCheatCompat.Check(SystemReader.Instance); // read only: registry, services, files, processes, TPM, ACPI tables, UEFI variables
        Assert.NotEmpty(r.Findings);
        Assert.Equal(Enum.GetValues<PlatformItem>().Length, r.Platform!.Count);
        foreach (var p in r.Platform) output.WriteLine($"{p.Item}: {p.Ok?.ToString() ?? "unknown"} - {p.Detail}");
    }
}
