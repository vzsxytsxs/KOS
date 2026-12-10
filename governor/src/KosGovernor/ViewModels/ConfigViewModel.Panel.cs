using System.Windows.Input;
using KosGovernor.Core;

namespace KosGovernor.ViewModels;

/// <summary>The Quick panel page: on/off, its key, what it shows, and whether captures see it (KosGovernor.Core QuickPanelSettings).</summary>
public sealed partial class ConfigViewModel
{
    public ICommand ChangePanelHotkeyCommand { get; private set; } = null!;

    /// <summary>One part the panel can show, with its switch.</summary>
    public sealed class PanelPartOption(ConfigViewModel owner, string id, string name, string help) : ObservableObject
    {
        public string Name { get; } = name;
        public string Help { get; } = help;
        public override string ToString() => Name;   // what UI Automation reads for the row
        public bool IsShown
        {
            get => owner.P.Items.Contains(id);
            set
            {
                if (value == IsShown) return;
                // The list keeps the panel's own order, whatever order the parts are switched on in.
                owner.Mutate(c => c.Panel.Items = value ? QuickPanelSettings.AllItems.Where(i => i == id || c.Panel.Items.Contains(i)).ToList() : c.Panel.Items.Where(i => i != id).ToList(),
                    Txt.GcPanelShows(Name.ToLowerInvariant(), value));
            }
        }
        internal void Refresh() => Raise(nameof(IsShown));
    }

    QuickPanelSettings P => _config.Panel;

    /// <summary>The panel's rows for the chosen parts, beside the switches: what each part is, with made-up values.</summary>
    public IReadOnlyList<PanelRow> PanelPreview => PanelSample(P.Items);

    /// <summary>The engine's own rows (<see cref="QuickPanelModel.Rows"/>) for a made-up state in which every part has something to show.</summary>
    internal static List<PanelRow> PanelSample(IReadOnlyList<string> items) => QuickPanelModel.Rows(new PanelData
    {
        Gamemode = true, Profiles = ["Profile 1", "Profile 2"], FpsLimit = 237, Rtss = true, Volume = 62,
        Apps = [new("1", "Discord", 80, false), new("2", "cs2", 100, false)],
        Outputs = [new("1", Txt.GvSampleSpeakers, true), new("2", "", false)],
        Fps = 144, Cpu = 31, CpuTemp = 58, Gpu = 87, GpuTemp = 64, Recording = true,
        Deck = [new("1", Txt.AudioMute)], GpuOn = Txt.PanelGamemode, GpuApplied = true,
    }, items);

    public IReadOnlyList<PanelPartOption> PanelParts { get; private set; } = [];

    void InitPanel()
    {
        ChangePanelHotkeyCommand = new RelayCommand(() => Capture("panel"));
        PanelParts =
        [
            new(this, "gamemode", Txt.PanelGamemode, Txt.GcPartGamemodeHelp),
            new(this, "profile", Txt.PanelProfile, Txt.GcPartProfileHelp),
            new(this, "fps-limit", Txt.PanelFpsLimit, Txt.GcPartFpsHelp),
            new(this, "volume", Txt.PanelVolume, Txt.GcPartVolumeHelp),
            new(this, "apps", Txt.GcPartApps, Txt.GcPartAppsHelp),
            new(this, "output", Txt.GcPartOutput, Txt.GcPartOutputHelp),
            new(this, "readings", Txt.GcPartReadings, Txt.GcPartReadingsHelp),
            new(this, "clip", Txt.PanelSaveClip, Txt.GcPartClipHelp),
            new(this, "screenshot", Txt.PanelScreenshot, Txt.GcPartScreenshotHelp),
            new(this, "deck", Txt.DeckTitle, Txt.GcPartDeckHelp),
            new(this, "gpu", Txt.PanelGpuProfile, Txt.GcPartGpuHelp),
        ];
    }

    public bool PanelOn { get => P.Enabled; set { if (value != P.Enabled) Mutate(c => c.Panel.Enabled = value, value ? Txt.GcPanelOn(KeyText(P.Hotkey)) : Txt.GcPanelOff); } }
    public bool PanelInCaptures
    {
        get => P.ShowInCaptures;
        set { if (value != P.ShowInCaptures) Mutate(c => c.Panel.ShowInCaptures = value, Txt.GcPanelInCaptures(value)); }
    }
    public string PanelHotkeyText => _capturing && _captureFor == "panel" ? PressKeys : KeyText(P.Hotkey);

    void RaisePanel()
    {
        foreach (var n in new[] { nameof(PanelOn), nameof(PanelInCaptures), nameof(PanelHotkeyText), nameof(PanelPreview) }) Raise(n);
        foreach (var p in PanelParts) p.Refresh();
    }
}
