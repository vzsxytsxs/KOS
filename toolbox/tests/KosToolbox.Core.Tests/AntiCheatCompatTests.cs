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
public sealed class AntiCheatCompatTests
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
    }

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
        f.User[Shell + "DarkRegedit"] = 1;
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
        Assert.Equal(AntiCheatSeverity.MayBlock, r.Worst);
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
    [InlineData("DarkRegedit", 1, true)]
    [InlineData("DarkTools", 1, true)]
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
        // Nothing in the project's text justifies Blocks yet, so the aggregation is tested with made-up findings.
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

    // ---------- the switch reader on the host: read only ----------

    [Fact]
    public void ReadingTheSwitchHereNeverThrows() => _ = AntiCheatCompat.IsOn();

    [Fact]
    public void TheRealReaderChecksThisPcWithoutThrowing()
    {
        var r = AntiCheatCompat.Check(SystemReader.Instance); // read only: registry, services, files, processes
        Assert.NotEmpty(r.Findings);
    }
}
