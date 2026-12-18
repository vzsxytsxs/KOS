using System.IO;
using KosToolbox.Core.Bios;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The BIOS page against a made-up read (<see cref="BiosPageViewModel.Show"/>): SCEWIN never runs. Apply is only pressed with a wrong
/// value, which stops before anything is written.
/// </summary>
[Collection("AppPaths.DataRoot")] // statics (the toasts' observer): one class at a time
public sealed class BiosPageTests : IDisposable
{
    readonly List<(string Message, ToastKind Kind)> _toasts = new();

    public BiosPageTests() => Toasts.Observer = (m, k) => { lock (_toasts) _toasts.Add((m, k)); };
    public void Dispose() => Toasts.Observer = null;

    static string List(string name, string token, string @default, string current) => string.Join("\r\n",
        $"Setup Question\t= {name}", "Help String\t= What it does.", $"Token\t={token}\t// Do NOT change this line", $"Offset\t={token}", "Width\t=01",
        $"BIOS Default\t={(@default == "00" ? "[00]Disabled" : "[01]Enabled")}",
        $"Options\t={(current == "00" ? "*" : "")}[00]Disabled\t// Move \"*\" to the desired Option", $"         {(current == "01" ? "*" : "")}[01]Enabled", "");

    /// <summary>Three lists and a number: C States (on, default on), Spread Spectrum (on, default off), Fast Boot (on, default on), Power Limit 1 (125, default 0).</summary>
    static BiosPageViewModel Page()
    {
        var script = NvramScript.Parse(string.Join("\r\n", "// AMISCE Utility. Ver 5.05.01.0002", "HIICrc32= 1A2B3C4D", "",
            List("C States", "01", "01", "01"), List("Spread Spectrum", "02", "00", "01"), List("Fast Boot", "03", "01", "01"),
            "Setup Question\t= Power Limit 1", "Help String\t= PL1 in watts", "Token\t=04\t// Do NOT change this line", "Offset\t=04", "Width\t=02",
            "BIOS Default\t=<0> ", "Value\t=<125>", ""));
        var q = script.Questions.ToDictionary(x => x.Name);
        var page = new BiosPageViewModel();
        Assert.Equal("none", page.HeadlineState);                 // nothing read: no dot
        page.Show(script, new DateTime(2026, 12, 10, 10, 0, 0), new BiosCpu("GenuineIntel", 6, 0xB7), new Dictionary<string, BiosRecommendation>
        {
            [q["C States"].Key] = new(q["C States"].Options[0].Value, "Disabled", null, Optional: false, NewerRyzen: false),
            [q["Spread Spectrum"].Key] = new(q["Spread Spectrum"].Options[0].Value, "Disabled", null, Optional: true, NewerRyzen: false),
            [q["Fast Boot"].Key] = new(q["Fast Boot"].Options[1].Value, "Enabled", null, Optional: false, NewerRyzen: false),
        });
        return page;
    }

    static string[] Shown(BiosPageViewModel page) => page.View.Cast<BiosSettingRow>().Select(r => r.Name).ToArray();

    [Fact]
    public void TheCardSaysHowManySettingsAreOffTheRecommendedValue_AndTheChipsCountWhatEachFilterShows()
    {
        var page = Page();
        Assert.Equal(Txt.BiosNotAtRecommended(1), page.Headline); // the optional one is left out, as the button leaves it
        Assert.Equal("warn", page.HeadlineState);
        Assert.Equal(new[] { "all", "notrecommended", "notdefault", "pending" }, page.Chips.Select(c => c.Key));
        Assert.Equal(new[] { 4, 2, 2, 0 }, page.Chips.Select(c => c.Count));
        Assert.Same(page.Chips[0], page.SelectedChip);

        page.SelectedChip = page.Chips[1];
        Assert.Equal(new[] { "C States", "Spread Spectrum" }, Shown(page));
        Assert.Equal("C States", page.View.Cast<BiosSettingRow>().First().ToString()); // what UI Automation reads for the list's row
        page.SelectedChip = page.Chips[2];                        // one filter at a time
        Assert.Equal(new[] { "Spread Spectrum", "Power Limit 1" }, Shown(page));
        Assert.False(page.OnlyNotRecommended);
        page.SelectedChip = page.Chips[0];
        Assert.Equal(4, Shown(page).Length);
    }

    [Fact]
    public void TheWindowsBarCountsWhatWaits_AMarkedValueIsNotInEffectYet_AWrongValueStopsApplyAndWaitsToo_DiscardEmptiesIt()
    {
        var page = Page();
        var bar = page.PendingBar!;
        Assert.False(bar.IsVisible);
        Assert.Equal(Txt.BiosApplyNote, bar.Note);

        page.RecommendedCommand.Execute(null);                    // marks C States; the optional one stays
        Assert.Equal(1, bar.Count);
        Assert.Equal(Txt.BiosPending(1, 0), bar.Text);
        Assert.Equal(1, page.Chips[3].Count);
        Assert.Equal(1, page.Chips[1].Count);                     // the marked row leaves "Not at recommended"...
        Assert.Equal(Txt.BiosNotAtRecommended(1), page.Headline); // ...but the BIOS itself is still off it until Apply
        page.SelectedChip = page.Chips[3];
        Assert.Equal(new[] { "C States" }, Shown(page));
        page.SelectedChip = page.Chips[0];

        var number = page.View.Cast<BiosSettingRow>().Single(r => r.IsNumber);
        number.Text = "12x";                                      // a wrong value waits too, and stops Apply
        Assert.True(number.HasError);
        Assert.Equal(2, bar.Count);
        Assert.Equal(Txt.BiosPending(1, 1), bar.Text);
        bar.ApplyCommand.Execute(null);
        lock (_toasts) Assert.Contains(_toasts, x => x.Message == Txt.FixValueFirst && x.Kind == ToastKind.Warning);
        Assert.False(page.IsBusy);

        var read = 0;                                             // the same sum, other words: the screen is told to read the text again
        bar.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(bar.Text)) read++; };
        number.Text = "120";
        Assert.False(number.HasError);
        Assert.True(read > 0);
        Assert.Equal(2, bar.Count);
        Assert.Equal(Txt.BiosPending(2, 0), bar.Text);

        bar.DiscardCommand.Execute(null);
        Assert.False(bar.IsVisible);
        Assert.Equal(new[] { 4, 2, 2, 0 }, page.Chips.Select(c => c.Count));
    }

    /// <summary>
    /// Phase 21 item 6: "Choose the file" shows only once the tools folder was looked at and has no SCEWIN; a cancelled dialog does nothing; a
    /// chosen, AMI-signed SCEWIN is copied into tools\SCEWIN and the page carries on (the button goes, Read BIOS can run). The signer and the owner
    /// are seams (test files have no AMI signature); nothing runs SCEWIN.
    /// </summary>
    [Fact]
    public async Task ChooseTheFileShowsOnlyWhenScewinIsMissing_AndThePageCarriesOnAfterTheCopy()
    {
        var theKos = KosToolbox.Core.Persistence.AppPaths.TheKosRoot;
        var (prepare, signer, owner) = (Scewin.PrepareFolder, Scewin.SignerOf, Scewin.OwnerProblemOf);
        var dir = Path.Combine(Path.GetTempPath(), "kos-bios-page-" + Guid.NewGuid().ToString("N"));
        try
        {
            KosToolbox.Core.Persistence.AppPaths.TheKosRoot = Path.Combine(dir, "TheKOS");
            Scewin.PrepareFolder = d => Directory.CreateDirectory(d);
            Scewin.SignerOf = _ => "American Megatrends International, LLC";
            Scewin.OwnerProblemOf = _ => null;
            var page = new BiosPageViewModel();
            Assert.False(page.ShowChooseScewin);                       // not looked at yet: no button flashing
            await page.RefreshAsync();
            Assert.True(page.ShowChooseScewin);
            Assert.True(page.ChooseScewinCommand.CanExecute(null));
            Assert.False(page.ReadCommand.CanExecute(null));

            await page.ImportScewinAsync(null);                        // dialog cancelled
            Assert.True(page.ShowChooseScewin);
            Assert.Empty(_toasts);

            if (!KosToolbox.Core.Execution.Elevation.IsAdmin) return;  // the copy runs as administrator (CI runs elevated; a standard user would get UAC)
            var from = Path.Combine(dir, "Board tools");
            Directory.CreateDirectory(from);
            foreach (var f in new[] { "SCEWIN_64.exe", "amifldrv64.sys", "amigendrv64.sys" }) File.WriteAllText(Path.Combine(from, f), f);
            await page.ImportScewinAsync(Path.Combine(from, "SCEWIN_64.exe"));
            Assert.Equal((Txt.ScewinCopied(Scewin.ImportFolder), ToastKind.Success), _toasts.Single());
            Assert.True(page.HasScewin);
            Assert.False(page.ShowChooseScewin);
            Assert.True(page.ReadCommand.CanExecute(null));            // the page carries on: Read BIOS is there now
        }
        finally
        {
            KosToolbox.Core.Persistence.AppPaths.TheKosRoot = theKos;
            (Scewin.PrepareFolder, Scewin.SignerOf, Scewin.OwnerProblemOf) = (prepare, signer, owner);
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { /* a temp folder left behind is harmless */ } catch (UnauthorizedAccessException) { /* same */ }
        }
    }
}
