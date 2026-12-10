using System.IO;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>Settings as tabs (General, Phone, History, About): a preference is a switch that shows what was read back, History and About
/// are tabs over the same view model, and what is state stays in sight in the General tab.</summary>
[Collection("AppPaths.DataRoot")]
public sealed class SettingsTabsTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-settings-tabs-" + Guid.NewGuid().ToString("N"));
    readonly string _oldData = AppPaths.DataRoot;

    public SettingsTabsTests() { Directory.CreateDirectory(_dir); AppPaths.DataRoot = _dir; }

    public void Dispose()
    {
        AppPaths.DataRoot = _oldData;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp cleanup: left to the OS */ }
    }

    [Fact]
    public void A_preference_that_is_on_or_off_is_a_switch_that_shows_what_was_read_back()
    {
        bool value = false, refuse = false;
        var pref = new PreferenceViewModel("Animations", "What it does", () => value, v => { if (!refuse) value = v; });
        var told = 0;
        pref.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(pref.IsOn)) told++; };
        Assert.True(pref.IsSwitch);
        Assert.False(pref.IsOn);

        pref.ToggleCommand.Execute(null);
        Assert.True(value);
        Assert.True(pref.IsOn);
        Assert.Equal(1, told);
        pref.ToggleCommand.Execute(null);
        Assert.False(value);
        Assert.False(pref.IsOn);
        Assert.Equal(2, told);

        // The change didn't take: the switch, which has already moved with the click, is told the value that was read.
        refuse = true;
        pref.ToggleCommand.Execute(null);
        Assert.False(pref.IsOn);
        Assert.Equal(3, told);
    }

    [Fact]
    public void A_preference_whose_two_choices_have_names_keeps_the_segmented_control()
    {
        var portuguese = false;
        var pref = new PreferenceViewModel("Language", "", () => portuguese, v => portuguese = v, "English", "Português");
        Assert.False(pref.IsSwitch);
        Assert.Equal(["English", "Português"], pref.Options.Select(o => o.Label));
        pref.SelectCommand.Execute(pref.Options[1].Key);
        Assert.True(portuguese);
        Assert.True(pref.Options[1].IsSelected);
    }

    [Fact]
    public async Task History_and_About_are_tabs_over_the_settings_view_model()
    {
        var settings = new SettingsViewModel();
        var history = new SettingsHistoryViewModel(settings);
        var about = new SettingsAboutViewModel(settings);
        Assert.Equal(("history", Txt.PageHistory), (history.Key, history.Title));
        Assert.Equal(("about", Txt.SectionAbout), (about.Key, about.Title));
        Assert.Same(settings, history.Settings);
        Assert.Same(settings, about.Settings);

        // Opening the History tab reads the history (the window refreshes the page it shows, and that page is the tab).
        var read = false;
        settings.PropertyChanged += (_, e) => read |= e.PropertyName == nameof(settings.History);
        await history.RefreshAsync();
        Assert.True(read);
    }

    [Fact]
    public void The_General_tab_keeps_state_in_sight_and_moves_explanations_to_the_row()
    {
        var xaml = AntiCheatViewModelTests.Source("Views", "Templates.xaml");
        var general = Between(xaml, "<DataTemplate DataType=\"{x:Type vm:SettingsViewModel}\">", "<DataTemplate DataType=\"{x:Type vm:SettingsHistoryViewModel}\">");

        // Four groups, all open.
        Assert.Equal(4, Count(general, "<Expander Style=\"{StaticResource GroupCard}\""));
        foreach (var title in new[] { "SectionPreferences", "UpdateHomeTitle", "BootGuardTitle", "SectionProfilesData" })
            Assert.Contains($"<Expander Style=\"{{StaticResource GroupCard}}\" Header=\"{{x:Static t:Txt.{title}}}\" IsExpanded=\"True\"", general);

        // State: not an administrator, a log that can't be written, what the last update check found, what waits for a good start,
        // an import's preview with Apply and Cancel, and its result.
        Assert.Contains("<Border Style=\"{StaticResource StateCard}\" Margin=\"0,0,0,10\" Visibility=\"{Binding CanRestartAsAdmin, Converter={StaticResource BoolToVis}}\">", general);
        Assert.Contains("Command=\"{Binding RestartAsAdminCommand}\"", general);
        Assert.Contains("<ContentControl Content=\"{Binding Logs}\" ContentTemplate=\"{StaticResource LogProblem}\"", general);
        Assert.Equal(3, Count(general, "Text=\"{Binding Status}\" TextWrapping=\"Wrap\"")); // update, boot safety net, profile
        Assert.Contains("ItemsSource=\"{Binding Preview}\"", general);
        Assert.Contains("Command=\"{Binding ApplyCommand}\"", general);
        Assert.Contains("Command=\"{Binding CancelCommand}\"", general);

        // The recovery command is for the day Windows doesn't start: behind the row's click, but readable there, not only copied.
        var recovery = Between(general, "<Expander Style=\"{StaticResource SettingItem}\"", "</Expander>");
        Assert.Contains("Command=\"{Binding CopyRecoveryCommand}\"", recovery);
        Assert.Contains("<TextBox Text=\"{Binding RecoveryCommand, Mode=OneWay}\" IsReadOnly=\"True\"", recovery);
        Assert.Contains("Text=\"{x:Static t:Txt.BootGuardRecovery}\"", recovery);

        // Explanations: the row's or the button's tooltip, with the same text for a screen reader.
        foreach (var tip in new[] { "ToolTip=\"{x:Static t:Txt.BootGuardDetail}\"", "ToolTip=\"{x:Static t:Txt.ProfileNote}\"", "ToolTip=\"{x:Static t:Txt.FirstBootSettingsDetail}\"",
                                    "ToolTip=\"{Binding UserLogsTip}\"", "ToolTip=\"{Binding ElevatedLogsTip}\"", "ToolTip=\"{Binding DataText}\"", "ToolTip=\"{x:Static t:Txt.LogsDetail}\"" })
            Assert.Contains(tip, general);

        // A preference's switch shows what was read back and runs the command; its explanation is the row's tooltip.
        var pref = Between(xaml, "<DataTemplate DataType=\"{x:Type vm:PreferenceViewModel}\">", "</DataTemplate>");
        Assert.Contains("Style=\"{StaticResource Switch}\" IsChecked=\"{Binding IsOn, Mode=OneWay}\" Command=\"{Binding ToggleCommand}\"", pref);
        Assert.Contains("Style=\"{StaticResource FieldRow}\" ToolTip=\"{Binding Description}\"", pref);
        Assert.Equal(2, Count(pref, "AutomationProperties.HelpText=\"{Binding Description}\""));
    }

    [Fact]
    public void History_and_About_draw_from_the_settings_view_model_at_the_top_of_the_sheet()
    {
        var xaml = AntiCheatViewModelTests.Source("Views", "Templates.xaml");
        var history = Between(xaml, "<DataTemplate DataType=\"{x:Type vm:SettingsHistoryViewModel}\">", "<DataTemplate DataType=\"{x:Type vm:SettingsAboutViewModel}\">");
        var about = xaml[xaml.IndexOf("<DataTemplate DataType=\"{x:Type vm:SettingsAboutViewModel}\">", StringComparison.Ordinal)..];
        foreach (var tab in new[] { history, about })
            Assert.Matches("<Border Style=\"\\{StaticResource Card\\}\" Padding=\"[0-9,]+\" VerticalAlignment=\"Top\" DataContext=\"\\{Binding Settings\\}\">", tab);

        Assert.Contains("ItemsSource=\"{Binding History}\"", history);
        Assert.Contains("Command=\"{Binding UndoCommand}\"", history);
        Assert.Contains("Text=\"{x:Static t:Txt.HistoryEmpty}\"", history);
        Assert.Contains("Content=\"{x:Static t:Txt.HistoryDetail}\" ContentTemplate=\"{StaticResource NoteIcon}\"", history); // the paragraph, behind the (i)

        Assert.Contains("ItemsSource=\"{Binding KosInfo}\"", about);
        Assert.Contains("Text=\"{Binding ScriptsText}\"", about);
        Assert.Contains("Visibility=\"{Binding ShowLocationWarning, Converter={StaticResource BoolToVis}}\"", about); // a warning: state, in sight
        Assert.Contains("Command=\"{Binding OpenGitHubCommand}\"", about);
    }

    static string Between(string text, string from, string to)
    {
        var start = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, from);
        var end = text.IndexOf(to, start + from.Length, StringComparison.Ordinal);
        Assert.True(end > start, to);
        return text[start..end];
    }

    static int Count(string text, string part) => text.Split(part).Length - 1;
}
