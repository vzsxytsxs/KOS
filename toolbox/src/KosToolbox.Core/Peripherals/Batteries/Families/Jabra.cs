using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Jabra headsets over Jabra's GN protocol, on the vendor collection FF00:0005 (64-byte report 05): request 05 dst 00 seq 46 class op,
/// reply 05 00 dst seq (C0 | len) class op payload.. (len counts from [1]); class FE = NAK with the reason in [6]. Battery = class 12 op 02,
/// payload [flags][level]: flags bit 0 charging, level 0–100. Addresses: 04 = the headset behind a Link dongle, 08 = a headset plugged in directly
/// cable. A collection whose product string names a "Link" is asked at 04 first, the others at 08 first; a NAK at 04 from a dongle (or
/// reason F3, peer offline) means the headset is off. 700 ms per address. Wire facts from Wireless Battery src/drivers/jabra.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9; the two products the source names as verified (it asks every Jabra product).
/// </summary>
public static class JabraBattery
{
    public const byte ReportId = 0x05, DongleHeadset = 0x04, UsbHeadset = 0x08, BatteryClass = 0x12, BatteryOp = 0x02, Nak = 0xFE, PeerOffline = 0xF3;
    public const int TimeoutMs = 700;

    static byte _sequence = 0x20;

    public static byte[] Request(byte dst, byte sequence, byte cls, byte op) => new byte[] { dst, 0x00, sequence, 0x46, cls, op };

    /// <summary>
    /// A reply (report id at [0]) to the request <paramref name="dst"/> / <paramref name="sequence"/>: (false, payload) for an answer to
    /// <paramref name="cls"/> / <paramref name="op"/>, (true, [reason]) for a NAK, null when it is neither.
    /// </summary>
    public static (bool Nak, byte[] Payload)? Reply(ReadOnlySpan<byte> r, byte dst, byte sequence, byte cls, byte op)
    {
        if (r.Length < 7 || r[0] != ReportId || r[1] != 0 || r[2] != dst || r[3] != sequence || (r[4] & 0xC0) != 0xC0) return null;
        if (r[5] == Nak) return (true, new[] { r[6] });
        var len = r[4] & 0x3F;
        return r[5] == cls && r[6] == op && len >= 6 && len + 1 <= r.Length ? (false, r[7..(len + 1)].ToArray()) : null;
    }

    /// <summary>Battery payload [flags][level]; a level above 100 is unknown.</summary>
    public static PeripheralBattery? Decode(byte[] payload) =>
        payload.Length >= 2 ? new PeripheralBattery(payload[1] <= 100 ? payload[1] : null, (payload[0] & 0x01) != 0) : null;

    static PeripheralBattery? Read(IHidTransport t)
    {
        var dongle = t.Collection.Product?.Contains("Link") == true;
        foreach (var dst in dongle ? new[] { DongleHeadset, UsbHeadset } : new[] { UsbHeadset, DongleHeadset })
        {
            var sequence = _sequence++;
            if (BatteryIo.Ask(t, ReportId, Request(dst, sequence, BatteryClass, BatteryOp), TimeoutMs,
                    r => Reply(r, dst, sequence, BatteryClass, BatteryOp) is not null) is not { } r) continue;
            var (nak, payload) = Reply(r, dst, sequence, BatteryClass, BatteryOp)!.Value;
            if (!nak && Decode(payload) is { } battery) return battery;
            if (nak && dst == DongleHeadset && (dongle || payload[0] == PeerOffline)) return new PeripheralBattery(null, null, Asleep: true);
        }
        return null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF00 && c.Usage == 0x0005 && c.OutputLength >= 64 && c.InputLength >= 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x0B0E, new ushort[] { 0x2E51 }, "Jabra Link 390 headset", PeripheralKind.Headset, Accept, Read, Tested: true),
        new(0x0B0E, new ushort[] { 0x2548 }, "Jabra Evolve3 75", PeripheralKind.Headset, Accept, Read, Tested: true),
    };
}
