using System.IO;
using System.Windows.Controls;
using System.Windows.Threading;
using KosGovernor.Core;
using KosGovernor.Views;
using Xunit;

namespace KosGovernor.App.Tests;

/// <summary>
/// The forms that were dialogs (Phase 18 item 4): the rule editor, the choice of processors and rules from open programs show in
/// one drawer of the main window, and who opens one still gets its answer on the next line (<see cref="DrawerStack"/>). The stack
/// runs here for real, on its own thread with its own message loop; the forms themselves are read from their source (building
/// one needs the app's resources, and the rule editor lists this PC's power plans and screen modes).
/// </summary>
public sealed class DrawerStackTests
{
    static string View(string name) => File.ReadAllText(Path.Combine(ViewsBaselineTests.Root(), "src", "KosGovernor", "Views", name));

    /// <summary>Runs <paramref name="then"/> once the stack is waiting inside Show (it is posted to the loop Show runs).</summary>
    static void Later(Action then) => Dispatcher.CurrentDispatcher.BeginInvoke(then, DispatcherPriority.Background);

    static DrawerStack Shown(List<object?> tops)
    {
        var stack = new DrawerStack();
        stack.Changed += () => tops.Add(stack.Top);
        return stack;
    }

    [Fact]
    public void Show_waits_for_the_form_and_returns_its_answer() => NavTests.OnSta(() =>
    {
        var tops = new List<object?>();
        var stack = Shown(tops);
        Later(() => { Assert.Same("editor", stack.Top); stack.Finish("editor", true); });
        Assert.True(stack.Show("editor"));
        Assert.Null(stack.Top);
        Later(() => stack.Finish("editor", false));
        Assert.False(stack.Show("editor"));
        Assert.Equal(new object?[] { "editor", null, "editor", null }, tops);
    });

    [Fact]
    public void A_form_opened_from_another_covers_it_and_only_the_top_one_can_finish() => NavTests.OnSta(() =>
    {
        var tops = new List<object?>();
        var stack = Shown(tops);
        // A stand-in for the editor's field: what was typed under the processors' form is still there when it comes back.
        var field = new ComboBox { IsEditable = true, Text = "typed, not saved" };
        bool? picked = null;
        Later(() =>
        {
            Later(() =>
            {
                Assert.Same("processors", stack.Top);
                stack.Finish(field, true);                  // the covered form: nothing
                Assert.Same("processors", stack.Top);
                stack.Finish("processors", false);
            });
            picked = stack.Show("processors");              // as the editor does from a choice's handler
            Assert.Same(field, stack.Top);
            Assert.Equal("typed, not saved", field.Text);
            Assert.True(field.IsEnabled);                   // the editor reads a field only while it is enabled
            stack.Finish(field, true);
        });
        Assert.True(stack.Show(field));
        Assert.False(picked);
        Assert.Equal(new object?[] { field, "processors", field, null }, tops);
    });

    [Fact]
    public void Cancel_all_ends_every_form_as_cancelled_the_top_one_first() => NavTests.OnSta(() =>
    {
        var tops = new List<object?>();
        var stack = Shown(tops);
        var answers = new List<string>();
        Later(() =>
        {
            Later(stack.CancelAll);
            answers.Add("processors " + stack.Show("processors"));
        });
        answers.Add("editor " + stack.Show("editor"));
        Assert.Equal(new[] { "processors False", "editor False" }, answers);
        Assert.Null(stack.Top);
        stack.CancelAll();                                  // nothing open: nothing
        Assert.Equal(new object?[] { "editor", "processors", "editor", null }, tops);
    });

    [Fact]
    public void With_no_window_to_draw_it_or_with_the_app_closing_a_form_is_cancelled() => NavTests.OnSta(() =>
    {
        Assert.False(new DrawerStack().Show("editor"));     // nobody shows it: it would wait for ever

        var tops = new List<object?>();
        var stack = Shown(tops);
        Later(() => Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background));
        Assert.False(stack.Show("editor"));
        Assert.Null(stack.Top);
        Assert.Equal(new object?[] { "editor", null }, tops);
    });

    [Fact]
    public void The_three_forms_are_shown_by_the_drawer_and_keep_what_the_dialogs_did()
    {
        foreach (var (file, save, answer) in new[]
                 {
                     ("RuleDialog", "OnSave", "bool Run() => DrawerStack.Window.Show(this);"),
                     ("CpuDialog", "OnOk", "return DrawerStack.Window.Show(d) ? (true, d.Mask, d.NameBox.Text.Trim()) : (false, 0, \"\");"),
                     ("AddRulesDialog", "OnAdd", "if (!DrawerStack.Window.Show(d)) return null;"),
                 })
        {
            var xaml = View(file + ".xaml");
            var code = View(file + ".xaml.cs");
            Assert.StartsWith("<UserControl x:Class=\"KosGovernor.Views." + file + "\"", xaml);
            Assert.Contains("public partial class " + file + " : UserControl", code);
            Assert.Contains(answer, code);
            Assert.DoesNotContain("ShowDialog", code);
            Assert.DoesNotContain("DialogResult", code);
            Assert.Contains("DrawerStack.Window.Finish(this, true);", code);
            Assert.Contains("void OnCancel(object sender, RoutedEventArgs e) => DrawerStack.Window.Finish(this, false);", code);
            // Enter saves, Esc and the X cancel.
            Assert.Contains("IsDefault=\"True\" Click=\"" + save + "\"", xaml);
            Assert.Contains("IsCancel=\"True\" Click=\"OnCancel\"", xaml);
            Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(xaml, "Click=\"OnCancel\"").Count);
        }
        // Who opens them is as it was: the answer on the next line, and the save finds its rule again in the file just read.
        var rules = File.ReadAllText(Path.Combine(ViewsBaselineTests.Root(), "src", "KosGovernor", "ViewModels", "ConfigViewModel.Rules.cs"));
        Assert.Contains("var edited = RuleDialog.EditProcess(existing is null ? null : Clone(existing), _main.RunningNames, _config,", rules);
        Assert.Contains("if (edited is null) return;", rules);
        Assert.Contains("var old = exe is null ? null : Find(l, exe);", rules);
        Assert.Contains("var p = Find(list(c.Active), exe) ?? throw new InvalidOperationException(Txt.GcRuleGone(exe));", rules);
        Assert.Contains("if (AddRulesDialog.Pick(_main.OpenPrograms(new GameList(_config.AutoGamemode.Games)), _config) is not { } pick) return;", rules);
    }

    [Fact]
    public void The_window_draws_the_form_on_top_over_the_page_and_cancels_the_forms_when_it_shows_something_else()
    {
        var xaml = View("MainWindow.xaml");
        var layer = xaml[xaml.IndexOf("<Grid x:Name=\"DrawerLayer\"", StringComparison.Ordinal)..];
        Assert.StartsWith("<Grid x:Name=\"DrawerLayer\" Grid.ColumnSpan=\"2\" Visibility=\"Collapsed\"", layer);    // over the sections and the page
        Assert.Contains("KeyboardNavigation.TabNavigation=\"Cycle\" KeyboardNavigation.ControlTabNavigation=\"Cycle\" KeyboardNavigation.DirectionalNavigation=\"Cycle\"", layer);
        Assert.Contains("<Border Background=\"{StaticResource BgBrush}\" Opacity=\"0.55\" />", layer);                 // it takes the clicks
        Assert.Contains("<ContentControl x:Name=\"DrawerSlot\" Style=\"{StaticResource Drawer}\" HorizontalAlignment=\"Right\"", layer);
        Assert.DoesNotContain("IsEnabled", layer);
        // The last thing in the window's grid: drawn over all the rest.
        Assert.EndsWith("</Grid>\r\n        </Grid>\r\n    </DockPanel>\r\n</Window>", xaml.TrimEnd());

        var code = View("MainWindow.xaml.cs");
        Assert.Contains("DrawerStack.Window.Changed += ShowDrawer;", code);
        Assert.Contains("DrawerSlot.Content = form;", code);
        Assert.Contains("DrawerLayer.Visibility = form is null ? Visibility.Collapsed : Visibility.Visible;", code);
        Assert.Contains("_vm.Nav.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Nav.Page)) DrawerStack.Window.CancelAll(); };", code);
        Assert.Contains("if (e.PropertyName != nameof(ConfigViewModel.ProfileName) || profile == (_vm.Config.Config.ActiveProfile, _vm.Config.ProfileName)) return;", code);
        Assert.Contains("Closing += (_, _) => DrawerStack.Window.CancelAll();", code);
        // The page's keys (Ctrl+F, Esc on the table) do nothing under a form; the check comes first.
        var keys = code[code.IndexOf("protected override void OnPreviewKeyDown(KeyEventArgs e)", StringComparison.Ordinal)..];
        Assert.True(keys.IndexOf("if (DrawerStack.Window.Top is not null) { base.OnPreviewKeyDown(e); return; }", StringComparison.Ordinal) is > 0 and var at
                    && at < keys.IndexOf("_vm.Config.CapturingHotkey", StringComparison.Ordinal));
        // Nothing disables the page or a form: a rule's field is read only while it is enabled.
        Assert.DoesNotContain("IsEnabled = false", code);
    }

    [Fact]
    public void More_is_open_when_the_rule_sets_what_it_holds()
    {
        Assert.False(RuleDialog.HasMore(null));
        Assert.False(RuleDialog.HasMore(new ProcessRule { Exe = "a.exe", Priority = CpuPriority.High, IncludeChildren = true }));
        Assert.True(RuleDialog.HasMore(new ProcessRule { Exe = "a.exe", DelaySeconds = 5 }));
        Assert.True(RuleDialog.HasMore(new ProcessRule { Exe = "a.exe", PowerPlan = Guid.NewGuid() }));
        Assert.True(RuleDialog.HasMore(new ProcessRule { Exe = "a.exe", CpuLimit = new CpuLimit { Percent = 50 } }));
        Assert.True(RuleDialog.HasMore(new ProcessRule { Exe = "a.exe", DisplayMode = new DisplayModeSetting { Width = 1280, Height = 960 } }));

        var xaml = View("RuleDialog.xaml");
        var more = xaml[xaml.IndexOf("<Grid x:Name=\"MoreFields\"", StringComparison.Ordinal)..];
        Assert.StartsWith("<Grid x:Name=\"MoreFields\" Margin=\"0,8,0,0\" Visibility=\"Collapsed\">", more);
        foreach (var name in new[] { "DelayBox", "PlanBox", "ScreenBox", "LimitPercentBox", "LimitOverBox", "LimitCoresBox", "LimitForBox" })
            Assert.Contains("x:Name=\"" + name + "\"", more);
        var code = View("RuleDialog.xaml.cs");
        Assert.Contains("d.MoreFields.Visibility = HasMore(rule) ? Visibility.Visible : Visibility.Collapsed;", code);
        Assert.Contains("void OnMore(object sender, RoutedEventArgs e) => MoreFields.Visibility = MoreFields.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;", code);
        Assert.Contains("void CollapseExtras() => Collapse(MoreRow, MoreFields);", code);   // a service's or a thread's rule has none of them
    }
}
