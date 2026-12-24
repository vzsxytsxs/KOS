using KosToolbox.Core.Text;
using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// DualShock 4 and DualSense: the battery is part of the gamepad collection's regular input report, so nothing is sent. Offsets (report
/// id at [0]) from Linux hid-playstation.c as summarised by Wireless Battery (src/drivers/playstation.cpp): DualShock 4 USB report 01
/// byte 30, Bluetooth 11 byte 32 (low nibble level, bit 4 cable); DualSense USB 01 byte 53, Bluetooth 31 byte 54 (low nibble 0–10, high
/// nibble 1 charging, 2 full). On Bluetooth the controller sends the reduced report 01 (sticks and buttons, no battery: its byte 30 is
/// 0, which read as 5 %) until the calibration feature report (05, 41 bytes) is read, as Linux's hid-playstation does when it binds; then
/// it sends the full report. Reading that report only switches the report format to what a USB controller always sends.
/// </summary>
public static class PlayStationCodec
{
    public static bool IsDualShock4(ushort pid) => pid is 0x05C4 or 0x09CC or 0x0BA0;
    public static bool IsDualSense(ushort pid) => pid is 0x0CE6 or 0x0DF2;

    public static PeripheralBattery? Decode(ushort pid, ReadOnlySpan<byte> r, bool bluetooth = false)
    {
        if (bluetooth && r[0] == 0x01) return null; // the reduced report: no battery in it
        if (IsDualShock4(pid))
        {
            var at = r[0] == 0x01 ? 30 : r[0] == 0x11 ? 32 : 0;
            if (at == 0 || r.Length <= at) return null;
            // The USB wireless adapter stays listed with its controller off: bit 2 of the byte after says none is connected (Linux
            // hid-playstation, DS4_STATUS1_DONGLE_STATE)
            if (pid == 0x0BA0 && r[0] == 0x01 && r.Length > 31 && (r[31] & 0x04) != 0) return null;
            int level = r[at] & 0x0F;
            var cable = (r[at] & 0x10) != 0;
            // On the battery the level runs 0 to 8 (full): the 5 % steps of 10n+5 never reached 100 %. On the cable it reads one step
            // higher at the same charge (a v2, 2026-12-18: 7 on Bluetooth, 8 the moment the cable went in; it was 80 % there and 100 %
            // just after unplugging), up to 11 = full: the same scale one step down, under 100 % until full.
            if (!cable) return new PeripheralBattery(Math.Min(level * 100 / 8, 100), false);
            return level >= 11 ? new PeripheralBattery(100, false) : new PeripheralBattery(Math.Clamp((level - 1) * 100 / 8, 0, 95), true);
        }
        if (IsDualSense(pid))
        {
            var at = r[0] == 0x01 ? 53 : r[0] == 0x31 ? 54 : 0;
            if (at == 0 || r.Length <= at) return null;
            int level = r[at] & 0x0F, state = r[at] >> 4;
            return state == 2 ? new PeripheralBattery(100, true) : new PeripheralBattery(Math.Min(level * 10 + 5, 100), state == 1);
        }
        return null;
    }

    /// <summary>
    /// DualShock 4 USB output report 05, after its id (Linux hid-sony): flags (0x02 light bar, 0x04 its blink, here 0/0 = steady; 0x01
    /// rumble not set, so the motors at [3] and [4] are left alone), R, G, B at [5..7], blink on and off times at [8] and [9].
    /// </summary>
    public static byte[] Ds4LightBar(int rgb)
    {
        var p = new byte[31];
        p[0] = 0x06;
        p[5] = (byte)(rgb >> 16);
        p[6] = (byte)(rgb >> 8);
        p[7] = (byte)rgb;
        return p;
    }

    /// <summary>
    /// DualShock 4 Bluetooth output report 11 after its id (Linux hid-playstation): hardware control (HID report, CRC32, poll interval),
    /// audio control, then the same fields as the USB report (flags, rumble, light bar R G B, blink) from [2], zeros up to 73, and at
    /// [73..76] the CRC32 (little endian) of 0xA2, the report id and everything before it.
    /// </summary>
    public static byte[] Ds4LightBarBluetooth(int rgb)
    {
        var p = new byte[77];
        p[0] = 0xC4;
        p[2] = 0x06;
        p[7] = (byte)(rgb >> 16);
        p[8] = (byte)(rgb >> 8);
        p[9] = (byte)rgb;
        var crc = Crc32(0xA2, 0x11, p.AsSpan(0, 73));
        p[73] = (byte)crc;
        p[74] = (byte)(crc >> 8);
        p[75] = (byte)(crc >> 16);
        p[76] = (byte)(crc >> 24);
        return p;
    }

    /// <summary>
    /// DualSense USB output report 02 after its id: the common part of Linux hid-playstation's struct dualsense_output_report_common
    /// (47 bytes; the report's 15 reserved bytes after it are zeros, which the padding gives). Colour: valid_flag1 at [1] = 0x04 (light
    /// bar control), R G B at [44..46]; nothing else is flagged, so rumble, audio and the player LEDs are left alone. <paramref name="setup"/>:
    /// instead, valid_flag2 at [38] = 0x02 (light bar setup) and lightbar_setup at [41] = 0x02 (light out), what Linux sends once
    /// (dualsense_reset_leds) because the controller keeps its own light bar colour until then.
    /// </summary>
    public static byte[] DsLightBar(int rgb, bool setup = false)
    {
        var p = new byte[47];
        if (setup) (p[38], p[41]) = (0x02, 0x02);
        else (p[1], p[44], p[45], p[46]) = (0x04, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return p;
    }

    /// <summary>
    /// DualSense Bluetooth output report 31 after its id (Linux hid-playstation, struct dualsense_output_report_bt): the sequence number in
    /// [0]'s high nibble (Linux counts it up on every report), the tag 0x10 at [1], the same common part as USB from [2], zeros up to 73,
    /// and at [73..76] the CRC32 (little endian) of 0xA2, the report id and everything before it.
    /// </summary>
    public static byte[] DsLightBarBluetooth(int rgb, int sequence, bool setup = false) => DsBluetooth(DsLightBar(rgb, setup), sequence);

    /// <summary>
    /// DualSense: the light bar given back to the controller, the opposite of the setup sent before a colour: valid_flag2 at [38] =
    /// 0x02 (light bar setup) and lightbar_setup at [41] = 0x01 (light on, Linux's DS_OUTPUT_LIGHTBAR_SETUP_LIGHT_ON).
    /// </summary>
    public static byte[] DsLightBarOwn()
    {
        var p = new byte[47];
        (p[38], p[41]) = (0x02, 0x01);
        return p;
    }

    public static byte[] DsLightBarOwnBluetooth(int sequence) => DsBluetooth(DsLightBarOwn(), sequence);

    /// <summary>The blue a DualShock 4 shows as the first controller: what it is sent to "give its light back" (it has no report
    /// that hands the light bar back to the controller).</summary>
    public const int Ds4Own = 0x000040;

    static byte[] DsBluetooth(byte[] common, int sequence)
    {
        var p = new byte[77];
        p[0] = (byte)((sequence & 0x0F) << 4);
        p[1] = 0x10;
        common.CopyTo(p, 2);
        var crc = Crc32(0xA2, 0x31, p.AsSpan(0, 73));
        p[73] = (byte)crc;
        p[74] = (byte)(crc >> 8);
        p[75] = (byte)(crc >> 16);
        p[76] = (byte)(crc >> 24);
        return p;
    }

    /// <summary>The light bar has no brightness of its own: each channel of the color scaled to <paramref name="percent"/>, rounded to the nearest (0 = off, 100 = the color).</summary>
    public static int Scale(int rgb, int percent)
    {
        int Channel(int shift) => (((rgb >> shift) & 0xFF) * Math.Clamp(percent, 0, 100) + 50) / 100;
        return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }

    /// <summary>CRC-32 (the zlib one) of the two seed bytes followed by <paramref name="data"/>.</summary>
    internal static uint Crc32(byte first, byte second, ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        void Add(byte b)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        Add(first);
        Add(second);
        foreach (var b in data) Add(b);
        return ~crc;
    }

    /// <summary>The USB rate nearest to the reports counted (a 0.5 s count is a few percent off).</summary>
    public static int Rate(int reports, double seconds) =>
        new[] { 125, 250, 500, 1000, 2000, 4000, 8000 }.MinBy(r => Math.Abs(Math.Log(reports / seconds / r)));
}

/// <summary>
/// Battery, the light bar (Off or a color) over USB or Bluetooth, and over USB the polling rate it reports at, counted from its input
/// reports. The rate isn't a setting: the controller asks USB for it, and changing it takes a filter driver.
/// </summary>
public sealed class PlayStationDriver : PeripheralDriver
{
    // The light bar can't be read back: the last color (unscaled) and brightness sent by this process, per device (none = never sent).
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (int Rgb, int Percent)> Sent = new();
    static int _sequence; // the DualSense's Bluetooth report counter
    readonly HidCollection _gamepad;

    PlayStationDriver(HidDevice d, HidCollection gamepad)
        : base(d, "PlayStation", PlayStationCodec.IsDualSense(d.ProductId) ? "DualSense" : "DualShock 4",
            // DualShock 4 v2: battery, rate and light bar checked on its cable; marked tested over Bluetooth too by the maintainer, who owns it (2026-12-04)
            tested: d.ProductId == 0x09CC) => _gamepad = gamepad;

    public static PlayStationDriver? Claim(HidDevice d) =>
        d.VendorId == 0x054C && (PlayStationCodec.IsDualShock4(d.ProductId) || PlayStationCodec.IsDualSense(d.ProductId))
        && d.Collections.FirstOrDefault(c => c.UsagePage == 0x01 && c.Usage == 0x05) is { } g ? new PlayStationDriver(d, g) : null;

    // Every model has a light bar (DualShock 4: output report 05 on its cable, 11 with a CRC over Bluetooth; DualSense: 02, and 31 with a
    // CRC over Bluetooth); the rate is counted on the cable only.
    public override PeripheralKind Kind => PeripheralKind.Controller;
    public override PeripheralConnection? Connection => Device.Bluetooth ? PeripheralConnection.Bluetooth : PeripheralConnection.Wired;
    public override IReadOnlySet<PeripheralSetting> Writable => new HashSet<PeripheralSetting> { PeripheralSetting.Lighting, PeripheralSetting.Brightness };
    public override IReadOnlyList<LightingEffect> Effects => new[] { LightingEffect.Off, LightingEffect.Static };

    public override PeripheralState Read()
    {
        if (Device.Bluetooth) return new() { Name = Model, Battery = ReadBattery(), Lighting = LightingNow(), Brightness = Percent() };
        var (battery, hz) = With(_gamepad, true, t =>
        {
            t.FlushQueue();
            PeripheralBattery? b = null;
            var reports = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 500)
                if (t.Read(100) is { } r && r[0] == 0x01) { reports++; b ??= PlayStationCodec.Decode(Device.ProductId, r); }
            return (b, reports > 10 ? PlayStationCodec.Rate(reports, clock.Elapsed.TotalSeconds) : (int?)null);
        });
        return new()
        {
            Name = Model, Battery = battery,
            Polling = hz is { } h ? new PeripheralPolling(h, new[] { h }) : null,
            Lighting = LightingNow(), Brightness = Percent(),
        };
    }

    PeripheralLighting LightingNow() => Sent.TryGetValue(Device.Key, out var s)
        ? new PeripheralLighting(s.Rgb == 0 ? LightingEffect.Off : LightingEffect.Static, s.Rgb == 0 ? null : s.Rgb)
        : new PeripheralLighting(LightingEffect.Static, null);

    int Percent() => Sent.TryGetValue(Device.Key, out var s) ? s.Percent : 100;

    /// <summary>Over Bluetooth the controller only sends its full reports (and takes the full output report) after this feature report is read.</summary>
    public static void FullReports(IHidTransport t)
    {
        try { t.GetFeature(0x05, 41); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or ArgumentException)
        { Persistence.Log.Warn($"PlayStation controller: the calibration report couldn't be read over Bluetooth: {ex.Message}"); }
    }

    public override PeripheralState SetLighting(LightingEffect effect, int color)
    {
        Require(effect is LightingEffect.Off or LightingEffect.Static, Txt.PeriLightBar);
        return SetLightBar(effect == LightingEffect.Off ? 0 : color, Percent());
    }

    /// <summary>The light bar's color stays as chosen; only what is sent is scaled, so 100 % gives the color back.</summary>
    public override PeripheralState SetBrightness(int percent)
    {
        Require(percent is >= 0 and <= 100, Txt.PeriBrightnessRange);
        Require(Sent.TryGetValue(Device.Key, out var now), Txt.PeriLightBarColorFirst); // nothing to scale before a color is chosen here
        return SetLightBar(now.Rgb, percent);
    }

    /// <summary>The light bar at <paramref name="rgb"/> (0 = off) scaled to <paramref name="percent"/>: what KOS Engine's gamemode sends.</summary>
    public PeripheralState SetLightBar(int rgb, int percent)
    {
        rgb &= 0xFFFFFF;
        var sent = PlayStationCodec.Scale(rgb, percent);
        With(_gamepad, true, t =>
        {
            WriteLightBar(t, Device.ProductId, Device.Bluetooth, sent);
            return 0;
        });
        Sent[Device.Key] = (rgb, Math.Clamp(percent, 0, 100));
        return Read();
    }

    /// <summary>
    /// The light bar's output reports on an open controller: what <see cref="SetLightBar"/> sends, also for KOS Engine's couch mode,
    /// which has the controller open already. <paramref name="rgb"/> null: the controller's own light back (a DualSense is told
    /// so; a DualShock 4 is sent <see cref="PlayStationCodec.Ds4Own"/>). Output reports only: nothing is kept in the controller.
    /// </summary>
    public static void WriteLightBar(IHidTransport t, ushort productId, bool bluetooth, int? rgb, int timeoutMs = HidHandle.DefaultTimeout)
    {
        if (bluetooth) FullReports(t);
        if (PlayStationCodec.IsDualShock4(productId))
        {
            var colour = rgb ?? PlayStationCodec.Ds4Own;
            if (bluetooth) t.Write(0x11, PlayStationCodec.Ds4LightBarBluetooth(colour), timeoutMs);
            else t.Write(0x05, PlayStationCodec.Ds4LightBar(colour), timeoutMs);
            return;
        }
        if (rgb is not { } sent)
        {
            if (bluetooth) t.Write(0x31, PlayStationCodec.DsLightBarOwnBluetooth(Interlocked.Increment(ref _sequence)), timeoutMs);
            else t.Write(0x02, PlayStationCodec.DsLightBarOwn(), timeoutMs);
            return;
        }
        // The DualSense keeps its own colour until the light bar is set up (each time: a reconnected controller has its own again)
        foreach (var setup in new[] { true, false })
            if (bluetooth) t.Write(0x31, PlayStationCodec.DsLightBarBluetooth(sent, Interlocked.Increment(ref _sequence), setup), timeoutMs);
            else t.Write(0x02, PlayStationCodec.DsLightBar(sent, setup), timeoutMs);
    }

    public override PeripheralBattery? ReadBattery() => With(_gamepad, true, t =>
    {
        var end = Environment.TickCount64 + (Device.Bluetooth ? 1500 : 500);
        var switched = false;
        while (Environment.TickCount64 < end)
        {
            if (t.Read(100) is not { } r) continue;
            if (PlayStationCodec.Decode(Device.ProductId, r, Device.Bluetooth) is { } b) return b;
            // Only the reduced report comes in: ask once for the full ones.
            if (Device.Bluetooth && r[0] == 0x01 && !switched) { switched = true; FullReports(t); }
        }
        return null;
    });
}
