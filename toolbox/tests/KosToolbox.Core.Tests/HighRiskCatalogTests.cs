using KosToolbox.Core.Catalog;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The catalog's risk levels: which entries are High, and what each one asks before it applies its risky option.</summary>
public class HighRiskCatalogTests
{
    // The CLAUDE.md list: VBS and memory integrity, Windows Firewall <-> KOS Firewall, Windows Update off or paused, Utilman -> cmd,
    // CFG, mitigations, DEP. (The Defender entry arrives with the Defender work and must be High too.)
    static readonly string[] Expected =
    [
        "vbs", "hvci", "firewall", "windows-update", "login-screen-command-prompt", "cfg", "process-mitigations", "spectre-meltdown", "dep",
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
    [InlineData("windows-update", "off", true)]
    [InlineData("windows-update", "on", false)]
    [InlineData("windows-update", "manual", false)]
    [InlineData("firewall", "kos", true)]
    [InlineData("firewall", "off", true)]
    [InlineData("firewall", "on", false)]
    [InlineData("login-screen-command-prompt", "on", true)]
    [InlineData("login-screen-command-prompt", "off", false)]
    [InlineData("hvci", "off", true)]
    [InlineData("hvci", "on", false)]
    public void OnlyTheRiskyOptionAsksForConfirmation(string id, string option, bool asks)
    {
        var t = KosCatalog.Tweaks.Single(x => x.Id == id);
        Assert.Contains(t.Options, o => o.Key == option);
        Assert.Equal(asks, t.ConfirmationFor(option) is not null);
    }

    [Fact]
    public void ANormalEntryNeverAsks()
    {
        foreach (var t in KosCatalog.Tweaks.Where(x => x.Risk == TweakRisk.Normal))
            Assert.All(t.Options, o => Assert.Null(t.ConfirmationFor(o.Key)));
    }
}
