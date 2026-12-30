using KosToolbox.Core.Catalog;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The catalog's risk levels: which entries are High, and what each one asks before it applies its risky option.</summary>
public class HighRiskCatalogTests
{
    // The CLAUDE.md list: VBS and memory integrity, Windows Firewall <-> KOS Firewall, Windows Update off or paused, Utilman -> cmd,
    // CFG, mitigations, DEP. (The Defender entry arrives with the Defender work and must be High too.) UAC since 2026-12-13 (user decision):
    // both profiles default it to off, so on a PC installed as Basic with UAC on the Doctor and "Apply KOS defaults" must ask before turning it off.
    static readonly string[] Expected =
    [
        "vbs", "hvci", "firewall", "windows-update", "login-screen-command-prompt", "cfg", "process-mitigations", "spectre-meltdown", "dep",
        "driver-blocklist", "xhci-imod", "defender", "uac",
    ];

    static IEnumerable<Tweak> High => KosCatalog.Tweaks.Where(t => t.Risk == TweakRisk.High);

    [Fact]
    public void TheListedEntriesAreHighRisk()
    {
        var ids = High.Select(t => t.Id).ToHashSet();
        Assert.True(Expected.All(ids.Contains), "Missing from High: " + string.Join(", ", Expected.Where(e => !ids.Contains(e))));
    }

    [Fact]
    public void EveryHighEntryStatesItsConsequenceAndKeepsAProtectiveOption()
    {
        Assert.NotEmpty(High);
        foreach (var t in High)
        {
            Assert.False(string.IsNullOrWhiteSpace(t.RiskNote), $"{t.Id}: a High entry must state the consequence.");
            var risky = t.RiskyOptions.ToList();
            Assert.NotEmpty(risky);
            Assert.All(risky, o => Assert.Contains(t.Options, x => x.Key == o)); // no option that doesn't exist
            Assert.True(risky.Count < t.Options.Count, $"{t.Id}: at least one option (the one that keeps or restores the protection) must apply without asking.");
        }
    }

    [Theory]
    [InlineData("windows-update", "paused", true)]
    [InlineData("windows-update", "store", true)]
    [InlineData("windows-update", "off", true)]
    [InlineData("windows-update", "on", false)]
    [InlineData("windows-update", "manual", false)]
    [InlineData("firewall", "kos", true)]
    [InlineData("firewall", "off", true)]
    [InlineData("firewall", "on", false)]
    [InlineData("login-screen-command-prompt", "on", true)]
    [InlineData("login-screen-command-prompt", "off", false)]
    [InlineData("hvci", "off", true)]
    [InlineData("defender", "off", true)]
    [InlineData("defender", "on", false)]
    [InlineData("driver-blocklist", "off", true)]
    [InlineData("driver-blocklist", "on", false)]
    [InlineData("xhci-imod", "on", true)]
    [InlineData("xhci-imod", "off", false)]
    [InlineData("hvci", "on", false)]
    [InlineData("dep", "off", true)]
    [InlineData("dep", "on", false)]
    [InlineData("cfg", "off", true)]
    [InlineData("cfg", "on", false)]
    [InlineData("process-mitigations", "off", true)]
    [InlineData("process-mitigations", "on", false)]
    [InlineData("spectre-meltdown", "off", true)]
    [InlineData("spectre-meltdown", "on", false)]
    [InlineData("vbs", "off", true)]
    [InlineData("vbs", "on", false)]
    [InlineData("uac", "off", true)]
    [InlineData("uac", "on", false)]
    public void OnlyTheRiskyOptionAsksForConfirmation(string id, string option, bool asks)
    {
        var t = KosCatalog.Tweaks.Single(x => x.Id == id);
        Assert.Contains(t.Options, o => o.Key == option);
        Assert.Equal(asks, t.ConfirmationFor(option) is not null);
    }

    [Fact]
    public void ADefenderOrSmartScreenEntryMustBeHighRisk()
    {
        // The Defender entry exists since Phase 2: this is no longer vacuous (the list is not empty) and any Defender or SmartScreen entry added later must be High too.
        var defender = KosCatalog.Tweaks.Where(t => (t.Id + " " + t.Name).Contains("defender", StringComparison.OrdinalIgnoreCase)
            || (t.Id + " " + t.Name).Contains("smartscreen", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.Contains(defender, t => t.Id == "defender");
        Assert.All(defender, t => Assert.True(t.Risk == TweakRisk.High, $"{t.Id}: a Defender or SmartScreen entry must be High-risk."));
    }

    [Fact]
    public void ANormalEntryNeverAsks()
    {
        // the exceptions: the start menu (it asks before downloading Open-Shell, OpenShellOnDemandTests) and the dark file dialogs (DarkModeTests)
        foreach (var t in KosCatalog.Tweaks.Where(x => x.Risk == TweakRisk.Normal && x.Id is not ("start-menu" or "dark-windows" or "dark-file-dialogs")))
            Assert.All(t.Options, o => Assert.Null(t.ConfirmationFor(o.Key)));
        Assert.All(KosCatalog.Tweaks, t => Assert.True(t.Ask is null || t.Id is "start-menu" or "dark-windows" or "dark-file-dialogs", $"{t.Id}: may not ask"));
    }
}

/// <summary>
/// The engine refuses a risky option of a High entry unless the caller says the user confirmed: apply, restore and undo alike, so no
/// page, command or saved value can get around the question. Fake settings: nothing touches the system.
/// </summary>
[Collection("AppPaths.DataRoot")]
public class HighRiskEngineTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-risk-" + Guid.NewGuid().ToString("N"));
    public HighRiskEngineTests() { AppPaths.DataRoot = _dir; }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ } }

    // Off is the risky option. Starts as Off ("0") unless a start value is given.
    static (Tweak T, FakeSetting S, TweakEngine E) Make(string start, bool high = true)
    {
        var s = new FakeSetting("risk-" + Guid.NewGuid().ToString("N"), start);
        var t = Tweak.Toggle("risk-" + Guid.NewGuid().ToString("N"), "Protection", "d", "p").Add(s, (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        t.LessSecureOption = Tweak.Off;
        if (high) t.HighRisk("The protection is removed.");
        return (t, s, new TweakEngine { VerifyDelay = TimeSpan.Zero, RunElevated = (_, _) => throw new InvalidOperationException("must not elevate") });
    }

    [Fact]
    public async Task TheRiskyOptionIsRefusedWithoutConfirmationAndChangesNothing()
    {
        var (t, s, e) = Make("1");
        var r = await e.ApplyAsync(t, Tweak.Off);
        Assert.False(r.Success);
        Assert.Contains("confirmation", r.Message);
        Assert.Equal("1", s.Value);
        Assert.Null(e.Backups.Get(t.Id)); // nothing was even attempted
    }

    [Fact]
    public async Task ConfirmedTheRiskyOptionApplies_AndTheProtectiveOneNeverNeedsIt()
    {
        var (t, s, e) = Make("1");
        Assert.True((await e.ApplyAsync(t, Tweak.Off, confirmed: true)).Success);
        Assert.Equal("0", s.Value);
        Assert.True((await e.ApplyAsync(t, Tweak.On)).Success); // no confirmation parameter
        Assert.Equal("1", s.Value);
    }

    [Fact]
    public async Task ANormalEntryIsNeverRefused()
    {
        var (t, s, e) = Make("1", high: false);
        Assert.True((await e.ApplyAsync(t, Tweak.Off)).Success);
        Assert.Equal("0", s.Value);
    }

    [Fact]
    public async Task RestoringARiskyOptionNeedsConfirmation()
    {
        var (t, s, e) = Make("0"); // starts risky: the saved original is Off
        Assert.True((await e.ApplyAsync(t, Tweak.On)).Success);
        Assert.NotNull(e.ConfirmationFor(t, RestoreTarget.Original));

        var r = await e.RestoreAsync(t, RestoreTarget.Original);
        Assert.False(r.Success);
        Assert.Equal("1", s.Value);

        Assert.True((await e.RestoreAsync(t, RestoreTarget.Original, confirmed: true)).Success);
        Assert.Equal("0", s.Value);
    }

    [Fact]
    public async Task RestoringACustomStateOfAHighEntryNeedsConfirmation_ButNotOfANormalOne()
    {
        var (t, s, e) = Make("7"); // matches no option: the saved state is custom
        Assert.True((await e.ApplyAsync(t, Tweak.On)).Success);
        Assert.NotNull(e.ConfirmationFor(t, RestoreTarget.Previous));
        Assert.False((await e.RestoreAsync(t, RestoreTarget.Previous)).Success);
        Assert.Equal("1", s.Value);
        Assert.True((await e.RestoreAsync(t, RestoreTarget.Previous, confirmed: true)).Success);
        Assert.Equal("7", s.Value);

        var (n, ns, ne) = Make("7", high: false);
        Assert.True((await ne.ApplyAsync(n, Tweak.On)).Success);
        Assert.Null(ne.ConfirmationFor(n, RestoreTarget.Previous));
        Assert.True((await ne.RestoreAsync(n, RestoreTarget.Previous)).Success);
        Assert.Equal("7", ns.Value);
    }

    [Fact]
    public async Task UndoingToARiskyOptionNeedsConfirmation()
    {
        var (t, s, e) = Make("0");
        Assert.True((await e.ApplyAsync(t, Tweak.On)).Success);
        var change = e.History.Load().Last();
        Assert.NotNull(TweakEngine.ConfirmationFor(t, change));

        Assert.False((await e.UndoAsync(t, change)).Success);
        Assert.Equal("1", s.Value);
        Assert.True((await e.UndoAsync(t, change, confirmed: true)).Success);
        Assert.Equal("0", s.Value);
    }

    [Fact]
    public void TheElevatedSideRefusesAnUnconfirmedRiskyOption()
    {
        // "login-screen-command-prompt" on = Utilman -> cmd (High). Validation only: nothing runs.
        Assert.Throws<InvalidOperationException>(() => new ElevatedJob { TweakId = "login-screen-command-prompt", Option = "on" }.Validate());
        new ElevatedJob { TweakId = "login-screen-command-prompt", Option = "on", Confirmed = true }.Validate();
        new ElevatedJob { TweakId = "login-screen-command-prompt", Option = "off" }.Validate(); // the protective option needs none
    }
}

public class HighRiskServicesTests
{
    [Fact]
    public void ServicesOfAHighRiskEntryAreFlaggedForRestore_OthersAreNot()
    {
        Assert.NotEmpty(TweakEngine.HighRiskNotesForServices(["wuauserv"]));              // Windows Update
        Assert.NotEmpty(TweakEngine.HighRiskNotesForServices(["BFE", "Spooler"]));        // the firewall's service among others
        Assert.NotEmpty(TweakEngine.HighRiskNotesForServices(["WUAUSERV"]));              // names are case-insensitive
        Assert.Empty(TweakEngine.HighRiskNotesForServices(["Spooler", "Fax"]));
        Assert.Empty(TweakEngine.HighRiskNotesForServices([]));
    }
}
