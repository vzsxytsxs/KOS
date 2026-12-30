using System.IO;
using KosToolbox.Core.Bios;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using KosToolbox.Views;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// The question before VT-d or the IOMMU goes off, on the three ways to write (Recommended, a change by hand, a backup), and the page following
/// anti-cheat mode. The files are in a temp folder; what would run SCEWIN is replaced and only keeps the request.
/// </summary>
[Collection("AppPaths.DataRoot")] // AppPaths.TheKosRoot, AntiCheatCompat.OnOverride and the toasts' observer are replaced here
public sealed class BiosIommuTests : IDisposable
{
    readonly string _theKos = AppPaths.TheKosRoot, _dir = Path.Combine(Path.GetTempPath(), "kos-bios-iommu-" + Guid.NewGuid().ToString("N"));
    readonly List<BiosJob> _written = new();
    readonly List<IReadOnlyList<string>> _asked = new();
    readonly List<string> _toasts = new();
    bool _antiCheat;

    public BiosIommuTests()
    {
        AppPaths.TheKosRoot = Path.Combine(_dir, "TheKOS");
        AntiCheatCompat.OnOverride = () => _antiCheat;
        Toasts.Observer = (m, _) => { lock (_toasts) _toasts.Add(m); };
        Directory.CreateDirectory(Scewin.BackupFolder);
        File.WriteAllText(Scewin.CurrentFile, Nvram("0F", "01"));
    }

    public void Dispose()
    {
        AppPaths.TheKosRoot = _theKos;
        AntiCheatCompat.OnOverride = null;
        Toasts.Observer = null;
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* a temp folder left behind is harmless */ } catch (UnauthorizedAccessException) { /* same */ }
    }

    const string Vtd = "1/1/01", Eist = "2/2/01";

    static string Nvram(string vtd, string eist)
    {
        static string Q(string name, string token, string current) => string.Join("\r\n", $"Setup Question\t= {name}", "Help String\t= ", $"Token\t={token}\t// Do NOT change this line",
            $"Offset\t={token}", "Width\t=01", $"Options\t={(current == "00" ? "*" : "")}[00]Disabled\t// Move \"*\" to the desired Option",
            $"         {(current == "01" ? "*" : "")}[01]Enabled", $"         {(current == "0F" ? "*" : "")}[0F]Auto", "");
        return string.Join("\r\n", "// AMISCE Utility. Ver 5.05.01.0002", "HIICrc32= 1A2B3C4D", "", Q("VT-d", "1", vtd), Q("EIST", "2", eist));
    }

    async Task<BiosPageViewModel> Page(DialogChoice answer)
    {
        var page = new BiosPageViewModel
        {
            ReadCpu = () => new CpuType("GenuineIntel", 6, 0x9E, PCores: 6),
            AskIommuOff = names => { _asked.Add(names); return answer; },
            JobRunner = job => { _written.Add(job); return Task.FromResult<BiosResult?>(new BiosResult { Error = "not written: a test" }); },
        };
        await page.RefreshAsync();
        return page;
    }

    static BiosSettingRow Row(BiosPageViewModel page, string name) => page.View.Cast<BiosSettingRow>().Single(r => r.Name == name);

    /// <summary>Marks "VT-d off" and "EIST off" the given way and presses the button that writes.</summary>
    static async Task Write(BiosPageViewModel page, string way)
    {
        if (way == "backup")
        {
            for (var i = 0; i < 200 && page.DiffView.Count < 2; i++) await Task.Delay(25);
            page.CheckAllCommand.Execute(null);
            Assert.All(page.DiffView.Cast<BiosDiffRow>(), r => Assert.True(r.IsChecked));
            page.RestoreCommand.Execute(null);
        }
        else
        {
            if (way == "recommended") page.RecommendedCommand.Execute(null);
            else foreach (var name in new[] { "VT-d", "EIST" }) Row(page, name).SelectedChoice = Row(page, name).Choices.Single(c => c.Label == "Disabled");
            Assert.Equal("00", Row(page, "VT-d").Pending);
            page.ApplyCommand.Execute(null);
        }
        await Task.Delay(50);
    }

    [Theory]
    [InlineData("recommended", false)]
    [InlineData("hand", false)]
    [InlineData("hand", true)]
    [InlineData("backup", false)]
    [InlineData("backup", true)]
    public async Task EachWayToWriteAsksOnce_AndDoesWhatWasAnswered(string way, bool antiCheat)
    {
        _antiCheat = antiCheat;
        File.WriteAllText(Path.Combine(Scewin.BackupFolder, "BIOS.20261201-100000.txt"), Nvram("00", "00"));

        await Write(await Page(DialogChoice.Cancel), way);
        Assert.Equal(new[] { "VT-d" }, Assert.Single(_asked));
        Assert.Empty(_written);                                        // Cancel, Esc and closing the window: nothing at all

        await Write(await Page(DialogChoice.Primary), way);            // Keep them on: the rest is written
        Assert.Equal(Eist, Assert.Single(Assert.Single(_written).Changes).Key);
        Assert.False(_written[0].IommuOffConfirmed);

        await Write(await Page(DialogChoice.Secondary), way);          // Turn off anyway
        Assert.Equal(new[] { Vtd, Eist }, _written[1].Changes.Select(c => c.Key).Order());
        Assert.True(_written[1].IommuOffConfirmed);
        Assert.Equal(3, _asked.Count);
    }

    [Fact]
    public async Task KeepingTheOnlyChangeWritesNothing_AndItIsNoLongerPending()
    {
        var page = await Page(DialogChoice.Primary);
        var row = Row(page, "VT-d");
        row.SelectedChoice = row.Choices.Single(c => c.Label == "Disabled");
        page.ApplyCommand.Execute(null);
        await Task.Delay(50);
        Assert.Empty(_written);
        Assert.False(row.IsPending);
        lock (_toasts) Assert.Contains(Txt.BiosIommuKept, _toasts);
    }

    [Fact]
    public async Task NothingIsAskedWhenVtdIsOffAlreadyOrGoesOn()
    {
        File.WriteAllText(Scewin.CurrentFile, Nvram("00", "01"));
        var page = await Page(DialogChoice.Cancel);
        Row(page, "VT-d").SelectedChoice = Row(page, "VT-d").Choices.Single(c => c.Label == "Enabled");
        page.ApplyCommand.Execute(null);
        await Task.Delay(50);
        Assert.Empty(_asked);
        Assert.False(Assert.Single(_written).IommuOffConfirmed);
    }

    [Fact]
    public async Task ThePageFollowsAntiCheatMode_AndKeepsWhatIsPending()
    {
        var page = await Page(DialogChoice.Cancel);
        var (vtd, eist) = (Row(page, "VT-d"), Row(page, "EIST"));
        Assert.Equal("Disabled", vtd.Recommendation!.Label);
        Assert.Contains("Intel, no E-cores", page.RecommendedText);
        Assert.Contains(eist.Recommendation!.Why!, eist.Why);
        eist.UseRecommended();
        Assert.Equal(1, page.Chips[1].Count);

        _antiCheat = true;
        await page.RefreshAsync();                                     // every visit to the page
        Assert.Same(vtd, Row(page, "VT-d"));
        Assert.Equal("Auto", vtd.Recommendation!.Label);
        Assert.Equal(0, page.Chips[1].Count);                          // Auto is in effect
        Assert.True(eist.IsPending);
    }

    [Fact]
    public void TheQuestionNamesTheSettingsAndTheInstalledAntiCheats()
    {
        var text = Txt.BiosIommuMessage(["VT-d", "IGD VTD Enable"], [AntiCheats.Faceit]);
        foreach (var part in new[] { "VT-d", "IGD VTD Enable", "DMA", AntiCheats.Faceit }) Assert.Contains(part, text);
        Assert.DoesNotContain("Installed", Txt.BiosIommuMessage(["VT-d"], []));
    }
}
