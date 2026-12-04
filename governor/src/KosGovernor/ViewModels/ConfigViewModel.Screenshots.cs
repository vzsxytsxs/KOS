using System.Windows.Input;
using KosGovernor.Core;
using Microsoft.Win32;

namespace KosGovernor.ViewModels;

/// <summary>KOS Engine's screenshots (General tab): on or off, the two keys, the folder and the format.</summary>
public sealed partial class ConfigViewModel
{
    public ICommand ChangeRegionHotkeyCommand { get; }
    public ICommand ChangeFullHotkeyCommand { get; }
    public ICommand ResetScreenshotHotkeysCommand { get; }
    public ICommand ChooseScreenshotFolderCommand { get; }
    public ICommand DefaultScreenshotFolderCommand { get; }

    /// <summary>Unset follows the image: on with KOS, off on another Windows (where the Snipping Tool has the keys). A click sets it.</summary>
    public bool ScreenshotsOn
    {
        get => _config.Screenshots.IsOn;
        set { if (value != _config.Screenshots.IsOn) Mutate(c => c.Screenshots.Enabled = value, value ? "Screenshots on: KOS Engine takes the keys." : "Screenshots off."); }
    }

    public string RegionHotkeyText => _capturing && _captureFor == "region" ? PressKeys : KeyText(_config.Screenshots.RegionHotkey);
    public string FullHotkeyText => _capturing && _captureFor == "full" ? PressKeys : KeyText(_config.Screenshots.FullHotkey);
    public string ScreenshotFolderText => _config.Screenshots.Folder ?? "Pictures\\Screenshots";

    public static IReadOnlyList<string> ScreenshotFormats => ScreenshotSettings.Formats;
    public string ScreenshotFormat
    {
        get => _config.Screenshots.Format;
        set { if (value is not null && value != _config.Screenshots.Format) Mutate(c => c.Screenshots.Format = value, $"Screenshots are saved as {value.ToUpperInvariant()}."); }
    }

    void ResetScreenshotHotkeys()
    {
        var d = new ScreenshotSettings();
        Mutate(c => { c.Screenshots.RegionHotkey = d.RegionHotkey; c.Screenshots.FullHotkey = d.FullHotkey; }, "Screenshot keys reset to Win+Shift+S and Print Screen.");
    }

    void ChooseScreenshotFolder()
    {
        var pick = new OpenFolderDialog { Title = "Folder for screenshots" };
        if (pick.ShowDialog() != true) return;
        if (ScreenshotSettings.FolderProblem(pick.FolderName) is { } problem) { _main.Report(problem, true); return; }
        Mutate(c => c.Screenshots.Folder = pick.FolderName, $"Screenshots go to {pick.FolderName}.");
    }
}
