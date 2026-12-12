using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// DAREU's Togran protocol: feature report 0A (65 bytes) on collection 000C:0001 (consumer control). Request 0A [slot &lt;&lt; 4] [len]
/// [class] [cmd]; after 30 ms the reply is read back (up to 15 times) until it echoes class and command with (byte 1 &amp; 0F) = 2.
/// Class 00 / A0 on slot 0 lists what the receiver has paired: [7] count, then per slot [present] [pid hi] [pid lo]. Class 07 / 80
/// on a slot (0 on a cable) gives [7] status (1 = charging), [8] level, [9] maximum (0 = 100). All reads. Wire facts from Wireless
/// Battery src/drivers/dareu.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class DareuTogranBattery
{
    public const byte ReportId = 0x0A;
    const int QueryMs = 15 * 30;

    public static byte[] Request(byte slot, byte length, byte cls, byte cmd) => new[] { (byte)(slot << 4), length, cls, cmd };
    public static byte[] ListRequest() => Request(0, 6, 0x00, 0xA0);
    public static byte[] BatteryRequest(byte slot) => Request(slot, 4, 0x07, 0x80);

    /// <summary>A reply to class / command (report id at [0]).</summary>
    public static bool Answers(ReadOnlySpan<byte> r, byte cls, byte cmd) => r.Length >= 11 && r[0] == ReportId && (r[1] & 0x0F) == 2 && r[3] == cls && r[4] == cmd;

    /// <summary>The slots a list reply names as present (at most 5).</summary>
    public static IEnumerable<byte> PresentSlots(byte[] r)
    {
        for (var slot = 1; slot <= Math.Min((int)r[7], 5) && 8 + 3 * (slot - 1) < r.Length; slot++)
            if (r[8 + 3 * (slot - 1)] != 0) yield return (byte)slot;
    }

    /// <summary>The battery of a class-07 reply; null when the level is above its maximum.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r)
    {
        var max = r[9] == 0 ? 100 : r[9];
        return r[8] <= max ? new PeripheralBattery(r[8] * 100 / max, r[7] == 1) : null;
    }

    static byte[]? Query(IHidTransport t, byte[] request, byte cls, byte cmd)
    {
        t.SetFeature(ReportId, request);
        for (var tries = 0; tries < 15; tries++)
        {
            PeripheralDriver.Delay(30);
            if (t.GetFeature(ReportId) is var r && Answers(r, cls, cmd)) return r;
        }
        return null;
    }

    static PeripheralBattery? Slot(IHidTransport t, byte slot) => Query(t, BatteryRequest(slot), 0x07, 0x80) is { } r ? Decode(r) : null;

    static PeripheralBattery? Receiver(IHidTransport t)
    {
        var end = BatteryIo.Now() + BatteryIo.MaxSilentMs;
        if (Query(t, ListRequest(), 0x00, 0xA0) is not { } list) return null;
        foreach (var slot in PresentSlots(list))
            if (BatteryIo.Now() + QueryMs <= end && Slot(t, slot) is { } battery) return battery;
        return null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0x000C && c.Usage == 0x0001 && c.FeatureLength == 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x260D, new ushort[] { 0x1148 }, "DAREU A980 Pro", PeripheralKind.Mouse, Accept, t => Slot(t, 0), Tested: true),
        new(0x260D, new ushort[] { 0x0046 }, "DAREU EK75 Pro", PeripheralKind.Keyboard, Accept, t => Slot(t, 0), Tested: true),
        new(0x260D, new ushort[] { 0x0042 }, "DAREU EK75 Pro", PeripheralKind.Keyboard, Accept, Receiver, Tested: true),
        new(0x260D, new ushort[] { 0x1131 }, "DAREU wireless mouse", PeripheralKind.Mouse, Accept, Receiver, Tested: true),
    };
}
