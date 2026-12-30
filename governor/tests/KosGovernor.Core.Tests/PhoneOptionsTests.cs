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
    [InlineData("heavyThreads", -1)]    // 0 (Automatic) to 4
    [InlineData("heavyThreads", 5)]
    [InlineData("threadDirector", null)]
    public void Anything_else_is_refused_and_nothing_changes(string? key, int? value)
    {
        var config = Config();
        var before = PhoneOptions.Read(config);
        Assert.NotNull(PhoneOptions.Apply(config, key, value));
        Assert.Equal(before, PhoneOptions.Read(config));
    }

    [Theory]
    [InlineData(0)] // Automatic
    [InlineData(1)] // what an app from before Automatic sends
    [InlineData(4)]
    public void The_phone_sets_every_number_of_threads_and_the_config_accepts_it(int value)
    {
        var config = Config();
        config.Active.System.HeavyThreads = 2;
        Assert.Null(PhoneOptions.Apply(config, "heavyThreads", value));
        Assert.Equal(value, config.Active.System.HeavyThreads);
        Assert.Equal(value, PhoneOptions.Read(config)["heavyThreads"]);
        Assert.Empty(Validation.Problems(config, CpuTopology.Current));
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
        // the grid as the Director page shows it, in CPU order; the widen rule and how far along it is
        Assert.Equal([(4, "Own", 0, ""), (5, "Game", 0, "")], d.Grid.Select(c => (c.Cpu, c.Role, c.Busy, c.Thread)));
        Assert.Equal((85, 10, 0), (d.WidenAt, d.WidenSeconds, d.HotSeconds));
    }

    [Fact]
    public void The_director_grid_is_bounded_and_shows_each_core_s_role_and_load()
    {
        var s = new DirectorSnapshot
        {
            Active = true, Game = "g.exe", HotSeconds = 40, // more than the widen time: shown full, not past it
            Cores = Enumerable.Range(0, 200).Reverse().Select(i => new DirectorCore { Cpu = i, Role = i == 3 ? "Own" : i == 0 ? "Avoided" : "Game", Busy = i == 3 ? 0.744 : 0, Thread = i == 3 ? "RenderThread" : null }).ToList(),
        };
        var d = PhoneDirector.From(s);
        Assert.Equal(PhoneDirector.MaxCores, d.Grid.Length);
        Assert.Equal(Enumerable.Range(0, PhoneDirector.MaxCores), d.Grid.Select(c => c.Cpu));
        Assert.Equal(("Avoided", 0), (d.Grid[0].Role, d.Grid[0].Busy));
        Assert.Equal(("Own", 74, "RenderThread"), (d.Grid[3].Role, d.Grid[3].Busy, d.Grid[3].Thread));
        Assert.Equal(d.WidenSeconds, d.HotSeconds);
    }

    [Fact]
    public void Every_option_has_the_Governor_page_s_name_and_explanation()
    {
        Assert.Equal(PhoneOptions.Keys.Order(), PhoneOptions.Texts.Select(t => t.Key).Order()); // each option once, none without text
        Assert.All(PhoneOptions.Texts, t => Assert.False(string.IsNullOrWhiteSpace(t.Name) || string.IsNullOrWhiteSpace(t.Help) || string.IsNullOrWhiteSpace(t.Group)));
        // the app cuts what is longer (Protocol.kt: group 40, name 80, help 400): a longer text would reach the phone cut
        Assert.All(PhoneOptions.Texts, t => Assert.True(t.Group.Length <= 40 && t.Name.Length <= 80 && t.Help.Length <= 400, t.Key));
        Assert.Equal("Wi-Fi without background scans", PhoneOptions.Texts.Single(t => t.Key == "wifiLowLatency").Name); // the key stays, the text is the PC's
        Assert.Equal("Disable processor idle states", PhoneOptions.Texts.Single(t => t.Key == "cStatesOff").Name);
    }

    [Fact]
    public void The_phone_app_s_fallback_texts_are_the_Governor_s()
    {
        // the app shows its own copy only for a PC too old to send the texts; it must still say what the PC says
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "phone"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var kotlin = File.ReadAllText(Path.Combine(dir!.FullName, "phone", "app", "src", "main", "java", "org", "thekos", "phone", "Protocol.kt"));
        foreach (var t in KosToolbox.Core.Text.Txt.GamemodeOptions)
            Assert.True(kotlin.Contains($"OptionText(\"{t.Key}\", \"{t.Group}\", \"{t.Name}\", \"{t.Help}\")"), $"Protocol.kt's fallback for {t.Key} differs from Txt.GamemodeOptions");
    }
}
