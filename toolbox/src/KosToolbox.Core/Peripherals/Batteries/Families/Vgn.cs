using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Odm;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// VGN / VXE / Dragonfly mice and keyboard dongles, by VGN's own families: each family has its collection (page, usage, report id) and
/// one "Get" request. Offsets with the report id at [0]:
/// Da (FF02:0002, report 08): KOS's report-8 request 08 04 .. 49; reply 08 04 .. [6] percent, [7] charging (no checksum check).
/// King (FF10:0010, report 20): 20 11 00 01 01 00 01 00 08; reply [8] 08, [16] bit 1 set = wireless (clear = cable, charging), [17] percent.
/// Kc2 (FFC1:0001, written as report B3, answered on B3 or B5): B3 06; reply [1] 06, [20] low 7 bits percent.
/// LdMs (FFA0:0002, report A0): A0 02 25; reply A0 02 25 [3] percent, or the pushed A0 50 status with [8] percent ([2] [3] zero = cable).
/// Yongjiaxin (FF01:0010, unnumbered): 00 55 30; reply 00 55 30 .. [9] percent, [10] 01 = cable (charging).
/// Tjx (FF01:0010, report F0): F0 30 02 00 02; reply F0 30 02 .. [4] length ≥ 2, [8] percent, [9] 01 charging.
/// Beiying dongle (FF02:0002, report 13): 13 4A 01 00.. sum, sum = (0x13 + Σ) at [19]; reply 13 4A .. [5] percent.
/// A first request waits 1 s, a second one 0.5 s (the source's retry, shortened to fit 1.5 s); the Da online probe (command 03) is not sent.
/// Wire facts from Wireless Battery src/drivers/vgn_client.cpp, vgn_protocol.cpp and vgn_table.inc at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class VgnBattery
{
    public enum Family { Da, King, Kc2, LdMs, Yongjiaxin, Tjx, BeiyingDongle }

    public static (byte ReportId, byte[] Payload) Request(Family f) => f switch
    {
        Family.Da => (Report8Codec.ReportId, Report8Codec.Request(Report8Codec.Battery)),
        Family.King => (0x20, new byte[] { 0x11, 0x00, 0x01, 0x01, 0x00, 0x01, 0x00, 0x08 }),
        Family.Kc2 => (0xB3, new byte[] { 0x06 }),
        Family.LdMs => (0xA0, new byte[] { 0x02, 0x25 }),
        Family.Yongjiaxin => (0x00, new byte[] { 0x55, 0x30 }),
        Family.Tjx => (0xF0, new byte[] { 0x30, 0x02, 0x00, 0x02 }),
        _ => (0x13, BeiyingRequest()),
    };

    static byte[] BeiyingRequest()
    {
        var p = new byte[19];
        p[0] = 0x4A;
        p[1] = 0x01;
        p[18] = (byte)(0x13 + BatteryIo.Sum(p.AsSpan(0, 18)));
        return p;
    }

    /// <summary>The level of <paramref name="f"/>'s reply (report id at [0]), or null when the report isn't one.</summary>
    public static PeripheralBattery? Decode(Family f, ReadOnlySpan<byte> r)
    {
        static bool Level(byte b) => b <= 100;
        switch (f)
        {
            case Family.Da:
                return r.Length >= 10 && r[0] == Report8Codec.ReportId && r[1] == Report8Codec.Battery && Level(r[6]) ? Report8Codec.DecodeBattery(r) : null;
            case Family.King:
                if (r.Length < 18 || r[0] != 0x20 || r[8] != 0x08 || !Level(r[17])) return null;
                return new PeripheralBattery(r[17], (r[16] & 0x02) == 0);
            case Family.Kc2:
                return r.Length >= 21 && r[0] is 0xB3 or 0xB5 && r[1] == 0x06 && Level((byte)(r[20] & 0x7F)) ? new PeripheralBattery(r[20] & 0x7F, null) : null;
            case Family.LdMs:
                if (r.Length < 4 || r[0] != 0xA0) return null;
                if (r[1] == 0x02 && r[2] == 0x25 && Level(r[3])) return new PeripheralBattery(r[3], null);
                if (r.Length >= 9 && r[1] == 0x50 && Level(r[8])) return new PeripheralBattery(r[8], r[2] == 0 && r[3] == 0);
                return null;
            case Family.Yongjiaxin:
                return r.Length >= 11 && r[0] == 0x00 && r[1] == 0x55 && r[2] == 0x30 && Level(r[9]) ? new PeripheralBattery(r[9], r[10] == 0x01) : null;
            case Family.Tjx:
                return r.Length >= 10 && r[0] == 0xF0 && r[1] == 0x30 && r[2] == 0x02 && r[4] >= 2 && Level(r[8]) ? new PeripheralBattery(r[8], r[9] == 0x01) : null;
            default:
                return r.Length >= 6 && r[0] == 0x13 && r[1] == 0x4A && Level(r[5]) ? new PeripheralBattery(r[5], null) : null;
        }
    }

    static PeripheralBattery? Read(IHidTransport t, Family f)
    {
        var (id, payload) = Request(f);
        foreach (var timeout in new[] { 1000, 500 })
            if (BatteryIo.Ask(t, id, payload, timeout, r => Decode(f, r) is not null) is { } r) return Decode(f, r);
        return null;
    }

    /// <summary>The family's collection, with room for its request and the reply bytes it reads.</summary>
    static bool Accept(Family f, HidCollection c)
    {
        var (page, usage, output, input) = f switch
        {
            Family.Da => (0xFF02, 0x0002, 17, 17),
            Family.King => (0xFF10, 0x0010, 9, 18),
            Family.Kc2 => (0xFFC1, 0x0001, 8, 21),
            Family.LdMs => (0xFFA0, 0x0002, 8, 9),
            Family.Yongjiaxin => (0xFF01, 0x0010, 8, 11),
            Family.Tjx => (0xFF01, 0x0010, 8, 10),
            _ => (0xFF02, 0x0002, 20, 8),
        };
        return c.UsagePage == page && c.Usage == usage && c.OutputLength >= output && c.InputLength >= input;
    }

    static VendorBatteryModel M(ushort vid, Family f, string name, params ushort[] pids) =>
        new(vid, pids, name, f is Family.Tjx or Family.BeiyingDongle ? PeripheralKind.Keyboard : PeripheralKind.Mouse,
            c => Accept(f, c), t => Read(t, f), Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        M(0x3554, Family.Da, "VGN wireless mouse", 0xF502, 0xF503, 0xF50A, 0xF50B, 0xFB49, 0xFB58),
        M(0x3554, Family.Da, "VGN F1 SE", 0xF511, 0xFB50, 0xFB51),
        M(0x3554, Family.Da, "VGN Y2 Ultra", 0xFB3D, 0xFB3E),
        M(0x3554, Family.Da, "VGN UFO Pro", 0xFB4A),
        M(0x3554, Family.Da, "VGN UFO Ultra", 0xFB4B),
        M(0x3554, Family.Da, "VGN Y2 Master", 0xFB52, 0xFB53),
        M(0x3554, Family.Da, "VGN Y2 Pro Max", 0xFB54, 0xFB55),
        M(0x3554, Family.Da, "VGN F2 Master", 0xFB56, 0xFB57),
        M(0x3554, Family.Da, "VGN Dragonfly 3 Master", 0xFB59),
        M(0x391D, Family.Da, "VGN Dragonfly 3 Master", 0x1005),
        M(0x391D, Family.Da, "VGN Dragonfly 3 MasterGT", 0x101D, 0x1A1A),
        M(0x391D, Family.Da, "VGN Dragonfly F2 MasterGT", 0x1032, 0x102D),
        M(0x391D, Family.Da, "VGN Dragonfly Y2 V2 MasterGT", 0x1034, 0x1A2F),
        M(0x391D, Family.Da, "VGN Dragonfly F2 Turbo", 0x1035, 0x1A30),
        M(0x391D, Family.Da, "VGN Dragonfly F2 Turbo+", 0x1036, 0x1A31),
        M(0x391D, Family.Da, "VGN Dragonfly F1 V2 SE+", 0x1038, 0x1A32),
        M(0x391D, Family.Da, "VGN Dragonfly 3 MINI SE+", 0x1A33, 0x1039),
        M(0x391D, Family.Da, "VGN wireless mouse", 0x1A05),
        M(0x372E, Family.King, "VGN Dragonfly King", 0x10AC, 0x10AD),
        M(0x9981, Family.King, "VGN Dragonfly King", 0x6002, 0x7002),
        M(0x391D, Family.Kc2, "VGN Dragonfly 3 Turbo", 0x1023),
        M(0x391D, Family.Kc2, "VGN Dragonfly 3 Turbo+", 0x1024),
        M(0x391D, Family.Kc2, "VGN Dragonfly F1 V5 Turbo", 0x1025),
        M(0x391D, Family.Kc2, "VGN Dragonfly F1 V5 Turbo+", 0x1026),
        M(0x391D, Family.Kc2, "VGN Dragonfly 3 MINI Turbo", 0x103C),
        M(0x391D, Family.Kc2, "VGN Dragonfly 3 MINI Turbo+", 0x103D),
        M(0x391D, Family.Kc2, "VGN Dragonfly F1 V5 Air Turbo", 0x1042),
        M(0x391D, Family.Kc2, "VGN Dragonfly F1 V5 Air Turbo+", 0x1043),
        M(0x391D, Family.Kc2, "VGN Dragonfly 3 RT+", 0x1045),
        M(0x391D, Family.LdMs, "VGN Dragonfly F1 V2 Extreme", 0x101B, 0x1A18),
        M(0x391D, Family.LdMs, "VGN Falcon3 Extreme", 0x102E, 0x1A2A),
        M(0x391D, Family.LdMs, "VGN Falcon3 Extreme+", 0x1037, 0x1A29),
        M(0x3837, Family.Yongjiaxin, "VGN Dragonfly 3 SE", 0x4042),
        M(0x391D, Family.Yongjiaxin, "VGN Dragonfly 3 SE", 0x1001, 0x1A01),
        M(0x391D, Family.Yongjiaxin, "VGN Dragonfly 3 Pro", 0x1003, 0x1A03),
        M(0x391D, Family.Yongjiaxin, "VGN Dragonfly Y2 V2 Pro", 0x100A),
        M(0x391D, Family.Yongjiaxin, "VGN Dragonfly Y2 V2 Plus", 0x100B),
        M(0x391D, Family.Yongjiaxin, "VGN Dragonfly F1 V2 Pro", 0x1017),
        M(0x391D, Family.Yongjiaxin, "VGN Dragonfly F1 V2 SE", 0x1019),
        M(0x391D, Family.Yongjiaxin, "VGN wireless mouse", 0x1A09, 0x1A0A, 0x1A14, 0x1A16),
        M(0xA8A4, Family.Tjx, "VGN N87", 0x2355),
        M(0x258A, Family.BeiyingDongle, "VGN V98 Pro V3", 0x024F, 0x027F),
        M(0x258A, Family.BeiyingDongle, "VGN V87 V2", 0x027B),
        M(0x391D, Family.BeiyingDongle, "VGN N75 V2", 0x2A01),
        M(0x391D, Family.BeiyingDongle, "VGN V108", 0x2A02),
    };
}
