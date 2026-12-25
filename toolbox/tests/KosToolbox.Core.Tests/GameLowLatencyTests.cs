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
        /// <summary>The programs that share the profile "game.exe".</summary>
        static string Of(string program) => program is "game" or "editor" ? "game.exe" : program;
        public GameLowLatency.Held? Read(string program, uint[] ids) => Profiles.TryGetValue(Of(program), out var p) ? new(Of(program), p.Where(v => ids.Contains(v.Key)).ToDictionary()) : null;
        public bool Write(string program, IReadOnlyDictionary<uint, uint?> values)
        {
            program = Of(program);
            var created = !Profiles.ContainsKey(program);
            if (created) Profiles[program] = new();
            if (Refuses) throw new InvalidOperationException("refused"); // the profile is made first, as with the real one
            if (values.Any(v => v.Value is not null && Unknown.Contains(v.Key))) throw new InvalidOperationException("refused"); // as NVIDIA's: nothing saved
            if (Forgets) return created;
            foreach (var (id, v) in values) if (v is { } x) Profiles[program][id] = x; else Profiles[program].Remove(id);
            return created;
        }
        public HashSet<uint> Unknown = [];
        public IReadOnlySet<uint> Refused(uint[] ids) => Unknown;
        public void DeleteIfEmpty(string program) { if (Profiles[Of(program)].Count == 0) Profiles.Remove(Of(program)); }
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
        Assert.Equal(new() { [0x007BA09E] = 1, [0x10835000] = 0, [0x0005F543] = 1 }, _driver.Profiles["game.exe"]);
        Assert.Equal(LowLatency.On, Now);
        Set(LowLatency.Ultra);
        Assert.Equal(new() { [0x007BA09E] = 1, [0x10835000] = 1, [0x0005F543] = 2 }, _driver.Profiles["game.exe"]);
        Assert.Equal(LowLatency.Ultra, Now);
        Set(LowLatency.Default);
        Assert.Empty(_driver.Profiles); // the profile was made for this
        Assert.Empty(_file.Profiles);
    }

    /// <summary>What NVIDIA's driver answered on the PC this was made on: both of Ultra's settings are not found.</summary>
    [Fact]
    public void ADriverThatTakesNoUltraOffersOnAloneAndOnlyWhatItTakesIsWritten()
    {
        _driver.Unknown = [0x10835000, 0x0005F543];
        Assert.Equal([LowLatency.Default, LowLatency.On], GameLowLatency.Offers(_driver));
        Set(LowLatency.On);
        Assert.Equal(new() { [0x007BA09E] = 1 }, _driver.Profiles["game.exe"]);
        Assert.Equal(LowLatency.On, Now);
        Assert.Throws<InvalidOperationException>(() => Set(LowLatency.Ultra));
        Assert.Equal(LowLatency.On, Now);
        Set(LowLatency.Default);
        Assert.Empty(_driver.Profiles);
        _driver.Unknown = [0x007BA09E];
        Assert.Empty(GameLowLatency.Offers(_driver));
    }

    /// <summary>On such a driver, what NVIDIA's own panel set: Ultra isn't said to be On, and Off comes back.</summary>
    [Fact]
    public void WhatThePanelSetOnADriverThatTakesNoUltra()
    {
        _driver.Unknown = [0x10835000, 0x0005F543];
        _driver.Profiles["game.exe"] = new() { [0x007BA09E] = 1, [0x10835000] = 1, [0x0005F543] = 2 };
        Assert.Equal(Txt.GameLowLatencyPanel, Assert.Throws<InvalidOperationException>(() => Set(LowLatency.On)).Message);
        Assert.Equal(LowLatency.Ultra, Now);
        Assert.Empty(_file.Profiles);
        Dictionary<uint, uint> off = new() { [0x007BA09E] = 3, [0x10835000] = 0, [0x0005F543] = 1 };
        _driver.Profiles["game.exe"] = new(off);
        Set(LowLatency.On);
        Set(LowLatency.Default);
        Assert.Equal(off, _driver.Profiles["game.exe"]);
    }

    [Fact]
    public void ARefusalLeavesNoProfileAndNoRecord()
    {
        _driver.Refuses = true;
        Assert.Throws<InvalidOperationException>(() => Set(LowLatency.On));
        Assert.Empty(_driver.Profiles);
        Assert.Empty(_file.Profiles);
    }

    [Fact]
    public void TwoProgramsInOneProfileShareOneRecord()
    {
        _driver.Profiles["game.exe"] = new() { [0x007BA09E] = 3 };
        Set(LowLatency.On);
        GameLowLatency.Set("editor", LowLatency.Ultra, _driver, () => _file, f => _file = f);
        GameLowLatency.Set("editor", LowLatency.Default, _driver, () => _file, f => _file = f);
        Assert.Equal(new() { [0x007BA09E] = 3 }, _driver.Profiles["game.exe"]);
        Set(LowLatency.Default);
        Assert.Equal(new() { [0x007BA09E] = 3 }, _driver.Profiles["game.exe"]);
    }

    [Fact]
    public void AValueTheUserSetSinceIsWhatGoesBack()
    {
        _driver.Profiles["game.exe"] = new() { [0x007BA09E] = 3 };
        Set(LowLatency.On);
        _driver.Profiles["game.exe"][0x007BA09E] = 2; // in NVIDIA's panel
        Set(LowLatency.On);
        Set(LowLatency.Default);
        Assert.Equal(new() { [0x007BA09E] = 2 }, _driver.Profiles["game.exe"]);
        Set(LowLatency.On);
        _driver.Profiles.Remove("game.exe"); // everything restored in the driver
        Set(LowLatency.On);
        Set(LowLatency.Default);
        Assert.Empty(_driver.Profiles);
    }

    [Fact]
    public void AFailedChangeFromOneModeToTheOtherStillGoesBackWhole()
    {
        Set(LowLatency.On);
        _driver.Refuses = true;
        Assert.Throws<InvalidOperationException>(() => Set(LowLatency.Ultra));
        _driver.Refuses = false;
        Set(LowLatency.Default);
        Assert.Empty(_driver.Profiles);
    }

    [Fact]
    public void AJournalThatCantBeReadIsAnErrorAndNotAnEmptyOne()
    {
        var path = Path.Combine(Path.GetTempPath(), $"kos-low-latency-{Guid.NewGuid():N}.json");
        Assert.Empty(GameLowLatency.Load(path).Profiles);
        try
        {
            foreach (var bad in new[] { "{ \"Profiles\": {", "null", "{ \"Profiles\": null }", "" })
            {
                File.WriteAllText(path, bad);
                Assert.Equal(Txt.GameLowLatencyJournal(path), Assert.Throws<InvalidOperationException>(() => GameLowLatency.Load(path)).Message);
            }
            File.WriteAllText(path, "{ \"Profiles\": { \"Game.exe\": { \"Before\": { \"8102046\": 3 } } } }");
            Assert.Equal(3u, GameLowLatency.Load(path).Profiles["game.exe"].Before[0x007BA09E]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void DefaultPutsBackWhatWasThereBeforeTheFirstChange()
    {
        _driver.Profiles["game.exe"] = new() { [0x007BA09E] = 3, [Other] = 240 };
        Set(LowLatency.On);
        Set(LowLatency.Ultra);
        Set(LowLatency.Default);
        Assert.Equal(new() { [0x007BA09E] = 3, [Other] = 240 }, _driver.Profiles["game.exe"]);
    }

    [Fact]
    public void WhatWasChangedInNvidiasPanelMeanwhileStays()
    {
        Set(LowLatency.Ultra);
        _driver.Profiles["game.exe"][0x007BA09E] = 2;
        Set(LowLatency.Default);
        Assert.Equal(new() { [0x007BA09E] = 2 }, _driver.Profiles["game.exe"]);
    }

    [Fact]
    public void OneSetInNvidiasPanelIsShownAndCanBeTakenOff()
    {
        _driver.Profiles["game.exe"] = new() { [0x007BA09E] = 1, [0x10835000] = 1, [0x0005F543] = 2, [Other] = 240 };
        Assert.Equal(LowLatency.Ultra, Now);
        Set(LowLatency.Default);
        Assert.Equal(new() { [Other] = 240 }, _driver.Profiles["game.exe"]);
    }

    [Fact]
    public void AValueTheDriverDoesNotKeepIsAnErrorAndWhatWasThereIsStillKnown()
    {
        _driver.Profiles["game.exe"] = new() { [0x007BA09E] = 3 };
        _driver.Forgets = true;
        Assert.Equal(Txt.GameLowLatencyNotKept, Assert.Throws<InvalidOperationException>(() => Set(LowLatency.On)).Message);
        Assert.Equal(3u, _file.Profiles["game.exe"].Before[0x007BA09E]);
        _driver.Refuses = true;
        Assert.Throws<InvalidOperationException>(() => Set(LowLatency.On));
    }
}
