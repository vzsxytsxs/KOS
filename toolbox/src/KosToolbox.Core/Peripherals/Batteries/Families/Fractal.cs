using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Fractal Design Scape headset, on its 2.4 GHz dongle (36BC:0001) or its USB cable (36BC:2001): output report 02 on FF00:0001 (64 bytes),
/// 02 type 21 = GET_DEVICE_STATE of type 11 (dongle) or F1 (headset, relayed by the dongle over the air). Reply input report 02 type 21,
/// at least 24 bytes: dongle [4] = 1 when the headset is linked; headset [15] percent, [23] = 1 on the USB cable (read as charging).
/// The dongle is asked first, then the headset; up to 1 s each, both within <see cref="BatteryIo.MaxSilentMs"/>. Wire facts from Wireless
/// Battery src/drivers/fractal.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class FractalBattery
{
    public const byte ReportId = 0x02, Dongle = 0x11, Headset = 0xF1, GetDeviceState = 0x21;
    public const int TimeoutMs = 1000;

    public static byte[] Request(byte type) => new[] { type, GetDeviceState };

    public static bool Answers(ReadOnlySpan<byte> r, byte type) => r.Length >= 24 && r[0] == ReportId && r[1] == type && r[2] == GetDeviceState;

    public static bool Linked(ReadOnlySpan<byte> dongleReply) => dongleReply[4] == 1;

    public static PeripheralBattery? DecodeHeadset(ReadOnlySpan<byte> r) => r[15] <= 100 ? new PeripheralBattery(r[15], r[23] == 1) : null;

    static Func<IHidTransport, PeripheralBattery?> Reader(bool cable) => t =>
    {
        var end = BatteryIo.Now() + BatteryIo.MaxSilentMs;
        byte[]? Ask(byte type) => end - BatteryIo.Now() is var left and > 0
            ? BatteryIo.Ask(t, ReportId, Request(type), (int)Math.Min(TimeoutMs, left), r => Answers(r, type))
            : null;
        if (!cable)
        {
            if (Ask(Dongle) is not { } dongle) return null;
            if (!Linked(dongle)) return new PeripheralBattery(null, null, Asleep: true); // headset off, out of range or on its stand
        }
        return Ask(Headset) is { } r ? DecodeHeadset(r) : null;
    };

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF00 && c.Usage == 0x0001 && c.OutputLength >= 4 && c.InputLength >= 24;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x36BC, new ushort[] { 0x0001 }, "Fractal Design Scape", PeripheralKind.Headset, Accept, Reader(cable: false), Tested: true),
        new(0x36BC, new ushort[] { 0x2001 }, "Fractal Design Scape", PeripheralKind.Headset, Accept, Reader(cable: true), Tested: true),
    };
}
