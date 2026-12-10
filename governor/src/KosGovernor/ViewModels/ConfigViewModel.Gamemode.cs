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

    IEnumerable<RuleRow> StartRows(bool on)
    {
        var starts = Phase(_config.Active, on).Start;
        for (var i = 0; i < starts.Count; i++)
        {
            var index = i;
            var s = starts[i];
            yield return new RuleRow
            {
                Title = Txt.GcStartRow(Path.GetFileName(s.Path)), Summary = string.IsNullOrWhiteSpace(s.Arguments) ? s.Path : $"{s.Path}  {s.Arguments}",
                Indent = new Thickness(12, 0, 0, 0), Weight = FontWeights.SemiBold, IsStart = true,
                EditCommand = new RelayCommand(() => EditStart(on, index)),
                DeleteCommand = new RelayCommand(() => Delete(Txt.GcFromTheList(Path.GetFileName(s.Path)),c => Phase(c.Active, on).Start.RemoveAt(index))),
            };
        }
    }

    void AddStart(bool on)
    {
        var pick = new OpenFileDialog { Title = Txt.GcProgramToOpen, Filter = Txt.GcExeFilter };
        if (pick.ShowDialog() != true) return;
        var (ok, args) = Dialog.Prompt(Txt.GcArguments, Txt.GcArgumentsFor(Path.GetFileName(pick.FileName)), "", _ => null);
        if (!ok) return;
        var entry = new StartEntry { Path = pick.FileName, Arguments = args.Length == 0 ? null : args };
        Mutate(c => Phase(c.Active, on).Start.Add(entry), Txt.GcAdded(Path.GetFileName(entry.Path)));
    }

    void EditStart(bool on, int index)
    {
        var s = Phase(_config.Active, on).Start[index];
        var (ok, args) = Dialog.Prompt(Txt.GcArguments, Txt.GcArgumentsFor(Path.GetFileName(s.Path)), s.Arguments ?? "", _ => null);
        if (ok) Mutate(c => Phase(c.Active, on).Start[index].Arguments = args.Length == 0 ? null : args, Txt.GcSaved);
    }

    static string PressKeys => Txt.GcPressKeys;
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
        if (!bare) { _main.Report(Txt.GcUseModifier, true); return; }
        switch (_captureFor)
        {
            case "killswitch": Mutate(c => c.KillswitchHotkey = hk, Txt.GcKillswitchHotkeySaved); break;
            case "region": Mutate(c => c.Screenshots.RegionHotkey = hk, Txt.GcScreenshotKeySaved); break;
            case "full": Mutate(c => c.Screenshots.FullHotkey = hk, Txt.GcScreenshotKeySaved); break;
            case "replay-save": Mutate(c => c.Replay.SaveHotkey = hk, Txt.GcSaveClipKeySaved); break;
            case "replay-toggle": Mutate(c => c.Replay.ToggleHotkey = hk, Txt.GcReplayKeySaved); break;
            case "panel": Mutate(c => c.Panel.Hotkey = hk, Txt.GcPanelKeySaved); break;
            default: Mutate(c => c.Hotkey = hk, Txt.GcHotkeySaved); break;
        }
    }

    // ---------- masks ----------

    public sealed record MaskRow(string Name, string Cpus, ICommand EditCommand, ICommand DeleteCommand);

    public IReadOnlyList<MaskRow> MaskRows => _config.Masks.Select(m =>
    {
        var name = m.Name;
        return new MaskRow(name, m.Cpus, new RelayCommand(() => EditMask(name)),
            new RelayCommand(() => Delete(Txt.GcTheMask(name), c =>c.Masks.RemoveAll(x => x.Name == name))));
    }).ToList();

    void EditMask(string? name)
    {
        var existing = name is null ? null : _config.Masks.FirstOrDefault(m => m.Name == name);
        var initial = existing is null ? 0 : CpuSpec.ParseList(existing.Cpus, _main.Topology, out _) ?? 0;
        var (ok, mask, newName) = CpuDialog.Pick(existing is null ? Txt.GcNewMask : Txt.GcEditMask,initial, _config, name ?? "", askName: true);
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
        }, Txt.GcMaskSaved(newName));
    }

    // ---------- profiles ----------

    public void SwitchProfile(int index) => Mutate(c => c.ActiveProfile = index, null);

    public void NewProfile(bool copy)
    {
        var (ok, name) = Dialog.Prompt(copy ? Txt.GcDuplicateProfile : Txt.GcNewProfile, Txt.GcProfileNameAsk, copy ? Txt.GcProfileCopyName(ProfileName) : Txt.GcProfileNumber(_config.Profiles.Count + 1),
            n => NameProblem(n, null));
        if (!ok) return;
        Mutate(c =>
        {
            var p = copy ? Clone(c.Active) : new Profile();
            p.Name = name;
            c.Profiles.Add(p);
            c.ActiveProfile = c.Profiles.Count - 1;
        }, Txt.GcProfileCreated(name));
    }

    public void RenameProfile()
    {
        var current = ProfileName;
        var (ok, name) = Dialog.Prompt(Txt.GcRenameProfile, Txt.GcNewProfileNameAsk, current, n => NameProblem(n, current));
        if (ok && name != current) Mutate(c =>
        {
            foreach (var g in c.AutoGamemode.PerGame ?? []) if (string.Equals(g.Profile, current, StringComparison.OrdinalIgnoreCase)) g.Profile = name; // games that use it follow
            c.Active.Name = name;
        }, Txt.GcProfileRenamed);
    }

    public void DeleteProfile()
    {
        if (_config.Profiles.Count == 1) { _main.Report(Txt.GcOnlyProfile, true); return; }
        if (!Dialog.Confirm(Txt.GcDeleteProfile, Txt.GcDeleteProfileAsk(ProfileName), Txt.GcDelete)) return;
        Mutate(c =>
        {
            var name = c.Active.Name;
            foreach (var g in c.AutoGamemode.PerGame ?? []) if (string.Equals(g.Profile, name, StringComparison.OrdinalIgnoreCase)) g.Profile = null; // those games use the active one
            c.AutoGamemode.PerGame?.RemoveAll(g => g.IsEmpty);
            if (c.AutoGamemode.PerGame is { Count: 0 }) c.AutoGamemode.PerGame = null;
            c.Profiles.RemoveAt(c.ActiveProfile);
            c.ActiveProfile = 0;
        }, Txt.GcProfileDeleted);
    }

    string? NameProblem(string name, string? current) =>
        name.Length is 0 or > 60 ? Txt.GcNameLength
        : _config.Profiles.Any(p => p.Name != current && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ? Txt.GcProfileExists : null;

    void Export()
    {
        var save = new SaveFileDialog { Title = Txt.GcExportProfile, FileName = $"{ProfileName}.json", Filter = Txt.GcProfileFilter };
        if (save.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(save.FileName, ConfigStore.Export(_config, _config.Active));
            _main.Report(Txt.GcProfileExported(save.FileName));
        }
        catch (Exception ex) { _main.Report(Txt.GcExportFailed(ex.Message), true); }
    }

    void Import()
    {
        var open = new OpenFileDialog { Title = Txt.GcImportProfile, Filter = Txt.GcProfileFilter };
        if (open.ShowDialog() != true) return;
        string json;
        try { json = File.ReadAllText(open.FileName); }
        catch (Exception ex) { _main.Report(Txt.GcFileUnreadable(ex.Message), true); return; }
        Profile? imported = null;
        Mutate(c =>
        {
            imported = ConfigStore.Import(c, json);
            var starts = imported.OnEnable.Start.Concat(imported.OnDisable.Start).Select(s => s.Path).ToList();
            var kills = Validation.AllRules(imported).OfType<ProcessRule>().Where(r => r.Action == RuleAction.Terminate).Select(r => r.Exe).ToList();
            // The imported profile runs as administrator: shows what it opens and terminates before accepting.
            if ((starts.Count > 0 || kills.Count > 0) && !Dialog.Confirm(Txt.GcImportProfile,
                    Txt.GcImportAsk(starts.Count > 0 ? string.Join(", ", starts) : null, kills.Count > 0 ? string.Join(", ", kills) : null), Txt.GcImport))
                throw new OperationCanceledException(Txt.GcImportCancelled);
        }, null);
        if (imported is not null && _config.Profiles.Any(p => p.Name == imported.Name)) _main.Report(Txt.GcProfileImported(imported.Name));
    }

    // ---------- general ----------

    public IReadOnlyList<ColumnOption> ProcessColumnOptions => ProcessColumns.Select(k => new ColumnOption(k, !_config.General.HiddenProcessColumns.Contains(k),
        (key, visible) => Mutate(c => { c.General.HiddenProcessColumns.Remove(key); if (!visible) c.General.HiddenProcessColumns.Add(key); }), ColumnLabel(k))).ToList();

    public IReadOnlyList<ColumnOption> ThreadColumnOptions => ThreadColumns.Select(k => new ColumnOption(k, !_config.General.HiddenThreadColumns.Contains(k),
        (key, visible) => Mutate(c => { c.General.HiddenThreadColumns.Remove(key); if (!visible) c.General.HiddenThreadColumns.Add(key); }), ColumnLabel(k))).ToList();

    // ---------- automatic gamemode ----------

    public bool AutoGamemode
    {
        get => _config.AutoGamemode.Enabled;
        set { if (value != _config.AutoGamemode.Enabled) Mutate(c => c.AutoGamemode.Enabled = value, Txt.GcAutoGamemode(value)); }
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
            return Txt.GcGameListText(builtIn.Count(g => !g.IsBlacklisted), builtIn.Count(g => g.IsBlacklisted), _config.AutoGamemode.Games.Count != 0);
        }
    }

    public sealed record GameRow(string Name, string Kind, ICommand RemoveCommand);

    public IReadOnlyList<GameRow> GameRows => _config.AutoGamemode.Games.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
        .Select(g => new GameRow(g.Name + ".exe", g.IsBlacklisted ? Txt.GcKindNever : Txt.GcKindGame,new RelayCommand(() => SetGame(g.Name, null)))).ToList();

    /// <summary>The Governor profile a game uses when it turns gamemode on (null = the active one); its other settings (KOS Toolbox › Games) stay.</summary>
    public bool SetGameProfile(string program, string? profile)
    {
        var key = GameList.Key(program);
        return Mutate(c => c.AutoGamemode.SetProfile(key, profile), KosToolbox.Core.Text.Txt.GameProfileSet(key + ".exe", profile ?? KosToolbox.Core.Text.Txt.GameActiveProfile));
    }

    /// <summary>Saves a game's own settings (replacing what it had); empty settings remove them. The list stays absent while no game has any.</summary>
    public bool SetGameSettings(PerGameSettings settings)
    {
        var key = GameList.Key(settings.Name);
        settings.Name = key;
        return Mutate(c =>
        {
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
            true => Txt.GcGameOn(label),
            false => Txt.GcGameNever(label),
            null => Txt.GcGameBuiltIn(label),
        });
    }
}
