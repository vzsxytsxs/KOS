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
}
