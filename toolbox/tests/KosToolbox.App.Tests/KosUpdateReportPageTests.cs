using System.IO;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The KOS state page after a Windows update: the report lists what differs outside the toolbox, grouped, and each row's Reapply goes
/// through the page's own apply (the catalog entry at the user's option or the KOS one, a raw item through KosStateFix). Fakes only.
/// </summary>
[Collection("AppPaths.DataRoot")]
public sealed class KosUpdateReportPageTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-apptests-" + Guid.NewGuid().ToString("N"));
    readonly List<(string Message, ToastKind Kind)> _toasts = new();

    public KosUpdateReportPageTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = _dir;
        Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    List<(string Message, ToastKind Kind)> Toasted() { lock (_toasts) return _toasts.ToList(); }

    sealed class Never : IRiskConfirmer { public bool Confirm(string title, string consequence, string applyText) => throw new InvalidOperationException("no question expected"); }

    static Tweak Plain()
    {
        var t = Tweak.Toggle("test-" + Guid.NewGuid().ToString("N"), "Test setting", "A test entry.", "Windows");
        t.Add(new RegistrySetting(Hive.CurrentUser, @"Software\KosAppTests\" + Guid.NewGuid().ToString("N"), "Value", RegistryValueKind.DWord),
            (Tweak.On, Target.Set("1")), (Tweak.Off, Target.Set("0")));
        t.KosDefault = Tweak.Off;
        return t;
    }

    static KosSnapshot At(string ubr, params string[] updates) =>
        new() { Windows = new KosWindowsBuild { Build = "26200", Ubr = ubr, Updates = updates.ToList() } };

    static KosReport Report(KosSnapshot before, KosSnapshot now, params KosItem[] items) =>
        new(items, 10, 0, new KosReference(KosReferenceKind.LastGood, before), null, now, new KosSnapshot());

    static async Task WaitUntil(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) await Task.Delay(25);
        Assert.True(done());
    }

    [Fact]
    public async Task AfterAnUpdateEachRowReappliesThroughThePage_TheUsersOptionNotTheKosOne()
    {
        var t = Plain();
        var engine = new List<string>();
        var raw = new List<string>();
        var card = new TweakViewModel(t, new Never(), (tw, option, ct, started, confirmed) =>
        {
            engine.Add($"{tw.Id}={option}");
            return Task.FromResult(new OperationResult(true, "applied (fake)", default!));
        });
        var page = new KosStatePageViewModel([card])
        {
            DefenderConfirmer = new Never(),
            RawApplier = ids => { raw.AddRange(ids); return Task.CompletedTask; },
            Recheck = () => Task.FromResult<KosReport?>(Report(At("1"), At("2"))),
        };
        // the user chose On in the toolbox (the KOS default is Off); the update put it back to Off
        var mine = new KosItem("tweak:" + t.Id, KosSection.Outside, KosArea.Settings, t.Name, "p", "On", "Off", "") { Option = Tweak.On };
        var service = new KosItem("e:7", KosSection.Outside, KosArea.Services, "wuauserv", "p", "Disabled", "Manual", "");
        var left = new KosItem("tweak:other", KosSection.Toolbox, KosArea.Settings, "Left", "p", "a", "b", "");
        page.Show(Report(At("1", "RollupFix 26100.1"), At("2", "RollupFix 26100.1", "RollupFix 26100.2"), mine, service, left));

        Assert.True(page.ShowUpdate);
        Assert.Equal(new[] { "tweak:" + t.Id, "e:7" }, page.UndoneRows.Select(r => r.Row.Item.Id)); // the toolbox's own choice isn't listed
        Assert.Contains("RollupFix 26100.2", page.UpdateTitle);

        page.UndoneRows[0].ReapplyCommand.Execute(null);
        await WaitUntil(() => Toasted().Any(x => x.Message == Txt.KosApplied(1, 1)));
        Assert.Equal(new[] { $"{t.Id}={Tweak.On}" }, engine);
        Assert.Empty(raw);

        lock (_toasts) _toasts.Clear();
        page.UndoneRows[1].ReapplyCommand.Execute(null);
        await WaitUntil(() => Toasted().Any(x => x.Message == Txt.KosApplied(1, 1)));
        Assert.Equal(new[] { "e:7" }, raw);
        Assert.Single(engine);
    }

    [Fact]
    public void WithoutAnUpdateSinceTheReferenceThereIsNoReport()
    {
        var page = new KosStatePageViewModel([]);
        page.Show(Report(At("2", "RollupFix 26100.2"), At("2", "RollupFix 26100.2"),
            new KosItem("e:1", KosSection.Outside, KosArea.Services, "x", "p", "a", "b", "")));
        Assert.False(page.ShowUpdate);
        Assert.Empty(page.UndoneRows);
    }

    [Fact]
    public async Task TheHealthCheckShowsTheReadersVerdicts()
    {
        var page = new KosStatePageViewModel([])
        {
            HealthReaderFactory = () => new HealthReader(_ => 3, _ => false, _ => true, () => false, () => "on", null, null),
        };
        await page.RunHealthAsync();
        Assert.Equal(Txt.HealthStatus(false, Txt.HealthWingetAliasMissing), page.HealthRows.Last().Status);
        Assert.All(page.HealthRows.SkipLast(1), r => Assert.Equal(Txt.HealthOk, r.Status));
    }

    [Fact]
    public void WhatIsCheckedWaitsOnThePendingBar_DiscardUnchecksIt_ApplyPutsItBack()
    {
        var applied = new List<string>();
        var page = new KosStatePageViewModel([])
        {
            Applier = items => { applied.AddRange(items.Select(i => i.Id)); return Task.CompletedTask; },
            HealthReaderFactory = () => new HealthReader(_ => 3, _ => false, _ => true, () => false, () => "on", null, null),
        };
        Assert.Null(page.IsClean);                                                   // not checked yet: the verdict has no color
        page.Show(Report(At("1"), At("1"),
            new KosItem("e:1", KosSection.Outside, KosArea.Services, "a", "p", "x", "y", ""),
            new KosItem("e:2", KosSection.Outside, KosArea.Settings, "b", "p", "x", "y", "")));
        Assert.False(page.IsClean);
        Assert.Equal([false, false], page.Groups.Select(g => g.IsExpanded));         // the list by kind starts closed
        Assert.Equal(2, page.PendingBar!.Count);                                      // what changed outside the toolbox comes checked, as before

        page.Groups[0].Rows[0].IsChecked = false;
        Assert.Equal((1, Txt.KosCheckedCount(1), Txt.KosApplyChecked, Txt.KosApplyNoteShort),
            (page.PendingBar.Count, page.PendingBar.Text, page.PendingBar.ApplyText, page.PendingBar.Note));
        page.Groups[0].IsChecked = true;                                             // a kind's box checks its rows
        Assert.Equal(2, page.PendingBar.Count);
        page.SelectTabCommand.Execute("repair");                                     // Repair Windows applies nothing: no bar there
        Assert.False(page.PendingBar.IsVisible);
        page.SelectTabCommand.Execute("check");
        Assert.Equal(2, page.PendingBar.Count);
        page.PendingBar.DiscardCommand.Execute(null);
        Assert.False(page.PendingBar.IsVisible);
        Assert.All(page.Groups.SelectMany(g => g.Rows), r => Assert.False(r.IsChecked));
        Assert.Empty(applied);

        page.Groups[0].Rows[0].IsChecked = true;
        page.PendingBar.ApplyCommand.Execute(null);
        Assert.Equal([page.Groups[0].Rows[0].Item.Id], applied);

        page.FilterSectionCommand.Execute(KosSection.Outside);                       // a tile's filter opens what it finds
        Assert.Equal([true, true], page.Groups.Select(g => g.IsExpanded));
        page.Show(Report(At("1"), At("1")));
        Assert.True(page.IsClean);
        Assert.False(page.PendingBar.IsVisible);                                      // a new check: nothing is checked
    }
}
