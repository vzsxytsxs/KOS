using System.ComponentModel;
using KosToolbox.Core.Latency;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Sample = KosToolbox.Core.Latency.PadButtons;

namespace KosGovernor.Core;

/// <summary>
/// One input report of a DualShock 4 or a DualSense (the Edge too) as couch mode takes it: the buttons in their Xbox places (Cross is
/// A, Circle is B, Square is X, Triangle is Y, L1 and R1 the shoulders, Share or Create is View, Options is Menu, the PS button is the
/// logo button), the left stick, and the battery where the report carries it. The bytes are read by the toolbox's own parsers
/// (<see cref="ControllerTest.ParsePlayStation"/>, <see cref="PlayStationCodec.Decode"/>).
/// </summary>
public static class PlayStationPad
{
    public const ushort Sony = 0x054C;

    static readonly (Sample From, PadButtons To)[] Buttons =
    [
        (Sample.Up, PadButtons.Up), (Sample.Down, PadButtons.Down), (Sample.Left, PadButtons.Left), (Sample.Right, PadButtons.Right),
        (Sample.A, PadButtons.A), (Sample.B, PadButtons.B), (Sample.X, PadButtons.X), (Sample.Y, PadButtons.Y),
        (Sample.LeftShoulder, PadButtons.LB), (Sample.RightShoulder, PadButtons.RB), (Sample.View, PadButtons.View), (Sample.Menu, PadButtons.Menu),
        (Sample.LeftStick, PadButtons.LeftStick), (Sample.RightStick, PadButtons.RightStick), (Sample.Home, PadButtons.Guide),
    ];

    public static bool Is(ushort vendorId, ushort productId) => ControllerTest.KindOf(vendorId, productId) is PadKind.DualShock4 or PadKind.DualSense;

    /// <summary>
    /// Null: not an input report of that controller. Percent is -1 when this report doesn't carry the battery (the short report a
    /// controller sends over Bluetooth until it is asked for the full ones).
    /// </summary>
    public static (PadState State, int Percent)? Read(ushort productId, bool bluetooth, ReadOnlySpan<byte> report)
    {
        if (Full(productId, bluetooth, report) is not { } s) return null;
        var buttons = PadButtons.None;
        foreach (var (from, to) in Buttons) if ((s.Buttons & from) != 0) buttons |= to;
        return (new PadState(buttons, Axis(s.Lx), Axis(s.Ly)), PlayStationCodec.Decode(productId, report, bluetooth)?.Percent ?? -1);
    }

    /// <summary>The whole reading, as the toolbox's controller test takes it (both sticks, the triggers, every button); null: not
    /// an input report of that controller.</summary>
    public static PadSample? Full(ushort productId, bool bluetooth, ReadOnlySpan<byte> report)
    {
        var kind = ControllerTest.KindOf(Sony, productId);
        if (kind is not (PadKind.DualShock4 or PadKind.DualSense) || report.Length == 0) return null;
        // Windows hands every report in a buffer as long as the collection's longest one, and a DualSense's short Bluetooth report 1
        // is told from the cable's report 1 by its length alone: over Bluetooth it is cut back to its own ten bytes.
        var r = bluetooth && kind == PadKind.DualSense && report[0] == 0x01 && report.Length > 10 ? report[..10] : report;
        return ControllerTest.ParsePlayStation(kind, r, 0);
    }

    static short Axis(double v) => (short)Math.Round(Math.Clamp(v, -1, 1) * short.MaxValue);
}

/// <summary>
/// The DualShock 4 and DualSense controllers connected, by cable or Bluetooth: XInput doesn't see them, so they are read by HID, on the
/// couch's own thread. A read never waits: it takes the newest reports Windows kept for the handle (two) and keeps what they say.
/// Nothing is written to a controller but its light bar's colour, when couch mode's light bar option is on (<see cref="Light"/>:
/// an output report, nothing the controller keeps). Over Bluetooth a controller sends a short report without its battery until its calibration
/// report is read (as the toolbox's battery reading does); that is asked once, and only while the couch is on screen.
/// </summary>
internal sealed class PlayStationPads : IPadSource
{
    sealed class Pad(HidHandle handle)
    {
        public readonly HidHandle Handle = handle;
        public PadState State;
        public int Percent = -1;
        public bool AskedFull;
        public byte[]? Report;
    }

    readonly Pad?[] _pads = new Pad?[4];
    /// <summary>The paths looked at already: a controller that stays connected is opened once, not at every look.</summary>
    readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The couch is on screen: only then is a Bluetooth controller asked for the reports that carry its battery.</summary>
    public bool Shown { get; set; }

    public void Scan()
    {
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<HidCollection> found;
        // Sony's vendor id is in its controllers' paths, by cable and by Bluetooth: no other device is opened or asked anything.
        try { found = HidDevices.Collections(path => path.Contains("054c", StringComparison.OrdinalIgnoreCase) && present.Add(path) && !_seen.Contains(path)); }
        catch (Win32Exception) { return; }
        _seen.IntersectWith(present); // unplugged: looked at again when it comes back
        foreach (var c in found)
        {
            _seen.Add(c.Path);
            if (c.UsagePage != 0x01 || c.Usage != 0x05 || c.InputLength == 0 || !PlayStationPad.Is(c.VendorId, c.ProductId)) continue;
            var slot = Array.IndexOf(_pads, null);
            if (slot < 0) continue; // a fifth one waits for a place (Drop)
            var name = $"{(PlayStationCodec.IsDualSense(c.ProductId) ? "DualSense" : "DualShock 4")} ({(c.Bluetooth ? "Bluetooth" : "cable")})"; // never its path: over Bluetooth it carries the address
            try
            {
                var handle = HidHandle.OpenReadWrite(c);
                try { handle.SetInputBuffers(2); } // the fewest Windows keeps: what is read is what is held now
                catch { handle.Dispose(); throw; }
                _pads[slot] = new Pad(handle);
                Log.Info($"Couch mode: a {name} is read by HID.");
            }
            catch (Win32Exception ex) { Log.Warn($"Couch mode: a {name} couldn't be opened: {ex.Message}"); } // tried again when it is connected again
        }
    }

    public bool Read(int slot, out PadState state)
    {
        state = default;
        if (slot is < 0 or > 3 || _pads[slot] is not { } pad) return false;
        var c = pad.Handle.Collection;
        try
        {
            for (var i = 0; i < 3 && pad.Handle.Read(0) is { } report; i++)
            {
                if (PlayStationPad.Read(c.ProductId, c.Bluetooth, report) is not { } read) continue;
                pad.State = read.State;
                pad.Report = report;
                if (read.Percent >= 0) pad.Percent = read.Percent;
                else if (c.Bluetooth && Shown && !pad.AskedFull)
                {
                    pad.AskedFull = true;
                    PlayStationDriver.FullReports(pad.Handle);
                }
            }
        }
        catch (Win32Exception) { Drop(slot); return false; } // unplugged, or out of reach
        state = pad.State;
        return true;
    }

    public int Battery(int slot) => -1;

    public int Percent(int slot) => slot is >= 0 and <= 3 && _pads[slot] is { } pad ? pad.Percent : -1;

    public bool Connected(int slot) => slot is >= 0 and <= 3 && _pads[slot] is not null;

    public PadSample? Sample(int slot) =>
        slot is >= 0 and <= 3 && _pads[slot] is { Report: { } report } pad ? PlayStationPad.Full(pad.Handle.Collection.ProductId, pad.Handle.Collection.Bluetooth, report) : null;

    /// <summary>The light bar of the controller in that slot: a colour (0xRRGGBB), or null for its own light back. What the
    /// toolbox's controller card sends, on the handle that is open already; a controller that doesn't take it is only logged.</summary>
    public void Light(int slot, int? rgb)
    {
        if (slot is < 0 or > 3 || _pads[slot] is not { } pad) return;
        var c = pad.Handle.Collection;
        try { PlayStationDriver.WriteLightBar(pad.Handle, c.ProductId, c.Bluetooth, rgb, LightTimeoutMs); }
        // ArgumentException, InvalidOperationException: a device with a PlayStation id whose output report isn't the controller's
        catch (Exception ex) when (ex is Win32Exception or TimeoutException or IOException or ArgumentException or InvalidOperationException) { Log.Warn($"Couch mode: a controller's light bar wasn't set: {ex.Message}"); }
    }

    /// <summary>The couch's thread waits no longer for a controller to take the report.</summary>
    const int LightTimeoutMs = 200;

    void Drop(int slot)
    {
        _pads[slot]?.Handle.Dispose();
        _pads[slot] = null;
        // Whatever isn't open is looked at again: this one if it is still there, and one that found no place.
        _seen.RemoveWhere(path => !_pads.Any(p => p is not null && p.Handle.Collection.Path.Equals(path, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Couch mode was turned off: no controller stays open.</summary>
    public void Close()
    {
        for (var slot = 0; slot < _pads.Length; slot++) Drop(slot);
        _seen.Clear();
    }
}
