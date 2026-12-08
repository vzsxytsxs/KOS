using System.Windows;
using KosGovernor.Core;
using KosToolbox.Core.Text;
using Log = KosToolbox.Core.Persistence.Log;

namespace KosGovernor.Views;

/// <summary>A game's own gamemode settings: the profile it uses and the optional settings on top (empty = the profile's own).</summary>
public partial class GameProfileDialog : Window
{
    readonly string _name;
    public PerGameSettings? Result { get; private set; }

    GameProfileDialog(string program, GovernorConfig config)
    {
        InitializeComponent();
        _name = GameList.Key(program);
        var current = config.AutoGamemode.SettingsFor(_name);
        Title = Heading.Text = Txt.GameSettingsTitle(_name + ".exe");
        Help.Text = Txt.GameSettingsHelp;
        (ProfileLabel.Text, DpiLabel.Text, PollingLabel.Text, EqLabel.Text, FpsLabel.Text, ScreenLabel.Text) =
            (Txt.GameFieldProfile, Txt.GameFieldDpi, Txt.GameFieldPolling, Txt.GameFieldEqualizer, Txt.GameFieldFps, Txt.GameFieldScreen);
        DpiBox.ToolTip = PollingBox.ToolTip = Txt.GameDpiHelp;
        EqBox.ToolTip = Txt.GameEqualizerHelp;

        ProfileBox.ItemsSource = new[] { new Opt(Txt.GameActiveProfile, null) }.Concat(config.Profiles.Select(p => new Opt(p.Name, p.Name))).ToList();
        Select(ProfileBox, current?.Profile);
        PollingBox.ItemsSource = new[] { new Opt(Txt.GameKeepProfile, null) }.Concat(Validation.PollingRates.Select(hz => new Opt($"{hz} Hz", hz))).ToList();
        Select(PollingBox, current?.PollingHz);
        DpiBox.Text = current?.Dpi?.ToString() ?? "";
        EqBox.Text = current?.Equalizer ?? "";
        FpsBox.Text = current?.FpsLimit?.ToString() ?? "";

        var screens = new List<Opt> { new(Txt.GameKeepProfile, null) };
        try
        {
            if (KosToolbox.Core.Gpu.WindowsDisplays.List().FirstOrDefault(s => s.Primary) is { } primary)
                screens.AddRange(KosToolbox.Core.Gpu.WindowsDisplays.Modes(primary.GdiName)
                    .Select(m => new Opt($"{m.Width}×{m.Height} @ {m.Hz} Hz", $"{m.Width}x{m.Height}@{m.Hz}")));
        }
        catch (Exception ex) { Log.Warn($"Listing screen modes failed: {ex.Message}"); }
        var mode = current?.DisplayMode is { } dm ? $"{dm.Width}x{dm.Height}@{dm.RefreshHz}" : null;
        if (mode is not null && screens.All(o => (string?)o.Value != mode)) screens.Add(new Opt(current!.DisplayMode!.ToString(), mode));
        ScreenBox.ItemsSource = screens;
        Select(ScreenBox, mode);
        DialogSetup.Prepare(this, Root);
    }

    static void Select(System.Windows.Controls.ComboBox box, object? value) =>
        box.SelectedItem = box.Items.Cast<Opt>().FirstOrDefault(o => Equals(o.Value, value)) ?? box.Items[0];

    /// <summary>The settings chosen, or null when cancelled.</summary>
    public static PerGameSettings? Edit(string program, GovernorConfig config)
    {
        var d = new GameProfileDialog(program, config);
        return d.ShowDialog() == true ? d.Result : null;
    }

    void OnOk(object sender, RoutedEventArgs e)
    {
        var settings = PerGameSettings.FromFields(_name, (ProfileBox.SelectedItem as Opt)?.Value as string, DpiBox.Text, (PollingBox.SelectedItem as Opt)?.Value as int?,
            EqBox.Text, FpsBox.Text, (ScreenBox.SelectedItem as Opt)?.Value is string m ? RuleDialog.ParseMode(m) : null, out var problem);
        if (settings is null)
        {
            Error.Text = $"{problem}: {Txt.GameNotANumber}";
            Error.Visibility = Visibility.Visible;
            return;
        }
        Result = settings;
        DialogResult = true;
    }
}
