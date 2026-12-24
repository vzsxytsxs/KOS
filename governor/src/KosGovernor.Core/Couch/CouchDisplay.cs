using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using KosToolbox.Core.Gpu;

namespace KosGovernor.Core;

/// <summary>The screens as the couch's Display block reads and changes them; the real ones are Windows' (tests replace them).</summary>
public interface ICouchScreens
{
    /// <summary>The screens connected, on or off.</summary>
    int Connected();
    /// <summary>The screens that are on, as Windows has them now.</summary>
    DisplayLayout Layout();
    /// <summary>The main screen's HDR; null when it has none.</summary>
    bool? Hdr();
    void SetHdr(bool on);
    /// <summary>One: the main screen alone (the couch's own).</summary>
    void Set(DisplayWhere where);
    void Restore(DisplayLayout layout);
    /// <summary>Every screen that can be used, on or off, by the key that finds it again (<see cref="CouchTvChoice.ScreenKey"/>).</summary>
    IReadOnlyList<(string Key, string Name, bool On)> Screens();
    /// <summary>The key of the one screen that is on; null when more are (or none).</summary>
    string? Alone();
    /// <summary>The picture on that screen alone, turning it on first when it is off.</summary>
    void OnlyOn(string key);
}

/// <summary>The default sound output, as TV mode switches it (the engine's own audio, the phone API's; tests replace it).</summary>
public interface ICouchSound
{
    /// <summary>The default output's id; null when Windows doesn't say.</summary>
    string? Default();
    /// <summary>Null when done, else why not.</summary>
    string? Set(string id);
}

/// <summary>The screens as they were before a switch of where the picture is shown (journal). TV mode keeps more: the sound output
/// and HDR from before, and what it set (<see cref="CouchDisplay.TvOff"/> puts back only what is still as it left it).</summary>
public sealed class CouchDisplayState
{
    public DisplayWhere Where { get; set; }
    public byte[] Paths { get; set; } = [];
    public byte[] Modes { get; set; } = [];
    public bool Tv { get; set; }
    /// <summary>The TV's key, when TV mode changed the screens (empty: they were that way already).</summary>
    public string TvScreen { get; set; } = "";
    /// <summary>The output before and the one TV mode set (null: it set none).</summary>
    public string? OutputBefore { get; set; }
    public string? OutputSet { get; set; }
    /// <summary>HDR before and as TV mode set it: -1 not changed.</summary>
    public int HdrBefore { get; set; } = -1;
    public int HdrSet { get; set; } = -1;
    /// <summary>TV mode put the picture on the TV alone (it wasn't so already).</summary>
    public bool ScreensSet { get; set; }
}

/// <summary>
/// The couch's Display block: where the picture is shown (the couch's own screen alone, every screen its own picture, the same on
/// all) and the main screen's HDR. A switch of where can leave the person with no picture in front of them, so it is never final by
/// itself: the screens as they were are saved first (couch-display.json) and, unless <see cref="Keep"/> comes within
/// <see cref="ReturnMs"/>, they are put back (<see cref="Tick"/>). They are put back too when the couch is left or its app ends
/// (<see cref="Back"/>), and at the next start of an engine that stopped meanwhile (<see cref="RecoverAtStart"/>). On the couch's thread.
/// </summary>
public sealed class CouchDisplay(ICouchScreens? screens = null, string? statePath = null)
{
    public const int ReturnMs = 15_000;

    readonly ICouchScreens _screens = screens ?? new WindowsScreens();
    string StatePath => statePath ?? Path.Combine(ConfigStore.Directory, "couch-display.json");
    CouchDisplayState? _before;
    long _until;

    /// <summary>A switch waits for its answer.</summary>
    public bool Pending => _before is not null;

    /// <summary>Whole seconds until the screens go back, 15 down to 1; 0 when no switch waits.</summary>
    public int SecondsLeft(long nowMs) => _before is null ? 0 : (int)Math.Clamp((_until - nowMs + 999) / 1000, 1, ReturnMs / 1000);

    /// <summary>The app's line: where (0 one screen, 1 each its own, 2 the same on all), the screens connected, HDR (-1 none, 0 off, 1 on).</summary>
    public string Line()
    {
        try { return Line(DisplaySettings.Where(_screens.Layout()), _screens.Connected(), _screens.Hdr()); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { return Line(DisplayWhere.One, 1, null); } // Windows doesn't say: nothing to choose
    }

    public static string Line(DisplayWhere where, int connected, bool? hdr) =>
        $"display\t{((int)where).ToString(CultureInfo.InvariantCulture)}\t{Math.Clamp(connected, 1, 99).ToString(CultureInfo.InvariantCulture)}\t{(hdr is null ? -1 : hdr == true ? 1 : 0).ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Switches where the picture is shown and starts the count. False: nothing was done (a switch still waits for its answer, one
    /// screen is connected, it is shown that way already, or Windows refused).
    /// </summary>
    public bool Switch(DisplayWhere where, long nowMs)
    {
        if (Pending || _tv is not null) return false; // in TV mode the screens are TV mode's until it is left
        try
        {
            if (_screens.Connected() < 2) return false;
            var now = _screens.Layout();
            var before = new CouchDisplayState { Where = DisplaySettings.Where(now), Paths = now.Paths, Modes = now.Modes };
            if (before.Where == where) return false;
            Save(before); // first: an engine that stops during the switch still puts the screens back
            try { _screens.Set(where); }
            catch { Delete(); throw; }
            (_before, _until) = (before, nowMs + ReturnMs);
            Log.Info($"Couch mode: the picture is shown {Name(where)} (it was {Name(before.Where)}); back in {ReturnMs / 1000} s unless it is kept.");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couch mode: where the picture is shown wasn't changed: {ex.Message}");
            return false;
        }
    }

    /// <summary>True when the time ran out and the screens were put back just now.</summary>
    public bool Tick(long nowMs)
    {
        if (_before is null || nowMs < _until) return false;
        Back();
        return true;
    }

    int _told;

    /// <summary>
    /// What to tell the app now, null when nothing new: the seconds left when they changed (`note display 0` ends the notice), and,
    /// when the time ran out, that the screens went back (<see cref="Tick"/> is done here).
    /// </summary>
    public string? Tell(long nowMs)
    {
        var back = Tick(nowMs);
        var left = SecondsLeft(nowMs);
        if (left == _told) return null;
        _told = left;
        return back ? "note\tdisplay\t0\ndone\tdisplay-back" : $"note\tdisplay\t{left.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>The person keeps the picture where it is now. TV mode's journal stays: leaving TV mode puts things back from it.</summary>
    public void Keep()
    {
        if (_before is not { } before) return;
        _before = null;
        if (before.Tv) { _tv = before; Log.Info("Couch mode: TV mode was kept."); return; }
        Delete();
        Log.Info("Couch mode: where the picture is shown was kept.");
    }

    /// <summary>The screens as they were before the switch that waits; nothing when none does. Returns what TV mode couldn't put back.</summary>
    public IReadOnlyList<string> Back()
    {
        if (_before is not { } before) return [];
        _before = null;
        if (before.Tv) return PutBackTv(before);
        PutBack(before);
        return [];
    }

    // ---------- TV mode ----------
    /// <summary>The ICouchSound TV mode switches outputs with; none: TV mode leaves the sound alone.</summary>
    public ICouchSound? Sound { get; set; }

    CouchDisplayState? _tv;

    /// <summary>TV mode is on: kept, or waiting for its answer.</summary>
    public bool TvOn => _tv is not null || _before?.Tv == true;

    /// <summary>The screens that can be the TV, by key, with their names; empty when Windows doesn't say.</summary>
    public IReadOnlyList<(string Key, string Name, bool On)> Screens()
    {
        try { return _screens.Screens(); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { Log.Warn($"Couch mode: the screens couldn't be listed: {ex.Message}"); return []; }
    }

    /// <summary>
    /// TV mode: the picture on the TV alone, the sound to its output, HDR as chosen, each only when it isn't so already. What was
    /// there before is saved first (the journal) and, like a switch of where, it all goes back unless kept within
    /// <see cref="ReturnMs"/>. False: nothing was done (a switch waits, TV mode is on, no TV is chosen, or Windows refused).
    /// </summary>
    public bool TvSwitch(CouchTvChoice choice, long nowMs)
    {
        if (Pending || _tv is not null || !choice.Configured) return false;
        try
        {
            var now = _screens.Layout();
            var state = new CouchDisplayState { Where = DisplaySettings.Where(now), Paths = now.Paths, Modes = now.Modes, Tv = true, TvScreen = choice.Screen };
            var moveScreens = _screens.Alone() != choice.Screen;
            if (choice.Output is { } output && Sound?.Default() is { } was && was != output) (state.OutputBefore, state.OutputSet) = (was, output);
            Save(state); // first: an engine that stops halfway still puts things back
            try
            {
                if (moveScreens) { _screens.OnlyOn(choice.Screen); state.ScreensSet = true; }
                if (state.OutputSet is { } set && Sound!.Set(set) is { } why)
                {
                    Log.Warn($"Couch mode: TV mode's sound output wasn't set ({why}).");
                    state.OutputSet = null;
                }
                if (choice.Hdr >= 0 && _screens.Hdr() is { } hdr && hdr != (choice.Hdr == 1))
                {
                    _screens.SetHdr(choice.Hdr == 1);
                    (state.HdrBefore, state.HdrSet) = (hdr ? 1 : 0, choice.Hdr);
                }
                Save(state);
            }
            catch
            {
                PutBackTv(state);
                throw;
            }
            (_before, _until) = (state, nowMs + ReturnMs);
            Log.Info($"Couch mode: TV mode on (screens {(state.ScreensSet ? "switched" : "as they were")}, sound {(state.OutputSet is null ? "as it was" : "switched")}, HDR {(state.HdrSet < 0 ? "as it was" : state.HdrSet == 1 ? "on" : "off")}); back in {ReturnMs / 1000} s unless it is kept.");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couch mode: TV mode wasn't turned on: {ex.Message}");
            return false;
        }
    }

    /// <summary>Leaves TV mode (turned off, or couch mode left): what it changed goes back, read back. Returns what didn't: "screen",
    /// "sound", "hdr" (changed by someone else meanwhile, or Windows refused). Nothing when TV mode isn't on.</summary>
    public IReadOnlyList<string> TvOff()
    {
        if (_before?.Tv == true) return Back();
        if (_tv is not { } tv) return [];
        _tv = null;
        return PutBackTv(tv);
    }

    /// <summary>Puts back only what is still as TV mode left it: HDR while the TV is the screen on and HDR as set, then the output
    /// while it is the one set, then the screens while the TV is alone. Each is read back.</summary>
    List<string> PutBackTv(CouchDisplayState s)
    {
        var missed = new List<string>();
        string? alone = null;
        try { alone = _screens.Alone(); } catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { } // the screens can't be read: taken as "not the TV alone", so nothing of them is put back and each is named
        var onTv = alone == s.TvScreen;
        Step("hdr", s.HdrSet >= 0, () =>
        {
            if (!onTv || _screens.Hdr() != (s.HdrSet == 1)) return false;
            _screens.SetHdr(s.HdrBefore == 1);
            return _screens.Hdr() == (s.HdrBefore == 1);
        });
        Step("sound", s.OutputSet is not null, () => Sound is { } sound && sound.Default() == s.OutputSet && sound.Set(s.OutputBefore!) is null && sound.Default() == s.OutputBefore);
        Step("screen", s.ScreensSet, () =>
        {
            if (!onTv) return false;
            try { _screens.Restore(new DisplayLayout(s.Paths, s.Modes)); }
            catch (InvalidOperationException) { _screens.Set(s.Where); } // after a restart Windows numbers the adapters anew
            return DisplaySettings.Where(_screens.Layout()) == s.Where;
        });
        Delete();
        Log.Info(missed.Count == 0 ? "Couch mode: TV mode off, everything as it was." : $"Couch mode: TV mode off; not put back (changed meanwhile, or refused): {string.Join(", ", missed)}.");
        return missed;

        void Step(string what, bool changed, Func<bool> putBack)
        {
            if (!changed) return;
            try { if (putBack()) return; }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { Log.Warn($"Couch mode: TV mode's {what} wasn't put back: {ex.Message}"); }
            missed.Add(what);
        }
    }

    void PutBack(CouchDisplayState before)
    {
        try
        {
            try { _screens.Restore(new DisplayLayout(before.Paths, before.Modes)); }
            catch (InvalidOperationException ex)
            {
                // Windows refuses the screens as saved (after a restart it numbers the adapters anew): the same kind of layout, at least
                Log.Warn($"Couch mode: the screens as they were weren't taken ({ex.Message}); asking Windows for {Name(before.Where)}.");
                _screens.Set(before.Where);
            }
            Log.Info($"Couch mode: the picture is shown {Name(before.Where)} again, as before.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { Log.Error("Couch mode: the screens couldn't be put back as they were", ex); }
        Delete();
    }

    /// <summary>Engine start: a switch the engine didn't see answered is put back now.</summary>
    public void RecoverAtStart()
    {
        try
        {
            if (Load() is not { } left) return;
            Log.Info("Couch mode: a switch of where the picture is shown wasn't answered before the engine closed: putting the screens back.");
            if (left.Tv) PutBackTv(left);
            else PutBack(left);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Log.Error("Couch mode: putting the screens back failed", ex); }
    }

    /// <summary>The main screen's HDR on or off; false when it has none or Windows refused.</summary>
    public bool SetHdr(bool on)
    {
        try
        {
            if (_screens.Hdr() is null) return false;
            _screens.SetHdr(on);
            Log.Info($"Couch mode: HDR {(on ? "on" : "off")}.");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            Log.Warn($"Couch mode: HDR wasn't turned {(on ? "on" : "off")}: {ex.Message}");
            return false;
        }
    }

    static string Name(DisplayWhere where) => where switch { DisplayWhere.One => "on one screen", DisplayWhere.Extend => "on every screen, each its own", _ => "the same on every screen" };

    CouchDisplayState? Load()
    {
        try
        {
            if (!File.Exists(StatePath) || (statePath is null && (ConfigStore.FolderProblem() ?? ConfigStore.OwnerProblem(StatePath)) is not null)) return null;
            return JsonSerializer.Deserialize(File.ReadAllText(StatePath), GovernorJson.Default.CouchDisplayState);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Log.Warn($"Couch mode: {StatePath} can't be read ({ex.Message})."); return null; }
    }

    void Save(CouchDisplayState s)
    {
        if (statePath is null) ConfigStore.PrepareDirectory();
        File.Delete(StatePath + ".tmp"); // an old .tmp could be a hard link to another file
        File.WriteAllText(StatePath + ".tmp", JsonSerializer.Serialize(s, GovernorJson.Default.CouchDisplayState));
        File.Move(StatePath + ".tmp", StatePath, overwrite: true);
    }

    void Delete()
    {
        try { File.Delete(StatePath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"Couch mode: {StatePath} wasn't deleted ({ex.Message})."); }
    }

    /// <summary>Windows' screens. The main one is the couch's: its window is always put there (KosCouch.cpp, Refresh).</summary>
    sealed class WindowsScreens : ICouchScreens
    {
        public int Connected() => DisplaySettings.Connected();

        public DisplayLayout Layout() => DisplaySettings.Layout();

        static DisplayTarget Target()
        {
            var gdi = WindowsDisplays.List().FirstOrDefault(d => d.Primary)?.GdiName ?? throw new InvalidOperationException("Windows names no main screen.");
            return DisplaySettings.Targets().FirstOrDefault(t => t.GdiName.Equals(gdi, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("The main screen isn't on.");
        }

        public bool? Hdr() => DisplaySettings.ReadHdr(Target()) is { Supported: true } h ? h.Enabled : null;

        public void SetHdr(bool on) => DisplaySettings.SetHdr(Target(), on);

        public void Set(DisplayWhere where) => DisplaySettings.SetWhere(where, Target());

        public void Restore(DisplayLayout layout) => DisplaySettings.Restore(layout);

        public IReadOnlyList<(string Key, string Name, bool On)> Screens() =>
            [.. DisplaySettings.Screens().Select(s => (CouchTvChoice.ScreenKey(s.Product, s.Name), s.Name, s.On))];

        public string? Alone() => DisplaySettings.Targets() is [var one] ? CouchTvChoice.ScreenKey(one.Product, one.Name) : null;

        public void OnlyOn(string key)
        {
            DisplayTarget? Find() => DisplaySettings.Targets().FirstOrDefault(t => CouchTvChoice.ScreenKey(t.Product, t.Name) == key);
            var tv = Find();
            if (tv is null)
            {
                // shortcut: an off screen is turned on through Windows' last extended layout (Win+P's), which has every screen Windows
                // remembers; a screen it never extended to stays off. Upgrade: build its path from QDC_ALL_PATHS.
                DisplaySettings.SetWhere(DisplayWhere.Extend, DisplaySettings.Targets()[0]);
                tv = Find() ?? throw new InvalidOperationException("The TV didn't turn on.");
            }
            DisplaySettings.SetWhere(DisplayWhere.One, tv);
        }
    }
}
