using System.ComponentModel;
using KosToolbox.Core.Peripherals.Corsair;
using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Corsair Bragi receivers and devices KOS's other Bragi readers don't list, read with GET (02) only: built by
/// <see cref="BragiLink.Payload"/>, levels scaled by <see cref="VendorBatteryCodec.BragiPercent"/>. Two framings: prefixed, 02 [target]
/// 02 [property] (as numbered report 02 on a 64-byte collection, behind report id 0 on a 65-byte one), and plain, [target] 02 [property]
/// behind report id 0 (the later Slipstream receivers, e.g. 2B00). Reply [source = target &amp; 7] 02 [status 0 = OK] [value, LE32],
/// past the report id and, prefixed, one more byte. Properties: 36 children bitmask (asked on the receiver, target 08), 0F battery
/// 0–1000, 10 charge state (1 charging, 3 full). Children 09.. (bit i = child i, or 1–3 without a mask) are asked before the device
/// itself. Wire facts from Wireless Battery src/drivers/corsair.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class CorsairBragiBattery
{
    public const byte Self = BragiLink.SelfTarget, Children = 0x36, Battery = 0x0F, Charge = 0x10;
    const int GetMs = 300;

    /// <summary>The request past the report id.</summary>
    public static byte[] Request(byte target, byte property, bool plain) =>
        plain ? BragiLink.Payload(target, BragiLink.Get, property) : new byte[] { 0x02 }.Concat(BragiLink.Payload(target, BragiLink.Get, property)).ToArray();

    /// <summary>The reply to a GET on <paramref name="target"/> (report id at [0], 0 for an unnumbered report), or null.</summary>
    public static BragiReply? Decode(ReadOnlySpan<byte> r, byte target, bool plain)
    {
        var k = (r.Length > 0 && r[0] == 0 ? 1 : 0) + (plain ? 0 : 1);
        return r.Length >= k + 7 && r[k] == (target & 0x07) && r[k + 1] == BragiLink.Get
            ? new BragiReply(r[k + 2], (uint)(r[k + 3] | r[k + 4] << 8 | r[k + 5] << 16 | r[k + 6] << 24)) : null;
    }

    static BragiReply? Get(IHidTransport t, byte target, byte property, bool plain)
    {
        var request = Request(target, property, plain);
        t.FlushQueue();
        try
        {
            // Prefixed on a 64-byte collection is numbered report 02; Windows refuses it at once when the collection has no such id.
            if (!plain && t.Collection.OutputLength == 64) t.Write(0x02, request.AsSpan(1));
            else t.Write(0x00, request);
        }
        catch (Win32Exception) { return null; }
        return BatteryIo.Listen(t, GetMs, r => Decode(r, target, plain) is not null) is { } reply ? Decode(reply, target, plain) : null;
    }

    static PeripheralBattery? Read(IHidTransport t)
    {
        var end = BatteryIo.Now() + BatteryIo.MaxSilentMs;
        var plain = false;
        var mask = Get(t, Self, Children, plain);
        if (mask is null) mask = Get(t, Self, Children, plain = true);
        if (mask is null) return null; // neither framing answers
        var bits = mask is { Ok: true } m && (m.Value & 0xFE) != 0 ? m.Value : 0b1110u;
        var targets = Enumerable.Range(1, 7).Where(i => (bits >> i & 1) != 0).Select(i => (byte)(Self | i)).Append(Self);
        foreach (var target in targets)
        {
            uint? Level() => BatteryIo.Now() + GetMs <= end && Get(t, target, Battery, plain) is { Ok: true } r ? r.Value : null;
            var level = Level();
            for (var retry = 0; retry < 2 && level is 0 or > 1000; retry++) level = Level();
            if (level is not { } l || l > 1000) continue;
            var charge = BatteryIo.Now() + GetMs <= end ? Get(t, target, Charge, plain) : null;
            return new PeripheralBattery(VendorBatteryCodec.BragiPercent(l), charge is { Ok: true } c ? c.Value is 1 or 3 : null);
        }
        return null;
    }

    static bool Accept(HidCollection c) => c.OutputLength is 64 or 65 && c.InputLength is 64 or 65 && (c.UsagePage >= 0xFF00 || c.Interface == 4);

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x1B1C, new ushort[] { 0x2B00, 0x2B22, 0x1BDC, 0x1BA6 }, "Corsair wireless device", PeripheralKind.Other, Accept, Read, Tested: true),
    };
}
