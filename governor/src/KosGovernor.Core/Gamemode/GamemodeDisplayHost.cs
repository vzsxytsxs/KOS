using System.Text.Json;
using KosToolbox.Core.Gpu;

namespace KosGovernor.Core;

/// <summary>What a game's vibrance and HDR changed on the main screen: the value before, and the one gamemode wrote (journal).</summary>
public sealed class GamemodeDisplayState
{
    public string GdiName { get; set; } = "";
    public int? VibranceBefore { get; set; }
    public int? VibranceAfter { get; set; }
    public bool? HdrBefore { get; set; }
    public bool? HdrAfter { get; set; }
    /// <summary>Every game's resolution and refresh rate, set as a temporary mode (Windows' saved mode is what comes back).</summary>
    public DisplayModeSetting? ModeAfter { get; set; }
}

/// <summary>The screen's side of what a game turns on (its digital vibrance and HDR), through the reads and writes the toolbox's Display page uses.</summary>
public interface IDisplayControl
{
    /// <summary>The main screen's GDI name; null when there is none.</summary>
    string? Primary();
    /// <summary>Vibrance now and the driver's range; null where the driver has none (not NVIDIA).</summary>
    (int Current, int Min, int Max)? Vibrance(string gdi);
    void SetVibrance(string gdi, int level);
    /// <summary>HDR now; null when the screen can't do it.</summary>
    bool? Hdr(string gdi);
    void SetHdr(string gdi, bool on);
    /// <summary>The screen's mode now; null when it can't be read.</summary>
    DisplayModeSetting? Mode(string gdi);
    /// <summary>A temporary mode (not saved); <see cref="ResetMode"/> goes back to Windows' saved one.</summary>
    void SetMode(string gdi, DisplayModeSetting mode);
    void ResetMode(string gdi);
}

/// <summary>
/// The screen in gamemode: Every game's vibrance, HDR and resolution (config.json EveryGame), with the game's own vibrance and HDR on top when
/// a game turned gamemode on (its own resolution is a rule of the game's program, so Every game's is left out then). Written when gamemode
/// turns on, after the value from before is saved in gamemode-display.json; gamemode off puts each back only where the screen still has what
/// gamemode wrote (a change made meanwhile stays). A state left by an engine that didn't end gamemode is put back at the next start. Runs on
/// the engine thread.
/// </summary>
public sealed class GamemodeDisplayHost(IDisplayControl? control = null, string? statePath = null)
{
    readonly IDisplayControl _display = control ?? new WindowsDisplay();
    string StatePath => statePath ?? Path.Combine(ConfigStore.Directory, "gamemode-display.json");

    public void Switch(bool on, PerGameSettings? game, EveryGameSettings? every = null)
    {
        try
        {
            if (!on) TurnOff();
            else
            {
                // the game's own wins; its own resolution is its program's rule, so Every game's isn't set under it
                var (vibrance, hdr) = (game?.Vibrance ?? every?.Vibrance, game?.Hdr ?? every?.Hdr);
                var mode = game?.DisplayMode is null ? every?.DisplayMode : null;
                if (vibrance is not null || hdr is not null || mode is not null) TurnOn(game?.Name ?? "Every game", vibrance, hdr, mode);
            }
        }
        catch (Exception ex) { Log.Error($"Gamemode: the screen's vibrance/HDR/resolution ({(on ? "on" : "off")}) failed", ex); }
    }

    void TurnOn(string who, int? vibrance, bool? hdr, DisplayModeSetting? mode)
    {
        if (Load() is not null) TurnOff(); // a state not put back yet: back first, so "before" is never gamemode's own value
        if (_display.Primary() is not { } gdi) return;
        var state = new GamemodeDisplayState { GdiName = gdi };
        if (vibrance is { } pct)
        {
            if (_display.Vibrance(gdi) is { } v)
            {
                state.VibranceBefore = v.Current;
                state.VibranceAfter = Level(pct, v.Min, v.Max);
            }
            else Log.Warn($"Gamemode: {who}'s vibrance skipped: the driver of {gdi} has no digital vibrance (NVIDIA only).");
        }
        if (hdr is { } wantHdr)
        {
            if (_display.Hdr(gdi) is { } now) { state.HdrBefore = now; state.HdrAfter = wantHdr; }
            else Log.Warn($"Gamemode: {who}'s HDR skipped: {gdi} can't do HDR.");
        }
        var modeNow = mode is null ? null : _display.Mode(gdi);
        if (mode is not null && modeNow is not null && !Same(modeNow, mode)) state.ModeAfter = mode;
        if (state.VibranceAfter is null && state.HdrAfter is null && state.ModeAfter is null) return;
        Save(state); // saved first: a crash while writing still puts back
        if (state.VibranceAfter is { } level && level != state.VibranceBefore) _display.SetVibrance(gdi, level);
        if (state.HdrAfter is { } on && on != state.HdrBefore) _display.SetHdr(gdi, on);
        if (state.ModeAfter is { } m)
            try
            {
                _display.SetMode(gdi, m);
                // what the screen has now, not what was asked: a driver sets 60 Hz as 59 (59.94), and gamemode off compares with this
                if (_display.Mode(gdi) is { } set) { state.ModeAfter = set; Save(state); }
            }
            catch (InvalidOperationException ex) { Log.Warn($"Gamemode: {who}'s screen mode {m} wasn't applied: {ex.Message}"); state.ModeAfter = null; Save(state); }
        Log.Info($"Gamemode: {who} on {gdi}: vibrance {state.VibranceBefore}→{state.VibranceAfter?.ToString() ?? "unchanged"}, HDR {state.HdrBefore}→{state.HdrAfter?.ToString() ?? "unchanged"}, mode {modeNow}→{state.ModeAfter?.ToString() ?? "unchanged"}.");
    }

    /// <summary>The screen has the mode (a mode without a rate matches any rate).</summary>
    static bool Same(DisplayModeSetting now, DisplayModeSetting want) =>
        now.Width == want.Width && now.Height == want.Height && (want.RefreshHz is null || now.RefreshHz == want.RefreshHz);

    /// <summary>The driver's level for <paramref name="percent"/> of its range.</summary>
    internal static int Level(int percent, int min, int max) => min + (int)Math.Round((max - min) * Math.Clamp(percent, 0, 100) / 100.0);

    void TurnOff()
    {
        if (Load() is not { } s) return;
        if (s.VibranceAfter is { } after && s.VibranceBefore is { } before)
        {
            if (_display.Vibrance(s.GdiName)?.Current is var now && now == after) { if (before != after) _display.SetVibrance(s.GdiName, before); }
            else Log.Info($"Gamemode: vibrance of {s.GdiName} left as it is ({now}): it was changed during gamemode.");
        }
        if (s.HdrAfter is { } hdrAfter && s.HdrBefore is { } hdrBefore)
        {
            if (_display.Hdr(s.GdiName) is var now && now == hdrAfter) { if (hdrBefore != hdrAfter) _display.SetHdr(s.GdiName, hdrBefore); }
            else Log.Info($"Gamemode: HDR of {s.GdiName} left as it is: it was changed during gamemode.");
        }
        if (s.ModeAfter is { } modeAfter)
        {
            if (_display.Mode(s.GdiName) is { } now && Same(now, modeAfter)) _display.ResetMode(s.GdiName);
            else Log.Info($"Gamemode: the screen mode of {s.GdiName} left as it is: it was changed during gamemode.");
        }
        Delete();
    }

    /// <summary>Engine start: what a gamemode the engine didn't end changed is put back now.</summary>
    public void RecoverAtStart()
    {
        try { if (Load() is not null) { Log.Info("The last gamemode didn't end before the engine closed: putting the game's vibrance/HDR back."); TurnOff(); } }
        catch (Exception ex) { Log.Error("Putting the game's vibrance/HDR back failed", ex); }
    }

    GamemodeDisplayState? Load()
    {
        try
        {
            if (!File.Exists(StatePath) || (statePath is null && (ConfigStore.FolderProblem() ?? ConfigStore.OwnerProblem(StatePath)) is not null)) return null;
            return JsonSerializer.Deserialize(File.ReadAllText(StatePath), GovernorJson.Default.GamemodeDisplayState);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Log.Warn($"Gamemode: {StatePath} can't be read ({ex.Message})."); return null; }
    }

    void Save(GamemodeDisplayState s)
    {
        if (statePath is null) ConfigStore.PrepareDirectory();
        File.Delete(StatePath + ".tmp"); // an old .tmp could be a hard link to another file
        File.WriteAllText(StatePath + ".tmp", JsonSerializer.Serialize(s, GovernorJson.Default.GamemodeDisplayState));
        File.Move(StatePath + ".tmp", StatePath, overwrite: true);
    }

    void Delete()
    {
        try { File.Delete(StatePath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Gamemode: {StatePath} wasn't deleted ({ex.Message})."); }
    }

    /// <summary>The real screen: the primary display (Windows), vibrance through NVAPI, HDR through Windows' advanced color.</summary>
    internal sealed class WindowsDisplay : IDisplayControl
    {
        public string? Primary() => WindowsDisplays.List().FirstOrDefault(d => d.Primary)?.GdiName;

        public (int Current, int Min, int Max)? Vibrance(string gdi)
        {
            try { var v = DisplaySettings.ReadVibrance(gdi); return (v.Current, v.Min, v.Max); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return null; } // no NVIDIA driver on this screen
        }

        public void SetVibrance(string gdi, int level) => DisplaySettings.SetVibrance(gdi, level);

        static DisplayTarget? Target(string gdi) => DisplaySettings.Targets().FirstOrDefault(t => t.GdiName.Equals(gdi, StringComparison.OrdinalIgnoreCase));

        public bool? Hdr(string gdi) => Target(gdi) is { } t && DisplaySettings.ReadHdr(t) is { Supported: true } h ? h.Enabled : null;

        public void SetHdr(string gdi, bool on)
        {
            if (Target(gdi) is { } t) DisplaySettings.SetHdr(t, on);
        }

        public DisplayModeSetting? Mode(string gdi) =>
            WindowsDisplays.List().FirstOrDefault(d => d.GdiName.Equals(gdi, StringComparison.OrdinalIgnoreCase)) is { } d ? new() { Width = d.Width, Height = d.Height, RefreshHz = d.Hz } : null;

        public void SetMode(string gdi, DisplayModeSetting mode) => WindowsDisplays.SetTemporaryMode(gdi, mode.Width, mode.Height, mode.RefreshHz);

        public void ResetMode(string gdi) => WindowsDisplays.ResetTemporaryMode(gdi);
    }
}
