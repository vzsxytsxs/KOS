using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// The CBMouse 33-byte summed frame on FF02:0000 (report id 0 + 32 bytes; KOS's buffer has the id 0 at [0], so payload byte n is at
/// [n + 1]). Payload: [0] command, [1] status (0 in requests), [2] packets, [3] data length, [4..30] data, [31] = sum, mod 256,
/// of [4..30]. AULA SC580 GetDeviceInfo = 30 00 01 (AJAZZ AJ179: 10), both read-only. Reply status: 0 = OK, 1 = busy (retry in
/// 300 ms), 2 = mouse not reachable, 3 = bad data (retry); D1 / D2 are pushed notifications. Data [8] charge state (SC580: 0 battery,
/// 1 charging, 2 full; AJ179: non-zero = charging), [9] level 0–100, [10] online. While an SC580 charges its level reads a fixed 100,
/// so no level is given then. Wire facts from Wireless Battery src/drivers/aula.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class CbmouseBattery
{
    public const byte Sc580Info = 0x30, Aj179Info = 0x10;
    const byte Ok = 0, Busy = 1, Offline = 2;

    /// <summary>The request past the report id 0 (the AJ179's has no packet count).</summary>
    public static byte[] Request(byte command) => command == Sc580Info ? new byte[] { command, 0x00, 0x01 } : new[] { command };

    /// <summary>A reply's checksum (report id 0 at [0]) is right and its data isn't all zeros (a zero echo sums to 0 too).</summary>
    public static bool Summed(ReadOnlySpan<byte> r) =>
        r.Length >= 33 && BatteryIo.Sum(r[5..32]) == r[32] && r[5..32].IndexOfAnyExcept((byte)0) >= 0;

    /// <summary>The battery of a status-0, summed reply to <paramref name="command"/>; null when it holds no usable level.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, byte command)
    {
        if (r[15] == 0) return new PeripheralBattery(null, null, Asleep: true); // the mouse is unreachable (sleeping or too far)
        if (r[14] > 100) return null;
        if (command == Aj179Info) return new PeripheralBattery(r[14], r[13] != 0);
        // State 1: the fixed 100 isn't the level. State 2 (full) is on external power: KOS shows full on power as charging.
        return r[13] == 1 ? new PeripheralBattery(null, true) : new PeripheralBattery(r[14], r[13] == 2);
    }

    /// <summary>
    /// The SC580 read: one 1000 ms deadline, the request resent every 250 ms, on a busy or data-error status and when the receiver
    /// returns a frame answering some older request.
    /// </summary>
    public static PeripheralBattery? ReadSc580(IHidTransport t)
    {
        var end = BatteryIo.Now() + 1000;
        t.FlushQueue();
        while (BatteryIo.Now() < end)
        {
            t.Write(0, Request(Sc580Info));
            var resendAt = Math.Min(BatteryIo.Now() + 250, end);
            for (var again = false; !again && BatteryIo.Now() < resendAt;)
            {
                if (t.Read((int)Math.Clamp(resendAt - BatteryIo.Now(), 1, 100)) is not { Length: >= 33 } r || r[1] is 0xD1 or 0xD2) continue;
                if (r[1] != Sc580Info) { again = true; continue; }
                switch (r[2])
                {
                    case Ok when Summed(r): return Decode(r, Sc580Info);
                    case Ok: continue;
                    case Offline: return new PeripheralBattery(null, null, Asleep: true);
                    case Busy: PeripheralDriver.Delay((int)Math.Clamp(end - BatteryIo.Now(), 0, 300)); again = true; break;
                    default: again = true; break;
                }
            }
        }
        return null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF02 && c.Usage == 0x0000 && c.OutputLength >= 33 && c.InputLength >= 33;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x088D, new ushort[] { 0x062E }, "AULA SC580", PeripheralKind.Mouse, Accept, ReadSc580, Tested: true),
        new(0x089D, new ushort[] { 0x062F }, "AULA SC580", PeripheralKind.Mouse, Accept, ReadSc580, Tested: true),
    };
}
