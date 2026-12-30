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
        Assert.Equal(TweakKind.Choice, Entry.Kind);
        Assert.Equal(["auto", Tweak.On, Tweak.Off], Entry.Options.Select(o => o.Key)); // on and off keep their keys: saved profiles that name them still apply
        Assert.Equal(Txt.AntiCheatToggleName, Entry.Name);
    }

    [Fact]
    public void ItWritesTheMachineWideDwordTheEngineAndTheCheckRead()
    {
        var spec = Assert.Single(Entry.Specs);
        var setting = Assert.IsType<AntiCheatCompatSetting>(spec.Setting); // reads the effective value, writes the registry DWORD
        Assert.Equal(@"reg:HKLM\SOFTWARE\TheKOS\AntiCheatCompat", setting.Key);
        Assert.Equal(new RegistrySetting(Hive.LocalMachine, AntiCheatCompat.KeyPath, AntiCheatCompat.ValueName, RegistryValueKind.DWord).Key, setting.Key);
        Assert.True(setting.MachineWide);
        Assert.Equal("2", spec.Targets["auto"].Value);
        Assert.Equal("1", spec.Targets[Tweak.On].Value);
        Assert.Equal("0", spec.Targets[Tweak.Off].Value);
        Assert.True(Entry.NeedsAdmin);
    }

    [Fact]
    public void BasicDefaultsToAutomaticAndAdvancedToOff()
    {
        Assert.Equal(("auto", Tweak.Off), Entry.ProfileDefaults);
        Assert.Null(Entry.KosDefault); // a profile default replaces the single one
        Assert.Equal("auto", Entry.DefaultFor(KosProfile.Basic));
        Assert.Equal(Tweak.Off, Entry.DefaultFor(KosProfile.Advanced));
        Assert.Null(Entry.DefaultFor(null));
    }

    [Fact]
    public void ItDefaultsAgreeWithWhatTheEngineReadsWhenTheValueIsAbsent()
    {
        // What the entry writes for the profile's default is what an absent value reads as.
        foreach (var profile in new[] { KosProfile.Basic, KosProfile.Advanced })
            Assert.Equal(AntiCheatCompat.ModeOf(int.Parse(Entry.Specs.Single().Targets[Entry.DefaultFor(profile)!].Value!), null), AntiCheatCompat.ModeOf(null, profile));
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

    // ---------- Automatic ----------

    [Theory]
    [InlineData(null, KosProfile.Basic, AntiCheatMode.Auto)]
    [InlineData(null, KosProfile.Advanced, AntiCheatMode.Off)]
    [InlineData(null, null, AntiCheatMode.On)] // the profile couldn't be read
    [InlineData(0, KosProfile.Basic, AntiCheatMode.Off)]
    [InlineData(1, KosProfile.Basic, AntiCheatMode.On)]
    [InlineData(1, KosProfile.Advanced, AntiCheatMode.On)]
    [InlineData(2, KosProfile.Advanced, AntiCheatMode.Auto)]
    [InlineData(3, KosProfile.Advanced, AntiCheatMode.On)]
    [InlineData("2", KosProfile.Advanced, AntiCheatMode.On)] // not a DWORD: the cautious side
    [InlineData(2L, KosProfile.Advanced, AntiCheatMode.On)]
    public void TheThreeOptionsAsStored(object? raw, KosProfile? profile, AntiCheatMode mode)
    {
        Assert.Equal(mode, AntiCheatCompat.ModeOf(raw, profile));
        // the RW option and Home look at the whole PC: automatic counts as on
        Assert.Equal(mode != AntiCheatMode.Off, WithoutOverride(() => AntiCheatCompat.IsOn(() => raw, () => profile)));
    }

    /// <summary>The rule of every KOS before Automatic existed, copied from it: the new value must read as on there.</summary>
    [Fact]
    public void AnOlderKosReadsAutomaticAsOn()
    {
        Assert.Equal(2, (int)AntiCheatMode.Auto); // what is written
        static bool Before(object? raw, KosProfile? profile) => raw switch { null => profile != KosProfile.Advanced, int i => i != 0, _ => true };
        Assert.True(Before((int)AntiCheatMode.Auto, KosProfile.Advanced));
        Assert.True(Before((int)AntiCheatMode.Auto, KosProfile.Basic));
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public void AFailedReadIsAlwaysOnNotAutomatic(Exception failure)
    {
        Assert.True(WithoutOverride(() => AntiCheatCompat.Mode(() => throw failure, () => KosProfile.Basic) == AntiCheatMode.On));
        Assert.True(WithoutOverride(() => AntiCheatCompat.Mode(() => null, () => throw failure) == AntiCheatMode.On));
    }

    // ---------- IsOn fails closed ----------

    static bool WithoutOverride(Func<bool> act)
    {
        var saved = AntiCheatCompat.OnOverride;
        try { AntiCheatCompat.OnOverride = null; return act(); }
        finally { AntiCheatCompat.OnOverride = saved; }
    }

    public static TheoryData<Exception> Failures => new()
    {
        new IOException("io"), new UnauthorizedAccessException("denied"), new System.Security.SecurityException("security"),
        new InvalidOperationException("other"), new NullReferenceException(), new ObjectDisposedException("key"), new Win32ExceptionLike(),
    };

    sealed class Win32ExceptionLike : Exception { }

    [Theory]
    [MemberData(nameof(Failures))]
    public void AnUnreadableRegistryIsOnWhateverTheException(Exception failure)
    {
        // The profile would say off (Advanced) if the value were absent: it is the failure that makes it on.
        Assert.True(WithoutOverride(() => AntiCheatCompat.IsOn(() => throw failure, () => KosProfile.Advanced)));
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public void AnUnreadableProfileIsOnWhateverTheException(Exception failure) =>
        Assert.True(WithoutOverride(() => AntiCheatCompat.IsOn(() => null, () => throw failure)));

    [Fact]
    public void AnOverrideThatThrowsIsOnToo()
    {
        var saved = AntiCheatCompat.OnOverride;
        try
        {
            AntiCheatCompat.OnOverride = () => throw new InvalidOperationException("boom");
            Assert.True(AntiCheatCompat.IsOn());
        }
        finally { AntiCheatCompat.OnOverride = saved; }
    }

    [Fact]
    public void ReadableValuesAreNotJustOn()
    {
        // The positive controls: the fail-closed tests above are not satisfied by an IsOn that always says on.
        Assert.False(WithoutOverride(() => AntiCheatCompat.IsOn(() => null, () => KosProfile.Advanced)));
        Assert.False(WithoutOverride(() => AntiCheatCompat.IsOn(() => 0, () => KosProfile.Basic)));
        Assert.True(WithoutOverride(() => AntiCheatCompat.IsOn(() => null, () => KosProfile.Basic)));
        Assert.True(WithoutOverride(() => AntiCheatCompat.IsOn(() => 1, () => KosProfile.Advanced)));
        Assert.True(WithoutOverride(() => AntiCheatCompat.IsOn(() => "1", () => KosProfile.Advanced)));
    }

    [Fact]
    public void AnUnknownProfileWithAnAbsentValueIsOn() => Assert.True(WithoutOverride(() => AntiCheatCompat.IsOn(() => null, () => null)));
}
