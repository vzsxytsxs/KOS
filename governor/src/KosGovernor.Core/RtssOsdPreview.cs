namespace KosGovernor.Core;

/// <summary>What RTSS's overlay would show with the chosen items, with made-up values: the RTSS page's preview (nothing is read from a game).</summary>
public static class RtssOsdPreview
{
    public static IReadOnlyList<string> Lines(RtssOsdItems items)
    {
        var lines = new List<string>();
        if ((items & RtssOsdItems.Fps) != 0) lines.Add("144 FPS");
        if ((items & RtssOsdItems.FrameTime) != 0) lines.Add("6.9 ms");
        if ((items & RtssOsdItems.FrametimeGraph) != 0) lines.Add("▁▂▁▃▁▂▁▁▂▁");
        var gpu = new List<string>();
        if ((items & RtssOsdItems.GpuLoad) != 0) gpu.Add("61 %");
        if ((items & RtssOsdItems.GpuTemperature) != 0) gpu.Add("58 °C");
        if ((items & RtssOsdItems.GpuClock) != 0) gpu.Add("1.8 GHz");
        if ((items & RtssOsdItems.GpuPower) != 0) gpu.Add("92 W");
        if (gpu.Count > 0) lines.Add("GPU " + string.Join(" · ", gpu));
        var rest = new List<string>();
        if ((items & RtssOsdItems.Vram) != 0) rest.Add("VRAM 2.1 GB");
        if ((items & RtssOsdItems.Cpu) != 0) rest.Add("CPU 48 %");
        if ((items & RtssOsdItems.Ram) != 0) rest.Add("RAM 7.7 GB");
        if (rest.Count > 0) lines.Add(string.Join(" · ", rest));
        return lines;
    }
}
