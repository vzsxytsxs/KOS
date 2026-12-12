using System.ComponentModel;
using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// JBL Quantum headsets (VID 0ECB). HIDV1 (350, 610, 360, 810, 910, 800): get feature 68 (link, 01 = headset connected), then get feature
/// 49 (percent), each a 2-byte report [id][value]; nothing is sent. The reply's id must be the one asked (the firmware answers an unknown
/// id with the previous one); the Quantum 800's 64-byte feature reports are read at full length when the 2-byte read fails. HIDV3 (520,
/// 650, 850, 950 and X): set feature 88 00 DD 01 00 01 00 02 00 0D 00 (get device info of feature 000D), then within 800 ms input report
/// 86 00 DD 01 00 01 .. [10] bit 7 error, [11..12] 0D 00, [13..14] size, [15] bit 7 charging, bits 0–6 percent. Wire facts from Wireless
/// Battery src/drivers/jbl.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class JblBattery
{
    public const byte LinkId = 0x68, LevelId = 0x49, InfoRequestId = 0x88, InfoReplyId = 0x86;
    public const int Hidv3TimeoutMs = 800;

    public static readonly byte[] BatteryInfoRequest = { 0x00, 0xDD, 0x01, 0x00, 0x01, 0x00, 0x02, 0x00, 0x0D, 0x00 };

    /// <summary>The value of a HIDV1 feature reply [id][value], or null when it answers another id.</summary>
    public static byte? Hidv1Value(ReadOnlySpan<byte> r, byte id) => r.Length >= 2 && r[0] == id ? r[1] : null;

    /// <summary>HIDV3 device-info value byte: bit 7 charging, bits 0–6 percent (above 100 is not a reading).</summary>
    public static PeripheralBattery? DecodeInfo(byte info) => (info & 0x7F) <= 100 ? new PeripheralBattery(info & 0x7F, (info & 0x80) != 0) : null;

    /// <summary>Whether an input report is the HIDV3 reply to the battery info request (null: unrelated, keep reading; false: an error reply).</summary>
    public static bool? IsInfoReply(ReadOnlySpan<byte> r)
    {
        if (r[0] != InfoReplyId || r[1] != 0x00 || r[2] != 0xDD || r[3] != 0x01 || r[4] != 0x00 || r[5] != 0x01) return null;
        if ((r[10] & 0x80) != 0) return false;
        return r[11] == 0x0D && r[12] == 0x00 && (r[13] | r[14]) != 0 ? true : null;
    }

    static byte? Get(IHidTransport t, byte id)
    {
        try
        {
            if (Hidv1Value(t.GetFeature(id, 2), id) is { } v) return v;
        }
        catch (Win32Exception) { } // a collection whose feature reports are longer refuses the 2-byte read
        return Hidv1Value(t.GetFeature(id), id);
    }

    static PeripheralBattery? Hidv1(IHidTransport t) =>
        Get(t, LinkId) == 1 && Get(t, LevelId) is { } level and <= 100 ? new PeripheralBattery(level, null) : null;

    static PeripheralBattery? Hidv3(IHidTransport t)
    {
        t.FlushQueue();
        t.SetFeature(InfoRequestId, BatteryInfoRequest);
        var end = BatteryIo.Now() + Hidv3TimeoutMs;
        for (long left; (left = end - BatteryIo.Now()) > 0;)
        {
            if (t.Read((int)Math.Min(left, 100)) is not { } r) continue;
            if (r.Length < 16) return null; // the source gives up on a short report
            switch (IsInfoReply(r))
            {
                case true: return DecodeInfo(r[15]);
                case false: return null;
            }
        }
        return null;
    }

    static VendorBatteryModel V1(ushort pid, string name, Func<HidCollection, bool> accept) =>
        new(0x0ECB, new[] { pid }, name, PeripheralKind.Headset, c => c.FeatureLength >= 2 && accept(c), Hidv1, Tested: true);

    static VendorBatteryModel V3(string name, params ushort[] pids) => new(0x0ECB, pids, name, PeripheralKind.Headset,
        c => c.UsagePage == 0xFF12 && c.FeatureLength >= 11 && c.InputLength >= 16, Hidv3, Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        V1(0x206B, "JBL Quantum 350 Wireless", c => c.Interface == 3 && c.UsagePage == 0x0001 && c.Usage == 0),
        V1(0x205C, "JBL Quantum 610 Wireless", c => c.Interface == 5),
        V1(0x2115, "JBL Quantum 360 Wireless", c => c.Interface == 5 && c.UsagePage == 0x0001 && c.Usage == 0),
        V1(0x2069, "JBL Quantum 810 Wireless", c => c.Interface == 5 && c.UsagePage == 0xFF13 && c.Usage == 0x0001),
        V1(0x2088, "JBL Quantum 910 Wireless", c => c.Interface == 5 && c.UsagePage == 0xFF13 && c.Usage == 0x0001),
        V1(0x203E, "JBL Quantum 800", c => c.Interface == 5 && c.UsagePage == 0xFF00 && c.Usage == 0x0001),
        V3("JBL Quantum 650 Wireless", 0x2125, 0x2126),
        V3("JBL Quantum 650X Wireless", 0x213B, 0x213D),
        V3("JBL Quantum 950 Wireless", 0x2127, 0x2128),
        V3("JBL Quantum 950X Wireless", 0x213E, 0x2140),
        V3("JBL Quantum 520 Wireless", 0x218D, 0x218E),
        V3("JBL Quantum 520X Wireless", 0x21A7, 0x21A9),
        V3("JBL Quantum 850 Wireless", 0x219A, 0x219B),
    };
}
