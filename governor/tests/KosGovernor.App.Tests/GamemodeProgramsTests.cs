using KosGovernor.Core;
using KosGovernor.ViewModels;
using Xunit;

namespace KosGovernor.App.Tests;

/// <summary>
/// Gamemode › Programs (Phase 18 item 4): "When it turns on" and "When it turns off" were two tabs sharing one list and one pair of
/// buttons; they are two cards on one tab, so each card's buttons say which phase they are for.
/// </summary>
public sealed class GamemodeProgramsTests
{
    [Fact]
    public void A_button_s_parameter_names_its_phase_and_only_off_is_the_turning_off_one()
    {
        Assert.True(ConfigViewModel.IsOn("on"));
        Assert.True(ConfigViewModel.IsOn(null));
        Assert.False(ConfigViewModel.IsOn("off"));

        var profile = new Profile();
        Assert.Same(profile.OnEnable, ConfigViewModel.Phase(profile, true));
        Assert.Same(profile.OnDisable, ConfigViewModel.Phase(profile, false));
        Assert.Same(profile.OnEnable.Rules, ConfigViewModel.PhaseList(true)(profile));
        Assert.Same(profile.OnDisable.Rules, ConfigViewModel.PhaseList(false)(profile));
    }

    [Fact]
    public void Each_card_lists_its_own_phase_and_its_buttons_add_to_it()
    {
        var xaml = ViewsBaselineTests.Sources(".xaml");
        var page = xaml[xaml.IndexOf("ConverterParameter=GmPrograms}", StringComparison.Ordinal)..xaml.IndexOf("ConverterParameter=GmGames}", StringComparison.Ordinal)];
        var cards = page.Split("<Border Style=\"{StaticResource GmCard}\"")[1..];
        Assert.Equal(2, cards.Length);

        foreach (var (card, title, rows, parameter, hint) in new[]
                 {
                     (cards[0], "GvWhenOn", "EnableRows", "on", "GcPhaseHintOn"),
                     (cards[1], "GvWhenOff", "DisableRows", "off", "GcPhaseHintOff"),
                 })
        {
            Assert.Contains("Text=\"{x:Static t:Txt." + title + "}\"", card);
            Assert.Contains("Command=\"{Binding AddStartCommand}\" CommandParameter=\"" + parameter + "\"", card);
            Assert.Contains("Command=\"{Binding AddGamemodeRuleCommand}\" CommandParameter=\"" + parameter + "\"", card);
            Assert.Equal(2, card.Split("CommandParameter=\"").Length - 1);                       // no button of the other phase
            Assert.Contains("ItemsSource=\"{Binding " + rows + "}\" ItemTemplate=\"{StaticResource GamemodeRuleRowTemplate}\"", card);
            Assert.Contains("Visibility=\"{Binding " + rows + ", Converter={StaticResource VisibleIf}, ConverterParameter=empty}\"", card);
            Assert.Equal(2, card.Split("{Binding " + rows).Length - 1);                           // and no list of the other phase
            Assert.DoesNotContain("{Binding " + (rows == "EnableRows" ? "DisableRows" : "EnableRows"), card);
            // What the phase's rules do is behind the (i) beside the title: the text is there, not open.
            Assert.Contains("ToolTip=\"{x:Static t:Txt." + hint + "}\"", card);
            Assert.DoesNotContain("<TextBlock Text=\"{x:Static t:Txt." + hint + "}\"", card);
        }

        var code = ViewsBaselineTests.Sources(".cs");
        Assert.Contains("AddGamemodeRuleCommand = new RelayCommand(p => EditRule(PhaseList(IsOn(p)), null));", code);
        Assert.Contains("AddStartCommand = new RelayCommand(p => AddStart(IsOn(p)));", code);
        Assert.Contains("public IReadOnlyList<RuleRow> EnableRows => PhaseRows(true);", code);
        Assert.Contains("public IReadOnlyList<RuleRow> DisableRows => PhaseRows(false);", code);
    }
}
