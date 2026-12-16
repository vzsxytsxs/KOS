using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// The "Launcher" battery query on FF0A:0001 (Nordic 1K receivers; report id 0 + 64 bytes, so frame byte n is at [n + 1] in KOS's
/// buffer). Request [op] 00 81 01 .. [63] with the 64 bytes summing to A1: op 41 over a receiver, 01 on the Darmoshark M3 PRO cable.
/// Darmoshark reply [op] 00 8C 01 .. [5] charging [6] level, the 41 reply also summing to A1. Keychron's 4K receiver answers 01 with a
/// layout tag at [6..7] (3434 and 362D = the 8K layout, not decoded) and then 41 with [5] charging, [6] level 1–100. All reads. Wire
/// facts from Wireless Battery src/drivers/darmoshark.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class LauncherBattery
{
    public const byte Receiver = 0x41, Cable = 0x01, Sum = 0xA1;
    const int AskMs = 600;

    /// <summary>The checksum byte that makes the 64-byte frame sum to A1.</summary>
    public static byte Checksum(ReadOnlySpan<byte> frame) => (byte)(Sum - BatteryIo.Sum(frame[..63]));

    /// <summary>The 64-byte frame past the report id 0.</summary>
    public static byte[] Request(byte op)
    {
        var f = new byte[64];
        f[0] = op;
        f[2] = 0x81;
        f[3] = 0x01;
        f[63] = Checksum(f);
        return f;
    }

    /// <summary>A Darmoshark reply to <paramref name="op"/> (report id 0 at [0]): level and, where the model has one, charging.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r, byte op, bool hasCharging)
    {
        if (r.Length < 65 || r[1] != op || r[3] != 0x8C || r[4] != 0x01) return null;
        var f = r[1..65];
        if (op == Receiver && f[63] != Checksum(f) || f[6] > 100 || op == Cable && f[6] == 0) return null;
        return new PeripheralBattery(f[6], hasCharging ? f[5] != 0 : null);
    }

    static PeripheralBattery? Read(IHidTransport t, byte op, bool hasCharging) =>
        BatteryIo.Ask(t, 0, Request(op), AskMs, r => Decode(r, op, hasCharging) is not null) is { } reply ? Decode(reply, op, hasCharging) : null;

    /// <summary>
    /// The full Launcher read for receivers of either layout (Keychron's 4K Link): 41 in the Darmoshark layout first; otherwise the 01
    /// probe, and on a 4K tag 41 again (level 1–100, [5] charging). Within 1.5 s.
    /// </summary>
    public static PeripheralBattery? ReadLauncher(IHidTransport t)
    {
        var end = BatteryIo.Now() + BatteryIo.MaxSilentMs;
        byte[]? Ask(byte op) =>
            BatteryIo.Ask(t, 0, Request(op), (int)Math.Clamp(end - BatteryIo.Now(), 0, AskMs), r => r.Length >= 14 && r[1] == op && r[4] == 0x01);
        if (Ask(Receiver) is { } first && Decode(first, Receiver, false) is { } darmoshark) return darmoshark;
        if (Ask(Cable) is not { } probe || (probe[7] | probe[8] << 8) is 0x3434 or 0x362D) return null; // tag at frame [6..7]
        return Ask(Receiver) is { } r && r[7] is >= 1 and <= 100 ? new PeripheralBattery(r[7], r[6] != 0) : null;
    }

    static bool Channel(HidCollection c) => c.UsagePage == 0xFF0A && c.Usage == 0x0001 && c.InputLength == 65 && c.OutputLength == 65;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x1915, new ushort[] { 0x0723 }, "Darmoshark M3S Pro", PeripheralKind.Mouse, c => Channel(c) && c.Interface == 3, t => Read(t, Receiver, false), Tested: true),
        new(0x1915, new ushort[] { 0x072D }, "Darmoshark M3 PRO", PeripheralKind.Mouse, Channel, t => Read(t, Cable, true), Tested: true),
        new(0x1915, new ushort[] { 0x0725, 0x0734 }, "Darmoshark M3 PRO", PeripheralKind.Mouse, Channel, t => Read(t, Receiver, true), Tested: true),
        new(0x1915, new ushort[] { 0x0727 }, "WAIZOWL OGM Wireless", PeripheralKind.Mouse, c => Channel(c) && c.Interface == 3, t => Read(t, Receiver, false), Tested: true),
    };
}
