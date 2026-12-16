using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Finalmouse Starlight X dongles (361D:0300, 0301), vendor page FF00. Each frame is [report id][payload length + 2][command][payload
/// length][payload]; a request has bit 7 set on the command and no payload (a GET). KOS sends output report 01 with GET 57 (the profile
/// list, which xpanel also asks first) and GET 96; the dongle then sends a burst of input reports 02 carrying plain command numbers:
/// 38 = [percent][mV LE], 37 = [charging 1/0], 36 = [link, 0 = mouse not reachable]. The burst gets up to 1 s; once the percentage is in,
/// at most 150 ms more for the charging frame. The percentage is the mouse's own (frame 38); the source's other path, a percentage
/// worked out from the voltage frame (5), is an estimate and isn't used. Wire facts from Wireless Battery src/drivers/finalmouse.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// NOT CLAIMED (decision 0060, after the security review): GET 96 is the source's "wake all" and goes out at every read, and phase 19
/// item 6 forbids waking a sleeping device more than today (the Chimera and Rongyuan receivers are out for the same reason). The codec
/// stays, tested, for when a capture shows what 96 does; <see cref="BatteryFamilies.All"/> doesn't list <see cref="Models"/>.
/// </summary>
public static class FinalmouseBattery
{
    public const byte OutId = 0x01, InId = 0x02, Roster = 57, WakeAll = 96, StateOfCharge = 38, Charging = 37, Link = 36;
    public const int BurstMs = 1000, ChargingWaitMs = 150;

    public static byte[] Get(byte command) => new byte[] { 2, (byte)(0x80 | command), 0 };

    /// <summary>A burst frame (report id at [0]): its command and payload, the payload cut to what the length bytes and the report allow.</summary>
    public static (byte Command, byte[] Payload)? Frame(ReadOnlySpan<byte> r)
    {
        if (r.Length < 4 || r[0] != InId) return null;
        var declared = Math.Min(r[1], r.Length - 2) - 2; // the length byte counts the command and the count byte
        if (declared < 0) return null;
        return (r[2], r.Slice(4, Math.Min(r[3], declared)).ToArray());
    }

    static PeripheralBattery? Read(IHidTransport t)
    {
        t.FlushQueue();
        foreach (var command in new[] { Roster, WakeAll }) t.Write(OutId, Get(command));
        int? percent = null, link = null;
        bool? charging = null;
        var deadline = BatteryIo.Now() + BurstMs;
        while (!(percent is not null && charging is not null) && BatteryIo.Now() < deadline)
        {
            var report = t.Read((int)Math.Clamp(deadline - BatteryIo.Now(), 1, 100));
            if (report is null || Frame(report) is not { } frame) continue;
            var body = frame.Payload;
            switch (frame.Command)
            {
                case StateOfCharge when body.Length >= 3 && body[0] <= 100:
                    if (percent is null) deadline = Math.Min(deadline, BatteryIo.Now() + ChargingWaitMs);
                    percent = body[0];
                    break;
                case Charging when body.Length >= 1:
                    charging = body[0] == 1;
                    break;
                case Link when body.Length >= 1:
                    link = body[0];
                    break;
            }
        }
        if (percent is not null) return new PeripheralBattery(percent, charging);
        return link == 0 ? new PeripheralBattery(null, null, Asleep: true) : null; // the dongle reports no link to the mouse
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF00 && c.InputLength >= 4 && c.OutputLength >= 4;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x361D, new ushort[] { 0x0300, 0x0301 }, "Finalmouse Starlight X", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
