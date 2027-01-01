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

    [Fact]
    public void The_plan_suggested_is_the_KOS_one_and_High_performance_only_without_it()
    {
        Guid kos = new("c839b18e-817e-4824-836c-9a542f5363ed"), older = new("b0a71852-3be4-43b1-9aff-70d3c8430794"), high = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"), own = Guid.NewGuid();
        Guid? Suggest(Guid? mine, params Guid[] installed) => ConfigViewModel.SuggestPlan(installed.Select((id, i) => new KosToolbox.Core.Power.PowerPlan(id, "plan", i == 0)).ToList(), mine);
        Assert.Equal(kos, Suggest(kos, high, older, kos));
        Assert.Equal(older, Suggest(kos, high, older));       // made for this PC, but not installed
        Assert.Equal(older, Suggest(null, high, older, kos)); // a KOS plan that isn't for this PC is not suggested
        Assert.Equal(high, Suggest(kos, own, high));
        Assert.Equal(own, Suggest(null, Guid.NewGuid(), own)); // the first that isn't active
        Assert.Null(Suggest(kos));
    }

    [Theory]
    [InlineData("GmCpuOn", "SysCStates, SysGameCores, SysBackgroundEfficiency, SysRestrain, SysKeepOff, SysLowDisk")]
    [InlineData("GmMemoryOn", "SysCleanMemory, SysPurgeStandby")]
    [InlineData("GmWindowsOn", "SysStopUpdate, SysStopSearch, SysPowerPlan")]
    [InlineData("GmDisplayOn", "SysDwmMmcss, SysTransparency, SysKeepAwake, SysBarOff, SysAudio, SysWifi")]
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
    public void What_it_changes_is_seventeen_one_line_rows_whose_click_opens_the_long_text()
    {
        var rows = Rows(Changes);
        Assert.Equal(new[]
        {
            "SysCStates GmCStatesName GmCStatesHelp", "SysGameCores GvGameCores GvGameCoresHelp", "SysBackgroundEfficiency GmEfficiencyName GmEfficiencyHelp", "SysRestrain GmRestrainName GmRestrainHelp", "SysKeepOff GmKeepOffName GmKeepOffHelp", "SysLowDisk GmLowDiskName GmLowDiskHelp",
            "SysCleanMemory GmCleanName GmCleanHelp", "SysPurgeStandby GvPurgeName GvPurgeHelp",
            "SysStopUpdate GmUpdateName GmUpdateHelp", "SysStopSearch GmSearchName GmSearchHelp", "SysPowerPlan PowerPlan GvPlanHelp",
            "SysDwmMmcss GmDwmName GmDwmHelp", "SysTransparency GmTransparencyName GmTransparencyHelp", "SysKeepAwake GmAwakeName GmAwakeHelp", "SysBarOff GmBarOffName GmBarOffHelp", "SysAudio GmAudioName GmAudioHelp", "SysWifi GmWifiName GmWifiHelp",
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
    public void Keeping_programs_off_the_game_s_cores_says_when_this_cpu_has_none_to_spare()
    {
        var topo = CpuTopology.Current; // which CPUs have none to spare: BackgroundSweepTests, over made-up ones
        var none = BackgroundChanges.LeftOver(topo, null) == 0 ? Txt.GmKeepOffNone : null;
        Assert.Equal(none, ConfigViewModel.KeepOffNote(new(), [], topo));
        Assert.Equal(none, ConfigViewModel.KeepOffNote(new() { GameCores = false, GameCoresSpec = "0" }, [], topo)); // chosen, but off
        Assert.Null(ConfigViewModel.KeepOffNote(new() { GameCores = true, GameCoresSpec = "0" }, [], topo));          // some cores chosen for the game: the rest are left over
        Assert.Equal(Txt.GmKeepOffTaken, ConfigViewModel.KeepOffNote(new() { GameCores = true, GameCoresSpec = CpuSpec.All }, [], topo));
        Assert.Null(ConfigViewModel.KeepOffNote(new() { GameCores = true, GameCoresSpec = CpuSpec.All, ThreadDirector = true }, [], topo)); // the director does it
        Assert.Equal(Txt.GmKeepOffTaken, ConfigViewModel.KeepOffNote(new() { GameCores = true, GameCoresSpec = CpuSpec.All, ThreadDirector = true }, [], topo, safeMode: true)); // which safe mode holds off
        Assert.Contains("Visibility=\"{Binding KeepOffProblem, Converter={StaticResource VisibleIf}, ConverterParameter=text}\"", Rows(Changes).Single(r => r.Bind == "SysKeepOff").Header);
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
    public void The_director_s_settings_are_its_switch_and_four_options_that_need_it_on()
    {
        var rows = Rows(DirectorSettings);
        Assert.Equal(new[]
        {
            "SysDirector GmDirectorName GmDirectorHelp", "SysMoveBackground GmMoveName GmMoveHelp",
            "SysNormalizePriorities GmNormalizeName GmNormalizeHelp", "SysAvoidInterrupts GmInterruptsName GmInterruptsHelp",
            "SysFrameThread GmFrameThreadName GmFrameThreadHelp",
        }, rows.Select(r => $"{r.Bind} {r.Name} {r.Help}"));
        Assert.Matches(@"ItemsSource=""\{Binding HeavyThreadOptions\}"" DisplayMemberPath=""Label"" SelectedValuePath=""Value"" SelectedValue=""\{Binding SysHeavyThreads\}""[^>]*IsEnabled=""\{Binding SysDirector\}""", rows[0].Header);
        Assert.DoesNotContain("IsEnabled=\"{Binding SysDirector}\" VerticalAlignment", rows[0].Header);   // the director's own switch is never disabled
        Assert.All(rows.Skip(1), r => Assert.Matches(@"<CheckBox [^>]*IsChecked=""\{Binding " + r.Bind + @"\}"" IsEnabled=""\{Binding SysDirector\}""", r.Header));
    }

    [Fact]
    public void The_frame_thread_option_says_it_is_not_recommended_on_its_line_and_when_opened()
    {
        using (UiLanguage.Use(false)) { Assert.EndsWith("(not recommended)", Txt.GmFrameThreadName); Assert.StartsWith("Not recommended", Txt.GmFrameThreadHelp); }
        using (UiLanguage.Use(true)) { Assert.EndsWith("(não recomendado)", Txt.GmFrameThreadName); Assert.StartsWith("Não recomendado", Txt.GmFrameThreadHelp); }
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
    static string Overlay => Page("Rtss", "<!-- Gamemode › Options:");
    static string Options => Page("GmOptions", "<!-- Director › Now:");

    [Fact]
    public void The_overlay_opens_with_no_text_and_its_first_card_is_one_row()
    {
        // Keep RTSS running is a row like What it changes': the click opens what it does. Whether RTSS is running stays on the line.
        var row = Assert.Single(Rows(Overlay));
        Assert.Equal("SysRtssKeepRunning GvKeepRtss GvKeepRtssHelp", $"{row.Bind} {row.Name} {row.Help}");
        Assert.Contains("<TextBlock Text=\"{Binding RtssStatus}\" />", row.Header);
        // What RTSS is and when the tab applies: behind the (i) beside the name, for the mouse and for the keyboard.
        Assert.Matches(@"Txt\.GvKeepRtss\}"" />\s*<TextBlock Text=""&#xE946;""[^>]*Focusable=""True""[^>]*ToolTipService\.ShowsToolTipOnKeyboardFocus=""True""[^>]*AutomationProperties\.HelpText=""\{x:Static t:Txt\.GvRtssHelp\}""><TextBlock\.ToolTip><ToolTip MaxWidth=""460""><TextBlock Text=""\{x:Static t:Txt\.GvRtssHelp\}""", row.Header);
        Assert.Empty(Regex.Matches(Overlay, @"Txt\.\w+Short\}"));                              // no explanation open on the tab
        // The overlay's switch is one line; what it does is its tooltip.
        Assert.Contains("IsChecked=\"{Binding SysRtssOsd}\" HorizontalAlignment=\"Left\" Content=\"{x:Static t:Txt.GvOsdName}\" ToolTip=\"{x:Static t:Txt.GvOsdHelp}\" AutomationProperties.HelpText=\"{x:Static t:Txt.GvOsdHelp}\" />", Overlay);
        Assert.DoesNotContain("CornerRadius=\"6\" Padding=\"14", Overlay);                     // the three cards are the Governor's card
        Assert.Equal(3, Regex.Matches(Overlay, @"<Border Style=""\{StaticResource GmCard\}""").Count);
        Assert.Matches(@"<StackPanel DockPanel\.Dock=""Left"" Margin=""0,0,18,0"">\s*<TextBlock Text=""\{x:Static t:Txt\.GvPreview\}""", Overlay);   // the preview at the left
    }

    [Fact]
    public void What_the_overlay_shows_is_a_chip_per_item()
    {
        // The ten items were check boxes in three columns: chips, on the same list and the same property, off with the overlay off.
        var list = ProcessesPageTests.Between(Overlay, "ItemsSource=\"{Binding RtssOsdOptions}\"", "</ItemsControl>");
        Assert.StartsWith("ItemsSource=\"{Binding RtssOsdOptions}\" Margin=\"0,12,0,0\" IsEnabled=\"{Binding SysRtssOsd}\" Focusable=\"False\">", list);
        Assert.Contains("<ItemsPanelTemplate><WrapPanel /></ItemsPanelTemplate>", list);
        Assert.Contains("<DataTemplate><ToggleButton Style=\"{StaticResource Chip}\" Content=\"{Binding Key}\" IsChecked=\"{Binding IsVisible}\" Margin=\"0,0,6,6\" /></DataTemplate>", list);
        Assert.Single(Regex.Matches(Overlay, @"\{Binding IsVisible\}"));
        Assert.Single(Regex.Matches(Overlay, @"\{Binding RtssOsdOptions\}"));
    }

    [Fact]
    public void The_limiter_s_modes_are_segments_and_what_each_does_is_its_tooltip()
    {
        var list = ProcessesPageTests.Between(Overlay, "<ListBox Style=\"{StaticResource SegmentList}\" ItemsSource=\"{Binding LimiterModeOptions}\"", "</ListBox>");
        Assert.Contains("ItemsSource=\"{Binding LimiterModeOptions}\" SelectedValuePath=\"Value\" SelectedValue=\"{Binding SysRtssLimiterMode}\"", list);
        Assert.Contains("AutomationProperties.Name=\"{x:Static t:Txt.GvRtssLimiterMode}\"", list);
        Assert.Matches(@"<Style TargetType=""ListBoxItem"" BasedOn=""\{StaticResource SegmentItem\}"">\s*<Setter Property=""ToolTip"" Value=""\{Binding Description\}"" />\s*"
            + @"<Setter Property=""AutomationProperties\.Name"" Value=""\{Binding Label\}"" />\s*<Setter Property=""AutomationProperties\.HelpText"" Value=""\{Binding Description\}"" />\s*</Style>", list);
        Assert.Single(Regex.Matches(Overlay, @"\{Binding LimiterModeOptions\}"));

        // The list's own look is the shared segment, which shows a choice's Label (the line under each name is the tooltip now).
        var styles = File.ReadAllText(Path.Combine(ViewsBaselineTests.Root(), "src", "KosGovernor", "Themes", "Styles.xaml"));
        var item = ProcessesPageTests.Between(styles, "<Style x:Key=\"SegmentItem\" TargetType=\"ListBoxItem\">", "<Style x:Key=\"SegmentList\"");
        Assert.Contains("Text=\"{Binding Label}\"", item);
        Assert.Contains("w:Motion.ShowWhen=\"{TemplateBinding IsSelected}\"", item);
        Assert.Contains("<Setter Property=\"FocusVisualStyle\" Value=\"{StaticResource FocusVisual}\" />", item);
        var segments = ProcessesPageTests.Between(styles, "<Style x:Key=\"SegmentList\" TargetType=\"ListBox\">", "<Style.Triggers>");
        Assert.Contains("<Setter Property=\"ItemContainerStyle\" Value=\"{StaticResource SegmentItem}\" />", segments);

        // Every mode has the text its tooltip shows.
        var options = ProcessesPageTests.Between(ProcessesPageTests.Model("ConfigViewModel.Rtss.cs"), "LimiterModeOptions { get; } = new LimiterOption[]", "};");
        Assert.Equal(5, Regex.Matches(options, @"new\(").Count);
        Assert.Equal(5, Regex.Matches(options, @"RtssLimiterMode\.\w+, Txt\.GcLimiter\w+Help\)").Count);
    }

    [Fact]
    public void The_per_game_limits_stay_on_the_overlay()
    {
        // The mockup draws a link to Games; the table and the game page's limit are two values (the decision record), so it stays.
        foreach (var bound in new[] { "ItemsSource=\"{Binding RtssGameRows}\"", "{Binding NewGameExe", "{Binding NewGameFps", "Command=\"{Binding AddGameLimitCommand}\"", "Txt.GvPerGameHelp}" })
            Assert.Contains(bound, Overlay);
    }

    [Fact]
    public void Options_is_three_cards()
    {
        var cards = Options.Split("<Border Style=\"{StaticResource GmCard}\"").Skip(1).ToList();
        Assert.Equal(new[] { "GmGroupTurningOn", "GroupShortcuts", "PanelProfile" },
            cards.Select(c => Regex.Match(c, @"<TextBlock Style=""\{StaticResource SectionLabel\}""[^>]*Text=""\{x:Static t:Txt\.(\w+)\}""").Groups[1].Value));

        // Turning on: the switch, how long after the last game, and this profile's programs; the last two need the first.
        var on = cards[0];
        Assert.Matches(@"ToolTip=""\{x:Static t:Txt\.GmAutoHelp\}"">\s*<DockPanel>\s*<CheckBox DockPanel\.Dock=""Right"" Style=""\{StaticResource Switch\}"" IsChecked=""\{Binding AutoGamemode\}""[^>]*"
            + @"AutomationProperties\.Name=""\{x:Static t:Txt\.GmAutoName\}"" AutomationProperties\.HelpText=""\{x:Static t:Txt\.GmAutoHelp\}"" />\s*<TextBlock Text=""\{x:Static t:Txt\.GmAutoName\}""", on);
        Assert.Matches(@"<TextBlock Text=""\{Binding Value, ElementName=OffDelaySlider, StringFormat=\{x:Static t:Txt\.GvOffDelayFormat\}\}""[^>]*IsEnabled=""\{Binding AutoGamemode\}"" />\s*"
            + @"<Slider x:Name=""OffDelaySlider"" Minimum=""0"" Maximum=""120"" TickFrequency=""5"" SmallChange=""5"" LargeChange=""15"" IsSnapToTickEnabled=""True"" "
            + @"Value=""\{Binding AutoOffDelay, Delay=400\}"" IsEnabled=""\{Binding AutoGamemode\}"" AutomationProperties\.Name=""\{x:Static t:Txt\.GvOffDelayName\}"" />", on);
        Assert.Matches(@"<CheckBox DockPanel\.Dock=""Right"" Style=""\{StaticResource Switch\}"" IsChecked=""\{Binding AutoOpensPrograms\}"" IsEnabled=""\{Binding AutoGamemode\}""[^>]*"
            + @"AutomationProperties\.Name=""\{x:Static t:Txt\.GvAutoOpensPrograms\}"" />\s*<TextBlock Text=""\{x:Static t:Txt\.GvAutoOpensPrograms\}""", on);
        Assert.Equal(2, Regex.Matches(on, "<CheckBox ").Count);

        // Shortcuts: each key's row says whose it is, the key, and has its two buttons.
        var keys = cards[1].Split("<Border Style=\"{StaticResource FieldRow}\"").Skip(1).ToList();
        Assert.Equal(2, keys.Count);
        foreach (var (row, name, key, change, reset) in new[]
                 {
                     (keys[0], "PanelGamemode", "HotkeyText", "ChangeHotkeyCommand", "ResetHotkeyCommand"),
                     (keys[1], "EngKillswitch", "KillswitchHotkeyText", "ChangeKillswitchHotkeyCommand", "ResetKillswitchHotkeyCommand"),
                 })
        {
            Assert.Contains($"Content=\"{{x:Static t:Txt.GvReset}}\" Margin=\"6,0,0,0\" Command=\"{{Binding {reset}}}\"", row);
            Assert.Contains($"Content=\"{{x:Static t:Txt.GvChange}}\" Command=\"{{Binding {change}}}\"", row);
            Assert.Matches($@"<Run Text=""\{{x:Static t:Txt\.{name}\}}""[^>]*/>\s*<Run Text=""\{{Binding {key}, Mode=OneWay\}}""", row);
            Assert.Equal(2, Regex.Matches(row, "Command=").Count);
        }
        Assert.StartsWith(" ToolTip=\"{x:Static t:Txt.GvKillswitchTip}\">", keys[1]);

        // Profile: which one the tabs are showing, and what is a profile's.
        Assert.Matches(@"<TextBlock Text=""\{Binding ProfileName\}""[^>]*/>\s*<TextBlock Text=""\{x:Static t:Txt\.GvProfileNote\}""", cards[2]);
        Assert.DoesNotContain("Command=", cards[2]);
    }

    [Fact]
    public void The_profile_note_names_the_tabs_and_what_the_config_holds_per_profile()
    {
        foreach (var portuguese in new[] { false, true })
            using (UiLanguage.Use(portuguese))
            {
                var parts = Txt.GvProfileNote.Split(". ");
                Assert.Equal(2, parts.Length);
                Assert.StartsWith($"{Txt.GcSecRules}, {Txt.GvTabChanges}, {Txt.TabPrograms} {(portuguese ? "e" : "and")} {Txt.GvTabOverlay} ", parts[0]);
                Assert.StartsWith($"{Txt.GcSecMasks}, ", parts[1]);
            }
        // What the note says is a profile's is in the profile; what it says is for every profile is not.
        foreach (var name in new[] { "Rules", "System", "OnEnable", "OnDisable" }) Assert.NotNull(typeof(Profile).GetProperty(name));
        foreach (var name in new[] { "RtssOsd", "RtssFrameLimit", "RtssGameLimits" }) Assert.NotNull(typeof(GamemodeSystemSettings).GetProperty(name));
        foreach (var name in new[] { "Masks", "Timer", "AutoGamemode", "Hotkey", "KillswitchHotkey" })
        {
            Assert.NotNull(typeof(GovernorConfig).GetProperty(name));
            Assert.Null(typeof(Profile).GetProperty(name));
            Assert.Null(typeof(GamemodeSystemSettings).GetProperty(name));
        }
        Assert.NotNull(typeof(AutoGamemodeSettings).GetProperty("Games"));
    }
}
