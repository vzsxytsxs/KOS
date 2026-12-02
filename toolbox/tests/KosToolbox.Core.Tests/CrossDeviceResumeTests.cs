using KosToolbox.Core.Catalog;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Cross Device Resume is off through the DisableCrossDeviceResume policy, not by removing its exe: with the exe missing the shell
/// shows "Windows cannot find ...CrossDeviceResume.exe" at every sign-in. The image, the post-setup list and the catalog agree.
/// </summary>
public class CrossDeviceResumeTests
{
    static Tweak Entry => KosCatalog.Find("cross-device-resume")!;

    [Fact]
    public void EveryOffValueOfTheCatalogIsWhatTheImageLeaves()
    {
        Assert.Equal(Tweak.Off, Entry.KosDefault);
        Assert.Equal(3, Entry.Specs.Count);
        foreach (var spec in Entry.Specs)
        {
            var reg = Assert.IsType<RegistrySetting>(spec.Setting);
            var root = reg.Hive == Hive.LocalMachine ? "HKLM" : "HKCU";
            var expected = KosExpected.Embedded.Registry.SingleOrDefault(e =>
                e.Root == root && string.Equals(e.Key, reg.Path, StringComparison.OrdinalIgnoreCase) && string.Equals(e.Name, reg.Name, StringComparison.OrdinalIgnoreCase));
            Assert.True(expected != null, $@"{root}\{reg.Path}|{reg.Name} is not in kos-expected.json: the image doesn't set it");
            Assert.Equal(spec.Targets[Tweak.Off].Value, expected!.Data.GetString());
        }
    }

    [Fact]
    public void TheShellPolicyIsSetUnderCurrentDevice()
    {
        // default\ alone (what the image set before) did not stop the shell on 26200: the current\device value is the one it reads.
        var v = KosExpected.Embedded.Registry.Single(e => e.Key == @"SOFTWARE\Microsoft\PolicyManager\current\device\Connectivity" && e.Name == "DisableCrossDeviceResume");
        Assert.Equal("HKLM", v.Root);
        Assert.Equal("1", v.Data.GetString());
    }

    [Fact]
    public void TheImageKeepsTheExe()
    {
        Assert.DoesNotContain(KosExpected.Embedded.Files, f => f.Path.Contains("CrossDeviceResume", StringComparison.OrdinalIgnoreCase));
        var prepare = File.ReadAllLines(Path.Combine(ImageImportTests.ImageRoot(), "building", "prepareiso.cmd"));
        Assert.DoesNotContain(prepare, l => !l.TrimStart().StartsWith("::") && l.Contains("CrossDeviceResume", StringComparison.OrdinalIgnoreCase));
    }
}
