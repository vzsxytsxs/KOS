using KosToolbox.Core.Catalog;
using KosToolbox.Core.Settings;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The catalog setting of the switch shows the effective option (the registry value, or the profile's default when it is absent) and writes the explicit DWORD. Nothing touches the registry.</summary>
public sealed class AntiCheatCompatSettingTests
{
    static AntiCheatCompatSetting Make(object? stored, KosProfile? profile, List<string?>? writes = null) =>
        new(() => stored, () => profile, v => writes?.Add(v));

    [Theory]
    [InlineData(KosProfile.Basic, "1")]
    [InlineData(KosProfile.Advanced, "0")]
    [InlineData(null, "1")] // the profile couldn't be read: the cautious side, as the engine reads it
    public void WithTheValueAbsentItReadsTheProfilesDefault(KosProfile? profile, string expected) => Assert.Equal(expected, Make(null, profile).Read());

    [Theory]
    [InlineData(KosProfile.Basic)]
    [InlineData(KosProfile.Advanced)]
    public void AWrittenOneIsOnAndAWrittenZeroIsOffWhateverTheProfile(KosProfile profile)
    {
        Assert.Equal("1", Make(1, profile).Read());
        Assert.Equal("0", Make(0, profile).Read());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-1)]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("garbage")]
    [InlineData(0L)]
    public void AnyOtherValueThatIsPresentReadsOnLikeTheEngineDoes(object stored)
    {
        Assert.Equal("1", Make(stored, KosProfile.Advanced).Read()); // where an absent value would be off
        Assert.True(AntiCheatCompat.Effective(stored, KosProfile.Advanced));
    }

    [Fact]
    public void AFailedReadThrowsSoTheCardShowsUnknownNotAGuess() =>
        Assert.Throws<IOException>(() => new AntiCheatCompatSetting(() => throw new IOException("no"), () => KosProfile.Basic, _ => { }).Read());

    [Theory]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData(null)]
    public void WritingPassesTheValueOnAndNullRestoresAbsent(string? value)
    {
        var writes = new List<string?>();
        Make(null, KosProfile.Basic, writes).Write(value);
        Assert.Equal([value], writes);
    }

    [Fact]
    public void ItHasTheRegistryValuesKeyAndAcceptsOnlyWhatARegistryDwordAccepts()
    {
        var s = Make(null, KosProfile.Basic);
        Assert.Equal(@"reg:HKLM\SOFTWARE\TheKOS\AntiCheatCompat", s.Key);
        Assert.True(s.MachineWide);
        Assert.Null(s.Unavailable());
        Assert.True(s.AcceptsSavedValue(null));
        Assert.True(s.AcceptsSavedValue("1"));
        Assert.False(s.AcceptsSavedValue("garbage"));
        Assert.True(s.ValueEquals("1", "1"));
        Assert.False(s.ValueEquals("1", "0"));
    }

    [Fact]
    public void TheCardMatchesTheOptionThatIsInForce()
    {
        // The catalog entry's targets against what the setting reads: absent under Basic is "on", under Advanced "off", so the card shows an option, never "not configured".
        var spec = Assert.Single(KosCatalog.Tweaks.Single(t => t.Id == AntiCheatCompat.TweakId).Specs);
        foreach (var (profile, option) in new[] { (KosProfile.Basic, Tweak.On), (KosProfile.Advanced, Tweak.Off) })
        {
            var read = Make(null, profile).Read();
            Assert.True(spec.Targets[option].Matches(spec.Setting, read), $"{profile} with the value absent should read as {option}");
            var other = option == Tweak.On ? Tweak.Off : Tweak.On;
            Assert.False(spec.Targets[other].Matches(spec.Setting, read));
        }
    }
}
