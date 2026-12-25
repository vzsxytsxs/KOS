using KosToolbox.Core.Gpu;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>A game's NVIDIA low latency mode: what is written, read back and put back. The driver is a made-up one: nothing reaches NVIDIA's.</summary>
public sealed class GameLowLatencyTests
{
    sealed class Driver : GameLowLatency.IDriver
    {
        public Dictionary<string, Dictionary<uint, uint>> Profiles = new();
        public bool Forgets, Refuses;
        public Dictionary<uint, uint>? Read(string program, uint[] ids) => Profiles.TryGetValue(program, out var p) ? p.Where(v => ids.Contains(v.Key)).ToDictionary() : null;
        public bool Write(string program, IReadOnlyDictionary<uint, uint?> values)
        {
            var created = !Profiles.ContainsKey(program);
            if (created) Profiles[program] = new();
            if (Refuses) throw new InvalidOperationException("refused"); // the profile is made first, as with the real one
            if (Forgets) return created;
            foreach (var (id, v) in values) if (v is { } x) Profiles[program][id] = x; else Profiles[program].Remove(id);
            return created;
        }
        public HashSet<uint> Unknown = [];
        public IReadOnlySet<uint> Refused(uint[] ids) => Unknown;
        public void DeleteIfEmpty(string program) { if (Profiles[program].Count == 0) Profiles.Remove(program); }
    }

    readonly Driver _driver = new();
    LowLatencyFile _file = new();
    void Set(LowLatency mode) => GameLowLatency.Set("game", mode, _driver, () => _file, f => _file = f);
    LowLatency Now => GameLowLatency.Read("game", _driver);
    const uint Other = 0x10835002; // a setting this never touches

    [Fact]
    public void OnAndUltraWriteWhatNvidiasOwnPanelDoes()
    {
        Assert.Equal(LowLatency.Default, Now);
        Set(LowLatency.On);
        Assert.Equal(new() { [0x007BA09E] = 1, [0x10835000] = 0, [0x0005F543] = 1 }, _driver.Profiles["game"]);
        Assert.Equal(LowLatency.On, Now);
        Set(LowLatency.Ultra);
        Assert.Equal(new() { [0x007BA09E] = 1, [0x10835000] = 1, [0x0005F543] = 2 }, _driver.Profiles["game"]);
        Assert.Equal(LowLatency.Ultra, Now);
        Set(LowLatency.Default);
        Assert.Empty(_driver.Profiles); // the profile was made for this
        Assert.Empty(_file.Programs);
    }

    /// <summary>What NVIDIA's driver answered on the PC this was made on: both of Ultra's settings are not found.</summary>
    [Fact]
    public void ADriverThatTakesNoUltraOffersOnAloneAndOnlyWhatItTakesIsWritten()
    {
        _driver.Unknown = [0x10835000, 0x0005F543];
        Assert.Equal([LowLatency.Default, LowLatency.On], GameLowLatency.Offers(_driver));
        Set(LowLatency.On);
        Assert.Equal(new() { [0x007BA09E] = 1 }, _driver.Profiles["game"]);
        Assert.Equal(LowLatency.On, Now);
        Assert.Throws<InvalidOperationException>(() => Set(LowLatency.Ultra));
        Assert.Equal(LowLatency.On, Now);
        Set(LowLatency.Default);
        Assert.Empty(_driver.Profiles);
        _driver.Unknown = [0x007BA09E];
        Assert.Empty(GameLowLatency.Offers(_driver));
    }

    [Fact]
    public void ARefusalLeavesNoProfileAndNoRecord()
    {
        _driver.Refuses = true;
        Assert.Throws<InvalidOperationException>(() => Set(LowLatency.On));
        Assert.Empty(_driver.Profiles);
        Assert.Empty(_file.Programs);
    }

    [Fact]
    public void DefaultPutsBackWhatWasThereBeforeTheFirstChange()
    {
        _driver.Profiles["game"] = new() { [0x007BA09E] = 3, [Other] = 240 };
        Set(LowLatency.On);
        Set(LowLatency.Ultra);
        Set(LowLatency.Default);
        Assert.Equal(new() { [0x007BA09E] = 3, [Other] = 240 }, _driver.Profiles["game"]);
    }

    [Fact]
    public void WhatWasChangedInNvidiasPanelMeanwhileStays()
    {
        Set(LowLatency.Ultra);
        _driver.Profiles["game"][0x007BA09E] = 2;
        Set(LowLatency.Default);
        Assert.Equal(new() { [0x007BA09E] = 2 }, _driver.Profiles["game"]);
    }

    [Fact]
    public void OneSetInNvidiasPanelIsShownAndCanBeTakenOff()
    {
        _driver.Profiles["game"] = new() { [0x007BA09E] = 1, [0x10835000] = 1, [0x0005F543] = 2, [Other] = 240 };
        Assert.Equal(LowLatency.Ultra, Now);
        Set(LowLatency.Default);
        Assert.Equal(new() { [Other] = 240 }, _driver.Profiles["game"]);
    }

    [Fact]
    public void AValueTheDriverDoesNotKeepIsAnErrorAndWhatWasThereIsStillKnown()
    {
        _driver.Profiles["game"] = new() { [0x007BA09E] = 3 };
        _driver.Forgets = true;
        Assert.Equal(Txt.GameLowLatencyNotKept, Assert.Throws<InvalidOperationException>(() => Set(LowLatency.On)).Message);
        Assert.Equal(3u, _file.Programs["game"].Before[0x007BA09E]);
        _driver.Refuses = true;
        Assert.Throws<InvalidOperationException>(() => Set(LowLatency.On));
    }
}
