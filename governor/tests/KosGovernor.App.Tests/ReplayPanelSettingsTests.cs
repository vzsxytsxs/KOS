using System.Text.RegularExpressions;
using KosGovernor.Core;
using KosGovernor.ViewModels;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.App.Tests;

/// <summary>
/// Instant replay, Quick panel, Settings and Director › Now (Phase 18 item 4): the pages are cards, no paragraph is open (each is
/// behind an (i)), a state stays in sight, and every control is on the property it was on. Read from the window's source (building
/// it needs the app's resources and the real config); the quick panel's preview is a function with no system state, which runs here.
/// </summary>
public sealed class ReplayPanelSettingsTests
{
    static readonly string Xaml = ProcessesPageTests.View("MainWindow.xaml");
    static string Page(string key, string next) => ProcessesPageTests.Between(Xaml, $"ConverterParameter={key}}}", next);
    static string Replay => Page("Replay", "<!-- Quick panel -->");
    static string Panel => Page("Panel", "<!-- Settings -->");
    static string Settings => Page("Settings", "x:Name=\"DrawerLayer\"");
    static string DirectorNow => Page("Director", "<!-- Director › Settings:");

    static int Count(string text, string part) => Regex.Matches(text, Regex.Escape(part)).Count;

    /// <summary>How many (i) of a view show a text: a focusable icon whose tooltip (mouse and keyboard) and help text are that text.</summary>
    static int Infos(string view, string key) => Regex.Matches(view,
        @"<TextBlock (?:DockPanel\.Dock=""Right"" )?Text=""&#xE946;""[^>]*Cursor=""Help"" Focusable=""True""[^>]*ToolTipService\.ShowsToolTipOnKeyboardFocus=""True""[^>]*AutomationProperties\.Name=""\{x:Static t:Txt\.MoreInformation\}"" "
        + @"AutomationProperties\.HelpText=""\{x:Static t:Txt\." + key + @"\}""><TextBlock\.ToolTip><ToolTip MaxWidth=""460""><TextBlock Text=""\{x:Static t:Txt\." + key + @"\}"" TextWrapping=""Wrap"" />").Count;

    [Theory]
    [InlineData("Replay", "GvReplayIntro", 1, 1)]          // the page's paragraph; the switch reads it to a screen reader too
    [InlineData("Replay", "GvReplayLeaveOut", 1, 0)]
    [InlineData("Replay", "AutoClipIntro", 1, 0)]
    [InlineData("Panel", "GvPanelIntro", 1, 1)]
    [InlineData("Settings", "GvCloseHint", 1, 0)]
    [InlineData("Settings", "GvRefreshHelp", 1, 0)]
    [InlineData("Settings", "PrefLanguageDetail", 1, 0)]
    [InlineData("Settings", "GvShotKeysHint", 1, 0)]
    [InlineData("Director", "GvDirectorIntro", 2, 0)]      // beside the title of each of the page's two states
    [InlineData("AddRules", "GvAddRulesHelp", 1, 0)]
    [InlineData("Window", "GvClickProcess", 1, 0)]         // the three hints that were open beside a title or a button
    [InlineData("Window", "GvRulesHint", 1, 0)]
    [InlineData("Window", "GvMasksHint", 1, 0)]
    public void A_paragraph_is_behind_an_i_and_nowhere_else(string where, string text, int infos, int asHelp)
    {
        var view = where switch { "Replay" => Replay, "Panel" => Panel, "Settings" => Settings, "Director" => DirectorNow, "Window" => Xaml, _ => ProcessesPageTests.View("AddRulesDialog.xaml") };
        Assert.Equal(infos, Infos(view, text));
        // An (i) names the text twice (tooltip and help text); a switch may read it as its help. It is never a text of the page.
        Assert.Equal(infos * 2 + asHelp, Count(view, $"Txt.{text}}}"));
        Assert.Equal(asHelp, Count(view, $"\" AutomationProperties.HelpText=\"{{x:Static t:Txt.{text}}}\" />"));
        Assert.Equal(infos * 2 + asHelp, Count(where == "AddRules" ? view : Xaml, $"Txt.{text}}}"));   // nor of another page
    }

    [Fact]
    public void Every_check_box_of_the_three_pages_is_a_switch()
    {
        foreach (var page in new[] { Replay, Panel, Settings })
        {
            var boxes = Regex.Matches(page, @"<CheckBox [^>]*>");
            Assert.NotEmpty(boxes);
            Assert.All(boxes, b => Assert.Contains("Style=\"{StaticResource Switch}\"", b.Value));
        }
        Assert.Equal(new[] { "ReplayOn", "ReplayOnlyGame", "IsOn", "Win", "AutoClipNotices", "ReplaySeparateTracks" }, Regex.Matches(Replay, @"<CheckBox [^>]*IsChecked=""\{Binding (\w+)\}""").Select(m => m.Groups[1].Value));
        Assert.Equal(new[] { "PanelOn", "IsShown", "PanelInCaptures" }, Regex.Matches(Panel, @"<CheckBox [^>]*IsChecked=""\{Binding (\w+)\}""").Select(m => m.Groups[1].Value));
        Assert.Equal(new[] { "StartWithWindows", "SessionReport", "ScreenshotsOn" }, Regex.Matches(Settings, @"<CheckBox [^>]*IsChecked=""\{Binding (\w+)\}""").Select(m => m.Groups[1].Value));
    }

    static IEnumerable<string> Titles(string page) =>
        Regex.Matches(page, @"<TextBlock Style=""\{StaticResource SectionLabel\}""(?: Margin=""0"")? Text=""(?:\{x:Static t:Txt\.)?(\w+)\}?"" />").Select(m => m.Groups[1].Value);

    [Fact]
    public void Replay_is_five_cards_and_what_can_record_stays_in_sight()
    {
        Assert.Equal(new[] { "GvWhenItRecords", "GvPicture", "AutoClipTitle", "GvSound", "GvClips" }, Titles(Replay));
        Assert.Equal(5, Count(Replay, "<Border Style=\"{StaticResource GmCard}\""));
        // Which encoder records, or why none can: a state, over the cards. With none, both columns are disabled as before.
        var top = Replay[..Replay.IndexOf("<Border Style=\"{StaticResource GmCard}\"", StringComparison.Ordinal)];
        Assert.Contains("<TextBlock Text=\"{Binding ReplayEncoderText}\"", top);
        Assert.Equal(2, Count(Replay, "IsEnabled=\"{Binding ReplayAvailable}\">"));
        Assert.Equal(1, Count(top, "IsEnabled=\"{Binding ReplayAvailable}\">"));   // the left column starts before the first card; the switch over it is not inside

        // The choices, the lists, the sliders and the keys are on the properties they were on.
        foreach (var kept in new[]
                 {
                     "IsChecked=\"{Binding ReplayWhenGamemode}\" GroupName=\"ReplayWhen\"", "IsChecked=\"{Binding ReplayWhenAlways}\" GroupName=\"ReplayWhen\"",
                     "IsChecked=\"{Binding ReplayAudioSystem}\" GroupName=\"ReplayAudio\"", "IsChecked=\"{Binding ReplayAudioApps}\" GroupName=\"ReplayAudio\"", "IsChecked=\"{Binding ReplayAudioNone}\" GroupName=\"ReplayAudio\"",
                     "ItemsSource=\"{Binding ReplayResolutions}\" SelectedItem=\"{Binding ReplayResolution}\"", "ItemsSource=\"{Binding ReplayFrameRates}\" SelectedItem=\"{Binding ReplayFps}\"",
                     "ItemsSource=\"{Binding ReplayCodecs}\" SelectedItem=\"{Binding ReplayCodec}\"", "ItemsSource=\"{Binding ReplayQualities}\" SelectedItem=\"{Binding ReplayQuality}\"",
                     "Text=\"{Binding ReplayKbps, UpdateSourceTrigger=LostFocus}\"", "<TextBlock Text=\"{Binding ReplayBitrateText}\"", "<TextBlock Text=\"{Binding ReplaySecondsText}\"",
                     "Minimum=\"15\" Maximum=\"300\" TickFrequency=\"15\" IsSnapToTickEnabled=\"True\" SmallChange=\"15\" LargeChange=\"60\"", "Value=\"{Binding ReplaySeconds, Delay=400}\"",
                     "Value=\"{Binding ReplayOutVolume, Delay=400}\"", "Value=\"{Binding ReplayMicVolume, Delay=400}\"", "IsEnabled=\"{Binding ReplayMicOn}\"",
                     "ItemsSource=\"{Binding ReplayMics}\" SelectedItem=\"{Binding ReplayMic}\"", "Text=\"{Binding ReplayNewApp, UpdateSourceTrigger=PropertyChanged}\"",
                     "Command=\"{Binding ClearReplayAppsCommand}\"", "Command=\"{Binding AddReplayAppCommand}\"", "Command=\"{Binding DefaultReplayFolderCommand}\"", "Command=\"{Binding ChooseReplayFolderCommand}\"",
                     "Text=\"{Binding ReplayLimitGb, UpdateSourceTrigger=LostFocus}\"", "Command=\"{Binding ChangeReplaySaveHotkeyCommand}\"", "Command=\"{Binding ChangeReplayToggleHotkeyCommand}\"",
                 })
            Assert.Equal(1, Count(Replay, kept));
        Assert.Contains("IsChecked=\"{Binding ReplayOnlyGame}\" VerticalAlignment=\"Center\" Margin=\"12,0,0,0\" AutomationProperties.Name=\"{x:Static t:Txt.GvGameWindowOnly}\" />", Replay);
        Assert.Contains("IsChecked=\"{Binding ReplaySeparateTracks}\" VerticalAlignment=\"Center\" Margin=\"12,0,0,0\" AutomationProperties.Name=\"{x:Static t:Txt.GvSeparateTracks}\" />", Replay);
    }

    [Fact]
    public void The_quick_panel_s_parts_are_switches_beside_the_panel_s_rows()
    {
        var parts = ProcessesPageTests.Between(Panel, "ItemsSource=\"{Binding PanelParts}\"", "</ItemsControl>");
        // What a part is was a text beside its name: it is the row's tooltip and the switch's help text.
        Assert.Contains("<Border ToolTip=\"{Binding Help}\">", parts);
        Assert.Contains("IsChecked=\"{Binding IsShown}\" VerticalAlignment=\"Center\" Margin=\"12,0,0,0\" AutomationProperties.Name=\"{Binding Name}\" AutomationProperties.HelpText=\"{Binding Help}\" />", parts);
        Assert.Contains("<TextBlock Text=\"{Binding Name}\"", parts);
        Assert.Equal(2, Count(Panel, "{Binding Help}"));
        Assert.Contains("IsChecked=\"{Binding PanelInCaptures}\" VerticalAlignment=\"Center\" Margin=\"12,0,0,0\" AutomationProperties.Name=\"{x:Static t:Txt.GvPanelInCaptures}\" />", Panel);
        Assert.Matches(@"Command=""\{Binding ChangePanelHotkeyCommand\}""[^>]*/>\s*<TextBlock [^>]*>\s*<Run Text=""\{x:Static t:Txt\.GvOpenOrClose\}""[^>]*/>\s*<Run Text=""\{Binding PanelHotkeyText, Mode=OneWay\}""", Panel);

        // The preview: the engine's picture of its window under the switches, and for a screen reader each part with its value.
        var preview = ProcessesPageTests.Between(Panel, "<StackPanel Grid.Row=\"1\"", "</StackPanel>");
        Assert.Contains("<Image Source=\"{Binding PanelPicture}\" Stretch=\"Uniform\"", preview);
        Assert.Contains("AutomationProperties.Name=\"{x:Static t:Txt.GvPreview}\" AutomationProperties.HelpText=\"{Binding PanelPreviewText}\" />", preview);
        var model = ProcessesPageTests.Model("ConfigViewModel.Panel.cs");
        Assert.Contains("public ImageSource PanelPicture => Picture(P.Items);", model);
        // Read again after every change (a part switched off leaves the preview).
        Assert.Contains("nameof(PanelPicture), nameof(PanelPreviewText) }) Raise(n);", ProcessesPageTests.Between(model, "void RaisePanel()", "p.Refresh()"));
    }

    [Fact]
    public void The_preview_is_the_engine_s_own_rows_for_the_chosen_parts()
    {
        foreach (var portuguese in new[] { false, true })
            using (UiLanguage.Use(portuguese))
            {
                var all = ConfigViewModel.PanelSample(QuickPanelSettings.AllItems);
                // Every part has something to show, in the panel's order, and nothing looks unavailable.
                Assert.Equal(QuickPanelSettings.AllItems, all.Select(r => r.Item).Distinct());
                Assert.All(all, r => Assert.True(r.Enabled, r.Item));
                Assert.Equal("readings", all[0].Item);
                var gamemode = all.Single(r => r.Item == "gamemode");
                Assert.Equal((Txt.PanelGamemode, Txt.PanelOn), (gamemode.Label, gamemode.Value));
                Assert.Equal("FPS 144 · CPU 31 % 58 °C · GPU 87 % 64 °C", all.Single(r => r.Item == "readings").Value);
                Assert.Equal(Txt.GvSampleSpeakers, all.Single(r => r.Item == "output").Value);
                Assert.Equal(2, all.Count(r => r.Item == "apps"));

                // Only the chosen parts, each as it is with all of them: the list the config holds decides.
                Assert.Empty(ConfigViewModel.PanelSample([]));
                Assert.Equal(all.Where(r => r.Item is "volume" or "clip"), ConfigViewModel.PanelSample(["volume", "clip"]));
                Assert.Equal(new[] { "clip", "gamemode" }, ConfigViewModel.PanelSample(["clip", "gamemode"]).Select(r => r.Item));
            }
    }

    [Fact]
    public void The_preview_picture_is_the_engine_s_drawing_of_its_window()
    {
        // 1280×720, premultiplied: exactly what the engine's own drawing gives for the same parts (no second drawing to drift)
        var all = ConfigViewModel.Picture(QuickPanelSettings.AllItems);
        Assert.Equal((1280, 720, System.Windows.Media.PixelFormats.Pbgra32), (all.PixelWidth, all.PixelHeight, all.Format));
        byte[] Pixels(System.Windows.Media.Imaging.BitmapSource b) { var px = new byte[1280 * 720 * 4]; b.CopyPixels(px, 1280 * 4, 0); return px; }
        var mine = Pixels(all);
        Assert.Equal(QuickPanelPaint.Picture(1280, 720, ConfigViewModel.PanelSampleData, QuickPanelSettings.AllItems, Txt.PanelGamemodeOnTitle), mine);
        // fewer parts, another picture; none: only the dim, the title and the keys
        Assert.NotEqual(mine, Pixels(ConfigViewModel.Picture(["volume"])));
        Assert.DoesNotContain(Enumerable.Range(0, 1280 * 720).Select(i => mine[i * 4 + 3]), a => a == 0); // nothing left see-through: dim or drawn
        // what a screen reader hears
        using var english = UiLanguage.Use(false);
        var text = ConfigViewModel.PreviewText(QuickPanelSettings.AllItems);
        Assert.StartsWith("FPS 144 · CPU 31 % 58 °C · GPU 87 % 64 °C, Gamemode: On, ", text);
        Assert.Equal(ConfigViewModel.PanelSample(QuickPanelSettings.AllItems).Count - 1, text.Count(ch => ch == ':')); // every part but the readings: name and value
        Assert.Equal("Volume: 62 %", ConfigViewModel.PreviewText(["volume"]));
        Assert.Contains("public string PanelPreviewText => PreviewText(P.Items);", ProcessesPageTests.Model("ConfigViewModel.Panel.cs"));
    }

    [Fact]
    public void Settings_is_five_cards_and_its_states_stay_in_sight()
    {
        Assert.Equal(new[] { "Engine", "GvRefreshIntervals", "PrefLanguage", "GvProfileFile", "PhoneShotTitle" }, Titles(Settings));
        Assert.Equal(5, Count(Settings, "<Border Style=\"{StaticResource GmCard}\""));

        // States, not explanations: whether the engine runs, and why Start with Windows can't be used.
        Assert.Contains("<Setter Property=\"Text\" Value=\"{x:Static t:Txt.GvEngineStoppedSettings}\" />", Settings);
        Assert.Matches(@"<DataTrigger Binding=""\{Binding DataContext\.EngineRunning, RelativeSource=\{RelativeSource AncestorType=Window\}\}"" Value=""True"">\s*<Setter Property=""Text"" Value=""\{x:Static t:Txt\.GvEngineInTray\}"" />", Settings);
        Assert.Matches(@"<TextBlock Text=""\{Binding SignInProblem\}""[^>]*Foreground=""\{StaticResource WarningBrush\}""[^>]*\s+Visibility=""\{Binding SignInProblem, Converter=\{StaticResource VisibleIf\}, ConverterParameter=text\}"" />", Settings);
        Assert.Contains("IsChecked=\"{Binding StartWithWindows}\" IsEnabled=\"{Binding CanStartWithWindows}\" VerticalAlignment=\"Center\" Margin=\"12,0,0,0\" AutomationProperties.Name=\"{x:Static t:Txt.GvStartWithWindows}\" />", Settings);
        Assert.Contains("IsChecked=\"{Binding SessionReport}\" VerticalAlignment=\"Center\" Margin=\"12,0,0,0\" AutomationProperties.Name=\"{x:Static t:Txt.GvRecordSession}\" />", Settings);
        Assert.Matches(@"<DockPanel ToolTip=""\{x:Static t:Txt\.GvShotsTip\}"">\s*<CheckBox [^>]*IsChecked=""\{Binding ScreenshotsOn\}""[^>]*AutomationProperties\.Name=""\{x:Static t:Txt\.GvShotsName\}"" />", Settings);
        Assert.Contains("<StackPanel IsEnabled=\"{Binding ScreenshotsOn}\"", Settings);

        // The two intervals: the same ranges, saved after the handle rests.
        Assert.Matches(@"<Slider x:Name=""GuiSlider"" Minimum=""100"" Maximum=""2000"" TickFrequency=""100"" SmallChange=""100"" LargeChange=""500""[^>]*\s+Value=""\{Binding GuiInterval, Delay=400\}""", Settings);
        Assert.Matches(@"<Slider x:Name=""EngineSlider"" Minimum=""500"" Maximum=""10000"" TickFrequency=""500"" SmallChange=""500"" LargeChange=""1000""[^>]*\s+Value=""\{Binding EngineInterval, Delay=400\}""", Settings);
        Assert.Contains("SelectedIndex=\"{Binding LanguageIndex}\"", Settings);

        foreach (var command in new[]
                 {
                     "StartEngineCommand", "StopEngineCommand", "ImportCommand", "ExportCommand", "ChangeRegionHotkeyCommand", "ChangeFullHotkeyCommand", "ResetScreenshotHotkeysCommand",
                     "ChooseScreenshotFolderCommand", "DefaultScreenshotFolderCommand",
                 })
            Assert.Equal(1, Count(Settings, $"Command=\"{{Binding {command}}}\""));
        Assert.Matches(@"Content=""\{x:Static t:Txt\.GvStop\}""[^>]*Command=""\{Binding StopEngineCommand\}"" />\s*<Button [^>]*Content=""\{x:Static t:Txt\.GvStart\}"" Command=""\{Binding StartEngineCommand\}"" />", Settings);
        Assert.Matches(@"Content=""\{x:Static t:Txt\.GvExport\}""[^>]*Command=""\{Binding ExportCommand\}"" />\s*<Button [^>]*Content=""\{x:Static t:Txt\.GcImport\}"" Command=""\{Binding ImportCommand\}"" />", Settings);
    }

    [Fact]
    public void The_director_s_page_is_the_governor_s_cards()
    {
        Assert.Equal(6, Count(DirectorNow, "<Border Style=\"{StaticResource GmCard}\""));
        Assert.Equal(1, Count(DirectorNow, "CornerRadius=\"6\""));                           // a core's tile in the map keeps its own, smaller corner
        Assert.Contains("<Border x:Name=\"b\" Background=\"{StaticResource CardBrush}\" BorderBrush=\"{StaticResource BorderBrush}\" BorderThickness=\"1\" CornerRadius=\"6\" Padding=\"10,8\">", DirectorNow);
        foreach (var page in new[] { Replay, Panel, Settings, DirectorNow })
            Assert.Contains("Margin=\"22,6,22,20\"", page[..page.IndexOf('\n', page.IndexOf('\n') + 1)]);   // the margins of the other pages
    }
}
