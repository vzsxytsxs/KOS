using KosToolbox.Core.Gpu;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>Home reads the GPU figures only its GPU detail shows (PCIe throughput, throttle reasons) only while that row is selected (Phase 17b, A1).</summary>
public class HomeGpuDetailTests
{
    [Fact]
    public void OnlyTheGpuRowAsksForTheDetailFigures()
    {
        Assert.True(HomeViewModel.WantsGpuDetail(new MonitorCard("gpu", "GPU", "")));
        Assert.False(HomeViewModel.WantsGpuDetail(new MonitorCard("cpu", "CPU", "")));
        Assert.False(HomeViewModel.WantsGpuDetail(new MonitorCard("disk0", "Disk 0", "")));
        Assert.False(HomeViewModel.WantsGpuDetail(null));
        Assert.False(HomeViewModel.WantsGpuDetail("gpu")); // a system row, not the card
    }

    [Fact]
    public void ALightReadingNeverPutsDashesOverTheDetailsFigures()
    {
        var full = new GpuSensors { PcieTxKb = 2048, PcieRxKb = 1024, ThrottleReasons = 0x20 };
        var light = new GpuSensors(); // what a sample with the detail closed returns for those two
        var live = new InfoSection("Sensors");

        HomeViewModel.UpdateGpuLive(live, full, detail: true);
        Assert.Equal("↑2.0 ↓1.0 MB/s", Row(live, Txt.GpuBandwidth));
        Assert.Equal(Txt.Active, Row(live, Txt.GpuThermalSlowdown));

        HomeViewModel.UpdateGpuLive(live, light, detail: false);
        Assert.Equal("↑2.0 ↓1.0 MB/s", Row(live, Txt.GpuBandwidth)); // kept until the next full reading
        Assert.Equal(Txt.Active, Row(live, Txt.GpuThermalSlowdown));

        HomeViewModel.UpdateGpuLive(live, new GpuSensors { PcieTxKb = 0, PcieRxKb = 1024, ThrottleReasons = 0 }, detail: true);
        Assert.Equal("↑0.0 ↓1.0 MB/s", Row(live, Txt.GpuBandwidth));
        Assert.Equal(Txt.GpuInactive, Row(live, Txt.GpuThermalSlowdown));

        HomeViewModel.UpdateGpuLive(null, full, detail: true); // the detail was never opened: nothing to update
    }

    static string Row(InfoSection s, string label) => s.Rows.Single(r => r.Label == label).Value;

    /// <summary>HomeViewModel can't be built in a test (WPF's live data), so what Overview's clicks do, where System status is read and
    /// what the window hands Home are checked in the source, line by line.</summary>
    [Fact]
    public void OverviewsClicksOpenTheRightPlace_AndSystemStatusIsReadWhenTheHardwareTabOpens()
    {
        var pages = AntiCheatViewModelTests.Source("ViewModels", "Pages.cs");
        // a tile: that device first, then the Hardware tab; a cover: that game's page; the Gamemode card's link: Every game
        Assert.Contains("OpenHardwareCommand = new RelayCommand(p => { if (p is not null) Select(p); OpenHardware?.Invoke(); });", pages);
        Assert.Contains("OpenGameCommand = new RelayCommand(p => { if (p is GameTile t) OpenGame?.Invoke(t.Game.Id); });", pages);
        Assert.Contains("OpenGamesCommand = new RelayCommand(() => OpenGames?.Invoke());", pages);
        Assert.Contains("OpenEveryGameCommand = new RelayCommand(() => GamesPageViewModel.OpenEveryGame?.Invoke(\"performance\"));", pages);
        // the sentence follows the lines: both are raised whenever a line changes
        Assert.Contains("Raise(nameof(LookCount));", pages);
        Assert.Contains("Raise(nameof(StateTitle));", pages);

        // Home's own refresh (the page the Toolbox opens on) reads the games beside the rest and no longer reads System status...
        var home = pages[pages.IndexOf("partial class HomeViewModel", StringComparison.Ordinal)..];
        var refresh = home[home.IndexOf("public override async Task RefreshAsync()", StringComparison.Ordinal)..];
        refresh = refresh[..refresh.IndexOf("\n    }", StringComparison.Ordinal)];
        Assert.Contains("MainViewModel.Fire(LoadGamesAsync());", refresh);
        Assert.DoesNotContain("ReadStatus", refresh);
        // ...the Hardware tab does, when it opens, over Home's own sampler
        var monitor = AntiCheatViewModelTests.Source("ViewModels", "HomeMonitor.cs");
        Assert.Contains("public override Task RefreshAsync() => home.ReadStatusAsync();", monitor);
        Assert.Contains("public override void OnShown(bool shown) => home.OnShown(shown);", monitor);
        Assert.Contains("internal async Task ReadStatusAsync() => SystemStatus = await Task.Run(ReadStatus);", monitor);
        Assert.Contains("public string StatusText => Txt.HomeStatusCount(_status.Count);", monitor);

        var main = AntiCheatViewModelTests.Source("ViewModels", "MainViewModel.cs");
        Assert.Contains("var home = new HomeViewModel { GamesSource = () => games.HomeAsync(), OpenGames = () => SelectedPage = games };", main);
        Assert.Contains("var hardware = new HomeHardwareViewModel(home);", main);
        Assert.Contains("home.OpenHardware = () => SelectedPage = hardware;", main);
        Assert.Contains("home.OpenGame = id => { SelectedPage = games; Fire(games.OpenGameAsync(id)); };", main);

        var templates = AntiCheatViewModelTests.Source("Views", "Templates.xaml");
        Assert.Contains("<TextBlock Style=\"{StaticResource StateTitle}\" Text=\"{Binding StateTitle}\" />", templates);
        Assert.Contains("<Button Style=\"{StaticResource HomeTileButton}\" Command=\"{Binding DataContext.OpenHardwareCommand, RelativeSource={RelativeSource AncestorType=ItemsControl}}\"", templates);
        Assert.Contains("Header=\"{x:Static t:Txt.HomeSystemStatus}\" Tag=\"{Binding StatusText}\"", templates);
        Assert.Contains("Command=\"{Binding OpenEveryGameCommand}\"", templates);
    }
}
