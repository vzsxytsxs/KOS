using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// DARKRIM SHADOW headset receiver 3654:6901: interface 3, FF02:0002, report id 0 + 64 bytes. Frame FE [seq 1–15] [command LE16]
/// [type] [index] [count] [length LE16] [payload] [CRC-16/CCITT-FALSE of everything before it, big-endian]. The request is GET basic
/// info (command 0010, type 01) with the battery selector 01 00; the reply (type 02, index 0, count 0 or 1) carries TLVs, of which
/// type 01 size 1 is the battery: bit 7 charging, bits 0–6 level. Startup notifications come first, so one 800 ms deadline covers them.
/// Wire facts from Wireless Battery src/drivers/darkrim.cpp and docs/darkrim.md at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class DarkrimBattery
{
    /// <summary>CRC-16/CCITT-FALSE (polynomial 1021, initial FFFF, MSB first).</summary>
    public static ushort Crc(ReadOnlySpan<byte> bytes)
    {
        ushort crc = 0xFFFF;
        foreach (var b in bytes)
        {
            crc ^= (ushort)(b << 8);
            for (var bit = 0; bit < 8; bit++) crc = (ushort)((crc & 0x8000) != 0 ? crc << 1 ^ 0x1021 : crc << 1);
        }
        return crc;
    }

    /// <summary>The GET battery frame for <paramref name="seq"/>, past the report id 0.</summary>
    public static byte[] Request(byte seq)
    {
        var frame = new byte[] { 0xFE, seq, 0x10, 0x00, 0x01, 0x00, 0x01, 0x02, 0x00, 0x01, 0x00, 0, 0 };
        var crc = Crc(frame.AsSpan(0, 11));
        frame[11] = (byte)(crc >> 8);
        frame[12] = (byte)crc;
        return frame;
    }

    /// <summary>The battery of a reply frame (the bytes past the report id) to <paramref name="seq"/>, or null.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> f, byte seq)
    {
        if (f.Length < 11 || f[0] != 0xFE || f[1] != seq || f[2] != 0x10 || f[3] != 0 || f[4] != 2 || f[5] != 0 || f[6] > 1) return null;
        var length = f[7] | f[8] << 8;
        if (length > 53 || length + 11 > f.Length) return null;
        var end = 9 + length;
        if (Crc(f[..end]) != (f[end] << 8 | f[end + 1])) return null;
        int? value = null;
        for (var i = 9; i < end;)
        {
            if (end - i < 2) return null;
            var (type, size) = (f[i], f[i + 1]);
            i += 2;
            if (size > end - i) return null;
            if (type == 1)
            {
                if (size != 1 || value is not null || (f[i] & 0x7F) > 100) return null;
                value = f[i];
            }
            i += size;
        }
        return value is { } v ? new PeripheralBattery(v & 0x7F, (v & 0x80) != 0) : null;
    }

    static byte _sequence;

    static PeripheralBattery? Read(IHidTransport t)
    {
        var seq = _sequence = (byte)(_sequence % 15 + 1);
        t.FlushQueue();
        t.Write(0, Request(seq), 200);
        return BatteryIo.Listen(t, 800, r => Decode(r.AsSpan(1), seq) is not null) is { } reply ? Decode(reply.AsSpan(1), seq) : null;
    }

    static bool Accept(HidCollection c) => c.Interface == 3 && c.UsagePage == 0xFF02 && c.Usage == 0x0002 && c.InputLength == 65 && c.OutputLength == 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x3654, new ushort[] { 0x6901 }, "DARKRIM SHADOW", PeripheralKind.Headset, Accept, Read, Tested: true),
    };
}
