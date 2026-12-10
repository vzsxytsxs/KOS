using System.IO;
using System.Text.RegularExpressions;
using KosGovernor.ViewModels;
using KosToolbox.Core.Text;
using Xunit;

namespace KosGovernor.App.Tests;

/// <summary>
/// Rules › Programs and Rules › CPU masks (Phase 18 item 4): a rule's row is one mold, the row of Gamemode › Programs (what changes
/// as chips, Edit and a menu); no hint is open; no button is round at its ends. Read from the views' source, as the other pages are.
/// </summary>
public sealed class RulesPageTests
{
    static readonly string Xaml = ProcessesPageTests.View("MainWindow.xaml");
    static readonly string Styles = File.ReadAllText(Path.Combine(ViewsBaselineTests.Root(), "src", "KosGovernor", "Themes", "Styles.xaml"));
    static string Rules => ProcessesPageTests.Between(Xaml, "<!-- Rules › Programs -->", "<!-- Rules › CPU masks -->");
    static string Masks => ProcessesPageTests.Between(Xaml, "<!-- Rules › CPU masks -->", "<!-- Gamemode › What it changes:");
    static string Row => ProcessesPageTests.Between(Styles, "<DataTemplate x:Key=\"GamemodeRuleRowTemplate\">", "</ResourceDictionary>");

    static int Count(string text, string part) => Regex.Matches(text, Regex.Escape(part)).Count;
    static IEnumerable<string> Columns(string part) => Regex.Matches(part, @"<ColumnDefinition Width=""([^""]+)"" />").Select(m => m.Groups[1].Value);

    [Fact]
    public void The_rules_list_is_the_programs_tab_s_row_under_its_column_titles()
    {
        Assert.Equal(1, Count(Rules, "ItemsSource=\"{Binding RuleRows}\" ItemTemplate=\"{StaticResource GamemodeRuleRowTemplate}\""));
        Assert.Equal(1, Count(Rules, "ItemsSource=\"{Binding "));
        Assert.DoesNotContain("RuleRowTemplate\"", Regex.Replace(ViewsBaselineTests.Sources(".xaml"), "GamemodeRuleRowTemplate", ""));   // the other row is gone

        // The titles sit on the row's own columns.
        var header = ProcessesPageTests.Between(Rules, "<!-- Same columns as GamemodeRuleRowTemplate", "<TextBlock DockPanel.Dock=\"Top\"");
        Assert.Equal(new[] { "*", "1.4*", "110" }, Columns(header));
        Assert.Equal(Columns(header), Columns(Row));
        Assert.Contains("<TextBlock Text=\"{x:Static t:Txt.FwColProgram}\" Style=\"{StaticResource GmColumn}\"", header);
        Assert.Contains("<TextBlock Grid.Column=\"1\" Text=\"{x:Static t:Txt.GvWhatChanges}\" Style=\"{StaticResource GmColumn}\"", header);

        // A profile can hold hundreds of rules: only the rows in sight are built, as in the list this was.
        Assert.Contains("VirtualizingPanel.IsVirtualizing=\"True\"", Rules);
        Assert.Contains("ScrollViewer.CanContentScroll=\"True\"", Rules);
        Assert.Contains("<ItemsPanelTemplate><VirtualizingStackPanel /></ItemsPanelTemplate>", Rules);

        // What was over the list is still there: the two ways to add, the search, the line of an empty list.
        Assert.Equal(1, Count(Rules, "Command=\"{Binding AddRuleCommand}\""));
        Assert.Equal(1, Count(Rules, "Command=\"{Binding AddFromOpenCommand}\""));
        Assert.Equal(1, Count(Rules, "Text=\"{Binding RuleSearch, UpdateSourceTrigger=PropertyChanged}\""));
        Assert.Contains("Visibility=\"{Binding RuleRows, Converter={StaticResource VisibleIf}, ConverterParameter=empty}\"", Rules);
        // The line of an empty list is under the titles, as on the Programs tab.
        var titles = Rules.IndexOf("Txt.GvWhatChanges}", StringComparison.Ordinal);
        var empty = Rules.IndexOf("<TextBlock DockPanel.Dock=\"Top\" Text=\"{x:Static t:Txt.GvNoRules}\"", StringComparison.Ordinal);
        Assert.True(titles > 0 && empty > titles && empty < Rules.IndexOf("<ItemsControl ", StringComparison.Ordinal));

        // The titles end where the rows end: the list keeps its scroll bar's place (10) whether it shows or not, 4 and 10 beside it.
        Assert.Contains("Height=\"28\" Margin=\"14,0,24,0\">", header);
        Assert.Contains("Focusable=\"False\" Margin=\"14,0,4,0\"", Rules);
        Assert.Contains("<ScrollViewer Focusable=\"False\" VerticalScrollBarVisibility=\"Visible\" Padding=\"0,0,10,0\"><ItemsPresenter /></ScrollViewer>", Rules);
    }

    [Fact]
    public void The_side_bar_says_the_app_s_name_on_top()
    {
        var bar = ProcessesPageTests.Between(Xaml, "<!-- ===== Sidebar:", "<!-- The profile and gamemode. -->");
        Assert.Contains("<TextBlock DockPanel.Dock=\"Top\" Text=\"KOS Governor\" FontFamily=\"{StaticResource DisplayFont}\" FontSize=\"14\" FontWeight=\"SemiBold\"", bar);
    }

    [Fact]
    public void A_rule_s_row_does_what_the_old_row_s_four_buttons_did()
    {
        // Edit is a button; a service rule, a thread rule (of a process's rule only) and Delete are the menu's items.
        Assert.Equal(1, Count(Row, "<Button Style=\"{StaticResource Small}\" Content=\"{x:Static t:Txt.GvEdit}\" Command=\"{Binding EditCommand}\" />"));
        var menu = ProcessesPageTests.Between(Row, "<ContextMenu>", "</ContextMenu>");
        Assert.Equal(new[] { "AddServiceCommand", "AddThreadCommand", "DeleteCommand" }, Regex.Matches(menu, @"Command=""\{Binding (\w+)\}""").Select(m => m.Groups[1].Value));
        Assert.Equal(2, Count(menu, "Visibility=\"{Binding IsProcess, Converter={StaticResource BoolToVis}}\""));
        Assert.Contains("<MenuItem Header=\"{x:Static t:Txt.GvAddServiceRule}\" ToolTip=\"{x:Static t:Txt.GvAddServiceRuleTip}\" Command=\"{Binding AddServiceCommand}\"", menu);
        Assert.Contains("<MenuItem Header=\"{x:Static t:Txt.GvAddThreadRule}\" ToolTip=\"{x:Static t:Txt.GvAddThreadRuleTip}\" Command=\"{Binding AddThreadCommand}\"", menu);
        Assert.Contains("<MenuItem Header=\"{x:Static t:Txt.GcDelete}\" Command=\"{Binding DeleteCommand}\"", menu);
        Assert.Contains("v:ClickMenu.Open=\"True\"", Row);                                            // a click opens the menu
        Assert.Contains("AutomationProperties.Name=\"{x:Static t:Txt.GvMoreRuleActions}\"", Row);     // "···" has a name for a screen reader
        Assert.Contains("<ItemsControl Grid.Column=\"1\" ItemsSource=\"{Binding Chips}\"", Row);
        Assert.Contains("Margin=\"{Binding Indent}\"", Row);                                          // a service's and a thread's rule stay under their program
    }

    [Fact]
    public void What_a_rule_changes_is_a_chip_per_part()
    {
        Assert.Equal(new[] { "CPU High", "Boost off", "CPU sets 0-5" }, new RuleRow { Summary = "CPU High · Boost off · CPU sets 0-5" }.Chips);
        Assert.Equal(new[] { "Terminate" }, new RuleRow { Summary = "Terminate" }.Chips);
        Assert.Empty(new RuleRow { Summary = "" }.Chips);
        Assert.Empty(new RuleRow { Summary = "C:\\Games\\a · b.exe", IsStart = true }.Chips);       // a program to open shows its path, whole
        // The parts are joined by what the chips split on.
        Assert.Contains("string.Join(\" · \", parts)", ProcessesPageTests.Model("Labels.cs"));
    }

    [Fact]
    public void A_mask_s_row_keeps_its_two_buttons()
    {
        Assert.Equal(1, Count(Masks, "<Button Style=\"{StaticResource Small}\" Content=\"{x:Static t:Txt.GvAddMask}\" Command=\"{Binding AddMaskCommand}\" />"));
        Assert.Equal(1, Count(Masks, "<Button Style=\"{StaticResource Small}\" Content=\"{x:Static t:Txt.GvEdit}\" Command=\"{Binding EditCommand}\" />"));
        Assert.Equal(1, Count(Masks, "<Button Style=\"{StaticResource Small}\" Content=\"{x:Static t:Txt.GcDelete}\" Margin=\"4,0,0,0\" Command=\"{Binding DeleteCommand}\" />"));
        Assert.Equal(1, Count(Masks, "ItemsSource=\"{Binding MaskRows}\""));
    }

    [Fact]
    public void No_button_is_round_at_its_ends()
    {
        // The shared button's corners are 8: under 26 of height its ends are half circles, which only the switch and a slider's handle may be.
        var all = ViewsBaselineTests.Sources(".xaml");
        var styles = Regex.Matches(all, @"<Style x:Key=""(\w+)"" TargetType=""Button"" BasedOn=""\{StaticResource \{x:Type Button\}\}"">(.*?)</Style>", RegexOptions.Singleline);
        Assert.Equal(new[] { "Small" }, styles.Select(m => m.Groups[1].Value));
        Assert.All(styles, m => Assert.True(int.Parse(Regex.Match(m.Groups[2].Value, @"Property=""MinHeight"" Value=""(\d+)""").Groups[1].Value) >= 26));

        // A button made lower in a view has a shape of its own (the details panel's choice: corners of 5).
        var low = Regex.Matches(all, @"<Button [^>]*\b(?:Min)?Height=""(\d+)""[^>]*>").Where(m => int.Parse(m.Groups[1].Value) < 26).Select(m => m.Value).ToList();
        Assert.All(low, b => Assert.Contains("Style=\"{StaticResource OptionButton}\"", b));
        Assert.Contains("<Border x:Name=\"b\" CornerRadius=\"5\"", ProcessesPageTests.Between(all, "<Style x:Key=\"OptionButton\" TargetType=\"Button\">", "</Style>"));

        // Remove, in the dense table of Windows settings, is a link: a button of the row's height was a pill.
        Assert.Contains("<Button Style=\"{StaticResource LinkButton}\" Content=\"{x:Static t:Txt.Remove}\" Click=\"OnRemove\" ToolTip=\"{x:Static t:Txt.GvGsRemoveTip}\"", ProcessesPageTests.View("GameSettingsView.xaml"));
    }

    [Fact]
    public void The_processes_prompt_shows_while_no_details_are_open_and_says_where_they_open()
    {
        var at = Xaml.IndexOf("AutomationProperties.HelpText=\"{x:Static t:Txt.GvClickProcess}\"", StringComparison.Ordinal);
        var icon = Xaml[at..Xaml.IndexOf("</TextBlock.Style>", at, StringComparison.Ordinal)];
        Assert.Contains("<Setter Property=\"Visibility\" Value=\"Collapsed\" />", icon);
        Assert.Contains("<Condition Binding=\"{Binding ShowConfig}\" Value=\"False\" />", icon);
        Assert.Contains("<Condition Binding=\"{Binding Panel.IsOpen}\" Value=\"False\" />", icon);

        // The details open in the drawer at the right: the text no longer says "below".
        foreach (var portuguese in new[] { false, true })
            using (UiLanguage.Use(portuguese))
            {
                Assert.DoesNotContain("below", Txt.GvClickProcess);
                Assert.DoesNotContain("abaixo", Txt.GvClickProcess);
                Assert.EndsWith(portuguese ? "os detalhes." : "its details.", Txt.GvClickProcess);
            }
    }
}
