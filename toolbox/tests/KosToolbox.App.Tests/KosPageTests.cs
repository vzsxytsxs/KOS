using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Profiles;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using KosToolbox.ViewModels;
using KosToolbox.Views;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The KOS page: no setting was lost or doubled when they left Tweaks, what was saved before the move still names them, a click applies with
/// Undo, and what depends on something off can't be used. The rows that apply write values of their own under HKCU\Software\KosAppTests.
/// </summary>
[Collection("AppPaths.DataRoot")]
public sealed class KosPageTests : IDisposable
{
    const string Root = @"Software\KosAppTests";
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-apptests-" + Guid.NewGuid().ToString("N"));
    readonly string _key = Root + @"\" + Guid.NewGuid().ToString("N");
    readonly List<(string Text, ToastKind Kind)> _toasts = [];

    public KosPageTests()
    {
        Directory.CreateDirectory(_dir);
        AppPaths.DataRoot = _dir;
        Toasts.Observer = (text, kind) => _toasts.Add((text, kind));
    }

    public void Dispose()
    {
        Toasts.Observer = null;
        Toasts.ActionObserver = null;
        AppPaths.DataRoot = TestSandbox.DataRoot;
        Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    /// <summary>What left Tweaks, by the tab it went to.</summary>
    static readonly Dictionary<string, string[]> Moved = new()
    {
        ["Start menu"] = ["start-menu", "kos-start-layout", "kos-start-animations", "kos-start-frames", "kos-start-cpu-drawing"],
        ["Taskbar"] = ["transparent-taskbar", "taskbar-tint", "taskbar-buttons", "kos-bar", "kos-bar-now-playing", "kos-bar-cpu", "kos-bar-memory", "kos-bar-gpu", "kos-bar-temperatures", "kos-bar-batteries", "kos-bar-all-monitors", "kos-bar-backdrop", "kos-bar-cpu-drawing"],
        ["Panels"] = ["kos-start-panel", "kos-start-clock", "kos-quiet-gamemode", "kos-app-notices"],
        ["Dark mode"] = ["dark-windows", "dark-file-dialogs"],
        ["Explorer"] = ["no-blank-folders", "menu-icons"],
        ["Couch mode"] = ["kos-couch", "kos-couch-hold", "kos-couch-combo", "kos-couch-open-sound", "kos-couch-capture", "kos-couch-dim", "kos-couch-tv-start", "kos-couch-tv-hdr"],
        ["KOS apps"] = ["task-manager"],
    };

    static string Baseline(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "toolbox", "KosToolbox.sln"))) dir = dir.Parent;
        return Path.Combine(dir.FullName, "toolbox", "tests", "KosToolbox.App.Tests", "Baseline", file);
    }

    static KosPageViewModel RealPage(IReadOnlyList<(string, KosRow)>? extra = null) =>
        new(KosCatalog.Tweaks.Where(t => t.Page == Pages.Kos).Select(t => (ICatalogItem)new TweakViewModel(t, null, (_, _, _, _, _) => throw new InvalidOperationException("nothing is applied here"))).ToList(),
            [], extra ?? [], t => new KosOption(t, _ => null, (_, _) => throw new InvalidOperationException("nothing is undone here")));

    static IEnumerable<KosOption> Options(KosTabViewModel tab) => tab.Blocks.SelectMany(b => b switch
    {
        KosRows r => r.Rows.OfType<KosOption>(),
        KosCards c => [c.Option],
        KosFigures f => f.Items.Select(i => i.Option),
        _ => [],
    });

    static IEnumerable<KosTabViewModel> Tabs(KosPageViewModel page) => page.Tabs.Cast<KosTabViewModel>();

    // ---------- the move ----------

    [Fact]
    public void EverySettingTweaksHadBefore_IsOnTweaksOrOnTheKosPage_Once()
    {
        var before = File.ReadAllLines(Baseline("tweaks-page-2026-12-31.txt")).Where(l => l.Length > 0).ToList();
        Assert.Equal(152, before.Count);
        var now = KosCatalog.Tweaks.Where(t => t.Page is Pages.Windows or Pages.Kos).ToList();
        foreach (var id in before) Assert.True(now.Count(t => t.Id == id) == 1, $"{id}: {now.Count(t => t.Id == id)} times");
        foreach (var (tab, ids) in Moved)
            foreach (var id in ids)
                Assert.Equal((Pages.Kos, tab), (now.Single(t => t.Id == id).Page, now.Single(t => t.Id == id).Tab));
        // what stayed is Windows' own
        Assert.Empty(before.Except(Moved.Values.SelectMany(i => i)).Where(id => now.Single(t => t.Id == id).Page != Pages.Windows));
    }

    [Fact]
    public void EachSettingOfTheKosPage_ShowsOnce_OnItsTab_AndATabWithNothingIsNotShown()
    {
        var page = RealPage();
        Assert.Equal(["Start menu", "Taskbar", "Panels", "Dark mode", "Explorer", "Couch mode", "KOS apps"], Tabs(page).Select(t => t.Key)); // no Theme, Search or Shortcuts yet
        foreach (var tab in Tabs(page))
        {
            var catalog = KosCatalog.Tweaks.Where(t => t.Page == Pages.Kos && t.Tab == tab.Key).Select(t => t.Id);
            Assert.Equal(catalog.Order(), Options(tab).Select(o => o.Id).Order());
        }
    }

    [Fact]
    public void TheCommandLineAndKosStart_OpenTheNewPlace()
    {
        var page = RealPage();
        foreach (var (key, ids) in Moved)
            foreach (var id in ids)
            {
                var (found, tab) = MainViewModel.Target([page], ["--item", id]);
                Assert.Same(page, found);
                Assert.Equal(key, ((KosTabViewModel)tab!).Key);
            }
        Assert.Same(page, MainViewModel.Target([page], ["--page", "kos"]).Page);
    }

    /// <summary>History, backup and profile as the Toolbox wrote them before the move: they name ids, not places.</summary>
    [Fact]
    public void WhatWasSavedBeforeTheMove_StillFindsTheSettings()
    {
        File.Copy(Baseline("before-kos-page-history.json"), AppPaths.History);
        File.Copy(Baseline("before-kos-page-backups.json"), AppPaths.Backups);
        var all = new ChangeHistory().Load();
        var moved = Moved.Values.SelectMany(i => i).ToHashSet();
        Assert.Equal(5, all.Count);
        foreach (var e in all)
        {
            Assert.Contains(e.TweakId, moved);
            var row = new HistoryRowViewModel(e, ChangeHistory.IsLatest(all, e), _ => Task.CompletedTask);
            Assert.True(row.CanUndo);
            Assert.NotEqual(e.TweakId, row.Name);      // found in the catalog: its name, not its id
            var tweak = KosCatalog.Find(e.TweakId)!;
            Assert.EndsWith("→ " + tweak.Options.Single(o => o.Key == e.Option).Label, row.Change);
            // undo works while the setting still reads as the change left it
            Assert.True(TweakEngine.StillAsLeft(tweak, e, new TweakState(TweakStatus.Matched, e.After, null)));
            Assert.All(e.Before.Values.Keys, k => Assert.Contains(tweak.Specs, s => s.Setting.Key == k));
        }
        Assert.Equal("blur", new BackupStore().Get("transparent-taskbar")!.Previous!.Option);

        var profile = ProfileFile.Read(File.ReadAllBytes(Baseline("before-kos-page.kosprofile")));
        var plan = ProfilePlans.Tweaks(profile.Tweaks, KosCatalog.Find, t => new TweakState(TweakStatus.NotConfigured, null, null));
        Assert.Empty(plan.Skipped);
        Assert.Equal(moved.Order(), plan.Changes.Select(c => c.Tweak.Id).Order());
    }

    /// <summary>The KOS state check and "Apply KOS defaults" go by the entry's KOS value, which the move must not lose.</summary>
    [Fact]
    public void TheKosDefaultsCameAlong()
    {
        var with = KosCatalog.Tweaks.Where(t => t.Page == Pages.Kos && t.KosDefault is not null).Select(t => $"{t.Id}={t.KosDefault}").Order();
        Assert.Equal(new[]
        {
            "dark-file-dialogs=off", "dark-windows=off", "kos-app-notices=off", "kos-quiet-gamemode=on", "kos-start-animations=kos", "kos-start-clock=separate", "kos-start-cpu-drawing=off", "kos-start-frames=monitor",
            "kos-start-layout=B5c", "kos-start-panel=columns", "menu-icons=off", "no-blank-folders=off", "start-menu=kosstart", "taskbar-buttons=windows", "taskbar-tint=none", "transparent-taskbar=off",
        }.Order(), with);
        Assert.True(RealPage().HasKosDefaults);
    }

    // ---------- a click ----------

    /// <summary>A setting of the page that writes its own value; <paramref name="applied"/> counts the writes.</summary>
    TweakViewModel Setting(string id, string tab, string[] options, Action? applied = null, bool fails = false, IRiskConfirmer? confirmer = null, string? risky = null)
    {
        var t = options.Length == 0 ? Tweak.Toggle(id, id, "A test entry.", Pages.Kos, tab, "G") : Tweak.Choice(id, id, "A test entry.", Pages.Kos, tab, "G", options.Select(o => (o, "the " + o)).ToArray());
        var setting = new RegistrySetting(Hive.CurrentUser, _key, id, RegistryValueKind.String);
        t.Add(setting, t.Options.Select((o, i) => (o.Key, i == 0 ? Target.Delete : Target.Set(o.Key))).ToArray());
        if (risky is not null) { t.Risk = TweakRisk.High; t.LessSecureOption = risky; t.RiskNote = "It is risky."; }
        return new TweakViewModel(t, confirmer, (tweak, option, _, _, _) =>
        {
            applied?.Invoke();
            if (fails) return Task.FromResult(new OperationResult(false, "It failed.", TweakState.ReadError("x")));
            Write(tweak, option);
            return Task.FromResult(new OperationResult(true, "Applied", TweakEvaluator.Evaluate(tweak)));
        });
    }

    void Write(Tweak tweak, string option)
    {
        using var k = Registry.CurrentUser.CreateSubKey(_key);
        if (option == tweak.Options[0].Key) k.DeleteValue(tweak.Id, throwOnMissingValue: false); else k.SetValue(tweak.Id, option);
    }

    sealed class Answers(bool yes) : IRiskConfirmer
    {
        public int Asked;
        public bool Confirm(string title, string message, string apply) { Asked++; return yes; }
    }

    [Fact]
    public async Task AClickAppliesAtOnce_AndUndoPutsBackWhatWasThere()
    {
        HistoryEntry? last = null;
        var undone = new List<HistoryEntry>();
        (string Text, Action Do)? button = null;
        Toasts.ActionObserver = (text, action) => button = (text, action);
        var t = Setting("kos-start-panel", "Panels", ["columns", "plain", "list"]);
        var o = new KosOption(t, _ => last, (tweak, e) => { undone.Add(e); Write(tweak, e.Before.Option!); return Task.FromResult<OperationResult?>(new(true, "Back", TweakEvaluator.Evaluate(tweak))); });
        await t.RefreshAsync();
        Assert.Equal("columns", o.Value);

        last = new HistoryEntry { TweakId = o.Id, Option = "list", After = "list", Before = new Snapshot { Option = "columns" } };
        await o.SelectAsync("list");
        Assert.Equal("list", o.Value);
        Assert.Equal((Txt.KosPageApplied(o.Name, "the list"), ToastKind.Success), Assert.Single(_toasts));

        await o.SelectAsync("list"); // already the one chosen
        Assert.Single(_toasts);

        Assert.Equal(Txt.HistoryUndo, button?.Text);
        button!.Value.Do(); // the notice's own button
        for (var i = 0; i < 100 && o.Value != "columns"; i++) await Task.Delay(20);
        Assert.Same(last, Assert.Single(undone));
        Assert.Equal("columns", o.Value); // read back, not assumed
    }

    /// <summary>A screen reader toggles the control without a click; while the change is applied the row stays usable, so the keyboard focus stays.</summary>
    [Fact]
    public async Task TheSwitchAppliesWhenItIsSet_AndIsNotTurnedOffMeanwhile()
    {
        var applied = 0;
        KosOption? o = null;
        bool? usable = null;
        var t = Setting("kos-x", "Panels", [], () => { applied++; usable = o!.CanChange; o.IsOn = true; });
        o = new KosOption(t, _ => null, (_, _) => throw new InvalidOperationException());
        await t.RefreshAsync();

        o.IsOn = false; // already off
        Assert.Equal(0, applied);
        o.IsOn = true;
        for (var i = 0; i < 100 && !o.IsOn; i++) await Task.Delay(20);

        Assert.True(o.IsOn);
        Assert.True(usable);
        Assert.Equal(1, applied); // a second click meanwhile does nothing
    }

    [Fact]
    public async Task ADeclinedOrFailedChange_AppliesNothing_AndTheSwitchGoesBack()
    {
        var applied = 0;
        var no = new Answers(false);
        var t = Setting("kos-x", "Panels", [], () => applied++, confirmer: no, risky: Tweak.On);
        var o = new KosOption(t, _ => null, (_, _) => throw new InvalidOperationException());
        await t.RefreshAsync();
        var told = 0;
        o.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(KosOption.IsOn)) told++; };
        await o.ToggleAsync();
        Assert.Equal((1, 0), (no.Asked, applied));
        Assert.False(o.IsOn);
        Assert.True(told > 0);  // the switch had flipped by itself
        Assert.Empty(_toasts);

        var bad = Setting("kos-y", "Panels", [], fails: true);
        var b = new KosOption(bad, _ => null, (_, _) => throw new InvalidOperationException());
        await bad.RefreshAsync();
        await b.ToggleAsync();
        Assert.Equal(ToastKind.Error, Assert.Single(_toasts).Kind);
        Assert.Contains("It failed.", _toasts[0].Text);
    }

    [Theory]
    [InlineData("start-menu", "windows", "kosstart", "kos-start-layout")]
    [InlineData("start-menu", "windows", "kosstart", "kos-app-notices")]
    [InlineData("transparent-taskbar", "off", "blur", "taskbar-tint")]
    [InlineData("kos-bar", "off", "on", "kos-bar-cpu")]
    [InlineData("dark-windows", "off", "on", "dark-file-dialogs")]
    [InlineData("dark-windows", "off", "modern", "dark-file-dialogs")] // a second way of being on
    [InlineData("kos-couch", "off", "controller", "kos-couch-dim")]
    public async Task WhatDependsOnSomethingOff_IsDimmedSaysWhy_AndCantBeChanged(string parent, string off, string on, string child)
    {
        var applied = 0;
        var p = Setting(parent, "Taskbar", [off, on]);
        var c = Setting(child, "Panels", ["a", "b"], () => applied++);
        KosOption Make(TweakViewModel t) => new(t, _ => null, (_, _) => throw new InvalidOperationException());
        var page = new KosPageViewModel([p, c], [], [], Make);
        var options = Tabs(page).SelectMany(Options).ToDictionary(o => o.Id);
        var row = options[child];

        Assert.False(row.IsBlocked); // nothing read yet: nothing known against it
        await page.RefreshAsync();
        Assert.True(row.IsBlocked);
        Assert.False(string.IsNullOrEmpty(row.Why));
        Assert.False(row.CanChange);
        await row.SelectAsync("b");
        Assert.Equal(0, applied);

        await options[parent].SelectAsync(on);
        Assert.False(row.IsBlocked);
        Assert.Null(row.Why);
        await row.SelectAsync("b");
        Assert.Equal(1, applied);
    }

    [Theory]
    [InlineData("KOS Bar: CPU load", "CPU load")]
    [InlineData("Modo sofá: segurar o botão do logo", "Segurar o botão do logo")]
    [InlineData("Taskbar tint (KOS Shell)", "Taskbar tint")]
    [InlineData("Não perturbe no modo jogo (avisos do KOS)", "Não perturbe no modo jogo")]
    [InlineData("KOS Start layout", "KOS Start layout")]
    public void ARowsNameLeavesOutWhatThePageSays(string catalog, string shown) => Assert.Equal(shown, KosOption.ShortName(catalog));

    // ---------- the pictures ----------

    static int Ink(KosScene scene, out byte[] pixels)
    {
        var d = new KosDrawing { Scene = scene, Corner = 11 };
        d.Measure(new Size(400, double.PositiveInfinity));
        d.Arrange(new Rect(d.DesiredSize));
        Assert.Equal(400 * scene.Height / scene.Width, d.DesiredSize.Height, 3); // as wide as it is given, as tall as it takes
        var b = new RenderTargetBitmap(400, (int)d.DesiredSize.Height, 96, 96, PixelFormats.Pbgra32);
        b.Render(d);
        var px = pixels = new byte[b.PixelWidth * b.PixelHeight * 4];
        b.CopyPixels(px, b.PixelWidth * 4, 0);
        return Enumerable.Range(0, px.Length / 4).Select(i => BitConverter.ToInt32(px, i * 4)).Distinct().Count();
    }

    /// <summary>Every option a picture shows changes the picture; an equal scene is the same one.</summary>
    [Fact]
    public void EachChoiceLooksDifferent() => LayoutSystemTests.OnSta(() =>
    {
        var bar = new TaskbarScene("on", "none", "windows", true, true, true, true, true, true, true, false);
        KosScene[][] sets =
        [
            [new StartScene("kosstart", "B5c", true), new StartScene("kosstart", "B1", true), new StartScene("kosstart", "B3", true), new StartScene("windows", "B5c", true), new StartScene("openshell", "B5c", true)],
            [new StartScene("kosstart", "B5c", false), new StartScene("kosstart", "B1", false), new StartScene("kosstart", "B3", false)],
            [bar, bar with { Style = "off" }, bar with { Style = "blur" }, bar with { Style = "acrylic" }, bar with { Tint = "light" }, bar with { Tint = "medium" }, bar with { Tint = "dark" }, bar with { Tint = "accent" }, bar with { Buttons = "white" },
                bar with { Bar = false }, bar with { Playing = false }, bar with { Cpu = false }, bar with { Memory = false }, bar with { Gpu = false }, bar with { Temperatures = false }, bar with { Batteries = false }, bar with { Backdrop = true }],
            [new TaskbarStyleScene("off", "none"), new TaskbarStyleScene("on", "none"), new TaskbarStyleScene("blur", "none"), new TaskbarStyleScene("acrylic", "none")],
            [new PanelScene("columns"), new PanelScene("plain"), new PanelScene("list")],
            [new ClockScene(false), new ClockScene(true)],
            [new DarkScene(false, false), new DarkScene(true, false), new DarkScene(true, false, true)], [new DarkScene(false, true), new DarkScene(true, true), new DarkScene(true, true, true)],
            [new FolderScene(false), new FolderScene(true)], [new ContextMenuScene(false), new ContextMenuScene(true)], [new CouchScene(false), new CouchScene(true)],
        ];
        foreach (var set in sets)
        {
            var seen = new List<string>();
            foreach (var scene in set)
            {
                Assert.True(Ink(scene, out var pixels) > 5, $"{scene} is almost empty");
                seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels)));
            }
            Assert.True(seen.Distinct().Count() == set.Length, $"{set[0].GetType().Name}: two choices look the same ({string.Join(", ", set.Where((_, i) => seen.Count(s => s == seen[i]) > 1))})");
        }
        Assert.Equal(bar, bar with { Style = "on" });
    });

    [Fact]
    public async Task APictureFollowsItsOptions_AndIsMadeOnlyWhenAsked()
    {
        var made = 0;
        var t = Setting("kos-couch", "Couch mode", ["off", "on"]);
        var o = new KosOption(t, _ => null, (_, _) => throw new InvalidOperationException());
        var picture = new KosPicture(() => { made++; return new CouchScene(o.Value == "on"); }, o);
        await t.RefreshAsync();
        await o.SelectAsync("on");
        Assert.Equal(0, made);                // no tab shows it: nothing is drawn
        var told = 0;
        picture.PropertyChanged += (_, _) => told++;
        Assert.Equal(new CouchScene(true), picture.Scene);
        await o.SelectAsync("off");
        Assert.True(told > 0);
        Assert.Equal(new CouchScene(false), picture.Scene);
    }

    // ---------- the rows that are not catalog entries ----------

    [Fact]
    public void ATabWithOnlySuchARow_Shows_AndThePageReadsItOnEveryVisit()
    {
        var value = 10.0;
        var row = new KosSliderRow("Size", null, 0, 100, 5, () => value, v => { value = v; return null; }, v => $"{v:0}");
        var page = RealPage([("Theme", row)]);
        Assert.Equal("Theme", Tabs(page).First().Key);
        Assert.Same(row, Assert.Single(Tabs(page).First().Blocks.OfType<KosRows>().Single().Rows));
        value = 40;
        row.Refresh();
        Assert.Equal((40.0, "40"), (row.Value, row.Text));
    }

    [Fact]
    public void ASliderWritesWhenLetGo_AndShowsWhatWasReadBack()
    {
        double value = 10; var writes = 0; string? problem = null;
        var row = new KosSliderRow("Size", null, 0, 100, 5, () => value, v => { writes++; if (problem is null) value = v; return problem; }, v => $"{v:0} %");
        row.Value = 50; row.Value = 60;
        Assert.Equal(0, writes);          // still held
        row.ReleaseCommand.Execute(null);
        row.ReleaseCommand.Execute(null); // let go again without a change
        Assert.Equal((1, 60.0), (writes, value));
        problem = "No.";
        row.Value = 80;
        row.ReleaseCommand.Execute(null);
        Assert.Equal((60.0, "No."), (row.Value, row.Error));
    }

    [Fact]
    public void AColorComesFromADotOrFromThePicker()
    {
        string? color = null; var writes = 0;
        var row = new KosColorRow("Color", null, [KosDot.Of("#FF0000", "Red"), KosDot.Of("#0000FF", "Blue")], () => color, c => { writes++; color = c; return null; });
        Assert.DoesNotContain(row.Dots, d => d.IsSelected);
        row.SelectCommand.Execute("#FF0000");
        Assert.Equal("#FF0000", color);
        Assert.Equal(["Red"], row.Dots.Where(d => d.IsSelected).Select(d => d.Label));
        row.Picker.HexText = "#0000ff";              // typed: shown, not written yet
        Assert.Equal("#FF0000", color);
        row.Picker.ReleaseCommand.Execute(null);
        Assert.Equal(("#0000FF", 2), (color, writes));
        row.Picker.ReleaseCommand.Execute(null);
        Assert.Equal(2, writes);                     // let go without a change
        row.Picker.HexText = "nope";
        row.Picker.ReleaseCommand.Execute(null);
        Assert.Equal("#0000FF", color);
    }

    [Fact]
    public void AListAddsAndRemoves_AndARefusedTextStaysInTheBox()
    {
        var items = new List<string> { "one" };
        var row = new KosListRow("List", null, "Add", () => items, t => { if (t == "bad") return "Not that."; items.Add(t); return null; }, t => { items.Remove(t); return null; });
        Assert.False(row.AddCommand.CanExecute(null));
        row.NewText = " two ";
        row.AddCommand.Execute(null);
        Assert.Equal(["one", "two"], row.Items);
        Assert.Equal("", row.NewText);
        row.NewText = "TWO";
        row.AddCommand.Execute(null);
        Assert.Equal((Txt.KosListHasIt, 2, "TWO"), (row.Error, row.Items.Count, row.NewText));
        row.NewText = "bad";
        row.AddCommand.Execute(null);
        Assert.Equal(("Not that.", "bad"), (row.Error, row.NewText));
        row.RemoveCommand.Execute("one");
        Assert.Equal(["two"], row.Items);
        Assert.Null(row.Error);
    }

    [Fact]
    public void AShortcutWaitsForAModifierAndAKey_EscGivesUp()
    {
        KosHotkey? saved = null;
        var row = new KosHotkeyRow("Keys", null, () => saved, k => { saved = k; return null; });
        Assert.Equal(Txt.KosNoShortcut, row.Text);
        Assert.False(row.Press(ModifierKeys.Control, Key.K)); // not waiting: the key goes on
        row.CaptureCommand.Execute(null);
        Assert.Equal(Txt.GcPressKeys, row.Text);
        Assert.True(row.Press(ModifierKeys.Control, Key.LeftCtrl));
        Assert.True(row.IsCapturing);
        Assert.True(row.Press(ModifierKeys.Control | ModifierKeys.Alt, Key.D1));
        Assert.Equal("Ctrl+Alt+1", row.Text);
        row.CaptureCommand.Execute(null);
        row.Press(ModifierKeys.None, Key.K);
        Assert.Equal((Txt.GcUseModifier, "Ctrl+Alt+1"), (row.Error, row.Text));
        row.CaptureCommand.Execute(null);
        row.Press(ModifierKeys.None, Key.Escape);
        Assert.Equal("Ctrl+Alt+1", row.Text);
        row.ClearCommand.Execute(null);
        Assert.Null(saved);
        Assert.Equal(Txt.KosNoShortcut, row.Text);
    }

    [Fact]
    public void TheNoticesButtonDoesItsActionOnce_AndClosesIt()
    {
        var done = 0;
        var toast = new ToastItem("Applied", ToastKind.Success, "Undo", () => done++);
        Toasts.Items.Add(toast);
        toast.ActionCommand.Execute(null);
        Assert.Equal(1, done);
        Assert.DoesNotContain(toast, Toasts.Items);
        Assert.Null(new ToastItem("Applied", ToastKind.Success).ActionText);
    }
}
