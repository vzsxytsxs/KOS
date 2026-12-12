using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Endgame Gear 4K mice (OP1w 4k, XM2w 4k, v1 and v2) through their common dongle 3367:1970: feature report A1 (64 bytes) on FF01:0002,
/// A1 [cmd] [target] .. with no checksum. Each command is set, then read back after 150, 250 and 350 ms while the status [1] says busy
/// (03). Status 01 = OK; 08 or 11 = the mouse is unreachable (sleeping or too far). B4 = battery, level at [16], no charging flag. Once a
/// command fails, every later answer carries that status until the probe 0F 0F is sent, so when B4 fails the probe goes out (then 0F 01
/// if 0F 0F isn't answered OK) and B4 once more, as the source does (the probe only clears the dongle's last-command status; it writes no
/// configuration, which is what phase 19 item 5 keeps out); the 0E identify is not sent (the name is fixed). Wire facts from Wireless
/// Battery src/drivers/endgame.cpp and tests/endgame_driver_test.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class EndgameBattery
{
    public const byte ReportId = 0xA1, Battery = 0xB4, Probe = 0x0F, Ok = 0x01, Busy = 0x03;

    public static byte[] Request(byte command, byte target) => new[] { command, target };

    /// <summary>The battery of a B4 reply (report id at [0]); null when it isn't one or holds no level.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r) => r.Length < 20 || r[0] != ReportId ? null : r[1] switch
    {
        Ok when r[16] <= 100 => new PeripheralBattery(r[16], null),
        0x08 or 0x11 => new PeripheralBattery(null, null, Asleep: true),
        _ => null,
    };

    /// <summary>Sets one command and reads its reply back while the dongle is busy; null when nothing with the A1 id came back.</summary>
    static byte[]? Command(IHidTransport t, byte command, byte target, long end)
    {
        t.SetFeature(ReportId, Request(command, target));
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var wait = 150 + attempt * 100;
            if (BatteryIo.Now() + wait > end) return null;
            PeripheralDriver.Delay(wait);
            var r = t.GetFeature(ReportId);
            if (r.Length < 20 || r[0] != ReportId) return null;
            if (r[1] != Busy) return r;
        }
        return null;
    }

    static PeripheralBattery? Read(IHidTransport t)
    {
        var end = BatteryIo.Now() + BatteryIo.MaxSilentMs;
        if (Command(t, Battery, 0x00, end) is { } first && first[1] == Ok) return Decode(first);
        if (Command(t, Probe, 0x0F, end)?[1] != Ok) Command(t, Probe, 0x01, end);
        return Command(t, Battery, 0x00, end) is { } second ? Decode(second) : null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFF01 && c.Usage == 0x0002 && c.FeatureLength >= 64;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x3367, new ushort[] { 0x1970 }, "Endgame Gear 4k wireless mouse", PeripheralKind.Mouse, Accept, Read, Tested: true),
    };
}
