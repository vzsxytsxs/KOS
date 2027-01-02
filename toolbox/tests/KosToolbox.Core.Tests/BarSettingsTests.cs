using KosToolbox.Core.Catalog;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The taskbar widget's switches in the catalog (phase 19 item 12): the widget's own, one per part (a bit of Parts each), every monitor
/// and the background. The registry itself is never touched here: the rules are pure, and the entries are read from the catalog.
/// </summary>
public class BarSettingsTests
{
    const int NowPlaying = 1, Cpu = 2, Memory = 4, Gpu = 8, Temperatures = 16, Batteries = 32, Default = NowPlaying | Cpu | Memory | Batteries;

    [Theory]
    [InlineData(null, Default)]   // never written: the default parts, not none and not all
    [InlineData(0, 0)]            // on with no part is a value of its own
    [InlineData(63, 63)]
    [InlineData(Cpu, Cpu)]
    [InlineData(64, Default)]     // out of range: KosBar and the engine fall back to the default, so the toolbox shows that
    [InlineData(-1, Default)]
    [InlineData("2", Default)]    // not a DWORD
    [InlineData(2L, Default)]     // a QWORD
    public void PartsAreReadAsKosBarReadsThem(object? value, int parts) => Assert.Equal(parts, BarPartSetting.Parts(value));

    [Theory]
    [InlineData(null, Cpu, false, NowPlaying | Memory | Batteries)]         // the first switch turned off starts from the default parts
    [InlineData(null, Gpu, true, Default | Gpu)]
    [InlineData(null, Cpu, true, Default)]                                  // already shown: the default is written out, nothing else changes
    [InlineData(0, Memory, true, Memory)]
    [InlineData(63, Batteries, false, 31)]
    [InlineData(Cpu, Cpu, false, 0)]                                        // the last part off: the widget is on with nothing shown
    [InlineData(64, NowPlaying, false, Cpu | Memory | Batteries)]           // a value KosBar reads as the default is changed from the default
    [InlineData(Cpu | Temperatures, Temperatures, false, Cpu)]
    public void ASwitchChangesItsOwnPartOnly(object? value, int part, bool shown, int written) => Assert.Equal(written, BarPartSetting.With(value, part, shown));

    [Fact]
    public void ASwitchWritesADwordKosBarReads_OnAKeyOfTheTestsOwn()
    {
        var path = @"Software\KosTest-" + Guid.NewGuid().ToString("N");
        try
        {
            Assert.Equal("1", BarPartSetting.ReadFrom(null, Cpu)); // no key at all: the default parts
            using var key = Registry.CurrentUser.CreateSubKey(path, writable: true);
            Assert.Equal(("1", "0"), (BarPartSetting.ReadFrom(key, Cpu), BarPartSetting.ReadFrom(key, Gpu)));
            BarPartSetting.WriteTo(key, Gpu, true);
            Assert.Equal(RegistryValueKind.DWord, key.GetValueKind("Parts")); // the engine and KosBar take nothing else
            Assert.Equal(Default | Gpu, key.GetValue("Parts"));
            BarPartSetting.WriteTo(key, Cpu, false);
            Assert.Equal(NowPlaying | Memory | Gpu | Batteries, key.GetValue("Parts"));
            Assert.Equal(("0", "1"), (BarPartSetting.ReadFrom(key, Cpu), BarPartSetting.ReadFrom(key, Gpu)));
            key.SetValue("Parts", (long)Gpu, RegistryValueKind.QWord); // something else wrote it: read as the default, and a switch puts a DWORD back
            Assert.Equal(("1", "0"), (BarPartSetting.ReadFrom(key, Cpu), BarPartSetting.ReadFrom(key, Gpu)));
            BarPartSetting.WriteTo(key, Memory, false);
            Assert.Equal((RegistryValueKind.DWord, (object)(NowPlaying | Cpu | Batteries)), (key.GetValueKind("Parts"), key.GetValue("Parts")));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false); }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("3")]
    [InlineData("64")]
    [InlineData("")]
    [InlineData("cpu")]
    public void OnlyAPartOfTheWidgetIsASetting(string part) => Assert.Throws<ArgumentException>(() => new BarPartSetting(part));

    [Fact]
    public void ASavedStateComesBackOnlyAsShownOrNot()
    {
        var cpu = new BarPartSetting("2");
        Assert.True(cpu.AcceptsSavedValue("0"));
        Assert.True(cpu.AcceptsSavedValue("1"));
        Assert.False(cpu.AcceptsSavedValue(null));
        Assert.False(cpu.AcceptsSavedValue("63"));
        Assert.False(cpu.MachineWide); // the user's own key: no elevated job
    }

    static Tweak Entry(string id) => KosCatalog.Tweaks.Single(t => t.Id == id);

    [Fact]
    public void TheCatalogHasTheWidgetsSwitch_OnIsEnabled1_OffIs0OrAbsent()
    {
        var spec = Assert.Single(Entry("kos-bar").Specs);
        var value = Assert.IsType<RegistrySetting>(spec.Setting);
        Assert.Equal(@"reg:HKCU\Software\TheKOS\Bar\Enabled", value.Key);
        Assert.Equal(RegistryValueKind.DWord, value.Kind);
        Assert.Equal(Target.Set("1"), spec.Targets["on"]);          // the engine starts KosBar only on 1
        Assert.Equal(Target.SetOrAbsent("0"), spec.Targets["off"]); // never written = off
        Assert.Null(Entry("kos-bar").KosDefault);                   // "Apply KOS defaults" leaves the user's widget alone
    }

    [Fact]
    public void TheCatalogHasOneSwitchPerPart_EachItsOwnBit()
    {
        string[] ids = ["kos-bar-now-playing", "kos-bar-cpu", "kos-bar-memory", "kos-bar-gpu", "kos-bar-temperatures", "kos-bar-batteries"];
        var keys = ids.Select(id =>
        {
            var entry = Entry(id);
            var spec = Assert.Single(entry.Specs);
            Assert.IsType<BarPartSetting>(spec.Setting);
            Assert.Equal((Target.Set("1"), Target.Set("0")), (spec.Targets["on"], spec.Targets["off"]));
            Assert.Null(entry.KosDefault);
            Assert.False(entry.NeedsAdmin);
            return spec.Setting.Key;
        }).ToArray();
        // In BarCore.h's order: a switch named CPU that wrote the memory's bit would pass a "six distinct bits" check.
        Assert.Equal(new[] { NowPlaying, Cpu, Memory, Gpu, Temperatures, Batteries }.Select(p => "kosbar:part:" + p), keys);
    }

    [Fact]
    public void TheCatalogHasEveryMonitorAndTheBackground_WithKosBarsDefaults()
    {
        var all = Assert.Single(Entry("kos-bar-all-monitors").Specs);
        Assert.Equal(@"reg:HKCU\Software\TheKOS\Bar\AllMonitors", all.Setting.Key);
        Assert.Equal((Target.SetOrAbsent("1"), Target.Set("0")), (all.Targets["on"], all.Targets["off"])); // never written = every monitor
        var back = Assert.Single(Entry("kos-bar-backdrop").Specs);
        Assert.Equal(@"reg:HKCU\Software\TheKOS\Bar\Backdrop", back.Setting.Key);
        Assert.Equal((Target.Set("1"), Target.SetOrAbsent("0")), (back.Targets["on"], back.Targets["off"])); // never written = no background
        var cpu = Assert.Single(Entry("kos-bar-cpu-drawing").Specs);
        Assert.Equal(@"reg:HKCU\Software\TheKOS\Bar\CpuDrawing", cpu.Setting.Key);
        Assert.Equal((Target.Set("1"), Target.SetOrAbsent("0")), (cpu.Targets["on"], cpu.Targets["off"])); // never written = the GPU
        Assert.Null(Entry("kos-bar-cpu-drawing").KosDefault);
    }

    [Fact]
    public void TheWidgetsSwitchesAreOneGroupOfTheKosPagesTaskbarTab_TheWidgetsOwnFirst()
    {
        var group = KosCatalog.Tweaks.Where(t => t.Id.StartsWith("kos-bar", StringComparison.Ordinal)).ToList();
        Assert.Equal(10, group.Count);
        Assert.Equal("kos-bar", group[0].Id);
        Assert.All(group, t => Assert.Equal(("kos", "Taskbar", "Taskbar widget"), (t.Page, t.Tab, t.Group)));
    }
}
