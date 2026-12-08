using KosToolbox.Core.KosState;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>After a Windows update: what counts as an update, how the differences are grouped, and the read-only health check's verdicts.</summary>
public sealed class KosUpdateReportTests
{
    static KosWindowsBuild Win(string ubr, params string[]? updates) => new() { Build = "26200", Ubr = ubr, Updates = updates?.ToList() };

    [Theory]
    [InlineData("Package_for_RollupFix~31bf3856ad364e35~amd64~~26100.9974.1.23", "RollupFix 26100.9974.1.23")]
    [InlineData("Package_for_KB5054156~31bf3856ad364e35~amd64~~26100.6717.1.4", "KB5054156 26100.6717.1.4")]
    [InlineData("Package_for_DotNetRollup_481~31bf3856ad364e35~amd64~~10.0.9363.1", "DotNetRollup_481 10.0.9363.1")]
    [InlineData("Package_for_ServicingStack_9971~31bf3856ad364e35~amd64~~26100.9971.1.11", "ServicingStack_9971 26100.9971.1.11")]
    [InlineData("Microsoft-Windows-Client-LanguagePack-Package~31bf3856ad364e35~amd64~en-US~10.0.26100.1", null)]
    [InlineData("Package_for_RollupFix~31bf3856ad364e35~amd64~~26100.9974.1.23~extra", null)]
    public void OnlyTopLevelServicingPackagesAreRead(string package, string? expected) => Assert.Equal(expected, KosUpdates.ShortName(package));

    [Fact]
    public void AnUpdateIsANewBuildOrANewPackage()
    {
        Assert.Null(KosUpdates.Since(Win("1", "A"), Win("1", "A")));
        Assert.Null(KosUpdates.Since(null, Win("2", "A")));                                  // nothing to compare with
        Assert.Null(KosUpdates.Since(Win("1", "A", "B"), Win("1", "A")));                    // a package that went away isn't an update

        var ubr = KosUpdates.Since(Win("1", "A"), Win("2", "A"));
        Assert.Equal(("26200.1", "26200.2"), (ubr!.From, ubr.To));
        Assert.Empty(ubr.NewUpdates);

        // a servicing stack or .NET update leaves the build as it was
        var same = KosUpdates.Since(Win("1", "A"), Win("1", "A", "ServicingStack_2 26100.2"));
        Assert.Equal(new[] { "ServicingStack_2 26100.2" }, same!.NewUpdates);

        // a reference written before the packages were recorded compares the build only
        Assert.Null(KosUpdates.Since(Win("1", null), Win("1", "A")));
    }

    static KosItem Item(string id, KosSection s = KosSection.Outside, KosArea a = KosArea.Settings, string path = "p", string? notFixable = null) =>
        new(id, s, a, "T " + id, path, "kos", "now", "") { NotFixable = notFixable };

    [Fact]
    public void TheReportListsExactlyWhatChangedOutsideTheToolbox_Grouped()
    {
        var items = new[]
        {
            Item("tweak:mine") with { Option = "on" },                                        // a setting the user applied
            Item("tweak:left", KosSection.Toolbox),                                           // still as the toolbox left it
            Item("e:3", a: KosArea.Services),                                                 // wuauserv's start type
            Item("tweak:hvci"),
            Item("tweak:variable-refresh-rate"),
            Item("e:9", a: KosArea.Registry, path: @"HKCU\Software\Microsoft\DirectX\UserGpuPreferences"),
            Item("tweak:start-menu", notFixable: Txt.StartMenuHostBoth),                      // Windows Start next to its .old
            Item("x:1", a: KosArea.Defender, notFixable: Txt.KosDefenderSafeMode),           // Defender back
            Item("tweak:defender", a: KosArea.Defender),
            Item("e:5", a: KosArea.Registry),                                                 // anything else: counted
            Item("s:1|v", KosSection.Other, KosArea.Registry),                                // since the last good state: not the update's
        };
        var report = new KosReport(items, 100, 0, new KosReference(KosReferenceKind.LastGood, new KosSnapshot { Windows = Win("1", "A") }), null,
            new KosSnapshot { Windows = Win("2", "A", "B") }, new KosSnapshot());

        var r = KosUpdateReport.From(report)!;

        Assert.Equal(new[] { "B" }, r.Since.NewUpdates);
        Assert.Equal(new[]
        {
            (KosUndoneKind.Tweaks, "tweak:mine"), (KosUndoneKind.Services, "e:3"), (KosUndoneKind.Hvci, "tweak:hvci"),
            (KosUndoneKind.RefreshRate, "tweak:variable-refresh-rate"), (KosUndoneKind.RefreshRate, "e:9"),
            (KosUndoneKind.KosStart, "tweak:start-menu"), (KosUndoneKind.Defender, "x:1"), (KosUndoneKind.Defender, "tweak:defender"),
        }, r.Rows.Select(x => (x.Kind, x.Item.Id)));
        Assert.Equal(1, r.Other);
        Assert.Equal("on", r.Rows[0].Item.Option);                 // reapplied at the user's option
        Assert.Equal(Txt.StartMenuHostBoth, r.Rows[5].Item.NotFixable);

        // no update since the reference: no report
        Assert.Null(KosUpdateReport.From(report with { MachineNow = new KosSnapshot { Windows = Win("1", "A") } }));
    }

    [Fact]
    public void OnlyAnOptionTheToolboxAppliedAndReadBackIsTheUsersChoice()
    {
        Assert.Equal("on", KosCheck.UserChoice(new HistoryEntry { TweakId = "t", Option = "on", After = "on" }));
        Assert.Null(KosCheck.UserChoice(new HistoryEntry { TweakId = "t", Option = null, After = "on" }));   // a restore
        Assert.Null(KosCheck.UserChoice(new HistoryEntry { TweakId = "t", Option = "on", After = null }));   // partly applied
        Assert.Null(KosCheck.UserChoice(new HistoryEntry { TweakId = "t", Option = "on", After = "off" }));
        Assert.Null(KosCheck.UserChoice(null));
    }

    static HealthReader Reader(Dictionary<string, int?> start, bool? store = true, bool? appInstaller = true, bool alias = true, string? wu = "on") => new(
        n => start.TryGetValue(n, out var v) ? v : 3, _ => false,
        f => f == WindowsHealth.StoreFamily ? store : appInstaller, () => alias, () => wu,
        n => n == "wuauserv" ? 3 : 2, n => n == "wuauserv" ? 4 : 2);

    [Fact]
    public void HealthOnAKosInstall_TheServicesWindowsUpdateTurnedOffSaySo()
    {
        var rows = WindowsHealth.Evaluate(Reader(new() { ["wuauserv"] = 4, ["bits"] = 4, ["UsoSvc"] = 4, ["dosvc"] = 4 }, wu: "off"));
        var wuauserv = rows.Single(r => r.Name == "wuauserv");
        Assert.False(wuauserv.Ok);
        Assert.Equal(Txt.HealthOffByWindowsUpdate("off"), wuauserv.Reason);
        Assert.Equal(("Manual", "Disabled", "Disabled, stopped"), (wuauserv.Before, wuauserv.After, wuauserv.Now));
        Assert.True(rows.Single(r => r.Name == "CryptSvc").Ok);
        Assert.True(rows.Single(r => r.Name == Txt.HealthStore).Ok);
        Assert.True(rows.Single(r => r.Name == Txt.HealthWinget).Ok);
    }

    [Fact]
    public void HealthProblems_EachWithItsReason()
    {
        var rows = WindowsHealth.Evaluate(Reader(new() { ["CryptSvc"] = 4, ["ClipSVC"] = null, ["wuauserv"] = 4 }, store: false, appInstaller: null, wu: "on"));
        Assert.Equal(Txt.HealthServiceDisabled, rows.Single(r => r.Name == "CryptSvc").Reason);
        Assert.Equal(Txt.HealthServiceDisabled, rows.Single(r => r.Name == "wuauserv").Reason); // Windows Update is On: disabled anyway is a problem
        var clip = rows.Single(r => r.Name == "ClipSVC");
        Assert.Equal((false, Txt.HealthServiceMissing, Txt.HealthNotInstalled), (clip.Ok, clip.Reason, clip.Now));
        Assert.Equal((false, Txt.HealthStoreMissing), rows.Single(r => r.Name == Txt.HealthStore) is var s ? (s.Ok, s.Reason) : default);
        Assert.Equal((false, Txt.HealthUnreadable), rows.Single(r => r.Name == Txt.HealthWinget) is var w ? (w.Ok, w.Reason) : default);
        Assert.Equal(new[] { "wuauserv", "bits", "UsoSvc", "dosvc", "CryptSvc", "ClipSVC", "InstallService", Txt.HealthStore, Txt.HealthWinget },
            rows.Select(r => r.Name));
    }

    [Fact]
    public void WingetNeedsBothAppInstallerAndItsAlias()
    {
        Assert.Equal(Txt.HealthWingetAliasMissing, WindowsHealth.Evaluate(Reader(new(), alias: false)).Last().Reason);
        Assert.Equal(Txt.HealthAppInstallerMissing, WindowsHealth.Evaluate(Reader(new(), appInstaller: false)).Last().Reason);
        Assert.Equal(Txt.HealthNotRecorded, WindowsHealth.Evaluate(Reader(new())).Last().Before); // the setup didn't record packages
    }
}
