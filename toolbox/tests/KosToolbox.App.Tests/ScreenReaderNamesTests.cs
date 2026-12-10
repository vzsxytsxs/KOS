using KosToolbox.Core.Text;
using KosToolbox.Core.KosState;
using KosToolbox.Core.SystemInfo;
using KosToolbox.ViewModels;
using Xunit;

namespace KosToolbox.App.Tests;

/// <summary>
/// What a screen reader is told (found using the pages for real, phase 18). UI Automation names a list's item, and a control whose
/// content is an object, by that object's ToString: a record's own text is a dump of its fields, a class's is its type name.
/// </summary>
public class ScreenReaderNamesTests
{
    [Fact]
    public void ATileARowALineAndAFieldAreNamedByWhatTheyShow()
    {
        Assert.Equal("Checked: 1,577", new SummaryTile("Checked", "1,577", "items").ToString());                       // KOS state's tiles
        Assert.Equal("Processor: Some CPU", new InfoRow("Processor", "Some CPU").ToString());                           // the hardware inspector's rows
        Assert.Equal("A step failed", new PostSetupIssue("10:00", "step", true, "A step failed", 1, 2, "why").ToString()); // Home's alert details
        Assert.Equal("FPS limit", new NumberField("FPS limit", true, "60", null, 0, 1000).ToString());                  // a game's fields
        Assert.Equal("Profile", new ChoiceField("Profile", true, "Default", [new GameChoice("One", 1)], null).ToString());
    }

    [Fact]
    public void ATabAndAGroupAreNamedByTheirTitle()
    {
        // Read in the real window with the rows above fixed: these five were still a type's name.
        var group = new FieldGroup("Limits", null, []);
        Assert.Equal("Limits", group.ToString());                                                         // a game's group of fields
        Assert.Equal("", new FieldGroup(null, null, []).ToString());                                      // a group with no title has no name, not a type's
        Assert.Equal("Performance", new GameTab("perf", "Performance", [group]).ToString());              // a game's tab
        Assert.Equal("Fans", new GpuTab("fans", "Fans", "").ToString());                                  // a GPU tab
        Assert.Equal("Sensors", new InfoSection("Sensors").ToString());                                   // the hardware inspector's sections
        Assert.Equal(Txt.KosAreaName(KosArea.Settings), new KosAreaGroup(new KosStatePageViewModel([]), KosArea.Settings, [], true).ToString());   // KOS state's groups
    }

    [Fact]
    public void HomesTwoCardsAreAPanelsChildren()
    {
        // As items of a list each card was named "System.Windows.Controls.Border".
        var home = AntiCheatViewModelTests.Source("Views", "Templates.xaml");
        var at = home.IndexOf(@"Text=""{x:Static t:Txt.HomeGamemode}""", StringComparison.Ordinal);
        var before = home[..at];
        var panel = before.LastIndexOf("<w:AutoColumns MinColumnWidth=\"420\"", StringComparison.Ordinal);
        Assert.True(panel > 0);
        Assert.DoesNotContain("<ItemsControl", before[panel..]);
        Assert.EndsWith(">", before[panel..before.IndexOf('\n', panel)].TrimEnd());
        Assert.DoesNotContain("/>", before[panel..before.IndexOf('\n', panel)]);   // it has children: the two cards
    }

    [Fact]
    public void TheGpuTabsAreLaidOutBeforeTheCardsLine()
    {
        // A dock panel gives room in the order of its children: with the card's line first, the sixth tab went to a second line
        // at the window's opening width. The tabs first; the card's line takes what is left and is cut (whole in its tooltip).
        var gpu = AntiCheatViewModelTests.Source("Views", "GpuTemplates.xaml");
        var tabs = gpu.IndexOf(@"<ItemsControl DockPanel.Dock=""Left"" ItemsSource=""{Binding Tabs}""", StringComparison.Ordinal);
        var line = gpu.IndexOf(@"Text=""{Binding DeviceLine}"" ToolTip=""{Binding DeviceLine}""", StringComparison.Ordinal);
        var list = gpu.IndexOf(@"<ComboBox DockPanel.Dock=""Right"" ItemsSource=""{Binding Devices}""", StringComparison.Ordinal);
        Assert.True(tabs > 0 && tabs < list && list < line);
        Assert.Contains(@"<TextBlock Style=""{StaticResource OneLine}"" HorizontalAlignment=""Right"" Text=""{Binding DeviceLine}""", gpu);
    }
}
