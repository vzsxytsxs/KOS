using KosGovernor.Core;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The options the phone may change: a closed list, each name writing its own setting, values in range; and the director's phone view.</summary>
public sealed class PhoneOptionsTests
{
    static GovernorConfig Config() => new();

    [Fact]
    public void Each_option_writes_exactly_its_own_setting()
    {
        foreach (var key in PhoneOptions.Keys)
        {
            var config = Config();
            var before = PhoneOptions.Read(config);
            var value = key == "heavyThreads" ? (before[key] == 3 ? 4 : 3) : 1 - before[key];
            Assert.Null(PhoneOptions.Apply(config, key, value));
            var after = PhoneOptions.Read(config);
            Assert.Equal(value, after[key]);
            foreach (var other in PhoneOptions.Keys.Where(k => k != key)) Assert.True(before[other] == after[other], $"{key} also changed {other}");
        }
    }

    [Theory]
    [InlineData("powerPlanId", 1)]      // not in the list
    [InlineData("ThreadDirector", 1)]   // names are exact
    [InlineData("", 1)]
    [InlineData(null, 1)]
    [InlineData("threadDirector", 2)]   // a switch is 0 or 1
    [InlineData("threadDirector", -1)]
    [InlineData("heavyThreads", 0)]     // 1 to 4
    [InlineData("heavyThreads", 5)]
    [InlineData("threadDirector", null)]
    public void Anything_else_is_refused_and_nothing_changes(string? key, int? value)
    {
        var config = Config();
        var before = PhoneOptions.Read(config);
        Assert.NotNull(PhoneOptions.Apply(config, key, value));
        Assert.Equal(before, PhoneOptions.Read(config));
    }

    [Fact]
    public void Options_held_off_by_anti_cheat_compatibility_are_listed()
    {
        var config = Config();
        config.Active.System.ThreadDirector = config.Active.System.CleanMemory = true;
        Assert.Empty(PhoneOptions.Held(config, AntiCheatPolicy.Effective(config.Active.System, compat: false)));
        Assert.Equal(["cleanMemory", "threadDirector"], PhoneOptions.Held(config, AntiCheatPolicy.Effective(config.Active.System, compat: true)).Order());
    }

    [Fact]
    public void The_director_view_has_the_busiest_threads_their_own_cores_and_what_was_moved()
    {
        Assert.False(PhoneDirector.From(null).Active);
        Assert.False(PhoneDirector.From(new DirectorSnapshot { Active = false, Game = "x" }).Active);
        var s = new DirectorSnapshot
        {
            Active = true, Game = "cs2.exe", GameCores = "2-7", Load = 0.456,
            Cores = [new DirectorCore { Cpu = 4, Role = "Own", Tid = 1100 }, new DirectorCore { Cpu = 5, Role = "Game" }],
            Threads = Enumerable.Range(1, 12).Select(i => new DirectorThread { Tid = 100 * i, Name = $"t{i}", Busy = i / 20.0, Decision = "kept" }).ToList(),
            Moved = ["discord.exe"], Lowered = ["obs64.exe"],
            History = Enumerable.Range(0, 9).Select(i => new DirectorEvent { Time = DateTime.UtcNow, Text = $"e{i}" }).ToList(),
        };
        var d = PhoneDirector.From(s);
        Assert.True(d.Active);
        Assert.Equal(("cs2.exe", "2-7", 46), (d.Game, d.Cores, d.Load));
        Assert.Equal(PhoneDirector.MaxThreads, d.Threads.Length);
        Assert.Equal(1200, d.Threads[0].Tid); // the busiest first
        Assert.Equal(60, d.Threads[0].Busy);
        Assert.Equal(4, d.Threads.Single(t => t.Tid == 1100).Cpu);
        Assert.All(d.Threads.Where(t => t.Tid != 1100), t => Assert.Equal(-1, t.Cpu));
        Assert.Equal(["discord.exe"], d.Moved);
        Assert.Equal(["obs64.exe"], d.Lowered);
        Assert.Equal(PhoneDirector.MaxHistory, d.History.Length);
        Assert.EndsWith("e8", d.History[^1]);
    }
}
