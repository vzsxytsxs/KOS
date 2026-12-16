using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Razer BlackShark V2 HyperSpeed dongle and Barracuda X Chroma (MediaTek vendor HID): output report 02, 64 bytes, [2] sequence, [6] 04,
/// [9] 80, [10] command, [62] = XOR of [0..61]. GET 21 = battery percent, GET 2A = charging. Reply 02 .. sequence .. command at [10], [12] ≥ 1,
/// value [13], [62] = XOR of [1..61]. The HyperSpeed dongle takes 60 | counter (0–1F) as the sequence; the Chroma a fixed 60 and a full
/// header check (02 60 00 00 00 05 00 80 80 cmd 01 01). Wire facts from Wireless Battery src/drivers/razer_headset.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class RazerMediaTekBattery
{
    public const byte ReportId = 0x02, Battery = 0x21, Charging = 0x2A, ChromaSequence = 0x60;
    static int _counter;

    public static byte NextSequence() => (byte)(0x60 | (Interlocked.Increment(ref _counter) - 1 & 0x1F));

    /// <summary>The payload (report 02's id not included) of GET <paramref name="command"/>.</summary>
    public static byte[] Request(byte command, byte sequence)
    {
        var b = new byte[64];
        b[0] = ReportId;
        b[2] = sequence;
        b[6] = 0x04;
        b[9] = 0x80;
        b[10] = command;
        b[62] = BatteryIo.Xor(b.AsSpan(0, 62));
        return b[1..];
    }

    /// <summary>The value of a reply (report id at [0]) to <paramref name="command"/> sent with <paramref name="sequence"/>, or null.</summary>
    public static int? Value(ReadOnlySpan<byte> r, byte command, byte sequence, bool chroma)
    {
        if (r.Length < 64 || r[0] != ReportId || r[2] != sequence || r[10] != command || r[12] < 1) return null;
        if (BatteryIo.Xor(r[1..62]) != r[62]) return null;
        if (chroma && !(r[1] == 0x02 && r[3] == 0 && r[4] == 0 && r[5] == 0 && r[6] == 0x05 && r[7] == 0 && r[8] == 0x80 && r[9] == 0x80
                        && r[11] == 0x01 && r[12] == 0x01)) return null;
        return r[13];
    }

    static int? Ask(IHidTransport t, byte command, bool chroma)
    {
        var sequence = chroma ? ChromaSequence : NextSequence();
        return BatteryIo.Ask(t, ReportId, Request(command, sequence), 650, r => Value(r, command, sequence, chroma) is not null) is { } r
            ? Value(r, command, sequence, chroma)
            : null;
    }

    static PeripheralBattery? Read(IHidTransport t, bool chroma)
    {
        var level = Ask(t, Battery, chroma);
        if (level is not (>= 0 and <= 100)) return null;
        var charging = Ask(t, Charging, chroma);
        return new PeripheralBattery(level, charging is { } c ? (chroma ? c == 1 : c > 0) : null);
    }

    static bool Control(HidCollection c, ushort page) => c.UsagePage == page && c.Usage == 0x0001 && c.InputLength >= 64 && c.OutputLength >= 64;

    public static readonly VendorBatteryModel[] Models =
    {
        // FF14 is the HyperSpeed dongle's control collection; FF00 only where the firmware has no FF14.
        new(0x1532, new ushort[] { 0x0565 }, "Razer BlackShark V2 HyperSpeed", PeripheralKind.Headset, c => Control(c, 0xFF14), t => Read(t, false), Tested: true),
        new(0x1532, new ushort[] { 0x0565 }, "Razer BlackShark V2 HyperSpeed", PeripheralKind.Headset, c => Control(c, 0xFF00), t => Read(t, false), Tested: true),
        new(0x1532, new ushort[] { 0x0574 }, "Razer Barracuda X Chroma", PeripheralKind.Headset, c => c.Interface == 3 && Control(c, 0xFF14), t => Read(t, true),
            Tested: true),
    };
}
