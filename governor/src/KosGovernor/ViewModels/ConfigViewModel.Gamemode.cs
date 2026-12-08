using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using KosGovernor.Core;
using KosGovernor.Views;
using Microsoft.Win32;

namespace KosGovernor.ViewModels;

/// <summary>Gamemode, CPU masks, profiles, general settings and automatic gamemode of the config view.</summary>
public sealed partial class ConfigViewModel
{
    // ---------- gamemode ----------

    IEnumerable<RuleRow> StartRows()
    {
        var starts = Phase(_config.Active).Start;
        for (var i = 0; i < starts.Count; i++)
        {
            var index = i;
            var s = starts[i];
            yield return new RuleRow
            {
                Title = $"Start: {Path.GetFileName(s.Path)}", Summary = string.IsNullOrWhiteSpace(s.Arguments) ? s.Path : $"{s.Path}  {s.Arguments}",
                Indent = new Thickness(12, 0, 0, 0), Weight = FontWeights.SemiBold, IsStart = true,
                EditCommand = new RelayCommand(() => EditStart(index)),
                DeleteCommand = new RelayCommand(() => Delete($"\"{Path.GetFileName(s.Path)}\" from the list", c => Phase(c.Active).Start.RemoveAt(index))),
            };
        }
    }

    void AddStart()
    {
        var pick = new OpenFileDialog { Title = "Program to open", Filter = "Programs (*.exe)|*.exe" };
        if (pick.ShowDialog() != true) return;
        var (ok, args) = Dialog.Prompt("Arguments", $"Arguments for {Path.GetFileName(pick.FileName)} (optional).", "", _ => null);
        if (!ok) return;
        var entry = new StartEntry { Path = pick.FileName, Arguments = args.Length == 0 ? null : args };
        Mutate(c => Phase(c.Active).Start.Add(entry), $"{Path.GetFileName(entry.Path)} added.");
    }

    void EditStart(int index)
    {
        var s = Phase(_config.Active).Start[index];
        var (ok, args) = Dialog.Prompt("Arguments", $"Arguments for {Path.GetFileName(s.Path)} (optional).", s.Arguments ?? "", _ => null);
        if (ok) Mutate(c => Phase(c.Active).Start[index].Arguments = args.Length == 0 ? null : args, "Saved.");
    }

    const string PressKeys = "Press the new shortcut… (Esc cancels)";
    public string HotkeyText => _capturing && _captureFor == "gamemode" ? PressKeys : KeyText(_config.Hotkey);
    /// <summary>KOS Engine's network killswitch (KOS Firewall says whether it cuts the local network too).</summary>
    public string KillswitchHotkeyText => _capturing && _captureFor == "killswitch" ? PressKeys : KeyText(_config.KillswitchHotkey);
    public ICommand ChangeKillswitchHotkeyCommand { get; }
    public ICommand ResetKillswitchHotkeyCommand { get; }
    static string KeyText(Hotkey h) => Labels.Hotkey(h, vk => KeyInterop.KeyFromVirtualKey((int)vk).ToString());

    public bool CapturingHotkey
    {
        get => _capturing;
        set
        {
            if (Set(ref _capturing, value))
                foreach (var n in new[] { nameof(HotkeyText), nameof(KillswitchHotkeyText), nameof(RegionHotkeyText), nameof(FullHotkeyText), nameof(ReplaySaveHotkeyText), nameof(ReplayToggleHotkeyText), nameof(PanelHotkeyText) }) Raise(n);
        }
    }

    /// <summary>Key captured by the window during "Change": needs at least one modifier, except Print Screen for a screenshot key.</summary>
    public void CaptureHotkey(ModifierKeys modifiers, Key key)
    {
        if (key == Key.Escape) { CapturingHotkey = false; return; }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        uint mods = 0;
        if (modifiers.HasFlag(ModifierKeys.Control)) mods |= Hotkey.Ctrl;
        if (modifiers.HasFlag(ModifierKeys.Alt)) mods |= Hotkey.Alt;
        if (modifiers.HasFlag(ModifierKeys.Shift)) mods |= Hotkey.Shift;
        if (modifiers.HasFlag(ModifierKeys.Windows)) mods |= Hotkey.Win;
        CapturingHotkey = false;
        var hk = new Hotkey { Modifiers = mods, Key = (uint)KeyInterop.VirtualKeyFromKey(key) };
        var bare = _captureFor is "region" or "full" ? ScreenshotSettings.HotkeyProblem(hk) is null : mods != 0; // Print Screen alone, for a screenshot key
        if (!bare) { _main.Report("Use at least one of Ctrl, Alt, Shift or Win with the key.", true); return; }
        switch (_captureFor)
        {
            case "killswitch": Mutate(c => c.KillswitchHotkey = hk, "Killswitch hotkey saved."); break;
            case "region": Mutate(c => c.Screenshots.RegionHotkey = hk, "Screenshot key saved."); break;
            case "full": Mutate(c => c.Screenshots.FullHotkey = hk, "Screenshot key saved."); break;
            case "replay-save": Mutate(c => c.Replay.SaveHotkey = hk, "Save clip key saved."); break;
            case "replay-toggle": Mutate(c => c.Replay.ToggleHotkey = hk, "Replay on/off key saved."); break;
            case "panel": Mutate(c => c.Panel.Hotkey = hk, "Quick panel key saved."); break;
            default: Mutate(c => c.Hotkey = hk, "Hotkey saved."); break;
        }
    }

    // ---------- masks ----------

    public sealed record MaskRow(string Name, string Cpus, ICommand EditCommand, ICommand DeleteCommand);

    public IReadOnlyList<MaskRow> MaskRows => _config.Masks.Select(m =>
    {
        var name = m.Name;
        return new MaskRow(name, m.Cpus, new RelayCommand(() => EditMask(name)),
            new RelayCommand(() => Delete($"the mask \"{name}\"", c => c.Masks.RemoveAll(x => x.Name == name))));
    }).ToList();

    void EditMask(string? name)
    {
        var existing = name is null ? null : _config.Masks.FirstOrDefault(m => m.Name == name);
        var initial = existing is null ? 0 : CpuSpec.ParseList(existing.Cpus, _main.Topology, out _) ?? 0;
        var (ok, mask, newName) = CpuDialog.Pick(existing is null ? "New mask" : "Edit mask", initial, _config, name ?? "", askName: true);
        if (!ok) return;
        Mutate(c =>
        {
            var m = name is null ? null : c.Masks.FirstOrDefault(x => x.Name == name);
            if (m is null) c.Masks.Add(m = new CpuMask());
            // Rename: rules that used the old name move to the new one.
            if (name is not null && name != newName)
                foreach (var r in c.Profiles.SelectMany(Validation.AllRules))
                {
                    if (r.Affinity == CpuSpec.MaskPrefix + name) r.Affinity = CpuSpec.MaskPrefix + newName;
                    if (r.CpuSets == CpuSpec.MaskPrefix + name) r.CpuSets = CpuSpec.MaskPrefix + newName;
                }
            m.Name = newName;
            m.Cpus = CpuSpec.FormatList(mask);
        }, $"Mask \"{newName}\" saved.");
    }

    // ---------- profiles ----------

    public void SwitchProfile(int index) => Mutate(c => c.ActiveProfile = index, null);

    public void NewProfile(bool copy)
    {
        var (ok, name) = Dialog.Prompt(copy ? "Duplicate profile" : "New profile", "Name of the profile.", copy ? $"{ProfileName} copy" : $"Profile {_config.Profiles.Count + 1}",
            n => NameProblem(n, null));
        if (!ok) return;
        Mutate(c =>
        {
            var p = copy ? Clone(c.Active) : new Profile();
            p.Name = name;
            c.Profiles.Add(p);
            c.ActiveProfile = c.Profiles.Count - 1;
        }, $"Profile \"{name}\" created and active.");
    }

    public void RenameProfile()
    {
        var current = ProfileName;
        var (ok, name) = Dialog.Prompt("Rename profile", "New name of the profile.", current, n => NameProblem(n, current));
        if (ok && name != current) Mutate(c =>
        {
            foreach (var g in c.AutoGamemode.PerGame ?? []) if (string.Equals(g.Profile, current, StringComparison.OrdinalIgnoreCase)) g.Profile = name; // games that use it follow
            c.Active.Name = name;
        }, "Profile renamed.");
    }

    public void DeleteProfile()
    {
        if (_config.Profiles.Count == 1) { _main.Report("The only profile can't be deleted.", true); return; }
        if (!Dialog.Confirm("Delete profile", $"Delete the profile \"{ProfileName}\" and its rules?", "Delete")) return;
        Mutate(c =>
        {
            var name = c.Active.Name;
            foreach (var g in c.AutoGamemode.PerGame ?? []) if (string.Equals(g.Profile, name, StringComparison.OrdinalIgnoreCase)) g.Profile = null; // those games use the active one
            c.AutoGamemode.PerGame?.RemoveAll(g => g.IsEmpty);
            if (c.AutoGamemode.PerGame is { Count: 0 }) c.AutoGamemode.PerGame = null;
            c.Profiles.RemoveAt(c.ActiveProfile);
            c.ActiveProfile = 0;
        }, "Profile deleted.");
    }

    string? NameProblem(string name, string? current) =>
        name.Length is 0 or > 60 ? "Use 1 to 60 characters."
        : _config.Profiles.Any(p => p.Name != current && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ? "There's already a profile with this name." : null;

    void Export()
    {
        var save = new SaveFileDialog { Title = "Export profile", FileName = $"{ProfileName}.json", Filter = "Governor profile (*.json)|*.json" };
        if (save.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(save.FileName, ConfigStore.Export(_config, _config.Active));
            _main.Report($"Profile exported to {save.FileName}.");
        }
        catch (Exception ex) { _main.Report($"Export failed: {ex.Message}", true); }
    }

    void Import()
    {
        var open = new OpenFileDialog { Title = "Import profile", Filter = "Governor profile (*.json)|*.json" };
        if (open.ShowDialog() != true) return;
        string json;
        try { json = File.ReadAllText(open.FileName); }
        catch (Exception ex) { _main.Report($"The file can't be read: {ex.Message}", true); return; }
        Profile? imported = null;
        Mutate(c =>
        {
            imported = ConfigStore.Import(c, json);
            var starts = imported.OnEnable.Start.Concat(imported.OnDisable.Start).Select(s => s.Path).ToList();
            var kills = Validation.AllRules(imported).OfType<ProcessRule>().Where(r => r.Action == RuleAction.Terminate).Select(r => r.Exe).ToList();
            // The imported profile runs as administrator: shows what it opens and terminates before accepting.
            if ((starts.Count > 0 || kills.Count > 0) && !Dialog.Confirm("Import profile",
                    $"This profile{(starts.Count > 0 ? $" opens these programs with gamemode: {string.Join(", ", starts)}" : "")}" +
                    $"{(starts.Count > 0 && kills.Count > 0 ? " and" : "")}{(kills.Count > 0 ? $" ends these programs: {string.Join(", ", kills)}" : "")}. Import it?", "Import"))
                throw new OperationCanceledException("Import cancelled.");
        }, null);
        if (imported is not null && _config.Profiles.Any(p => p.Name == imported.Name)) _main.Report($"Profile \"{imported.Name}\" imported. Pick it in the profile menu to use it.");
    }

    // ---------- general ----------

    public IReadOnlyList<ColumnOption> ProcessColumnOptions => ProcessColumns.Select(k => new ColumnOption(k, !_config.General.HiddenProcessColumns.Contains(k),
        (key, visible) => Mutate(c => { c.General.HiddenProcessColumns.Remove(key); if (!visible) c.General.HiddenProcessColumns.Add(key); }))).ToList();

    public IReadOnlyList<ColumnOption> ThreadColumnOptions => ThreadColumns.Select(k => new ColumnOption(k, !_config.General.HiddenThreadColumns.Contains(k),
        (key, visible) => Mutate(c => { c.General.HiddenThreadColumns.Remove(key); if (!visible) c.General.HiddenThreadColumns.Add(key); }))).ToList();

    // ---------- automatic gamemode ----------

    public bool AutoGamemode
    {
        get => _config.AutoGamemode.Enabled;
        set { if (value != _config.AutoGamemode.Enabled) Mutate(c => c.AutoGamemode.Enabled = value, value ? "Automatic gamemode on." : "Automatic gamemode off."); }
    }

    public int AutoOffDelay
    {
        get => _config.AutoGamemode.OffDelaySeconds;
        set { if (value != _config.AutoGamemode.OffDelaySeconds) Mutate(c => c.AutoGamemode.OffDelaySeconds = Math.Clamp(value, Validation.MinOffDelay, Validation.MaxOffDelay)); }
    }

    /// <summary>Of the active profile: also open the On Enable/On Disable programs on an automatic switch.</summary>
    public bool AutoOpensPrograms
    {
        get => _config.Active.AutoOpensPrograms;
        set { if (value != _config.Active.AutoOpensPrograms) Mutate(c => c.Active.AutoOpensPrograms = value); }
    }

    public string GameListText
    {
        get
        {
            var builtIn = GameList.BuiltIn;
            return $"Built-in list: {builtIn.Count(g => !g.IsBlacklisted)} games; {builtIn.Count(g => g.IsBlacklisted)} programs are never treated as games (launchers, browsers, tools). "
                   + (_config.AutoGamemode.Games.Count == 0 ? "Right-click a process › Gamemode to change it." : "Your changes:");
        }
    }

    public sealed record GameRow(string Name, string Kind, ICommand RemoveCommand);

    public IReadOnlyList<GameRow> GameRows => _config.AutoGamemode.Games.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
        .Select(g => new GameRow(g.Name + ".exe", g.IsBlacklisted ? "never a game" : "game", new RelayCommand(() => SetGame(g.Name, null)))).ToList();

    /// <summary>
    /// Saves a game's own settings (replacing what it had); empty settings remove them. The list stays absent while no game has any.
    /// <paramref name="keepPanel"/>: the dialog's save keeps what only the toolbox's Games panel sets (GPU profile, vibrance, HDR, lighting).
    /// </summary>
    public bool SetGameSettings(PerGameSettings settings, bool keepPanel = false)
    {
        var key = GameList.Key(settings.Name);
        settings.Name = key;
        return Mutate(c =>
        {
            if (keepPanel) settings.KeepPanelSettings(c.AutoGamemode.SettingsFor(key));
            c.AutoGamemode.PerGame?.RemoveAll(g => GameList.Key(g.Name).Equals(key, StringComparison.OrdinalIgnoreCase));
            if (!settings.IsEmpty) (c.AutoGamemode.PerGame ??= new()).Add(settings);
            if (c.AutoGamemode.PerGame is { Count: 0 }) c.AutoGamemode.PerGame = null;
        }, settings.IsEmpty ? KosToolbox.Core.Text.Txt.GameSettingsRemoved(key + ".exe") : KosToolbox.Core.Text.Txt.GameSettingsSaved(key + ".exe"));
    }

    /// <summary>
    /// Changes the program in the list: true = is a game, false = never a game, null = back to what the built-in list says. Only stores
    /// what differs from the built-in list.
    /// </summary>
    public void SetGame(string processName, bool? isGame)
    {
        var key = GameList.Key(processName);
        var builtIn = GameList.BuiltIn.FirstOrDefault(g => g.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
        var label = key + ".exe";
        Mutate(c =>
        {
            c.AutoGamemode.Games.RemoveAll(g => GameList.Key(g.Name).Equals(key, StringComparison.OrdinalIgnoreCase));
            if (isGame is { } game && (builtIn is null || builtIn.IsBlacklisted == game))
                c.AutoGamemode.Games.Add(new GameEntry(key, builtIn?.DisplayName, !game));
        }, isGame switch
        {
            true => $"{label} turns gamemode on when it starts.",
            false => $"{label} is never treated as a game.",
            null => $"{label} follows the built-in list again.",
        });
    }
}
