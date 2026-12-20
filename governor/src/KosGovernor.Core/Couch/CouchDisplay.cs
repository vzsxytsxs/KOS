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
}

/// <summary>The screens as they were before a switch of where the picture is shown (journal).</summary>
public sealed class CouchDisplayState
{
    public DisplayWhere Where { get; set; }
    public byte[] Paths { get; set; } = [];
    public byte[] Modes { get; set; } = [];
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
        if (Pending) return false;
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

    /// <summary>The person keeps the picture where it is now.</summary>
    public void Keep()
    {
        if (_before is null) return;
        _before = null;
        Delete();
        Log.Info("Couch mode: where the picture is shown was kept.");
    }

    /// <summary>The screens as they were before the switch that waits; nothing when none does.</summary>
    public void Back()
    {
        if (_before is not { } before) return;
        _before = null;
        PutBack(before);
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
            PutBack(left);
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
    }
}
