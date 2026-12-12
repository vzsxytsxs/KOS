using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Airoha RACE battery query through an unmodified Airoha dongle, collection FF13:0001 (62-byte reports). Request: output report 06 07 80 then
/// the RACE frame 05 5A 03 00 D6 0C 00 (command, length 3, id 0x0CD6 = battery, agent 0); a wrapper count that doesn't match the RACE
/// length hangs the dongle (only a replug frees it), so the frame is fixed. Answers: report 07, read on demand (GetInputReport):
/// [1] = count of new RACE bytes (0 = nothing new), [2] recipient, then RACE frames 05 type len(LE16) id(LE16) payload. The 5B frame
/// acknowledges; the 5D result 05 5D 05 00 D6 0C 00 [agent] [level] carries the level 0–100. No charging flag. Wire facts from
/// Wireless Battery src/drivers/akg.cpp and audeze.cpp (also endorfy.cpp) at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class AirohaRaceBattery
{
    public const byte OutId = 0x06, InId = 0x07;
    const byte Head = 0x05, Ack = 0x5B, Result = 0x5D;
    const ushort BatteryId = 0x0CD6;

    /// <summary>The request past the report id: RACE byte count, recipient 80 (the paired headset), the RACE frame.</summary>
    public static byte[] Request() => new byte[] { 0x07, 0x80, Head, 0x5A, 0x03, 0x00, 0xD6, 0x0C, 0x00 };

    /// <summary>
    /// RACE bytes put back together from successive reports 07 (only the new bytes of each); <see cref="Level"/> is set by a 5D battery
    /// result that follows its 5B acknowledgement (the AKG dongle's rule).
    /// </summary>
    public sealed class Stream
    {
        readonly List<byte> _bytes = new();
        bool _acked;
        public int? Level { get; private set; }

        public void Add(ReadOnlySpan<byte> r)
        {
            if (r.Length < 4 || r[0] != InId || r[1] == 0) return;
            _bytes.AddRange(r[3..Math.Min(r.Length, 3 + r[1])].ToArray());
            while (_bytes.Count > 0)
            {
                if (_bytes[0] != Head) { _bytes.RemoveAt(0); continue; } // not a frame header: drop the byte
                if (_bytes.Count < 4) return;
                var length = _bytes[2] | _bytes[3] << 8;
                if (length > 256) { _bytes.RemoveAt(0); continue; }
                if (_bytes.Count < 4 + length) return; // the rest comes in the next report
                var id = length >= 2 ? _bytes[4] | _bytes[5] << 8 : 0;
                if (id == BatteryId && _bytes[1] == Ack) _acked = true;
                if (id == BatteryId && _bytes[1] == Result && _acked && length >= 5 && _bytes[6] == 0 && _bytes[8] <= 100) Level = _bytes[8];
                _bytes.RemoveRange(0, 4 + length);
            }
        }
    }

    /// <summary>
    /// The level in a whole report 07 scanned for D6 0C 00 00 [level] (the Audeze rule: the report is a rolling buffer, the first
    /// marker is the newest); an acknowledgement 5B 03 00 D6 0C 00 00 is not one.
    /// </summary>
    public static int? FindLevel(ReadOnlySpan<byte> r)
    {
        if (r.Length < 1 || r[0] != InId) return null;
        for (var i = 1; i + 4 < r.Length; i++)
            if (r[i] == 0xD6 && r[i + 1] == 0x0C && r[i + 2] == 0 && r[i + 3] == 0 && r[i + 4] <= 100
                && !(i >= 3 && r[i - 3] == Ack && r[i - 2] == 0x03 && r[i - 1] == 0))
                return r[i + 4];
        return null;
    }

    /// <summary>
    /// The acknowledged read (AKG): drains queued reports 07 (at most 32, until one says nothing new), sends the request, then polls
    /// report 07 every 15 ms for 600 ms; asked twice.
    /// </summary>
    public static int? ReadAcked(IHidTransport t)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            for (var i = 0; i < 32 && t.GetInputReport(InId) is { Length: >= 2 } q && q[1] != 0; i++) { }
            t.Write(OutId, Request());
            var stream = new Stream();
            for (var end = BatteryIo.Now() + 600; BatteryIo.Now() < end;)
            {
                PeripheralDriver.Delay(15);
                stream.Add(t.GetInputReport(InId));
                if (stream.Level is { } level) return level;
            }
        }
        return null;
    }

    /// <summary>
    /// The scanned read (Audeze): sends the request once, then reads report 07 every 60 ms, at least 3 times, and on (10 at most) until a
    /// level is seen; the newest level found counts.
    /// </summary>
    public static int? ReadScanned(IHidTransport t)
    {
        t.Write(OutId, Request());
        int? level = null;
        for (var i = 0; i < 10 && (i < 3 || level is null); i++)
        {
            PeripheralDriver.Delay(60);
            if (FindLevel(t.GetInputReport(InId)) is { } l) level = l;
        }
        return level;
    }

    /// <summary>
    /// The level of a 5D battery result (status 0) found by walking the RACE frames of one whole report 07, no acknowledgement needed
    /// (the ENDORFY rule); null when the report holds none.
    /// </summary>
    public static int? FindResult(ReadOnlySpan<byte> r)
    {
        if (r.Length < 9 || r[0] != InId) return null;
        var at = 3; // RACE bytes start after id, count and 80
        while (at + 6 <= r.Length)
        {
            if (r[at] != Head) { at++; continue; }
            var end = at + 4 + System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(r.Slice(at + 2, 2));
            if (end < at + 6 || end > r.Length) return null; // a frame shorter than its id, or cut off
            // body: id (2, LE), status, then the result bytes; the level is the body's fifth byte
            var body = r[(at + 4)..end];
            var isBattery = r[at + 1] == Result && body.Length >= 5 && System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(body) == BatteryId;
            if (isBattery && body[2] == 0 && body[4] <= 100) return body[4];
            at = end;
        }
        return null;
    }

    /// <summary>
    /// The polled read (ENDORFY): notes report 07 as it is before asking, sends the request, then reads report 07 every 60 ms up to 12
    /// times; a report equal to the one before the request is old (except on the last read).
    /// </summary>
    public static int? ReadPolled(IHidTransport t)
    {
        var before = t.GetInputReport(InId);
        t.Write(OutId, Request());
        for (var i = 0; i < 12; i++)
        {
            PeripheralDriver.Delay(60);
            var r = t.GetInputReport(InId);
            if (r.AsSpan().SequenceEqual(before) && i + 1 < 12) continue;
            if (FindResult(r) is { } level) return level;
        }
        return null;
    }

    static bool Dongle(HidCollection c) => c.UsagePage == 0xFF13 && c.Usage == 0x0001 && c.InputLength == 62 && c.OutputLength == 62;

    static PeripheralBattery? Maxwell(IHidTransport t, bool cable)
    {
        // A dongle with no headset linked names itself "... Dongle" and repeats a stale value: not asked.
        if (!cable && t.Collection.Product?.TrimEnd().EndsWith("dongle", StringComparison.OrdinalIgnoreCase) == true)
            return new PeripheralBattery(null, null, Asleep: true);
        // shortcut: 0 % is taken as no reading (the source shows it only 90 s after power-on, when a headset briefly reports 0); needs state per device to do better.
        return ReadScanned(t) is { } level and > 0 ? new PeripheralBattery(level, cable ? true : null) : null;
    }

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x0ECB, new ushort[] { 0x20D9 }, "AKG N9 Hybrid", PeripheralKind.Headset, c => Dongle(c) && c.Interface == 3,
            t => ReadAcked(t) is { } level ? new PeripheralBattery(level, null) : null, Tested: true),
        new(0x3329, new ushort[] { 0x4B1A, 0x4B1E }, "Audeze Maxwell", PeripheralKind.Headset, Dongle, t => Maxwell(t, true), Tested: true),
        new(0x3329, new ushort[] { 0x4B19, 0x4B18 }, "Audeze Maxwell", PeripheralKind.Headset, Dongle, t => Maxwell(t, false), Tested: true),
        new(0x3329, new ushort[] { 0x4B29, 0x4B28 }, "Audeze Maxwell 2", PeripheralKind.Headset, Dongle, t => Maxwell(t, false), Tested: true),
    };
}
