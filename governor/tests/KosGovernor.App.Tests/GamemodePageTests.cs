using System.IO;
using System.Text.RegularExpressions;
using KosGovernor.Core;
using KosGovernor.ViewModels;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.App.Tests;

/// <summary>
/// Gamemode › What it changes and Director › Settings (Phase 18 item 4): the settings are groups of one-line rows; a group says how
/// many of its switches are on, a row's click opens what it does. The texts a group shows are computed by functions with no system
/// state, which run here; the rows are read from the window's source (building it needs the app's resources and the real config).
/// </summary>
public sealed class GamemodePageTests
{
    static readonly string Xaml = ProcessesPageTests.View("MainWindow.xaml");
    static string Page(string key, string next) => ProcessesPageTests.Between(Xaml, $"ConverterParameter={key}}}", next);
    static string Changes => Page("Gamemode", "<!-- Gamemode › Programs:");
    static string DirectorSettings => Page("DirectorSettings", "<!-- Instant replay:");

    sealed record Row(string Bind, string Name, string Help, string Header, string Start);

    /// <summary>The rows of a stretch of the window, in order: the switch's binding, the name and the text the click opens.</summary>
    static List<Row> Rows(string xaml) => xaml.Split("<Expander Style=\"{StaticResource GmRow}\"").Skip(1).Select(chunk =>
    {
        var start = chunk[..chunk.IndexOf('>')];
        var header = chunk[..chunk.IndexOf("</Expander.Header>", StringComparison.Ordinal)];
        var box = Assert.Single(Regex.Matches(header, @"<CheckBox [^>]*>"));
        Assert.EndsWith("/>", box.Value);                                                      // the switch holds no text: the name is the row's
        var name = Regex.Match(start, @"AutomationProperties\.Name=""\{x:Static t:Txt\.(\w+)\}""").Groups[1].Value;
        var help = Regex.Match(start, @" Content=""\{x:Static t:Txt\.(\w+)\}""").Groups[1].Value;
        Assert.Contains($"AutomationProperties.HelpText=\"{{x:Static t:Txt.{help}}}\"", start);
        Assert.Contains($"AutomationProperties.Name=\"{{x:Static t:Txt.{name}}}\"", box.Value); // without its text, the switch still has a name
        Assert.Contains($"AutomationProperties.HelpText=\"{{x:Static t:Txt.{help}}}\"", box.Value);
        Assert.Contains($"<TextBlock Style=\"{{StaticResource GmName}}\" Text=\"{{x:Static t:Txt.{name}}}\" />", header);
        Assert.DoesNotContain("ToolTip=", start);                                              // the click shows it: no tooltip over the open text
        return new Row(Regex.Match(box.Value, @"IsChecked=""\{Binding (\w+)\}""").Groups[1].Value, name, help, header, start);
    }).ToList();

    [Fact]
    public void A_group_s_line_counts_its_switches_that_are_on()
    {
        using (UiLanguage.Use(false))
        {
            Assert.Equal("0 of 2 on", ConfigViewModel.OnOf(false, false));
            Assert.Equal("1 of 3 on", ConfigViewModel.OnOf(false, true, false));
            Assert.Equal("4 of 4 on", ConfigViewModel.OnOf(true, true, true, true));
        }
        using (UiLanguage.Use(true)) Assert.Equal("2 de 3 ligados", ConfigViewModel.OnOf(true, false, true));
    }

    [Theory]
    [InlineData("GmCpuOn", "SysCStates, SysGameCores, SysBackgroundEfficiency, SysRestrain")]
    [InlineData("GmMemoryOn", "SysCleanMemory, SysPurgeStandby")]
    [InlineData("GmWindowsOn", "SysStopUpdate, SysStopSearch, SysPowerPlan")]
    [InlineData("GmDisplayOn", "SysDwmMmcss, SysTransparency, SysKeepAwake, SysAudio, SysWifi")]
    public void A_group_counts_exactly_the_switches_it_holds_and_is_read_again_after_every_change(string count, string switches)
    {
        // The group in the window: from its line to the next group's.
        var groups = Regex.Split(Changes, @"(?=<Expander [^>]*Tag=""\{Binding \w+\}"")");
        var group = Assert.Single(groups, g => g.Contains($"Tag=\"{{Binding {count}}}\""));
        Assert.Equal(switches, string.Join(", ", Rows(group).Select(r => r.Bind)));

        // The view model counts the same ones, and the name is among those raised after a change (or the line would go stale).
        var model = ProcessesPageTests.Model("ConfigViewModel.WindowsChanges.cs");
        Assert.Contains($"public string {count} => OnOf({switches});", model);
        var raised = ProcessesPageTests.Between(model, "static readonly string[] SystemNames = {", "};");
        Assert.Contains($"nameof({count})", raised);
        Assert.Contains("foreach (var n in SystemNames) Raise(n);", ProcessesPageTests.Model("ConfigViewModel.cs"));
    }

    [Fact]
    public void The_timer_s_line_says_the_resolution_and_when_or_that_Windows_decides()
    {
        Assert.Equal(Txt.GcTimerOff, ConfigViewModel.TimerLine(TimerMode.Off, 5070));
        Assert.Equal($"{0.507:0.0###} ms · {Txt.GcWhileGamemode}", ConfigViewModel.TimerLine(TimerMode.Gamemode, 5070));
        Assert.Equal($"{1.0:0.0###} ms · {Txt.GcAlways}", ConfigViewModel.TimerLine(TimerMode.Always, 10000));

        var model = ProcessesPageTests.Model("ConfigViewModel.Rtss.cs");
        Assert.Contains("new IntOption(Ms(v), v)", model);                                     // the list and the line write the resolution the same way
        Assert.Contains("public string TimerSummary => TimerLine(_config.Timer.Mode, _config.Timer.Resolution);", model);
        Assert.Contains("nameof(TimerSummary)", ProcessesPageTests.Between(ProcessesPageTests.Model("ConfigViewModel.WindowsChanges.cs"), "static readonly string[] SystemNames = {", "};"));

        // The group holds the two choices the card held, on the same properties.
        var group = ProcessesPageTests.Between(Changes, "Tag=\"{Binding TimerSummary}\"", "<!-- What gamemode changes for comfort");
        Assert.Contains("Header=\"{x:Static t:Txt.EngStTimer}\"", Changes);
        Assert.Matches(@"<ComboBox [^>]*ItemsSource=""\{Binding TimerResolutionOptions\}""[^>]*SelectedValue=""\{Binding TimerResolution\}"" IsEnabled=""\{Binding TimerOn\}""", group);
        Assert.Matches(@"<ListBox [^>]*ItemsSource=""\{Binding TimerModeOptions\}""[^>]*SelectedValue=""\{Binding TimerMode\}""[^>]*ToolTip=""\{x:Static t:Txt\.GvTimerTip\}""", group);
    }

    [Fact]
    public void What_it_changes_is_fourteen_one_line_rows_whose_click_opens_the_long_text()
    {
        var rows = Rows(Changes);
        Assert.Equal(new[]
        {
            "SysCStates GmCStatesName GmCStatesHelp", "SysGameCores GvGameCores GvGameCoresHelp", "SysBackgroundEfficiency GmEfficiencyName GmEfficiencyHelp", "SysRestrain GmRestrainName GmRestrainHelp",
            "SysCleanMemory GmCleanName GmCleanHelp", "SysPurgeStandby GvPurgeName GvPurgeHelp",
            "SysStopUpdate GmUpdateName GmUpdateHelp", "SysStopSearch GmSearchName GmSearchHelp", "SysPowerPlan PowerPlan GvPlanHelp",
            "SysDwmMmcss GmDwmName GmDwmHelp", "SysTransparency GmTransparencyName GmTransparencyHelp", "SysKeepAwake GmAwakeName GmAwakeHelp", "SysAudio GmAudioName GmAudioHelp", "SysWifi GmWifiName GmWifiHelp",
        }, rows.Select(r => $"{r.Bind} {r.Name} {r.Help}"));

        // The text is the row's Content, shown by the shared row only when it opens; none starts open.
        Assert.Contains("<Style x:Key=\"GmRow\" TargetType=\"Expander\" BasedOn=\"{StaticResource SettingItem}\"><Setter Property=\"ContentTemplate\" Value=\"{StaticResource RowHelp}\" /></Style>", Xaml);
        Assert.All(rows, r => Assert.DoesNotContain("IsExpanded", r.Start));
        // No explanation is open on the page: the short texts left it (the director's line keeps its one line, as drawn).
        Assert.Equal(new[] { "GmDirectorShort" }, Regex.Matches(Changes, @"Txt\.(\w+Short)\}").Select(m => m.Groups[1].Value));

        // The controls a row had are on its line, on the same properties.
        string Line(string bind) => rows.Single(r => r.Bind == bind).Header;
        Assert.Matches(@"ItemsSource=""\{Binding GameCoresOptions\}""[^>]*SelectedValue=""\{Binding SysGameCoresSpec\}"" IsEnabled=""\{Binding SysGameCores\}""", Line("SysGameCores"));
        Assert.Matches(@"ItemsSource=""\{Binding PowerPlanOptions\}""[^>]*SelectedValue=""\{Binding SysPowerPlanId\}"" IsEnabled=""\{Binding SysPowerPlan\}""", Line("SysPowerPlan"));
        Assert.Matches(@"ItemsSource=""\{Binding CleanDelayOptions\}""[^>]*SelectedValue=""\{Binding SysCleanDelay\}"" IsEnabled=""\{Binding SysCleanMemory\}""", Line("SysCleanMemory"));
        Assert.Matches(@"IsEnabled=""\{Binding SysPurgeStandby\}"">\s*<ComboBox [^>]*SelectedItem=""\{Binding SysPurgeStandbyMb\}""[^>]*/>\s*<ComboBox [^>]*SelectedItem=""\{Binding SysPurgeFreeMb\}""", Line("SysPurgeStandby"));
    }

    [Fact]
    public void A_warning_is_on_the_line_and_its_group_starts_open()
    {
        // "No effect on this PC" is a state, not an explanation: on the row's line (not in what the click opens), in a group that
        // starts open when there is one. The same for the timer's note.
        var dwm = Rows(Changes).Single(r => r.Bind == "SysDwmMmcss").Header;
        Assert.Matches(@"<TextBlock Text=""\{Binding DwmMmcssProblem\}""[^>]*Foreground=""\{StaticResource WarningBrush\}""[^>]*Visibility=""\{Binding DwmMmcssProblem, Converter=\{StaticResource VisibleIf\}, ConverterParameter=text\}""", dwm);

        foreach (var (tag, state) in new[] { ("GmDisplayOn", "DwmMmcssProblem"), ("TimerSummary", "TimerNote") })
        {
            var style = ProcessesPageTests.Between(Changes, $"Tag=\"{{Binding {tag}}}\"", "</Expander.Style>");
            Assert.Matches(@"BasedOn=""\{StaticResource GroupCard\}"">\s*<Setter Property=""IsExpanded"" Value=""True"" />\s*<Style\.Triggers><DataTrigger Binding=""\{Binding " + state
                + @"\}"" Value=""\{x:Null\}""><Setter Property=""IsExpanded"" Value=""False"" /></DataTrigger></Style\.Triggers>", style);
        }
        var timer = ProcessesPageTests.Between(Changes, "Tag=\"{Binding TimerSummary}\"", "<!-- What gamemode changes for comfort");
        Assert.Matches(@"<TextBlock Text=""\{Binding TimerNote\}""[^>]*Visibility=""\{Binding TimerNote, Converter=\{StaticResource VisibleIf\}, ConverterParameter=text\}""", timer);

        // The first group is open; the others start closed.
        Assert.Equal(new[] { "GmCpuOn" }, Regex.Matches(Changes, @"<Expander Style=""\{StaticResource GroupCard\}""[^>]*Tag=""\{Binding (\w+)\}""[^>]*IsExpanded=""True""").Select(m => m.Groups[1].Value));
        Assert.Equal(new[] { "GmCpuOn", "GmMemoryOn", "GmWindowsOn" }, Regex.Matches(Changes, @"<Expander Style=""\{StaticResource GroupCard\}""[^>]*Tag=""\{Binding (\w+)\}""").Select(m => m.Groups[1].Value));
    }

    [Fact]
    public void The_director_s_settings_are_its_switch_and_three_options_that_need_it_on()
    {
        var rows = Rows(DirectorSettings);
        Assert.Equal(new[]
        {
            "SysDirector GmDirectorName GmDirectorHelp", "SysMoveBackground GmMoveName GmMoveHelp",
            "SysNormalizePriorities GmNormalizeName GmNormalizeHelp", "SysAvoidInterrupts GmInterruptsName GmInterruptsHelp",
        }, rows.Select(r => $"{r.Bind} {r.Name} {r.Help}"));
        Assert.Matches(@"ItemsSource=""\{Binding HeavyThreadOptions\}"" SelectedItem=""\{Binding SysHeavyThreads\}""[^>]*IsEnabled=""\{Binding SysDirector\}""", rows[0].Header);
        Assert.DoesNotContain("IsEnabled=\"{Binding SysDirector}\" VerticalAlignment", rows[0].Header);   // the director's own switch is never disabled
        Assert.All(rows.Skip(1), r => Assert.Matches(@"<CheckBox [^>]*IsChecked=""\{Binding " + r.Bind + @"\}"" IsEnabled=""\{Binding SysDirector\}""", r.Header));
    }

    [Fact]
    public void How_it_decides_says_the_engine_s_own_numbers()
    {
        // The numbers come from the snapshot the Now tab reads (a new one holds the engine's values), never from the text.
        var s = new DirectorSnapshot { WidenAt = 0.7, WidenSeconds = 5, NarrowAt = 0.45, NarrowSeconds = 20 };
        Assert.Equal(Txt.GvDirHowWideText($"{0.7:P0}", "5", $"{0.45:P0}", "20"), DirectorViewModel.HowWideText(s));
        using (UiLanguage.Use(false))
            Assert.Equal($"When its load stays at {0.7:P0} or more for 5 s. Back to its own cores after 20 s under {0.45:P0}.", DirectorViewModel.HowWideText(s));
        Assert.Equal(DirectorViewModel.HowWideText(new DirectorSnapshot()), DirectorViewModel.HowWide);
        Assert.Contains("public static string HowWide => HowWideText(new DirectorSnapshot());", ProcessesPageTests.Model("Director.cs"));

        var texts = File.ReadAllText(Path.Combine(ViewsBaselineTests.Root(), "..", "toolbox", "src", "KosToolbox.Core", "Text", "Txt.Governor.cs"));
        var how = string.Concat(Regex.Matches(texts, @"GvDirHow\w*\b.*\r?\n(?:\s+\$?"".*\r?\n)*").Select(m => m.Value));
        Assert.Equal(7, Regex.Matches(how, "GvDirHow").Count);
        Assert.DoesNotMatch(@"\d", how);                                                       // no number written in a text

        var card = ProcessesPageTests.Between(DirectorSettings, "Txt.GvDirHow}", "Txt.GcDirIdleSummary");
        Assert.Equal(new[] { "GvDirHowOwn", "GvDirHowWide", "GvDirHowAlone" }, Regex.Matches(card, @"DockPanel\.Dock=""Left"" Width=""230"" Text=""\{x:Static t:Txt\.(\w+)\}""").Select(m => m.Groups[1].Value));
        Assert.Contains("Text=\"{x:Static t:Txt.GvDirHowOwnText}\"", card);
        Assert.Contains("Text=\"{x:Static vm:DirectorViewModel.HowWide}\"", card);
        Assert.Contains("Text=\"{x:Static t:Txt.GvDirHowAloneText}\"", card);
        Assert.Contains("Text=\"{x:Static t:Txt.GcDirIdleSummary}\"", DirectorSettings);     // when the director works at all
    }
}
