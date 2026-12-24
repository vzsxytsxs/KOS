using KosToolbox.Core.Catalog;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>Turning Bluetooth on also sets Device Setup Manager to manual; off never touches it (other devices use it).</summary>
public class BluetoothTweakTests
{
    [Fact]
    public void OnSetsDeviceSetupManagerToManual_AndOffNeverMentionsIt()
    {
        var tweak = KosCatalog.Find("bluetooth")!;
        var dsm = Assert.Single(tweak.Specs, s => s.Setting.Display.Contains("DsmSvc"));
        Assert.Equal("3", dsm.Targets["on"].Value);
        Assert.False(dsm.Targets.ContainsKey("off"));

        var bat = File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS", tweak.Scripts["on"].RelativePath));
        var off = bat.IndexOf("\n:d", StringComparison.Ordinal);
        Assert.Contains(@"Services\DsmSvc"" /v ""Start"" /t REG_DWORD /d ""3""", bat[..off]);
        Assert.DoesNotContain("DsmSvc", bat[off..]);
    }

    [Fact]
    public void ADisabledDeviceSetupManagerIsNotBluetoothOn_AndDoesNotMatterForOff()
    {
        var tweak = KosCatalog.Find("bluetooth")!;
        TweakState State(string services, string dsm) => TweakEvaluator.Match(tweak, tweak.Specs,
            tweak.Specs.ToDictionary(s => s.Setting, s => (string?)(s.Setting.Display.Contains("DsmSvc") ? dsm : services)));

        Assert.Equal("on", State("3", "3").Option);
        Assert.Equal(TweakStatus.Partial, State("3", "4").Status);
        Assert.Equal("off", State("4", "4").Option);
        Assert.Equal("off", State("4", "3").Option);
    }
}
