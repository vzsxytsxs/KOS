using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The Governor section of a .kosprofile: added the Governor's own way, without the programs a profile would open.</summary>
public sealed class ProfileTransferTests
{
    static GovernorConfig Source()
    {
        var c = new GovernorConfig { Masks = { new CpuMask { Name = "First", Cpus = "0" } } };
        var p = c.Profiles[0];
        p.Name = "Competitive";
        p.AutoOpensPrograms = true;
        p.Rules.Add(new ProcessRule { Exe = "game.exe", Affinity = "mask:First" });
        p.Rules.Add(new ProcessRule { Exe = "updater.exe", Action = RuleAction.Terminate });
        p.OnEnable.Rules.Add(new ProcessRule { Exe = "chat.exe", Action = RuleAction.Suspend });
        p.OnEnable.Start.Add(new StartEntry { Path = @"C:\Tools\overlay.exe", Arguments = "--quiet" });
        p.OnDisable.Start.Add(new StartEntry { Path = @"C:\Tools\backup.exe" });
        return c;
    }

    [Fact]
    public void ProfilesComeInWithTheirMasksButWithoutTheProgramsTheyWouldOpen()
    {
        var exported = ProfileTransfer.ExportAll(Source());
        var target = new GovernorConfig();
        var before = System.Text.Json.JsonSerializer.Serialize(target, GovernorJson.Default.GovernorConfig);

        var (result, items) = ProfileTransfer.Plan(target, exported);

        Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize(target, GovernorJson.Default.GovernorConfig)); // the current config isn't touched
        var item = Assert.Single(items);
        Assert.Null(item.Problem);
        Assert.Equal("Competitive", item.Name);
        Assert.Equal(new[] { "overlay.exe", "backup.exe" }, item.DroppedPrograms);
        Assert.Equal(new[] { "updater.exe", "chat.exe" }, item.EndsOrPauses);   // listed in the preview
        Assert.Equal(2, result.Profiles.Count);
        var added = result.Profiles[1];
        Assert.Empty(added.OnEnable.Start);
        Assert.Empty(added.OnDisable.Start);
        Assert.False(added.AutoOpensPrograms);
        Assert.Contains(result.Masks, m => m.Name == "First" && m.Cpus == "0");
        Assert.Empty(Validation.Problems(result, CpuTopology.Current));
    }

    [Fact]
    public void ANameAlreadyTakenGetsANumber_AndAProfileThatFailsValidationIsSkippedAlone()
    {
        var exported = ProfileTransfer.ExportAll(Source());
        var target = new GovernorConfig { Masks = { new CpuMask { Name = "First", Cpus = "0,1" } } }; // same mask name, other processors
        target.Profiles[0].Name = "Competitive";
        var ok = new GovernorConfig();
        ok.Profiles[0].Name = "Competitive";
        var (_, renamed) = ProfileTransfer.Plan(ok, exported);
        Assert.Equal("Competitive (2)", Assert.Single(renamed).Name);

        var (result, items) = ProfileTransfer.Plan(target, exported.Append("""{"Profile":{"Name":"Plain"}}"""));
        Assert.NotNull(items[0].Problem);   // the mask clash
        Assert.Null(items[1].Problem);
        Assert.Equal(new[] { "Competitive", "Plain" }, result.Profiles.Select(p => p.Name));
    }

    [Theory]
    [InlineData("""{"Profile":5}""")]
    [InlineData("""{"Profile":{"Name":"x","Rules":[{"Exe":"","Action":"Terminate"}]}}""")]   // a rule without a program fails validation
    [InlineData("""{"Profile":{"Name":"x","Rules":[{"Exe":"a.exe","Action":"Explode"}]}}""")]
    public void AMalformedOrInvalidProfileIsSkippedWithItsReason(string json)
    {
        var target = new GovernorConfig();
        var (result, items) = ProfileTransfer.Plan(target, new[] { json });
        Assert.NotNull(Assert.Single(items).Problem);
        Assert.Single(result.Profiles);
    }

    // JSON null where the Governor expects a list or a section: that profile is skipped with its reason, the next one still comes in
    [Theory]
    [InlineData("""{"Profile":{"Name":"x","OnEnable":null}}""")]
    [InlineData("""{"Profile":{"Name":"x","OnEnable":{"Start":[null]}}}""")]
    [InlineData("""{"Profile":{"Name":"x","OnDisable":{"Start":null}}}""")]
    [InlineData("""{"Profile":{"Name":"x","Rules":[null]}}""")]
    [InlineData("""{"Profile":{"Name":"x","Rules":null}}""")]
    [InlineData("""{"Profile":{"Name":"x","System":null}}""")]
    [InlineData("""{"Profile":{"Name":"x"},"Masks":null}""")]
    [InlineData("""{"Profile":{"Name":"x"},"Masks":[null]}""")]
    [InlineData("""{"Profile":{"Name":"x","Rules":[{"Exe":null,"Action":"Terminate"}]}}""")]
    [InlineData("""{"Profile":{"Name":"x","Rules":[{"Exe":"a.exe","Services":null}]}}""")]
    [InlineData("""{"Profile":{"Name":"x","Rules":[{"Exe":"a.exe","Threads":null}]}}""")]
    [InlineData("""{"Profile":{"Name":"x","OnEnable":{"Rules":[{"Exe":"a.exe","Services":[{"Service":null}]}]}}}""")]
    [InlineData("""{"Profile":{"Name":"x","OnDisable":{"Rules":[{"Exe":"a.exe","Threads":[null]}]}}}""")]
    [InlineData("""{"Profile":{"Name":"x","System":{"RtssGameLimits":[{"Exe":null,"Fps":60}]}}}""")]
    [InlineData("""{"Profile":{"Name":"x"},"Masks":[{"Name":null,"Cpus":"0"}]}""")]
    public void ANullPartSkipsThatProfileOnly(string json)
    {
        Assert.NotNull(ProfileTransfer.NullPart(System.Text.Json.JsonSerializer.Deserialize(json, GovernorJson.Default.ProfileFile)!)); // caught by the check, not by luck
        var (result, items) = ProfileTransfer.Plan(new GovernorConfig(), new[] { json, """{"Profile":{"Name":"Plain"}}""" });
        Assert.NotNull(items[0].Problem);
        Assert.Null(items[1].Problem);
        Assert.Equal(new[] { "Profile 1", "Plain" }, result.Profiles.Select(p => p.Name));
    }

    [Fact]
    public void KeepRtssRunningIsDropped_AndWhatTheProfileChangesInWindowsIsListed()
    {
        var src = new GovernorConfig();
        var p = src.Profiles[0];
        p.Name = "Heavy";
        (p.System.RtssKeepRunning, p.System.StopWindowsUpdate, p.System.CStatesOff) = (true, true, true);
        var (result, items) = ProfileTransfer.Plan(new GovernorConfig(), ProfileTransfer.ExportAll(src));
        var item = Assert.Single(items);
        Assert.Contains("RTSS", item.DroppedPrograms);
        Assert.False(result.Profiles[1].System.RtssKeepRunning);
        Assert.Contains(KosToolbox.Core.Text.Txt.GovSysStopWindowsUpdate, item.SystemChanges);
        Assert.Contains(KosToolbox.Core.Text.Txt.GovSysCStatesOff, item.SystemChanges);
    }

    // Every setting that makes gamemode change Windows (GamemodeSystemSettings.Any) shows in the preview: one added later must be named too.
    [Fact]
    public void EverySystemSettingThatCountsIsListed()
    {
        var bools = typeof(GamemodeSystemSettings).GetProperties().Where(x => x.PropertyType == typeof(bool) && x.CanWrite).ToList();
        foreach (var prop in bools)
        {
            var p = new Profile();
            foreach (var b in bools) b.SetValue(p.System, false);
            Assert.Empty(ProfileTransfer.SystemChanges(p));
            prop.SetValue(p.System, true);
            if (p.System.Any) Assert.True(ProfileTransfer.SystemChanges(p).Count > 0, prop.Name);
        }
        var q = new Profile();
        foreach (var b in bools) b.SetValue(q.System, false);
        q.System.RtssFrameLimit = 60;
        Assert.Single(ProfileTransfer.SystemChanges(q));
        q.System.RtssFrameLimit = 0;
        q.System.RtssLimiterMode = RtssLimiterMode.Reflex;
        Assert.Single(ProfileTransfer.SystemChanges(q));
        q.System.RtssLimiterMode = RtssLimiterMode.Own;
        q.System.RtssGameLimits.Add(new RtssGameLimit { Exe = "a.exe", Fps = 60 });
        Assert.Single(ProfileTransfer.SystemChanges(q));
        q = new Profile();
        foreach (var b in bools) b.SetValue(q.System, false);
        q.Rules.Add(new ProcessRule { Exe = "a.exe", DisplayMode = new DisplayModeSetting { Width = 1280, Height = 720 } });
        Assert.Equal(new[] { KosToolbox.Core.Text.Txt.GovSysRuleDisplayMode }, ProfileTransfer.SystemChanges(q));
    }

    [Fact]
    public void PerGameSettingsFollowTheirProfilesNewNameAndAreCheckedAsASaveChecksThem()
    {
        var src = new GovernorConfig();
        src.Profiles[0].Name = "Ranked";
        src.AutoGamemode.PerGame = [new() { Name = "cs2", Profile = "Ranked", Dpi = 800 }];
        var target = new GovernorConfig();
        target.Profiles[0].Name = "Ranked";
        target.Profiles.Add(new Profile { Name = "Mine" });
        target.AutoGamemode.PerGame = [new() { Name = "valorant", FpsLimit = 200 }];

        var (planned, items) = ProfileTransfer.Plan(target, ProfileTransfer.ExportAll(src));
        var games = ProfileTransfer.ExportGames(src).Concat(new[]
        {
            """{"Name":"dota2","Profile":"Nowhere"}""",      // a profile neither in the file nor here
            """{"Name":"apex","FpsLimit":5}""",              // out of range
            """{"Name":"C:\\x\\a.exe","Dpi":800}""",         // not a program name
            """{"Name":"valorant","Profile":"Mine"}""",      // replaces this PC's, with one of this PC's profiles
            """{"Name":"empty"}""",                          // nothing in it
            """{"Name":null}""", "[]",
        });
        var (result, gameItems) = ProfileTransfer.PlanGames(planned, games, items);
        Assert.Equal(new[] { "cs2.exe: profile Ranked (2), 800 DPI", "valorant.exe: profile Mine" },
            gameItems.Where(g => g.Problem is null).Select(g => $"{g.Program}: {g.What}"));
        Assert.True(gameItems.Single(g => g.Program == "valorant.exe" && g.Problem is null).Replaces);
        Assert.Equal(6, gameItems.Count(g => g.Problem is not null));
        Assert.Equal(new[] { "cs2:Ranked (2)", "valorant:Mine" }, result.AutoGamemode.PerGame!.Select(g => $"{g.Name}:{g.Profile}").OrderBy(x => x));
        Assert.Empty(Validation.Problems(result, CpuTopology.Current));
        Assert.Single(target.AutoGamemode.PerGame!); // the configuration passed in isn't changed
    }
}
