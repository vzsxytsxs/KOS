using KosToolbox.Core.Catalog;
using KosToolbox.Core.Settings;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The anti-cheat compatibility switch as a catalog entry: where it lives, what it writes, its per-profile default, and that it is no High-risk entry.</summary>
[Collection("AppPaths.DataRoot")] // the override seam is a static shared with the RW gate tests: one test class at a time
public sealed class AntiCheatSwitchTests
{
    static Tweak Entry => KosCatalog.Tweaks.Single(t => t.Id == "anticheat-compat");

    [Fact]
    public void TheEntryIsOnTheWindowsSecurityPageInItsOwnGroup()
    {
        Assert.Equal(AntiCheatCompat.TweakId, Entry.Id);
        Assert.Equal(Pages.Windows, Entry.Page);
        Assert.Equal(Pages.Security, Entry.Tab);
        Assert.Equal("Anti-cheat compatibility", Entry.Group);
        Assert.Equal(TweakKind.Toggle, Entry.Kind);
        Assert.Equal(Txt.AntiCheatToggleName, Entry.Name);
    }

    [Fact]
    public void ItWritesTheMachineWideDwordTheEngineAndTheCheckRead()
    {
        var spec = Assert.Single(Entry.Specs);
        var setting = Assert.IsType<RegistrySetting>(spec.Setting);
        Assert.Equal(Hive.LocalMachine, setting.Hive);
        Assert.Equal(@"SOFTWARE\TheKOS", setting.Path);
        Assert.Equal("AntiCheatCompat", setting.Name);
        Assert.Equal(RegistryValueKind.DWord, setting.Kind);
        Assert.Equal(AntiCheatCompat.KeyPath, setting.Path);
        Assert.Equal(AntiCheatCompat.ValueName, setting.Name);
        Assert.Equal("1", spec.Targets[Tweak.On].Value);
        Assert.Equal("0", spec.Targets[Tweak.Off].Value);
        Assert.True(Entry.NeedsAdmin);
    }

    [Fact]
    public void BasicDefaultsToOnAndAdvancedToOff()
    {
        Assert.Equal((Tweak.On, Tweak.Off), Entry.ProfileDefaults);
        Assert.Null(Entry.KosDefault); // a profile default replaces the single one
        Assert.Equal(Tweak.On, Entry.DefaultFor(KosProfile.Basic));
        Assert.Equal(Tweak.Off, Entry.DefaultFor(KosProfile.Advanced));
        Assert.Null(Entry.DefaultFor(null));
    }

    [Fact]
    public void ItDefaultsAgreeWithWhatTheEngineReadsWhenTheValueIsAbsent()
    {
        // The catalog says Basic on, Advanced off; IsOn follows the same table when nothing is written.
        Assert.Equal(Entry.DefaultFor(KosProfile.Basic) == Tweak.On, AntiCheatCompat.Effective(null, KosProfile.Basic));
        Assert.Equal(Entry.DefaultFor(KosProfile.Advanced) == Tweak.On, AntiCheatCompat.Effective(null, KosProfile.Advanced));
    }

    [Fact]
    public void ItIsNotAHighRiskEntryAndNeedsNoRestart()
    {
        Assert.Equal(TweakRisk.Normal, Entry.Risk);
        Assert.Null(Entry.LessSecureOption);
        Assert.Null(Entry.ConfirmationOption);
        Assert.False(Entry.RequiresReboot);
        Assert.False(string.IsNullOrWhiteSpace(Entry.Source));
        Assert.Empty(Entry.Scripts);
        Assert.Null(Entry.Refuse);
        Assert.Null(Entry.Prepare);
    }

    [Fact]
    public void TheDescriptionSaysWhatItSkipsAndThatItGuaranteesNothing()
    {
        var d = Entry.Description;
        Assert.Contains("RTSS", d);
        Assert.Contains("thread director", d);
        Assert.Contains("memory clean", d);
        Assert.Contains("RW", d);
        Assert.Contains("does not guarantee", d);
        Assert.Contains("Nothing is removed", d);
    }

    [Fact]
    public void TheOverrideSeamReplacesTheReadAndIsRestored()
    {
        var saved = AntiCheatCompat.OnOverride;
        try
        {
            AntiCheatCompat.OnOverride = () => true;
            Assert.True(AntiCheatCompat.IsOn());
            AntiCheatCompat.OnOverride = () => false;
            Assert.False(AntiCheatCompat.IsOn());
        }
        finally { AntiCheatCompat.OnOverride = saved; }
    }
}
