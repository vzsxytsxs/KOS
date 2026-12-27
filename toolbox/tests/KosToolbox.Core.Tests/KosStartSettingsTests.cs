using System.Text.Json;
using KosToolbox.Core.Catalog;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The toolbox's side of KOS Start: the Start menu choice, the layout in KOS Start's settings file, and the KOS state line it reads.</summary>
public class KosStartSettingsTests
{
    [Theory]
    [InlineData(null, "B5c")]
    [InlineData("", "B5c")]
    [InlineData("not json", "B5c")]
    [InlineData("{\"version\":1,\"layout\":\"B1\"}", "B1")]
    [InlineData("{\"version\":1,\"layout\":\"B3\",\"quick\":[]}", "B3")]
    [InlineData("{\"version\":1,\"layout\":\"B9\"}", "B5c")] // unknown: KOS Start's default, as KOS Start reads it
    [InlineData("{\"version\":2,\"layout\":\"B1\"}", "B5c")] // another format: KOS Start reads its defaults
    [InlineData("{\"layout\":\"B1\"}", "B5c")]
    [InlineData("{\"version\":1,\"layout\":7}", "B5c")]
    public void TheLayout_AsKosStartReadsIt(string? json, string layout) => Assert.Equal(layout, StartMenus.ReadLayout(json));

    [Fact]
    public void WritingTheConfig_RefusesALinkAlongThePath_AndWritesNothingThroughIt()
    {
        var root = TestLinks.NewTemp("kosstart-");
        try
        {
            var target = Path.Combine(root, "elsewhere");
            Directory.CreateDirectory(target);
            foreach (var linked in new[] { Path.Combine(root, "KOS"), Path.Combine(root, "KOS2", "Start") })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(linked)!);
                TestLinks.Junction(linked, target);
                var path = linked.EndsWith("Start") ? Path.Combine(linked, "start.json") : Path.Combine(linked, "Start", "start.json");
                Assert.Throws<InvalidOperationException>(() => StartMenus.ChangeConfig(path, _ => "{}"));
                Assert.Empty(Directory.EnumerateFileSystemEntries(target)); // nothing created through the link
            }

            var plain = Path.Combine(root, "KOS3", "Start", "start.json");
            StartMenus.ChangeConfig(plain, _ => "{\"version\":1}");
            Assert.Equal("{\"version\":1}", File.ReadAllText(plain));
        }
        finally { TestLinks.Delete(root); }
    }

    /// <summary>Couch mode keeps its hidden games in KOS Start's file (phase 26d): whatever the toolbox writes there keeps them.</summary>
    [Fact]
    public void WhateverTheToolboxWrites_KeepsTheGamesHiddenInCouchMode()
    {
        const string file = "{\"version\":1,\"layout\":\"B5c\",\"pins\":[\"A\"],\"hidden\":[\"steam:10\",\"epic:x\"]}";
        static string[] Hidden(string json)
        {
            using var doc = JsonDocument.Parse(json);
            return [.. doc.RootElement.GetProperty("hidden").EnumerateArray().Select(e => e.GetString()!)];
        }
        Assert.Equal(["steam:10", "epic:x"], Hidden(StartMenus.WithLayout(file, "B3")));
        Assert.Equal(["steam:10", "epic:x"], Hidden(StartMenus.WithAnimations(file, "off")));
        var (imported, _, _) = KosToolbox.Core.Profiles.StartProfile.Plan("{\"layout\":\"B1\",\"pins\":[\"B\"]}", file); // a profile's import too
        Assert.Equal(["steam:10", "epic:x"], Hidden(imported!));
    }

    [Fact]
    public void WritingALayout_KeepsTheQuickButtonsAndPins()
    {
        var json = StartMenus.WithLayout("{\"version\":1,\"layout\":\"B5c\",\"quick\":[\"gamemode\"],\"pins\":[\"A\",\"B\"]}", "B3");
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("B3", doc.RootElement.GetProperty("layout").GetString());
        Assert.Equal(["gamemode"], doc.RootElement.GetProperty("quick").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["A", "B"], doc.RootElement.GetProperty("pins").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("B3", StartMenus.ReadLayout(json));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("broken {")]
    [InlineData("{\"version\":2,\"quick\":[\"wifi\"]}")]
    [InlineData("[]")]
    public void WritingALayout_OverAFileKosStartCantRead_StartsAFreshOne(string? json)
    {
        var written = StartMenus.WithLayout(json, "B1");
        using var doc = JsonDocument.Parse(written);
        Assert.Equal(1, doc.RootElement.GetProperty("version").GetInt32());
        Assert.Equal("B1", doc.RootElement.GetProperty("layout").GetString());
        Assert.False(doc.RootElement.TryGetProperty("quick", out _)); // KOS Start's own defaults then
    }

    [Theory]
    [InlineData(null, "kos")]
    [InlineData("broken {", "kos")]
    [InlineData("{\"version\":1}", "kos")]
    [InlineData("{\"version\":1,\"animations\":\"on\"}", "on")]
    [InlineData("{\"version\":1,\"animations\":\"off\"}", "off")]
    [InlineData("{\"version\":1,\"animations\":\"fast\"}", "kos")]
    [InlineData("{\"version\":1,\"animations\":false}", "kos")]
    [InlineData("{\"version\":2,\"animations\":\"off\"}", "kos")]
    public void TheAnimationsChoice_AsKosStartReadsIt(string? json, string animations) => Assert.Equal(animations, StartMenus.ReadAnimations(json));

    [Fact]
    public void WritingTheAnimationsChoice_KeepsTheRest_AndRefusesAnUnknownOne()
    {
        var json = StartMenus.WithAnimations("{\"version\":1,\"layout\":\"B3\",\"quick\":[\"gamemode\"],\"pins\":[\"A\"]}", "off");
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("off", doc.RootElement.GetProperty("animations").GetString());
        Assert.Equal("B3", doc.RootElement.GetProperty("layout").GetString());
        Assert.Equal(["gamemode"], doc.RootElement.GetProperty("quick").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["A"], doc.RootElement.GetProperty("pins").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("off", StartMenus.ReadAnimations(json));
        Assert.Equal("B3", StartMenus.ReadLayout(StartMenus.WithLayout(json, "B3"))); // and a layout change keeps it
        Assert.Equal("off", StartMenus.ReadAnimations(StartMenus.WithLayout(json, "B1")));
        Assert.Equal("on", StartMenus.ReadAnimations(StartMenus.WithAnimations("broken {", "on")));
        Assert.Throws<ArgumentException>(() => StartMenus.WithAnimations(null, "fast"));
    }

    [Theory]
    [InlineData(null, "monitor")]
    [InlineData("broken {", "monitor")]
    [InlineData("{\"version\":1}", "monitor")]
    [InlineData("{\"version\":1,\"frames\":\"60\"}", "60")]
    [InlineData("{\"version\":1,\"frames\":60}", "monitor")]
    [InlineData("{\"version\":1,\"frames\":\"monitor\"}", "monitor")]
    [InlineData("{\"version\":1,\"frames\":\"120\"}", "monitor")]
    [InlineData("{\"version\":2,\"frames\":\"60\"}", "monitor")]
    public void TheFramesChoice_AsKosStartReadsIt(string? json, string frames) => Assert.Equal(frames, StartMenus.ReadFrames(json));

    [Fact]
    public void WritingTheFramesChoice_KeepsTheRest_AndRefusesAnUnknownOne()
    {
        var json = StartMenus.WithFrames("{\"version\":1,\"layout\":\"B3\",\"animations\":\"on\",\"quick\":[],\"pins\":[\"A\"]}", "60");
        Assert.Equal("60", StartMenus.ReadFrames(json));
        Assert.Equal("B3", StartMenus.ReadLayout(json));
        Assert.Equal("on", StartMenus.ReadAnimations(json));
        Assert.Equal("60", StartMenus.ReadFrames(StartMenus.WithAnimations(StartMenus.WithLayout(json, "B1"), "off"))); // the other choices keep it
        using var back = JsonDocument.Parse(StartMenus.WithFrames(json, "monitor"));
        Assert.False(back.RootElement.TryGetProperty("frames", out _)); // the default is written as nothing, as KOS Start does
        Assert.Equal(["A"], back.RootElement.GetProperty("pins").EnumerateArray().Select(e => e.GetString()));
        Assert.Throws<ArgumentException>(() => StartMenus.WithFrames(null, "120"));
    }

    [Theory]
    [InlineData(null, "columns")]
    [InlineData("broken {", "columns")]
    [InlineData("{\"version\":1,\"panel\":\"plain\"}", "plain")]
    [InlineData("{\"version\":1,\"panel\":\"list\"}", "list")]
    [InlineData("{\"version\":1,\"panel\":\"round\"}", "columns")]
    [InlineData("{\"version\":1,\"panel\":2}", "columns")]
    [InlineData("{\"version\":2,\"panel\":\"list\"}", "columns")]
    public void TheQuickPanelsLook_AsKosStartReadsIt(string? json, string panel) => Assert.Equal(panel, StartMenus.ReadPanel(json));

    [Fact]
    public void WritingTheQuickPanelsLook_KeepsTheRest_AndRefusesAnUnknownOne()
    {
        var json = StartMenus.WithPanel("{\"version\":1,\"layout\":\"B3\",\"frames\":\"60\",\"pins\":[\"A\"]}", "list");
        Assert.Equal("list", StartMenus.ReadPanel(json));
        Assert.Equal("B3", StartMenus.ReadLayout(json));
        Assert.Equal("60", StartMenus.ReadFrames(json));
        Assert.Equal("list", StartMenus.ReadPanel(StartMenus.WithFrames(StartMenus.WithLayout(json, "B1"), "monitor"))); // the other choices keep it
        using var back = JsonDocument.Parse(StartMenus.WithPanel(json, "columns"));
        Assert.False(back.RootElement.TryGetProperty("panel", out _)); // the default is written as nothing, as KOS Start does
        Assert.Throws<ArgumentException>(() => StartMenus.WithPanel(null, "round"));
    }

    [Fact]
    public void AnUnknownLayout_IsNeverWritten() => Assert.Throws<ArgumentException>(() => StartMenus.WithLayout(null, "B9"));

    [Fact]
    public void TheStartMenuEntry_OffersKosStart_AsTheKosDefault_AndChoosesItBeforeItsScript()
    {
        var entry = KosCatalog.Tweaks.Single(t => t.Id == "start-menu");
        Assert.Equal(["kosstart", "windows", "openshell"], entry.Options.Select(o => o.Key));
        Assert.Equal("kosstart", entry.KosDefault);
        Assert.NotNull(entry.Prepare);
        // KOS Start turns Windows' own menu off (user decision, 2026-12-06: it never opens in KOS Start's place) and Open-Shell off: the
        // script's 3, the same script and pin as Windows (1) and Open-Shell (2); the Windows menu app reads back renamed.
        Assert.Equal("3", entry.Scripts["kosstart"].Args);
        Assert.Equal("1", entry.Scripts["windows"].Args);
        Assert.Equal(entry.Scripts["windows"] with { Args = "3" }, entry.Scripts["kosstart"]);
        var host = entry.Specs.Single(s => s.Setting is StartMenuHostSetting).Targets;
        Assert.Equal(host["openshell"], host["kosstart"]);
        Assert.NotEqual(host["windows"], host["kosstart"]);
        // Windows' quick settings (ShellHost.exe) go off only with KOS Start, which has its own panel; optional: older Windows versions don't have the file.
        var quick = entry.Specs.Single(s => s.Setting.Key == "file:shell-host");
        Assert.Equal((Target.Set("off"), Target.Set("on"), Target.Set("on")), (quick.Targets["kosstart"], quick.Targets["windows"], quick.Targets["openshell"]));
        Assert.True(quick.Optional);
        Assert.Contains(@"\System32\ShellHost.exe", quick.Setting.Display);
        Assert.Equal("kosstart", entry.ConfirmationOption); // the user is told after applying that Windows' menu is off and how to get it back
        Assert.Contains("Windows key opens nothing", entry.ConfirmationNote);
        // Open-Shell's switch is optional: an installation without Open-Shell still has the entry.
        Assert.True(entry.Specs.Single(s => s.Setting is OpenShellAutoStartSetting).Optional);
        Assert.Contains(entry.Specs, s => s.Setting is KosStartSetting);
        var layout = KosCatalog.Tweaks.Single(t => t.Id == "kos-start-layout");
        Assert.Equal(["B5c", "B1", "B3"], layout.Options.Select(o => o.Key));
        Assert.Equal("B5c", layout.KosDefault);
        Assert.Contains("recent", layout.ConfirmationNote); // the user is told what B3 needs when choosing it
    }

    [Fact]
    public void ShellExperienceHost_IsItsOwnOption_OnByDefault_AndSaysWhatIsLost()
    {
        var entry = KosCatalog.Tweaks.Single(t => t.Id == "shell-experience-host");
        Assert.Equal(("on", "on"), (entry.KosDefault, entry.WindowsDefault));
        Assert.Equal(("1", "2"), (entry.Scripts["on"].Args, entry.Scripts["off"].Args));
        Assert.Contains(@"\ShellExperienceHost.exe", Assert.Single(entry.Specs).Setting.Display);
        foreach (var lost in new[] { "notification pop-ups", "calendar", "right-click menu", "Share" }) Assert.Contains(lost, entry.Description);
        // KOS Start never touches it (user decision, 2026-12-26).
        Assert.DoesNotContain(KosCatalog.Tweaks.Single(t => t.Id == "start-menu").Specs, s => s.Setting.Key == "file:shell-experience-host");
    }

    [Fact]
    public void TextInputHost_IsAnOption_OnByDefault_AndSaysWhatIsLostAndWhatWasntTested()
    {
        var entry = KosCatalog.Tweaks.Single(t => t.Id == "text-input-host");
        Assert.Equal(("on", "on"), (entry.KosDefault, entry.WindowsDefault));
        Assert.Equal(("1", "2"), (entry.Scripts["on"].Args, entry.Scripts["off"].Args));
        Assert.Contains(entry.Specs, s => s.Setting.Display.Contains(@"\TextInputHost.exe (.old = off)"));
        Assert.Contains(entry.Specs, s => s.Setting.Display.Contains("Debugger")); // the older script's block reads as not on
        foreach (var said in new[] { "Win+.", "Win+V", "touch keyboard", "Not tested: voice typing" }) Assert.Contains(said, entry.Description);
    }

    [Fact]
    public void TheKosStateLine_HasTheBuildAndHowManySettingsDiffered()
    {
        var json = KosStateSummary.Json("26300.9457", 3, new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc));
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("26300.9457", doc.RootElement.GetProperty("build").GetString());
        Assert.Equal(3, doc.RootElement.GetProperty("changed").GetInt32());
        Assert.StartsWith("2026-12-05T10:00:00", doc.RootElement.GetProperty("checked").GetString());
        Assert.Equal("", JsonDocument.Parse(KosStateSummary.Json(null, 0, DateTime.UtcNow)).RootElement.GetProperty("build").GetString());
    }

    [Fact]
    public void TheKosStateSummary_IsWrittenWhole_ToThePathGiven()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kos-start-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(dir, "Start", "kos-state.json");
            var report = new KosReport([], 0, 0, null, null, new KosSnapshot(), new KosSnapshot());
            KosStateSummary.Write(report, path);
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            Assert.Equal(0, doc.RootElement.GetProperty("changed").GetInt32());
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
