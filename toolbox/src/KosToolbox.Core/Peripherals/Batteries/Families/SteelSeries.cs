using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// SteelSeries headsets and mice KOS's VendorBatteryDriver doesn't list yet, each with a read-only status request. Unnumbered replies
/// (written with report id 0) carry the id 0 at [0], so their bytes sit one later than in the source:
/// Arctis 1 (FF43:0202): 06 12 → [2] 01 offline, [3] percent. Arctis 9 (interface 0): 00 20 → [4] raw 0x64–0x9A, [5] 01 charging.
/// Arctis Pro Wireless (interface 0): 00 41 AA → [1] 02 offline; 00 40 AA → [1] level 0–4.
/// Arctis Nova Pro Wireless base stations (interface 4, FFC0:0001): 06 B0 → [6] level 0–8, [15] 01 off / 02 charging.
/// Nova family (FFC0:0001): 00 B0 → a status block whose layout depends on the model (see <see cref="Nova"/>).
/// Arctis Nova Pro Omni (FFC0:0001): 01 B0 → [6] level (99 = full), [14] 08 headset linked, [15] 01 off / 02 charging.
/// Aerox / Prime (interface 3): 00 92 on the cable, 00 D2 through the receiver, resent every 100 ms for 1 s until the command is echoed
/// at [1]; [2] = (percent / 5 + 1) | charging &lt;&lt; 7 (0 = mouse off, above 21 unknown), or on the Aerox 3 Gen 2 [2] 00 battery / 01
/// charging / 02 full on the cable and [3] percent (FF not measured yet). A receiver's 40 FF means it can't reach the mouse.
/// Rival 650 (interface 0): 00 AA 01 → [1] percent, [3] charging. Rival Pro (interface 2): 00 92 → 92 00 [3] percent.
/// Wire facts from Wireless Battery src/drivers/steelseries.cpp and steelseries_elite.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class SteelSeriesBattery
{
    static readonly PeripheralBattery Off = new(null, null, Asleep: true);
    static int Clamp(int v) => Math.Min(v, 100);

    public static PeripheralBattery Arctis1(ReadOnlySpan<byte> r) => r[2] == 0x01 ? Off : new PeripheralBattery(Clamp(r[3]), null);

    public static PeripheralBattery Arctis9(ReadOnlySpan<byte> r) => new(VendorBatteryCodec.Map(r[4], 0x64, 0x9A), r[5] == 0x01);

    public static bool ProWirelessOnline(ReadOnlySpan<byte> r) => r[1] != 0x02;

    public static int? ProWirelessPercent(ReadOnlySpan<byte> r) => r[1] <= 4 ? VendorBatteryCodec.Map(r[1], 0, 4) : null;

    public enum NovaLayout { Arctis7Plus, Nova5, GameBuds, Nova7, Nova7Steps }

    /// <summary>The 00 B0 status block (id 0 at [0]) of the Nova family, per layout.</summary>
    public static PeripheralBattery Nova(ReadOnlySpan<byte> r, NovaLayout layout)
    {
        switch (layout)
        {
            case NovaLayout.Arctis7Plus: // [2] 01 offline, [3] level 0–4, [4] 01 charging
                return r[2] == 0x01 ? Off : new PeripheralBattery(VendorBatteryCodec.Map(r[3], 0, 4), r[4] == 0x01);
            case NovaLayout.Nova5: // Nova 3P Wireless and Nova 5: [2] 02 offline, [4] percent, [5] 01 charging
                return r[2] == 0x02 ? Off : new PeripheralBattery(Clamp(r[4]), r[5] == 0x01);
            case NovaLayout.GameBuds: // [4] / [5] 03 = left / right bud out of the case, levels [6] / [7]; the lower one
                int? level = r[4] == 0x03 ? r[6] : null;
                if (r[5] == 0x03) level = level is { } l ? Math.Min(l, r[7]) : r[7];
                return level is { } v ? new PeripheralBattery(Clamp(v), null) : Off;
            default: // Nova 7: [4] 00 offline, 01 / 02 charging, [3] percent (level 0–4 on the older ids)
                return r[4] == 0x00 ? Off
                    : new PeripheralBattery(layout == NovaLayout.Nova7Steps ? VendorBatteryCodec.Map(r[3], 0, 4) : Clamp(r[3]), r[4] is 0x01 or 0x02);
        }
    }

    /// <summary>An Aerox steps reply (id 0, cmd, level byte): 0 = off (asleep), 1–21 = 0–100 % in 5 % steps, above 21 unknown.</summary>
    public static PeripheralBattery? AeroxSteps(ReadOnlySpan<byte> r) => (r[2] & 0x7F) > 21 ? null : VendorBatteryCodec.SteelSeriesAerox(r[1..]);

    /// <summary>An Aerox 3 Gen 2 reply (id 0, cmd, status, percent); 00 00 from the receiver = mouse off.</summary>
    public static PeripheralBattery? AeroxGen2(ReadOnlySpan<byte> r, bool receiver)
    {
        if (r[2] > 0x02) return null;
        if (receiver && r[2] == 0 && r[3] == 0) return Off;
        return new PeripheralBattery(r[3] <= 100 ? r[3] : null, r[2] != 0x00);
    }

    /// <summary>Whether an input report is a receiver's "can't reach the mouse" (40 FF).</summary>
    public static bool Unreachable(ReadOnlySpan<byte> r) => r[1] == 0x40 && r[2] == 0xFF;

    public static PeripheralBattery? RivalPro(ReadOnlySpan<byte> r) => r[3] <= 100 ? new PeripheralBattery(r[3], null) : null;

    public static PeripheralBattery Omni(ReadOnlySpan<byte> r) =>
        r[14] == 0x08 && r[15] != 0x01 ? new PeripheralBattery(r[6] >= 99 ? 100 : r[6], r[15] == 0x02) : Off;

    static PeripheralBattery? Aerox(IHidTransport t, ushort cablePid, bool gen2)
    {
        var cable = t.Collection.ProductId == cablePid;
        var cmd = (byte)(cable ? 0x92 : 0xD2);
        t.FlushQueue();
        var end = BatteryIo.Now() + 1000;
        for (long left; (left = end - BatteryIo.Now()) > 0;) // the receiver answers only the latest command, so resend every 100 ms
        {
            t.Write(0, new[] { cmd }, (int)Math.Min(left, HidHandle.DefaultTimeout));
            if (BatteryIo.Listen(t, (int)Math.Min(100, end - BatteryIo.Now()), r => r.Length >= 4 && (r[1] == cmd || Unreachable(r))) is not { } reply) continue;
            if (Unreachable(reply)) return Off;
            return gen2 ? AeroxGen2(reply, !cable) : AeroxSteps(reply);
        }
        return null;
    }

    static PeripheralBattery? ProWireless(IHidTransport t)
    {
        if (BatteryIo.Ask(t, 0, new byte[] { 0x41, 0xAA }, 750) is not { } link) return null;
        if (!ProWirelessOnline(link)) return Off;
        return BatteryIo.Ask(t, 0, new byte[] { 0x40, 0xAA }, 750) is { } level && ProWirelessPercent(level) is { } p ? new PeripheralBattery(p, null) : null;
    }

    // Room for the request and for the last reply byte read.
    static bool Iface(HidCollection c, int n) => c.Interface == n && c.OutputLength >= 3 && c.InputLength >= 6;
    static bool Ffc0(HidCollection c) => c.UsagePage == 0xFFC0 && c.Usage == 0x0001 && c.OutputLength >= 2 && c.InputLength >= 17;

    static VendorBatteryModel Headset(ushort[] pids, string name, Func<HidCollection, bool> accept, Func<IHidTransport, PeripheralBattery?> read) =>
        new(0x1038, pids, name, PeripheralKind.Headset, accept, read, Tested: true);

    static VendorBatteryModel NovaModel(string name, NovaLayout layout, params ushort[] pids) =>
        Headset(pids, name, Ffc0, t => BatteryIo.Ask(t, 0, new byte[] { 0xB0 }, 1000) is { Length: >= 8 } r ? Nova(r, layout) : null);

    static VendorBatteryModel AeroxModel(string name, bool gen2, params ushort[] pids) =>
        new(0x1038, pids, name, PeripheralKind.Mouse, c => Iface(c, 3), t => Aerox(t, pids.Length > 1 ? pids[1] : (ushort)0, gen2), Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        Headset(new ushort[] { 0x12B3, 0x12B6, 0x12D7 }, "SteelSeries Arctis 1 Wireless", c => c.UsagePage == 0xFF43 && c.Usage == 0x0202 && c.OutputLength >= 2 && c.InputLength >= 4,
            t => BatteryIo.Ask(t, 0x06, new byte[] { 0x12 }, 1000) is { Length: >= 4 } r ? Arctis1(r) : null),
        Headset(new ushort[] { 0x12C2 }, "SteelSeries Arctis 9", c => Iface(c, 0),
            t => BatteryIo.Ask(t, 0, new byte[] { 0x20 }, 1000) is { Length: >= 6 } r ? Arctis9(r) : null),
        Headset(new ushort[] { 0x1290 }, "SteelSeries Arctis Pro Wireless", c => Iface(c, 0), ProWireless),
        Headset(new ushort[] { 0x12E5, 0x225D }, "SteelSeries Arctis Nova Pro Wireless", c => c.Interface == 4 && Ffc0(c),
            t => BatteryIo.Ask(t, 0x06, new byte[] { 0xB0 }, 1000) is { Length: >= 16 } r ? VendorBatteryCodec.NovaProWireless(r) : null),
        NovaModel("SteelSeries Arctis 7+", NovaLayout.Arctis7Plus, 0x220E, 0x2212, 0x2216, 0x2236),
        NovaModel("SteelSeries Arctis Nova 3P Wireless", NovaLayout.Nova5, 0x2269, 0x226D),
        NovaModel("SteelSeries Arctis Nova 5", NovaLayout.Nova5, 0x2232, 0x2253),
        NovaModel("SteelSeries Arctis GameBuds", NovaLayout.GameBuds, 0x230A),
        NovaModel("SteelSeries Arctis GameBuds X", NovaLayout.GameBuds, 0x2317),
        NovaModel("SteelSeries Arctis Nova 7", NovaLayout.Nova7Steps, 0x2202, 0x2206, 0x220A, 0x223A, 0x227A, 0x22A4),
        NovaModel("SteelSeries Arctis Nova 7", NovaLayout.Nova7, 0x22A1, 0x227E, 0x2258, 0x229E, 0x22AD, 0x22A9, 0x22A5, 0x22A7),
        Headset(new ushort[] { 0x2290, 0x2270 }, "SteelSeries Arctis Nova Pro Omni", Ffc0,
            t => BatteryIo.Ask(t, 0x01, new byte[] { 0xB0 }, 1000, r => r.Length >= 17 && r[0] == 0x01 && r[1] == 0xB0) is { } r ? Omni(r) : null),
        // Receiver first, then its cable.
        AeroxModel("SteelSeries Aerox 3 Wireless CS2 Dragon Lore Edition", false, 0x1878, 0x187A),
        AeroxModel("SteelSeries Aerox 3 Wireless Gen 2", true, 0x1890, 0x1892),
        AeroxModel("SteelSeries Aerox 5 Wireless Destiny 2 Lightfall Edition", false, 0x185C, 0x185E),
        AeroxModel("SteelSeries Prime Mini Wireless", false, 0x1848, 0x184A),
        AeroxModel("SteelSeries Aerox 5 Wireless Diablo IV Edition", false, 0x1860),
        new(0x1038, new ushort[] { 0x172B, 0x1726 }, "SteelSeries Rival 650 Wireless", PeripheralKind.Mouse, c => Iface(c, 0),
            t => BatteryIo.Ask(t, 0, new byte[] { 0xAA, 0x01 }, 300) is { Length: >= 4 } r ? VendorBatteryCodec.SteelSeriesRival(r.AsSpan(1)) : null, Tested: true),
        new(0x1038, new ushort[] { 0x1880 }, "SteelSeries Rival Pro", PeripheralKind.Mouse, c => Iface(c, 2),
            t => BatteryIo.Ask(t, 0, new byte[] { 0x92 }, 500, r => r.Length >= 4 && r[1] == 0x92 && r[2] == 0x00) is { } r ? RivalPro(r) : null, Tested: true),
    };
}
