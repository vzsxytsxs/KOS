using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// MAONO PD200W microphone over its receiver: output report C4 on interface 3, 000C:0001 (64/64). Frame [0] C4, [1] length L (checksum
/// included), [2..3] 00, [4] command (04 = get; 03 would set and is never sent), then register/value pairs (LE16 each) from [5], and an
/// LE16 checksum at [L−2] = 0x10000 − Σ bytes [0..L−2). Request: get register 0042 (battery) = C4 09 00 00 04 42 00 ED FE. The reply's
/// 0042 value is the percent; no charging flag. Wire facts from Wireless Battery src/drivers/maono.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class MaonoBattery
{
    public const byte ReportId = 0xC4, Get = 0x04;
    public const ushort BatteryRegister = 0x0042;

    public static ushort Checksum(ReadOnlySpan<byte> frame)
    {
        var sum = 0;
        foreach (var b in frame) sum += b;
        return (ushort)(0x10000 - (sum & 0xFFFF));
    }

    /// <summary>The payload after the report id: get <see cref="BatteryRegister"/>.</summary>
    public static byte[] Request()
    {
        byte[] f = { ReportId, 0x09, 0x00, 0x00, Get, BatteryRegister & 0xFF, BatteryRegister >> 8, 0, 0 };
        var sum = Checksum(f.AsSpan(0, 7));
        f[7] = (byte)sum;
        f[8] = (byte)(sum >> 8);
        return f[1..];
    }

    /// <summary>The battery register's value in a get reply (report id at [0]), or null when it isn't a valid one.</summary>
    public static int? Percent(ReadOnlySpan<byte> r)
    {
        if (r.Length < 11 || r[0] != ReportId || r[2] != 0 || r[3] != 0 || r[4] != Get) return null;
        int length = r[1], end = length - 2;
        if (length < 11 || length > r.Length || (end - 5) % 4 != 0 || (r[end] | r[end + 1] << 8) != Checksum(r[..end])) return null;
        for (var i = 5; i < end; i += 4)
            if ((r[i] | r[i + 1] << 8) == BatteryRegister)
                return (r[i + 2] | r[i + 3] << 8) is var v && v <= 100 ? v : null;
        return null;
    }

    static PeripheralBattery? Read(IHidTransport t) =>
        BatteryIo.Ask(t, ReportId, Request(), 1000, r => Percent(r) is not null) is { } r ? new PeripheralBattery(Percent(r), null) : null;

    static bool Accept(HidCollection c) =>
        c.Interface == 3 && c.UsagePage == 0x000C && c.Usage == 0x0001 && c.InputLength == 64 && c.OutputLength == 64 && c.FeatureLength == 0;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x352F, new ushort[] { 0x040E }, "MAONO PD200W", PeripheralKind.Other, Accept, Read, Tested: true),
    };
}
