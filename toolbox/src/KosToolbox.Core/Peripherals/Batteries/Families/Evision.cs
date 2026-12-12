using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// The EVision keyboard and mouse status query on FF1C:0092, numbered report 04 (64 bytes). Two request forms, both read-only:
/// checksummed, 04 [sum of bytes 3.. as LE16] 1A 03 00 00 55 (CHERRY, Akko), and sequenced, 04 [id LE16] 1A [variant] with the reply
/// echoing the id (AJAZZ AK992, ATK Z87 / V100; variant 06 for VGN / VXE boards). Reply 04 .. .. 1A: [8] level 0–100, [9] 0 battery,
/// 1 or 2 on USB power; type FF from an ATK receiver = keyboard asleep. Wire facts from Wireless Battery src/drivers/ajazz_ak992.cpp,
/// akko.cpp, cherry.cpp and atk_keyboard.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class EvisionBattery
{
    public const byte ReportId = 0x04, Status = 0x1A, SleepType = 0xFF;

    /// <summary>The checksummed request past the report id: [1..2] = the sum of the frame from byte 3 on.</summary>
    public static byte[] ChecksummedRequest()
    {
        var p = new byte[] { 0, 0, Status, 0x03, 0x00, 0x00, 0x55 };
        var sum = 0;
        for (var i = 2; i < p.Length; i++) sum += p[i];
        p[0] = (byte)sum;
        p[1] = (byte)(sum >> 8);
        return p;
    }

    /// <summary>The sequenced request past the report id: the id little-endian, the status command and the variant byte.</summary>
    public static byte[] SequencedRequest(ushort id, byte variant = 0) => new[] { (byte)id, (byte)(id >> 8), Status, variant };

    /// <summary>A status reply (report id at [0]).</summary>
    public static bool IsStatus(ReadOnlySpan<byte> r) => r.Length >= 10 && r[0] == ReportId && r[3] == Status;

    /// <summary>A report echoing request <paramref name="id"/>.</summary>
    public static bool Echoes(ReadOnlySpan<byte> r, ushort id) => r.Length >= 4 && r[0] == ReportId && r[1] == (byte)id && r[2] == (byte)(id >> 8);

    /// <summary>A sequenced reply's level, when its reserved bytes [5..6] are zero and level and state are in range.</summary>
    public static PeripheralBattery? DecodeSequenced(ReadOnlySpan<byte> r) =>
        IsStatus(r) && r[5] == 0 && r[6] == 0 && r[8] <= 100 && r[9] <= 2 ? new PeripheralBattery(r[8], r[9] != 0) : null;

    /// <summary>A checksummed reply's level; over 100 means no level came with the answer (CHERRY: asleep).</summary>
    public static PeripheralBattery DecodeChecksummed(ReadOnlySpan<byte> r) =>
        r[8] <= 100 ? new PeripheralBattery(r[8], r[9] != 0) : new PeripheralBattery(null, null, Asleep: true);

    static ushort _sequence;

    /// <summary>The next request id, 1..FFFF.</summary>
    public static ushort NextId() => _sequence = (ushort)(_sequence % 0xFFFF + 1);

    /// <summary>
    /// The checksummed query, asked up to twice with 400 ms each. <paramref name="levelOnly"/>: replies above 100 are skipped (Akko)
    /// instead of read as asleep (CHERRY).
    /// </summary>
    public static PeripheralBattery? ReadChecksummed(IHidTransport t, bool levelOnly)
    {
        for (var attempt = 0; attempt < 2; attempt++)
            if (BatteryIo.Ask(t, ReportId, ChecksummedRequest(), 400, r => IsStatus(r) && (!levelOnly || r[8] <= 100)) is { } reply)
                return DecodeChecksummed(reply);
        return null;
    }

    /// <summary>
    /// The sequenced query, waiting <paramref name="timeoutMs"/> per attempt, a new id each attempt. Replies to other ids and malformed
    /// ones are skipped; <paramref name="sleepType"/>: an echo of type FF says the keyboard sleeps (ATK receivers);
    /// <paramref name="strict"/>: [4] and [7] must be zero too (the ENDORFY Celeris reader asks 2 x 500 ms, strict).
    /// </summary>
    public static PeripheralBattery? ReadSequenced(IHidTransport t, int timeoutMs, byte variant = 0, bool sleepType = false,
        int attempts = 1, bool strict = false)
    {
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            var id = NextId();
            var reply = BatteryIo.Ask(t, ReportId, SequencedRequest(id, variant), timeoutMs,
                r => Echoes(r, id) && (sleepType && r[3] == SleepType
                                       || DecodeSequenced(r) is not null && (!strict || r[4] == 0 && r[7] == 0)));
            if (reply is not null)
                return reply[3] == SleepType ? new PeripheralBattery(null, null, Asleep: true) : DecodeSequenced(reply);
        }
        return null;
    }

    static bool Channel(HidCollection c) => c.UsagePage == 0xFF1C && c.Usage == 0x0092 && c.InputLength == 64 && c.OutputLength == 64;

    static Func<HidCollection, bool> Product(string name) =>
        c => Channel(c) && string.Equals(c.Product?.TrimEnd(), name, StringComparison.OrdinalIgnoreCase);

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x320F, new ushort[] { 0x50C3 }, "AJAZZ AK992", PeripheralKind.Keyboard,
            c => Channel(c) && c.Interface == 1 && c.FeatureLength == 0, t => ReadSequenced(t, 600), Tested: true),
        new(0x38EE, new ushort[] { 0x000C }, "Akko V9 Dash Pro", PeripheralKind.Mouse, Channel, t => ReadChecksummed(t, true), Tested: true),
        new(0x38EE, new ushort[] { 0x000F }, "Akko Dash V9 Ultra", PeripheralKind.Mouse, Channel, t => ReadChecksummed(t, true), Tested: true),
        new(0x046A, new ushort[] { 0x00EA, 0x00E3 }, "CHERRY MX 3.0S Wireless", PeripheralKind.Keyboard, Channel, t => ReadChecksummed(t, false), Tested: true),
        new(0x046A, new ushort[] { 0x01B7, 0x01B2 }, "CHERRY MX-LP 2.1 Compact Wireless", PeripheralKind.Keyboard, Channel,
            t => ReadChecksummed(t, false), Tested: true),
        new(0x373B, new ushort[] { 0x1012 }, "ATK Z87", PeripheralKind.Keyboard, Product("ATK Z87 Dongle"), t => ReadSequenced(t, 1000, sleepType: true), Tested: true),
        new(0x373B, new ushort[] { 0x305F }, "ATK V100", PeripheralKind.Keyboard, Product("ATK V100 2.4G Dongle"),
            t => ReadSequenced(t, 1000, sleepType: true), Tested: true),
    };
}
