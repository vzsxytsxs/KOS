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
        public bool IsShown
        {
            get => owner.P.Items.Contains(id);
            set
            {
                if (value == IsShown) return;
                // The list keeps the panel's own order, whatever order the parts are switched on in.
                owner.Mutate(c => c.Panel.Items = value ? QuickPanelSettings.AllItems.Where(i => i == id || c.Panel.Items.Contains(i)).ToList() : c.Panel.Items.Where(i => i != id).ToList(),
                    value ? $"The panel shows {Name.ToLowerInvariant()}." : $"The panel doesn't show {Name.ToLowerInvariant()}.");
            }
        }
        internal void Refresh() => Raise(nameof(IsShown));
    }

    QuickPanelSettings P => _config.Panel;

    public IReadOnlyList<PanelPartOption> PanelParts { get; private set; } = [];

    void InitPanel()
    {
        ChangePanelHotkeyCommand = new RelayCommand(() => Capture("panel"));
        PanelParts =
        [
            new(this, "gamemode", "Gamemode", "Its switch"),
            new(this, "profile", "Profile", "The active Governor profile"),
            new(this, "fps-limit", "FPS limit", "Gamemode's RTSS frame limit (with RTSS)"),
            new(this, "volume", "Volume", "The default output's volume and mute"),
            new(this, "apps", "Programs' volume", "Up to 5 programs playing sound"),
            new(this, "output", "Sound output", "The default output"),
            new(this, "readings", "Readings", "FPS (RTSS), CPU and GPU load and temperature"),
            new(this, "clip", "Save clip", "The instant replay's last seconds"),
            new(this, "screenshot", "Screenshot", "Saved where screenshots go"),
            new(this, "deck", "Stream Deck", "Up to 6 of the toolbox's Phone › Stream Deck buttons"),
            new(this, "gpu", "GPU profile", "The toolbox's gamemode GPU profile, on or back"),
        ];
    }

    public bool PanelOn { get => P.Enabled; set { if (value != P.Enabled) Mutate(c => c.Panel.Enabled = value, value ? $"Quick panel on: {KeyText(P.Hotkey)} opens it." : "Quick panel off: its key is free."); } }
    public bool PanelInCaptures
    {
        get => P.ShowInCaptures;
        set { if (value != P.ShowInCaptures) Mutate(c => c.Panel.ShowInCaptures = value, value ? "Screenshots and clips can show the panel." : "Screenshots and clips leave the panel out."); }
    }
    public string PanelHotkeyText => _capturing && _captureFor == "panel" ? PressKeys : KeyText(P.Hotkey);

    void RaisePanel()
    {
        foreach (var n in new[] { nameof(PanelOn), nameof(PanelInCaptures), nameof(PanelHotkeyText) }) Raise(n);
        foreach (var p in PanelParts) p.Refresh();
    }
}
