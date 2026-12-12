using System.ComponentModel;
using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// MCHOSE mice of the M HUB "inverted" protocol on FF01:0001 (feature ≥ 65 bytes): every byte after the report id is sent and answered
/// XOR FF. Request: status command 06 → [1] F9, padding FF; report 12 first, then 11 (the A5 Ultra only on 11); 120 ms between set and
/// get, 100 ms between attempts, sent again for every attempt. Reply [1] F9, payload p = [2..12] XOR FF: p0–1 paired vendor id, p2–3
/// model, p8 flags, p9 level, p10 charging. An all-zero payload is the receiver saying its mouse is asleep. The paired vendor id must be
/// the dongle's (or 41E4 on a 3837 dongle, or 3837 model 4016 for the L7 Ultra+ on 5253:1020); the A5 Ultra's is 0001 or 0BDA with model
/// 4762, level 0 = asleep. Wire facts from Wireless Battery src/drivers/mchose.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class MchoseHubBattery
{
    public const byte Status = 0x06, Inverted = Status ^ 0xFF;

    /// <summary>The payload after the report id for a feature report of <paramref name="featureLength"/> bytes.</summary>
    public static byte[] Request(int featureLength)
    {
        var p = new byte[featureLength - 1];
        Array.Fill(p, (byte)0xFF);
        p[0] = Inverted;
        return p;
    }

    static bool IsA5Ultra(ushort vid, ushort pid) => vid == 0x0BDA && pid == 0x4762;

    /// <summary>The battery in a reply on <paramref name="reportId"/> to the dongle <paramref name="vid"/>:<paramref name="pid"/>, or null when it isn't one.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, byte reportId, ushort vid, ushort pid)
    {
        if (r.Length < 13 || r[0] != reportId || r[1] != Inverted) return null;
        Span<byte> p = stackalloc byte[11];
        for (var i = 0; i < p.Length; i++) p[i] = (byte)(r[2 + i] ^ 0xFF);
        if (!p.ContainsAnyExcept((byte)0)) return new PeripheralBattery(null, null, Asleep: true);
        int paired = p[0] | p[1] << 8, model = p[2] | p[3] << 8;
        if (IsA5Ultra(vid, pid))
        {
            if (paired is not (0x0001 or 0x0BDA) || model != 0x4762 || p[9] > 100) return null;
            if (p[9] == 0) return new PeripheralBattery(null, null, Asleep: true);
        }
        else if (paired != vid && !(vid == 0x3837 && paired == 0x41E4) && !(vid == 0x5253 && pid == 0x1020 && paired == 0x3837 && model == 0x4016))
            return null;
        return p[9] <= 100 ? new PeripheralBattery(p[9], p[10] != 0) : null;
    }

    static PeripheralBattery? Read(IHidTransport t)
    {
        var c = t.Collection;
        var end = BatteryIo.Now() + BatteryIo.MaxSilentMs; // the source tries 5 times per report; as many as fit in the budget
        var request = Request(c.FeatureLength);
        foreach (var report in IsA5Ultra(c.VendorId, c.ProductId) ? new byte[] { 0x11 } : new byte[] { 0x12, 0x11 })
        {
            PeripheralBattery? asleep = null;
            for (var attempt = 0; attempt < 5 && BatteryIo.Now() + (attempt > 0 ? 220 : 120) <= end; attempt++)
            {
                if (attempt > 0) PeripheralDriver.Delay(100);
                try { t.SetFeature(report, request); }
                catch (Win32Exception) { break; } // a receiver without this report refuses it: try the other one
                PeripheralDriver.Delay(120);
                byte[] reply;
                try { reply = t.GetFeature(report); }
                catch (Win32Exception) { continue; }
                if (Decode(reply, report, c.VendorId, c.ProductId) is not { } b) continue;
                if (!b.Asleep) return b;
                asleep = b;
            }
            if (asleep is not null) return asleep; // this report is the one it answers: don't try the other
        }
        return null;
    }

    static bool Status01(HidCollection c) => c.UsagePage == 0xFF01 && c.Usage == 0x0001 && c.FeatureLength >= 65;

    static bool A5Ultra(HidCollection c) => Status01(c) && c.Product?.Trim().ToLowerInvariant() is "a5 ultra" or "mchose a5 ultra";

    static VendorBatteryModel Model(ushort vid, ushort pid, string name) => new(vid, new[] { pid }, name, PeripheralKind.Mouse, Status01, Read, Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        Model(0x5253, 0x1020, "MCHOSE wireless mouse"),
        Model(0x3837, 0x100C, "MCHOSE A5 V2 Ultra"),
        Model(0x3837, 0x100B, "MCHOSE A7 V2 Ultra+"),
        Model(0x3837, 0x1001, "MCHOSE K7 Ultra"),
        Model(0x3837, 0x100A, "MCHOSE wireless mouse"),
        Model(0x3837, 0x1012, "MCHOSE wireless mouse"),
        new(0x0BDA, new ushort[] { 0x4762 }, "MCHOSE A5 Ultra", PeripheralKind.Mouse, A5Ultra, Read, Tested: true),
    };
}
