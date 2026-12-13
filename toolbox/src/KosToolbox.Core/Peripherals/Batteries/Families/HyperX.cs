using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// HyperX headsets and Pulsefire mice (HP 03F0, Kingston 0951), read-only queries on output reports; every read stops at the first silent
/// query and all of them share <see cref="BatteryIo.MaxSilentMs"/>:
/// <list type="bullet">
/// <item>Cloud III Wireless (third id) / Cloud II Core Wireless: 66 82 → [2] link, 66 8A → [2] = 1 charging, 66 89 → [4] percent; 800 ms.</item>
/// <item>Cloud II Wireless (HP) / Cloud Flight for PS (FF90:0303): 06 FF BB 02 → [7] percent; 06 FF BB 03 → [4] = 1 charging; 1 s.</item>
/// <item>Cloud II Wireless (Kingston) / Cloud Flight S (FF13:0001, 62 bytes): 06 00 02 00 9A 00 00 68 4A 8E 0A 00 00 00 BB cmd 00, reply
/// 0B .. BB cmd: 02 → [7] percent, 03 → [4] = 1 charging; 1 s. The Kingston dongle takes one write per handle, after an input report 06
/// is read on the same handle, so only its level is asked.</item>
/// <item>Cloud Alpha Wireless: 21 BB 03 → [3] = 1 offline; 21 BB 0C → [3] = 1 charging; 21 BB 0B → [3] percent; 1 s.</item>
/// <item>Cloud Alpha 2 Wireless, Pulsefire Haste 2 family, Saga Pro: 52 01 → 53 01 [2] link; 50 02 → 51 02 [2] percent, [3] 1 charging (2
/// = charged and still on power, mice only); 1 s. FF .. from a mouse dongle = not ready yet; asked again, 4 tries at most.</item>
/// <item>Pulsefire Haste (original) and Dart: unnumbered 51 (report id 0), reply 51 ..; Haste [5] percent 1–100, [6] 1 or 2 charging (800
/// ms); Dart only 51 00 00 03 [5] percent, [6] 1 charging (1 s).</item>
/// <item>Cloud III S Wireless / Cloud Stinger 3 Wireless (64/64): 0C 02 03 01 00 cmd → [5] cmd, [6] value (FF invalid): 02 → 2 linked, 06 →
/// percent, 48 → 1 charging, 2 full; 1 s.</item>
/// </list>
/// Wire facts from Wireless Battery src/drivers/hyperx.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class HyperXBattery
{
    public static readonly byte[] KingstonFrame = { 0x00, 0x02, 0x00, 0x9A, 0x00, 0x00, 0x68, 0x4A, 0x8E, 0x0A, 0x00, 0x00, 0x00, 0xBB };

    static readonly PeripheralBattery Off = new(null, null, Asleep: true);

    /// <summary>The 16-byte Kingston payload after report id 06 for <paramref name="command"/> (02 level, 03 charging).</summary>
    public static byte[] KingstonRequest(byte command) => KingstonFrame.Concat(new byte[] { command, 0x00 }).ToArray();

    public static bool Cloud3Reply(ReadOnlySpan<byte> r, byte command) => r.Length >= 5 && r[0] == 0x66 && r[1] == command;
    public static bool Cloud2Reply(ReadOnlySpan<byte> r, byte command) => r.Length >= 8 && r[0] == 0x06 && r[1] == 0xFF && r[2] == 0xBB && r[3] == command;
    public static bool KingstonReply(ReadOnlySpan<byte> r, byte command) => r.Length >= 8 && r[0] == 0x0B && r[2] == 0xBB && r[3] == command;
    public static bool AlphaReply(ReadOnlySpan<byte> r, byte command) => r.Length >= 4 && r[0] == 0x21 && r[2] == command;
    public static bool NgenuityReply(ReadOnlySpan<byte> r, byte command, byte sub) => r.Length >= 8 && r[0] == command + 1 && r[1] == sub;
    public static bool Cloud3SReply(ReadOnlySpan<byte> r, byte command) => r.Length >= 7 && r[0] == 0x0C && r[5] == command && r[6] != 0xFF;
    public static bool UnnumberedReply(ReadOnlySpan<byte> r) => r.Length >= 7 && r[1] == 0x51;

    /// <summary>Haste 2 / Saga Pro / Alpha 2 battery reply 51 02: [2] percent, [3] 1 charging (<paramref name="mouse"/>: 2 = charged on power, counted as charging).</summary>
    public static PeripheralBattery? NgenuityBattery(ReadOnlySpan<byte> r, bool mouse) =>
        r[2] <= 100 ? new PeripheralBattery(r[2], r[3] == 1 || mouse && r[3] == 2) : null;

    /// <summary>Original Pulsefire Haste: [5] percent 1–100 (0 and FF: not available, e.g. on the cable), [6] 1 charging, 2 full.</summary>
    public static PeripheralBattery? HasteBattery(ReadOnlySpan<byte> r) =>
        r[5] is >= 1 and <= 100 ? new PeripheralBattery(r[5], r[6] is 1 or 2) : null;

    /// <summary>Pulsefire Dart: a level only in the 51 00 00 03 layout; other heartbeat replies (51 00 02 EC 05 ..) carry none.</summary>
    public static PeripheralBattery? DartBattery(ReadOnlySpan<byte> r) =>
        r[2] == 0 && r[3] == 0 && r[4] == 3 && r[5] <= 100 ? new PeripheralBattery(r[5], r[6] == 1) : null;

    /// <summary>Queries on one collection within one budget: each waits its own timeout or what is left, whichever is less.</summary>
    sealed class Session(IHidTransport t)
    {
        readonly long _end = BatteryIo.Now() + BatteryIo.MaxSilentMs;

        public byte[]? Ask(byte reportId, byte[] payload, int timeoutMs, Func<byte[], bool> accept) =>
            _end - BatteryIo.Now() is var left and > 0 ? BatteryIo.Ask(t, reportId, payload, (int)Math.Min(timeoutMs, left), accept) : null;
    }

    static PeripheralBattery? Cloud3(IHidTransport t)
    {
        var s = new Session(t);
        byte[]? Q(byte cmd) => s.Ask(0x66, new[] { cmd }, 800, r => Cloud3Reply(r, cmd));
        if (Q(0x82) is not { } link) return null;
        if (link[2] == 0) return Off;
        bool? charging = Q(0x8A) is { } c ? c[2] == 1 : null;
        return Q(0x89) is { } b && VendorBatteryCodec.HyperXPercent(b) is { } p ? new PeripheralBattery(p, charging) : null;
    }

    static PeripheralBattery? Cloud2(IHidTransport t)
    {
        var s = new Session(t);
        byte[]? Q(byte cmd) => s.Ask(0x06, new byte[] { 0xFF, 0xBB, cmd }, 1000, r => Cloud2Reply(r, cmd));
        if (Q(0x02) is not { } b || b[7] > 100) return null;
        return new PeripheralBattery(b[7], Q(0x03) is { } c ? c[4] == 1 : null);
    }

    static Func<IHidTransport, PeripheralBattery?> Kingston(bool levelOnly) => t =>
    {
        var s = new Session(t);
        byte[]? Q(byte cmd) => s.Ask(0x06, KingstonRequest(cmd), 1000, r => KingstonReply(r, cmd));
        if (levelOnly) Prime(t);
        if (Q(0x02) is not { } b || b[7] > 100) return null;
        return new PeripheralBattery(b[7], levelOnly ? null : Q(0x03) is { } c ? c[4] == 1 : null);
    };

    /// <summary>The Kingston Cloud II dongle ignores a write on a handle that hasn't fetched an input report 06 first; a failed fetch is ignored.</summary>
    static void Prime(IHidTransport t)
    {
        try { t.GetInputReport(0x06); }
        catch (System.ComponentModel.Win32Exception) { } // a failed fetch is ignored: the query after it tells
    }

    static PeripheralBattery? Alpha(IHidTransport t)
    {
        var s = new Session(t);
        byte[]? Q(byte cmd) => s.Ask(0x21, new byte[] { 0xBB, cmd }, 1000, r => AlphaReply(r, cmd));
        if (Q(0x03) is not { } link) return null;
        if (link[3] == 0x01) return Off;
        bool? charging = Q(0x0C) is { } c ? c[3] == 1 : null;
        return Q(0x0B) is { } b && b[3] <= 100 ? new PeripheralBattery(b[3], charging) : null;
    }

    static PeripheralBattery? Alpha2(IHidTransport t)
    {
        var s = new Session(t);
        if (s.Ask(0x52, new byte[] { 0x01 }, 1000, r => NgenuityReply(r, 0x52, 0x01)) is not { } link) return null;
        if (link[2] == 0) return Off;
        return s.Ask(0x50, new byte[] { 0x02 }, 1000, r => NgenuityReply(r, 0x50, 0x02)) is { } b ? NgenuityBattery(b, mouse: false) : null;
    }

    static Func<IHidTransport, PeripheralBattery?> Haste2(bool cable) => t =>
    {
        var s = new Session(t);
        var link = s.Ask(0x52, new byte[] { 0x01 }, 1000, r => NgenuityReply(r, 0x52, 0x01));
        if (!cable && link is not null && link[2] == 0) return Off;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            if (s.Ask(0x50, new byte[] { 0x02 }, 1000, r => r.Length > 0 && r[0] == 0xFF || NgenuityReply(r, 0x50, 0x02)) is not { } b) return null;
            if (b[0] != 0xFF) return NgenuityBattery(b, mouse: true);
            PeripheralDriver.Delay(30); // the dongle is waking the mouse: ask again
        }
        return null;
    };

    static PeripheralBattery? Haste(IHidTransport t) =>
        new Session(t).Ask(0, new byte[] { 0x51 }, 800, r => UnnumberedReply(r)) is { } r ? HasteBattery(r) : null;

    static PeripheralBattery? Dart(IHidTransport t) =>
        new Session(t).Ask(0, new byte[] { 0x51 }, 1000, r => UnnumberedReply(r)) is { } r ? DartBattery(r) : null;

    static PeripheralBattery? Cloud3S(IHidTransport t)
    {
        var s = new Session(t);
        byte[]? Q(byte cmd) => s.Ask(0x0C, new byte[] { 0x02, 0x03, 0x01, 0x00, cmd }, 1000, r => Cloud3SReply(r, cmd));
        if (Q(0x02) is not { } link) return null;
        if (link[6] != 2) return Off;
        int? percent = Q(0x06) is { } b && b[6] <= 100 ? b[6] : null;
        return percent is null ? null : new PeripheralBattery(percent, Q(0x48) is { } c ? c[6] is 1 or 2 : null);
    }

    static VendorBatteryModel Model(ushort vid, string name, PeripheralKind kind, Func<HidCollection, bool> accept,
        Func<IHidTransport, PeripheralBattery?> read, params ushort[] pids) => new(vid, pids, name, kind, accept, read, Tested: true);

    static bool Vendor(HidCollection c) => c.UsagePage >= 0xFF00;

    public static readonly VendorBatteryModel[] Models =
    {
        Model(0x03F0, "HyperX Cloud III Wireless", PeripheralKind.Headset, c => c.OutputLength == 62 && c.InputLength == 62, Cloud3, 0x0FCC),
        Model(0x03F0, "HyperX Cloud II Core Wireless", PeripheralKind.Headset, c => Vendor(c) && c.OutputLength >= 62 && c.InputLength >= 62, Cloud3,
            0x069F, 0x0995, 0x0795),
        Model(0x03F0, "HyperX Cloud II Wireless", PeripheralKind.Headset, c => c.UsagePage == 0xFF90 && c.Usage == 0x0303, Cloud2, 0x0696, 0x018B),
        Model(0x03F0, "HyperX Cloud Flight for PS", PeripheralKind.Headset, c => c.UsagePage == 0xFF90 && c.Usage == 0x0303, Cloud2, 0x0C8C),
        Model(0x0951, "HyperX Cloud II Wireless", PeripheralKind.Headset, c => c.UsagePage == 0xFF13 && c.Usage == 0x0001 && c.OutputLength == 62,
            Kingston(levelOnly: true), 0x1718),
        Model(0x0951, "HyperX Cloud Flight S", PeripheralKind.Headset,
            c => c.UsagePage == 0xFF13 && c.Usage == 0x0001 && c.InputLength == 62 && c.OutputLength == 62, Kingston(levelOnly: false), 0x16EA, 0x16EB),
        Model(0x03F0, "HyperX Cloud Alpha Wireless", PeripheralKind.Headset, c => Vendor(c) && c.OutputLength >= 3, Alpha, 0x098D),
        Model(0x03F0, "HyperX Cloud Alpha 2 Wireless", PeripheralKind.Headset, c => c.UsagePage == 0xFF13 && c.Usage == 0xFF00, Alpha2, 0x08BE),
        Model(0x03F0, "HyperX Pulsefire Haste Wireless", PeripheralKind.Mouse,
            c => c.UsagePage == 0xFF00 && c.Usage == 0x0001 && c.InputLength >= 65 && c.OutputLength >= 65, Haste, 0x028E, 0x048E),
        Model(0x03F0, "HyperX Pulsefire Haste 2 Core Wireless", PeripheralKind.Mouse, Haste2Channel, Haste2(cable: false), 0x0AB5),
        Model(0x03F0, "HyperX Pulsefire Haste 2 Wireless", PeripheralKind.Mouse, Haste2Channel, Haste2(cable: false), 0x0F98),
        Model(0x03F0, "HyperX Pulsefire Haste 2 Wireless", PeripheralKind.Mouse, Haste2Channel, Haste2(cable: true), 0x0D97),
        Model(0x03F0, "HyperX Pulsefire Haste 2 Mini", PeripheralKind.Mouse, Haste2Channel, Haste2(cable: false), 0x0DA0),
        Model(0x03F0, "HyperX Pulsefire Saga Pro", PeripheralKind.Mouse, Haste2Channel, Haste2(cable: false), 0x06BF),
        Model(0x0951, "HyperX Pulsefire Dart", PeripheralKind.Mouse, c => c.UsagePage == 0xFF00 && c.OutputLength >= 2 && c.InputLength >= 6, Dart, 0x16E1),
        Model(0x03F0, "HyperX Cloud III S Wireless", PeripheralKind.Headset, c => c.OutputLength == 64 && c.InputLength == 64, Cloud3S, 0x06BE, 0x02CC),
        Model(0x03F0, "HyperX Cloud Stinger 3 Wireless", PeripheralKind.Headset, c => c.OutputLength == 64 && c.InputLength == 64, Cloud3S, 0x03C6),
    };

    static bool Haste2Channel(HidCollection c) => Vendor(c) && c.OutputLength >= 2 && c.InputLength >= 8;
}
