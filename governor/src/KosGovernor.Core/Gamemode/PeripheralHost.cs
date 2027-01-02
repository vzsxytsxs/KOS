using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.AttackShark;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Razer;
using KosToolbox.Core.Peripherals.Royuan;

namespace KosGovernor.Core;

/// <summary>
/// Mouse settings for gamemode (gamemode-peripheral.json, chosen on the toolbox's Peripherals page), modelled on
/// <see cref="GamemodeGpuHost"/>. Gamemode on: reads what each listed device has, saves it, then writes the live DPI, polling rate, light
/// brightness (0 turns a mouse logo or a dock ring off) and light effect. Gamemode off: writes the saved values back. Mice and the dock:
/// volatile settings only, never onboard flash. A keyboard that stores every write (<see cref="PeripheralDriver.StoredOnly"/>, the R82HE)
/// gets its polling rate, lighting and rapid trigger written to flash, its whole lighting and switch columns saved first and written back
/// as they were. Only what differs is written; every write is read back by the driver.
/// </summary>
internal sealed class GamemodePeripheralHost(
    Func<List<PeripheralDriver>>? drivers = null, Func<GamemodePeripheral?>? load = null, Func<GamemodePeripheralState?>? loadState = null,
    Action<GamemodePeripheralState?>? saveState = null, Action<GamemodePeripheral>? saveConfig = null)
{
    // The devices and the two files; the tests give fakes (no HID device, no admin folder).
    readonly Func<List<PeripheralDriver>> _drivers = drivers ?? Drivers;
    readonly Func<GamemodePeripheral?> _load = load ?? GamemodePeripheral.Load;
    readonly Func<GamemodePeripheralState?> _loadState = loadState ?? GamemodePeripheral.LoadState;
    readonly Action<GamemodePeripheralState?> _saveState = saveState ?? GamemodePeripheral.SaveState;
    readonly Action<GamemodePeripheral> _saveConfig = saveConfig ?? (c => c.Save());

    // Warnings the user must see (the engine's notice): a device whose settings from before gamemode can't all go back. One each per
    // engine run (the log has every time); held until the tray is up, since the engine's start recovery runs before it.
    static readonly object WarnLock = new();
    static readonly HashSet<string> Warned = new();
    static readonly List<(string Title, string Text)> Pending = new();
    static Action<string, string>? _warn;

    /// <summary>Where warnings go from now on (the tray, once it is up); the ones held until then go there first.</summary>
    public static void ShowWarnings(Action<string, string>? warn)
    {
        List<(string Title, string Text)> held;
        lock (WarnLock) { _warn = warn; held = warn is null ? [] : [.. Pending]; if (warn is not null) Pending.Clear(); }
        foreach (var (title, text) in held) warn!(title, text);
    }

    /// <summary>Tests: a new engine run (nothing warned yet, nothing held, no tray).</summary>
    internal static void ResetWarnings() { lock (WarnLock) { Warned.Clear(); Pending.Clear(); _warn = null; } }

    static void WarnOnce(string device, string text)
    {
        Log.Warn($"Gamemode peripherals: {device}: {text}");
        Action<string, string>? warn;
        lock (WarnLock)
        {
            if (!Warned.Add(device + text)) return;
            warn = _warn;
            if (warn is null) { Pending.Add(($"Gamemode: {device}", text)); return; }
        }
        warn($"Gamemode: {device}", text);
    }

    /// <param name="game">The settings of the game that turned gamemode on: its DPI, polling rate and lighting for each device replace what
    /// Every game sets (only on, and only in what is written: the journal and the put-back stay the same; the file is never changed). A device
    /// the game names with no Every-game entry is written too.</param>
    public void Switch(bool on, PerGameSettings? game = null)
    {
        try { if (on) TurnOn(game); else TurnOff(); }
        catch (Exception ex) { Log.Error($"Gamemode peripheral settings ({(on ? "on" : "off")}) failed", ex); }
    }

    void TurnOn(PerGameSettings? game)
    {
        var config = _load();
        if (config is { Suspended: true })
        {
            Log.Warn("Gamemode peripheral settings skipped: writing them didn't finish last time (the PC may have crashed). Choose them again on the toolbox's Peripherals page.");
            return;
        }
        // Every game's devices, then the ones only this game names (an entry with nothing of its own)
        var devices = config?.Devices.ToList() ?? new();
        foreach (var g in game?.Devices ?? [])
            if (!g.IsEmpty && !devices.Any(e => e.VendorId == g.VendorId && e.ProductId == g.ProductId)) devices.Add(new() { VendorId = g.VendorId, ProductId = g.ProductId, Name = g.Name });
        if (devices.Count == 0) return;
        var drivers = _drivers();
        // A state left by a gamemode that didn't end still holds what the devices had before that one.
        // A device not in it (restored while another wasn't there, or new) is read now.
        var state = _loadState() ?? new GamemodePeripheralState();
        // Left mid-write by an engine stop: what an earlier gamemode left can't be trusted any more (gamemode's own writes would pass as the user's)
        if (state.Applying) { state.Applied.Clear(); state.After.Clear(); }
        // what is read before covers the game's own values too, so they go back like the rest
        foreach (var e in devices)
            if (Match(state.Before, e) is null && Find(drivers, e) is { } d && Read(d) is { } s) state.Before.Add(Before(d, s, Named(e, game?.OwnDevice(e.VendorId, e.ProductId))));
        state.Applying = true;
        _saveState(state); // a crash while writing leaves Applying behind: suspended at the next start
        // Only what was read before is written: a value that couldn't be read couldn't be put back
        foreach (var e in devices)
            if (state.Before.FirstOrDefault(b => b.VendorId == e.VendorId && b.ProductId == e.ProductId) is { } b)
            {
                var applied = Applied(e, b, game?.DeviceFor(e.VendorId, e.ProductId));
                Write(drivers, applied, $"gamemode values for {e.Name}", out var reached);
                // A device the write didn't reach (asleep, unplugged) keeps what an earlier gamemode left it with: gamemode off still compares with that
                if (!reached) continue;
                state.Applied.RemoveAll(x => x.VendorId == e.VendorId && x.ProductId == e.ProductId);
                state.After.RemoveAll(x => x.VendorId == e.VendorId && x.ProductId == e.ProductId);
                // What the device has now, in the journal's shape: gamemode off compares with it (not read back: everything goes back)
                if (Find(drivers, applied) is { } device && Read(device) is { } s) { state.Applied.Add(applied); state.After.Add(Before(device, s, applied)); }
            }
            else Log.Warn($"Gamemode peripherals: {Unreachable(drivers, e)}, so its settings couldn't be saved first: gamemode doesn't change it.");
        state.Applying = false;
        _saveState(state);
    }

    void TurnOff()
    {
        if (_loadState() is not { } state) return;
        var drivers = _drivers();
        // A device not there now (unplugged, asleep) or a write that failed: its entry stays and the next gamemode off tries again.
        var left = state.Before.Where(e => !Restore(drivers, state, e)).ToList();
        if (left.Count == 0) _saveState(null);
        // A put-back device's record stays: the next gamemode on replaces it when its write reaches the device; one not reached wasn't written,
        // so the old record is only ever compared with what the user or the put-back left, never with a gamemode write.
        else if (left.Count < state.Before.Count) { state.Before = left; _saveState(state); }
    }

    static GamemodePeripheralEntry? Match(List<GamemodePeripheralEntry> list, GamemodePeripheralEntry e) =>
        list.FirstOrDefault(x => x.VendorId == e.VendorId && x.ProductId == e.ProductId);

    /// <summary>
    /// Puts back what the device had before gamemode, only where it still has what gamemode left: a value the user changed during
    /// gamemode stays. Without a record of what gamemode left (a crash while writing, a state from an older version) everything goes back.
    /// </summary>
    static bool Restore(List<PeripheralDriver> drivers, GamemodePeripheralState state, GamemodePeripheralEntry before)
    {
        try
        {
            var entry = before;
            // Applying still set: the engine stopped while writing (RecoverAtStart), so what gamemode left isn't known: everything goes back
            if (!state.Applying && Match(state.Applied, before) is { } applied && Match(state.After, before) is { } after && Find(drivers, before) is { } d && Read(d) is { } s)
            {
                var changed = new List<string>();
                entry = StillAsLeft(before, after, Before(d, s, applied), changed);
                if (changed.Count > 0) Log.Info($"Gamemode peripherals: {before.Name}: {string.Join(", ", changed)} changed since gamemode set it: kept as they are now, not put back.");
            }
            var ok = Write(drivers, entry, $"the settings from before gamemode for {before.Name}", out var reached);
            if (!reached) Log.Info($"Gamemode peripherals: {before.Name}'s settings from before gamemode stay saved: they go back at the next gamemode off or KOS Engine start that finds it.");
            if (!ok && reached) WarnOnce(before.Name ?? KosToolbox.Core.Text.Txt.EngPeriADevice, KosToolbox.Core.Text.Txt.EngPeriNotWrittenBack);
            return ok;
        }
        catch (Exception ex) // one device never stops the others from going back
        {
            Log.Error($"Gamemode peripherals: putting back {before.Name} failed", ex);
            WarnOnce(before.Name ?? KosToolbox.Core.Text.Txt.EngPeriADevice, KosToolbox.Core.Text.Txt.EngPeriNotWrittenBack);
            return false;
        }
    }

    /// <summary>The entry with the values the game's own entry for the device sets named too: what has to be read before gamemode.
    /// The old one-for-every-device values aren't: they reach only what the entry itself sets, as they always did.</summary>
    internal static GamemodePeripheralEntry Named(GamemodePeripheralEntry e, PerGameDevice? own)
    {
        if (own is null) return e;
        var n = e.Copy();
        n.Dpi ??= own.Dpi;
        n.PollingHz ??= own.PollingHz;
        n.Effect ??= own.Lighting;
        return n;
    }

    /// <summary>What gamemode writes on a device: its profile, with the game's own DPI, polling rate and lighting on top; only what was read before (<paramref name="b"/>).</summary>
    internal static GamemodePeripheralEntry Applied(GamemodePeripheralEntry e, GamemodePeripheralEntry b, PerGameDevice? game) => new()
    {
            VendorId = e.VendorId, ProductId = e.ProductId, Name = e.Name,
            Dpi = b.Dpi is null && b.MouseDpiReport is null ? null : game?.Dpi ?? e.Dpi, PollingHz = b.PollingHz is null ? null : game?.PollingHz ?? e.PollingHz,
            Brightness = b.Brightness is null && b.KeyboardLight is null && b.MouseLightReport is null ? null : e.Brightness,
            Effect = b.Effect is null && b.KeyboardLight is null && b.MouseLightReport is null ? null : game?.Lighting ?? e.Effect, Color = game?.Lighting is null ? e.Color : game.Color ?? e.Color,
            AngleSnap = b.MouseDpiReport is null ? null : e.AngleSnap, Ripple = b.MouseDpiReport is null ? null : e.Ripple,
            DebounceMs = b.MouseLightReport is null ? null : e.DebounceMs,
            RapidTrigger = b.KeyboardSwitches is null ? null : e.RapidTrigger, RapidTriggerMm = e.RapidTriggerMm,
            LightBar = b.LightBar is null ? null : e.LightBar, LightBarBrightness = b.LightBar is null ? null : e.LightBarBrightness,
            WinLock = b.WinLock is null ? null : e.WinLock,
    };

    /// <summary>The entry to write back: each value of <paramref name="before"/> whose current value is still what gamemode left.</summary>
    internal static GamemodePeripheralEntry StillAsLeft(GamemodePeripheralEntry before, GamemodePeripheralEntry after, GamemodePeripheralEntry now, List<string> changed)
    {
        var r = new GamemodePeripheralEntry { VendorId = before.VendorId, ProductId = before.ProductId, Name = before.Name,
            LightBar = before.LightBar }; // a light bar can't be read: nothing to compare, so it always goes back
        T? Keep<T>(T? value, bool same, string name) { if (!same && value is not null) changed.Add(name); return same ? value : default; }
        r.Dpi = Keep(before.Dpi, after.Dpi == now.Dpi, "DPI");
        r.PollingHz = Keep(before.PollingHz, after.PollingHz == now.PollingHz, "polling rate");
        r.WinLock = Keep(before.WinLock, after.WinLock == now.WinLock, "Windows key lock");
        r.WinLockKeys = Keep(before.WinLockKeys, after.WinLockKeys == now.WinLockKeys, "Windows key lock keys");
        r.Brightness = Keep(before.Brightness, after.Brightness == now.Brightness, "brightness");
        var light = after.Effect == now.Effect && after.Color == now.Color;
        r.Effect = Keep(before.Effect, light, "lighting");
        r.Color = light ? before.Color : null;
        r.KeyboardLight = Keep(before.KeyboardLight, Equals(after.KeyboardLight, now.KeyboardLight), "lighting");
        // The R82HE's switch columns, key by key: a key the user changed during gamemode keeps what it has, the others go back
        if (before.KeyboardSwitches is { } bc && after.KeyboardSwitches is { } ac && now.KeyboardSwitches is { } nc)
        {
            var merged = KosToolbox.Core.Peripherals.Royuan.RoyuanColumns.RestoreUnchanged(bc, ac, nc, out var keys);
            if (keys > 0) changed.Add("switches");
            r.KeyboardSwitches = merged.SameAs(nc) ? null : merged; // nothing to write when every key was changed
        }
        else r.KeyboardSwitches = Keep(before.KeyboardSwitches, after.KeyboardSwitches is null && now.KeyboardSwitches is null, "switches");
        r.AngleSnap = Keep(before.AngleSnap, after.AngleSnap == now.AngleSnap, "angle snap");
        r.Ripple = Keep(before.Ripple, after.Ripple == now.Ripple, "ripple control");
        r.DebounceMs = Keep(before.DebounceMs, after.DebounceMs == now.DebounceMs, "key response");
        r.MouseDpiReport = Keep(before.MouseDpiReport, Same(after.MouseDpiReport, now.MouseDpiReport), "DPI settings");
        r.MouseLightReport = Keep(before.MouseLightReport, Same(after.MouseLightReport, now.MouseLightReport), "light settings");
        return r;
    }

    static bool Same(byte[]? a, byte[]? b) => a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);

    /// <summary>Engine start: a gamemode the engine didn't end is ended now.</summary>
    public void RecoverAtStart()
    {
        try
        {
            if (_loadState() is not { } state) return;
            if (state.Applying && _load() is { } config)
            {
                config.Suspended = true;
                _saveConfig(config);
                Log.Error("Writing the gamemode peripheral settings didn't finish (the PC may have crashed): they stay off until chosen again on the toolbox's Peripherals page.");
            }
            Log.Info("Gamemode peripherals: settings from before gamemode not put back yet (gamemode didn't end before the engine closed, or a device wasn't there to take them): putting them back.");
            TurnOff();
        }
        catch (Exception ex) { Log.Error("Recovering the peripheral settings from before gamemode failed", ex); }
    }

    internal static List<PeripheralDriver> Drivers() => HidDevices.List().Select(PeripheralRegistry.Claim).OfType<PeripheralDriver>().ToList();

    static PeripheralDriver? Find(List<PeripheralDriver> drivers, GamemodePeripheralEntry e) =>
        drivers.FirstOrDefault(d => d.Device.VendorId == e.VendorId && d.Device.ProductId == e.ProductId && !d.BatteryOnly);

    /// <summary>Why a device couldn't be read, for the log: not among the connected devices, or there and silent.</summary>
    internal static string Unreachable(List<PeripheralDriver> drivers, GamemodePeripheralEntry e) =>
        $"{e.Name ?? "the device"} " + (Find(drivers, e) is null ? "isn't connected" : "didn't answer (asleep, or busy with another program)");

    static PeripheralState? Read(PeripheralDriver d)
    {
        try { return d.Read() is { } s && s.Battery?.Asleep != true ? s : null; } // a dock reports no battery
        catch (Exception ex) when (ex is PeripheralException or System.ComponentModel.Win32Exception or IOException or TimeoutException) { return null; }
    }

    /// <summary>What the device has of each value gamemode will change: what gamemode off writes back.</summary>
    static GamemodePeripheralEntry Before(PeripheralDriver d, PeripheralState s, GamemodePeripheralEntry e)
    {
        var b = new GamemodePeripheralEntry { VendorId = e.VendorId, ProductId = e.ProductId, Name = e.Name,
            Dpi = e.Dpi is null ? null : s.Dpi?.X, PollingHz = e.PollingHz is null ? null : s.Polling?.Hz,
            WinLock = e.WinLock is null ? null : d.WinLock, WinLockKeys = e.WinLock is null ? null : d.WinLockKeySelection }; // known after the read, on a keyboard that has one
        // The light bar can't be read: what goes back is the color the toolbox last set (saved with the profile), as it showed.
        // shortcut: it goes back at 100 % of that dimmed color, so the engine's own record (its phone view) shows the dimmed color at 100 %
        // instead of the page's color and brightness; the light itself is right. Upgrade: save both apart in the profile if that view matters.
        if (d is PlayStationDriver)
        {
            b.LightBar = e.LightBar is null ? null : e.LightBarAfter;
            return b;
        }
        if (d is RoyuanDriver r)
        {
            if (e.Brightness is not null || e.Effect is not null) b.KeyboardLight = r.StoredLight;
            if (e.RapidTrigger is not null) b.KeyboardSwitches = r.Columns;
            return b;
        }
        if (d is AttackSharkDriver x)
        {
            // Every write is stored: the whole reports go back as they were. The decoded values are kept too: what goes back if a saved
            // report is ever unusable (a friend's engine failed every gamemode off on one), and what tells a value the user changed.
            if (e.Dpi is not null || e.AngleSnap is not null || e.Ripple is not null) b.MouseDpiReport = x.Raw(AttackSharkCodec.Dpi);
            if (e.Brightness is not null || e.Effect is not null || e.DebounceMs is not null) b.MouseLightReport = x.Raw(AttackSharkCodec.Light);
            b.AngleSnap = e.AngleSnap is null ? null : x.Extras?.AngleSnap;
            b.Ripple = e.Ripple is null ? null : x.Extras?.Ripple;
            // only a key response the mouse takes back (4 to 50 ms, even): an odd reading would fail every gamemode off as a fallback
            var ms = x.Extras?.DebounceMs;
            b.DebounceMs = e.DebounceMs is not null && ms is >= 4 and <= 50 && ms % 2 == 0 ? ms : null;
            b.Brightness = e.Brightness is null ? null : s.Brightness;
            if (e.Effect is not null && s.Lighting is { Effect: not LightingEffect.Other } xl) (b.Effect, b.Color) = (xl.Effect, xl.Color);
            return b;
        }
        b.Brightness = e.Brightness is null ? null : LiveBrightness(d);
        if (e.Effect is not null && LiveLighting(d) is { Effect: not LightingEffect.Other } l) (b.Effect, b.Color) = (l.Effect, l.Color);
        return b;
    }

    static PeripheralLighting? LiveLighting(PeripheralDriver d)
    {
        try { return d is RazerDriver r ? r.ReadLiveLighting() : null; }
        catch (Exception ex) when (ex is PeripheralException or System.ComponentModel.Win32Exception or IOException or TimeoutException) { return null; }
    }

    static int? LiveBrightness(PeripheralDriver d)
    {
        try { return d.HasLiveBrightness ? d.ReadLiveBrightness() : null; }
        catch (Exception ex) when (ex is PeripheralException or System.ComponentModel.Win32Exception or IOException or TimeoutException) { return null; }
    }

    /// <summary>
    /// The Attack Shark X11 (every write stored, so only what differs): the saved reports as they were (gamemode off), else the active
    /// stage's DPI, angle snap, ripple, the light (off, or an effect and colour) and key response.
    /// </summary>
    static void WriteAttackShark(AttackSharkDriver x, PeripheralState now, GamemodePeripheralEntry e)
    {
        var hasDpi = e.Dpi is not null || e.AngleSnap is not null || e.Ripple is not null;
        if (Usable(e, e.MouseDpiReport, KosToolbox.Core.Text.Txt.EngPeriDpiSettings, hasDpi) is { } dpi) { if (x.Raw(AttackSharkCodec.Dpi) is not { } cur || !cur.AsSpan().SequenceEqual(dpi)) x.Restore(dpi); }
        else
        {
            if (e.Dpi is { } v && now.Dpi?.X != v) x.SetDpi(v, v);
            if (e.AngleSnap is { } a && x.Extras?.AngleSnap != a) x.SetAngleSnap(a);
            if (e.Ripple is { } rp && x.Extras?.Ripple != rp) x.SetRipple(rp);
        }
        var hasLight = e.Brightness == 0 || e.Effect is not null || e.DebounceMs is not null; // what the else branch below can write
        if (Usable(e, e.MouseLightReport, KosToolbox.Core.Text.Txt.EngPeriLightSettings, hasLight) is { } light) { if (x.Raw(AttackSharkCodec.Light) is not { } cur || !cur.AsSpan().SequenceEqual(light)) x.Restore(light); }
        else
        {
            if (e.Brightness == 0) { if (now.Lighting?.Effect != LightingEffect.Off) x.SetLighting(LightingEffect.Off, 0); }
            else if (e.Effect is { } fx && (now.Lighting?.Effect != fx || fx is LightingEffect.Static or LightingEffect.Breathing && now.Lighting?.Color != e.Color))
                x.SetLighting(fx, e.Color ?? 0xFFFFFF);
            if (e.DebounceMs is { } ms && x.Extras?.DebounceMs != ms) x.SetDebounce(ms);
        }
    }

    /// <summary>
    /// A saved report gamemode off can write back, or null: an unusable one (empty, cut, wrong id or checksum) is dropped with a warning,
    /// and the decoded values from before gamemode go back instead when there are any (<paramref name="decoded"/>).
    /// </summary>
    static byte[]? Usable(GamemodePeripheralEntry e, byte[]? report, string what, bool decoded)
    {
        if (report is null || AttackSharkDriver.Restorable(report)) return report;
        WarnOnce(e.Name ?? "Attack Shark X11", KosToolbox.Core.Text.Txt.EngPeriUnreadable(what, report.Length, decoded));
        return null;
    }

    /// <summary>
    /// The keyboard (every write goes to flash, so only what differs): the saved switch columns or lighting as they were (gamemode off),
    /// else rapid trigger, the effect (lit: a brightness of 0 goes to 100 % with it) or the brightness alone.
    /// </summary>
    static void WriteKeyboard(RoyuanDriver r, PeripheralState now, GamemodePeripheralEntry e)
    {
        if (e.KeyboardSwitches is { } columns) r.WriteColumns(columns);
        else if (e.RapidTrigger is { } rt) r.SetRapidTrigger(rt, e.RapidTriggerMm ?? 0.1);
        if (e.KeyboardLight is { } light) { if (r.StoredLight != light) r.SetLight(light); }
        else if (e.Effect is { } fx)
        {
            if (now.Brightness is not > 0 || now.Lighting is not { } l || l.Effect != fx || fx != LightingEffect.Spectrum && l.Color != e.Color)
                r.SetLightingLit(fx, e.Color ?? 0xFFFFFF);
        }
        else if (e.Brightness is { } br && now.Brightness != br) r.SetBrightness(br);
    }

    /// <summary>Reads the device (getters, which also confirm its transaction id), then writes only what differs. True when done or nothing to do.</summary>
    static bool Write(List<PeripheralDriver> drivers, GamemodePeripheralEntry e, string what) => Write(drivers, e, what, out _);

    /// <param name="reached">The device answered, so a write may have been made (even when one then failed).</param>
    static bool Write(List<PeripheralDriver> drivers, GamemodePeripheralEntry e, string what, out bool reached)
    {
        reached = false;
        if (Find(drivers, e) is not { } d || Read(d) is not { } now)
        {
            Log.Warn($"Gamemode peripherals: {what}: not written, {Unreachable(drivers, e)}.");
            return false;
        }
        reached = true;
        try
        {
            if (e.Dpi is { } dpi && now.Dpi?.X != dpi && d.HasLiveDpi && d.Writable.Contains(PeripheralSetting.Dpi)) d.SetDpiLive(dpi, dpi);
            if (e.PollingHz is { } hz && now.Polling?.Hz != hz && d.Writable.Contains(PeripheralSetting.PollingRate)) d.SetPollingRate(hz);
            if (e.WinLock is { } wl && d.WinLock is { } lockNow && lockNow != wl) d.SetWinLock(wl);
            if (e.WinLockKeys is { } keys && d.WinLockKeySelection is { } keysNow && keysNow != keys) d.SetWinLockKeySelection(keys); // after the lock: turning it on can select a key
            if (d is RoyuanDriver r) WriteKeyboard(r, now, e);
            else if (d is AttackSharkDriver x) WriteAttackShark(x, now, e);
            else if (d is PlayStationDriver ps)
            {
                // Sent every time: the controller can't report its light bar, so there's nothing to compare it with
                if (e.LightBar is { } bar) ps.SetLightBar(bar, e.LightBarBrightness ?? 100);
            }
            else
            {
                if (e.Effect is { } fx && d is RazerDriver rz && LiveLighting(d) is var live
                    && !(live?.Effect == fx && (fx is LightingEffect.Off or LightingEffect.Spectrum || live.Color == e.Color)))
                    rz.SetLightingLive(fx, e.Color ?? 0xFFFFFF);
                if (e.Brightness is { } br && d.HasLiveBrightness && LiveBrightness(d) != br) d.SetBrightnessLive(br);
            }
            Log.Info($"Gamemode peripherals: {what} written{(d is PlayStationDriver ? " (a light bar can't be read back)" : " and read back")}.");
            return true;
        }
        catch (Exception ex) when (ex is PeripheralException or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception or IOException or TimeoutException)
        {
            Log.Warn($"Gamemode peripherals: writing {what} failed: {ex.Message}");
            return false;
        }
    }
}

/// <summary>
/// Device batteries for the tray: on its own background thread (a wireless read can take seconds), every 5 minutes, every minute while a
/// device is asleep or the dock shows the battery. Getters only, except the dock: with <see cref="GamemodePeripheral.DockBattery"/> on, a
/// Razer charging dock gets the Razer mouse's battery as its live color (red to green, breathing while charging; nothing stored).
/// Notices (<see cref="BatteryAlerts"/>): low battery at the device's warning level, once until it charges or climbs back; full charge if
/// asked (an information, dropped over an exclusive full-screen game; low battery waits for the game, decision 0059). A HID device plugged in
/// or removed, or the PC waking, reads at once (<see cref="Poke"/>, from the tray window). A controller that gives no reading leaves the tray
/// and KosBar until it answers again: one that is on always answers. Each reading with a
/// percent goes to the <see cref="BatteryHistory"/> when a point is due, unless <see cref="GamemodePeripheral.KeepBatteryHistory"/> is off.
/// </summary>
internal sealed class PeripheralBatteryMonitor
{
    static readonly TimeSpan Normal = TimeSpan.FromMinutes(5), Asleep = TimeSpan.FromMinutes(1);
    readonly Dictionary<string, PeripheralDriver> _drivers = new();
    readonly BatteryAlerts _alerts = new();
    // The last point of each device's history: the file is read only when a new point is due
    readonly Dictionary<uint, BatteryPoint> _recorded = new();
    GamemodePeripheral _options = new();
    readonly Action<string, string, bool, Func<bool>?> _notice; // title, text, warning, whether it still holds (a notice held over a full-screen game)
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _low = new(); // by device: at or under its warning level, not charging, at the last read
    readonly Action _changed;
    readonly Dictionary<string, TrayDevice> _shown = new();
    readonly ManualResetEvent _stop = new(false);
    readonly AutoResetEvent _poke = new(false);
    Thread? _thread;
    // The machine, replaced by tests
    internal Func<List<HidDevice>> Present = HidDevices.List;
    internal Func<HidDevice, PeripheralDriver?> Claim = PeripheralRegistry.Claim;
    internal Func<GamemodePeripheral?> Options = GamemodePeripheral.Load;
    internal Func<bool> BarShows = BarHost.ShowsBatteries; // KOS Bar is on and shows batteries

    /// <summary>A config change (the toolbox saved), a HID device plugged in or removed, the PC woke: scan now rather than at the next interval.</summary>
    public void Poke() => _poke.Set();

    /// <param name="notice">Title, text, warning, whether it still holds once a full-screen game ends (null: dropped then).</param>
    public PeripheralBatteryMonitor(Action<string, string, bool, Func<bool>?> notice, Action changed) => (_notice, _changed) = (notice, changed);

    /// <summary>The tray tooltip's line ("Viper Ultimate 72 %"), empty when nothing reports a battery.</summary>
    public static volatile string Line = "";

    /// <summary>One tray icon per device with a battery; a device asleep keeps the last reading it gave.</summary>
    /// <param name="Id">VID and PID: the icon's id, which Windows keys "show in the taskbar" on, so the user's choice sticks.</param>
    public sealed record TrayDevice(string Key, uint Id, string Name, TrayGlyph Glyph, int Percent, bool Charging, bool InTray = true, bool OnBar = true);
    public static volatile IReadOnlyList<TrayDevice> Devices = Array.Empty<TrayDevice>();

    /// <summary>The devices with a tray icon of their own: the ones chosen for the tray.</summary>
    internal static List<TrayDevice> InTray(IEnumerable<TrayDevice> devices) => devices.Where(d => d.InTray).ToList();

    public void Start()
    {
        _thread = new Thread(Loop) { IsBackground = true, Name = "Peripheral batteries", Priority = System.Threading.ThreadPriority.BelowNormal };
        _thread.Start();
    }

    public void Stop()
    {
        _stop.Set();
        _thread?.Join(2000);
    }

    void Loop()
    {
        using var own = TaskMeter.Own(EngineTask.Peripherals);
        while (true)
        {
            var asleep = false;
            try { using (TaskMeter.Measure(EngineTask.Peripherals)) asleep = Scan(); }
            catch (Exception ex) { Log.Warn($"Reading device batteries failed: {ex.Message}"); }
            if (WaitHandle.WaitAny(new WaitHandle[] { _stop, _poke }, asleep ? Asleep : Normal) == 0) return;
        }
    }

    internal bool Scan()
    {
        var present = Present();
        foreach (var gone in _drivers.Keys.Except(present.Select(d => d.Key)).ToList()) { _drivers.Remove(gone); _shown.Remove(gone); _low.TryRemove(gone, out _); }
        // A file that can't be read now (the toolbox writing it) keeps the last options: a warned device isn't re-armed, a hidden one stays hidden
        try { _options = Options() ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { } // the last options stay
        var options = _options;
        IReadOnlyCollection<uint> trayHidden = options.TrayHidden ?? new List<uint>(), barHidden = options.BarHidden ?? new List<uint>();
        var barShows = BarShows();
        var parts = new List<string>();
        var asleep = false;
        RazerDriver? dock = null;
        PeripheralBattery? mouse = null;
        foreach (var device in present)
        {
            if (!_drivers.TryGetValue(device.Key, out var driver))
            {
                if (Claim(device) is not { } claimed) continue;
                _drivers[device.Key] = driver = claimed; // kept: a Razer driver remembers the transaction id that answered
            }
            if (driver is RazerDriver { IsDock: true } d) { dock = d; continue; }
            PeripheralBattery? b;
            var readAt = DateTime.UtcNow;
            try { b = driver.ReadBattery(); }
            catch (Exception ex) when (ex is PeripheralException or System.ComponentModel.Win32Exception or IOException or TimeoutException or InvalidOperationException) { b = null; }
            if (b is null)
            {
                // A controller turned off can stay in the HID list: its last reading would stay forever
                // One that was shown is asked again in a minute: a single missed read hides it no longer than that
                if (driver.Kind == PeripheralKind.Controller) { asleep |= _shown.Remove(device.Key); _low.TryRemove(device.Key, out _); }
                continue;
            }
            var id = (uint)device.VendorId << 16 | device.ProductId;
            // chosen apart on the toolbox: the tray icon and KOS Bar (the tooltip line stays). No notice while neither shows it.
            bool tray = !trayHidden.Contains(id), bar = !barHidden.Contains(id), hide = !tray && !(bar && barShows);
            if (!tray && !bar) _shown.Remove(device.Key);
            else if (_shown.TryGetValue(device.Key, out var had)) _shown[device.Key] = had with { InTray = tray, OnBar = bar }; // asleep too
            var name = Short(driver.Model ?? device.Product ?? KosToolbox.Core.Text.Txt.EngPeriDevice);
            var level = options.WarnLevel(id);
            if (!b.Asleep && b.Percent is { } now) _low[device.Key] = level > 0 && now <= level && b.Charging != true;
            var key = device.Key;
            switch (_alerts.Check(device.Key, b, readAt, level, options.BatteryFullNotice, hide))
            {
                case BatteryAlerts.Kind.Low: _notice(KosToolbox.Core.Text.Txt.EngLowBatteryTitle, KosToolbox.Core.Text.Txt.EngLowBattery(name, b.Percent!.Value), true, () => _low.TryGetValue(key, out var low) && low); break;
                case BatteryAlerts.Kind.Full: _notice(KosToolbox.Core.Text.Txt.EngBatteryChargedTitle, KosToolbox.Core.Text.Txt.EngBatteryCharged(name), false, null); break;
            }
            if (b.Asleep) { asleep = true; continue; }
            if (b.Percent is not { } p) continue;
            if (options.KeepBatteryHistory) Record(id, new BatteryPoint(readAt, p, b.Charging == true));
            if (driver is RazerDriver) mouse = b;
            if (tray || bar) _shown[device.Key] = new TrayDevice(device.Key, id, driver.Model ?? device.Product ?? KosToolbox.Core.Text.Txt.EngPeriDevice, Glyph(driver.Kind), p, b.Charging == true, tray, bar);
            parts.Add($"{name} {p} %{(b.Charging == true ? "+" : "")}");
        }
        Line = string.Join(", ", parts);
        var devices = _shown.Values.OrderBy(d => d.Key, StringComparer.Ordinal).ToList();
        if (!devices.SequenceEqual(Devices)) { Devices = devices; _changed(); }
        return ShowOnDock(dock, mouse) || asleep;
    }

    /// <summary>A reading into the battery history when a point is due; the file is read each time, so a history the toolbox deleted stays deleted.</summary>
    void Record(uint id, BatteryPoint point)
    {
        if (_recorded.TryGetValue(id, out var last) && !BatteryHistory.Due(last, point)) return;
        try
        {
            var history = BatteryHistory.Load();
            if (history.Add(id, point)) history.Save();
            _recorded[id] = history.Devices.FirstOrDefault(d => d.Id == id)?.Points[^1] ?? point;
        }
        catch (Exception ex) { Log.Warn($"Saving the battery history failed: {ex.Message}"); } // the history never costs the tray its batteries
    }

    static TrayGlyph Glyph(PeripheralKind kind) => kind switch
    {
        PeripheralKind.Mouse => TrayGlyph.Mouse, PeripheralKind.Headset => TrayGlyph.Headset, PeripheralKind.Keyboard => TrayGlyph.Keyboard,
        PeripheralKind.Controller => TrayGlyph.Controller, _ => TrayGlyph.Other,
    };

    /// <summary>
    /// The mouse battery as the dock's live color, written only when the ring shows something else (read each time: a replugged dock or
    /// an effect applied on the toolbox is corrected too). True while the option is on and a dock is there.
    /// </summary>
    bool ShowOnDock(RazerDriver? dock, PeripheralBattery? mouse)
    {
        if (dock is null) { _dockShown = null; return false; }
        bool on;
        try
        {
            // gamemode: the dock's profile can turn the battery colors on or off for the session
            on = GamemodePeripheral.Load()?.DockBatteryShown(dock.Device.VendorId, dock.Device.ProductId, Gamemode) == true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return false; }
        if (!on)
        {
            if (_dockShown != false) RestoreDock(dock);
            _dockShown = false;
            return false;
        }
        _dockShown = true;
        if (mouse?.Percent is not { } p) return true; // asleep or not there: the dock keeps the last color
        var want = new PeripheralLighting(mouse.Charging == true ? LightingEffect.Breathing : LightingEffect.Static, DockBatteryColor.For(p));
        try
        {
            if (dock.ReadLiveLighting() == want) return true;
            if (dock.TransactionId is null) dock.Read(); // the dock reports no battery, so nothing has resolved its id yet
            dock.SetLightingLive(want.Effect, want.Color!.Value);
            Log.Info($"Dock: mouse battery {p} %{(mouse.Charging == true ? ", charging" : "")} shown as #{want.Color:X6}.");
        }
        catch (Exception ex) when (ex is PeripheralException or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception or IOException or TimeoutException)
        {
            Log.Warn($"Dock: showing the mouse battery failed: {ex.Message}");
        }
        return true;
    }

    /// <summary>Gamemode is on (set by the engine before it pokes the loop).</summary>
    public volatile bool Gamemode;
    /// <summary>Whether the ring shows the battery: null = not known yet (engine start, a dock plugged in).</summary>
    bool? _dockShown;

    /// <summary>The battery colors stop: the ring gets back the effect stored in the dock (live only), when it shows something else.</summary>
    static void RestoreDock(RazerDriver dock)
    {
        try
        {
            if (dock.Read().Lighting is not { Effect: not LightingEffect.Other } stored || dock.ReadLiveLighting() == stored) return;
            dock.SetLightingLive(stored.Effect, stored.Color ?? 0);
            Log.Info($"Dock: battery colors off, the ring's own effect ({stored.Effect}) is back.");
        }
        catch (Exception ex) when (ex is PeripheralException or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception or IOException or TimeoutException)
        {
            Log.Warn($"Dock: putting back the ring's own effect failed: {ex.Message}");
        }
    }

    static string Short(string name) => name.StartsWith("Razer ", StringComparison.Ordinal) || name.StartsWith("Logitech ", StringComparison.Ordinal) ? name[(name.IndexOf(' ') + 1)..] : name;
}
