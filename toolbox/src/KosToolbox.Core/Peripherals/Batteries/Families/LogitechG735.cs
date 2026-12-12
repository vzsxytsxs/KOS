using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Logitech G735 over its LIGHTSPEED dongle: output report F2 (271 bytes, FF03:0001) carrying a 16-byte header, then a HID++-style message
/// [16] feature index, [17] function &lt;&lt; 4 | software id 0B, [18..] parameters. Two reads: root getFeature(0104) gives the battery
/// feature's index, then its function 0 gives [18] level %, [19] next level, [20] state (1 or 2 = charging). Replies: [0] F2, [1] 00,
/// message from [16]; an error is FF idx fn|sw (headset off); replies of other software ids belong to other apps. Both reads share one
/// 1000 ms deadline. Wire facts from Wireless Battery src/drivers/logitech_g735.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class LogitechG735Battery
{
    public const byte ReportId = 0xF2, SoftwareId = 0x0B;

    static readonly byte[] Header = { 0x01, 0x05, 0x1E, 0xFA, 0x82, 0x40, 0xCE, 0x00, 0x00, 0x00, 0x20, 0x00, 0x00, 0x00, 0x00 };

    /// <summary>The payload (after the report id) asking <paramref name="function"/> of the feature at <paramref name="index"/>.</summary>
    public static byte[] Request(byte index, byte function, params byte[] parameters) =>
        [.. Header, index, (byte)(function << 4 | SoftwareId), .. parameters];

    /// <summary>The data of the answer to (index, function), empty for an error, or null when the report answers something else.</summary>
    public static byte[]? Answer(byte[] r, byte index, byte function)
    {
        if (r.Length < 20 || r[0] != ReportId || r[1] != 0) return null;
        var call = (byte)(function << 4 | SoftwareId);
        if (r[16] == index && r[17] == call) return r[18..];
        return r[16] == 0xFF && r[17] == index && r[18] == call ? Array.Empty<byte>() : null;
    }

    /// <summary>The battery function's data: level ≤ 100 and the state byte.</summary>
    public static PeripheralBattery? Decode(byte[] data) =>
        data.Length == 0 ? new PeripheralBattery(null, null, Asleep: true) : data[0] <= 100 ? new PeripheralBattery(data[0], data.Length > 2 && data[2] is 1 or 2) : null;

    static PeripheralBattery? Read(IHidTransport t)
    {
        var end = BatteryIo.Now() + 1000;
        byte[]? Call(byte index, byte function, params byte[] p)
        {
            var left = (int)(end - BatteryIo.Now());
            return left > 0 && BatteryIo.Ask(t, ReportId, Request(index, function, p), left, r => Answer(r, index, function) is not null) is { } r
                ? Answer(r, index, function)
                : null;
        }
        if (Call(0, 0, 0x01, 0x04) is not { } root) return null;
        if (root.Length == 0 || root[0] == 0) return new PeripheralBattery(null, null, Asleep: true); // the dongle says the headset is off
        return Call(root[0], 0) is { } data ? Decode(data) : null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF03 && c.Usage == 0x0001 && c.InputLength == 271 && c.OutputLength == 271;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x046D, new ushort[] { 0x0AD8 }, "Logitech G735", PeripheralKind.Headset, Accept, Read, Tested: true),
    };
}
