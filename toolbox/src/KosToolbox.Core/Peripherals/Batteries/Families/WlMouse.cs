using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Peripherals.Odm;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// WLMouse (VID 36A7) cables and receivers: KOS's feature-report-0 query (<see cref="Feature64Codec"/>, command 83) on usage page FFFF
/// with a 65-byte feature report. Request 00 00 00 02 02 00 83; reply 00 status 00 02 02 00 83 charging percent: status A1 or A2 =
/// answered, A0 = mouse asleep, anything else (the request still echoed back) is read again. Two tries, six reads 60 ms apart each.
/// Wire facts from Wireless Battery src/drivers/wlmouse.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class WlMouseBattery
{
    /// <summary>A reply (id at [0]): the battery, asleep, or null while it is still the echo (or the level is out of range).</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r)
    {
        if (r.Length < 9 || r[3] != 0x02 || r[4] != 0x02 || Feature64Codec.Status(r, Feature64Codec.Battery) is not { } status) return null;
        if (status == Feature64Codec.Waking) return new PeripheralBattery(null, null, Asleep: true);
        return status is Feature64Codec.Ok or 0xA2 && r[8] <= 100 ? new PeripheralBattery(r[8], r[7] == 0x01) : null;
    }

    /// <summary>Whether the reply ends the wait (an answer, asleep, or a level out of range).</summary>
    static bool Final(ReadOnlySpan<byte> r) =>
        r.Length >= 9 && r[3] == 0x02 && r[4] == 0x02 && Feature64Codec.Status(r, Feature64Codec.Battery) is Feature64Codec.Waking or Feature64Codec.Ok or 0xA2;

    static PeripheralBattery? Read(IHidTransport t)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            t.SetFeature(0, Feature64Codec.Request(Feature64Codec.Battery));
            for (var read = 0; read < 6; read++)
            {
                PeripheralDriver.Delay(60);
                var r = t.GetFeature(0);
                if (Final(r)) return Decode(r);
            }
        }
        return null;
    }

    static bool Accept(HidCollection c) => c.UsagePage == 0xFFFF && c.FeatureLength >= Feature64Codec.PayloadLength + 1;

    static VendorBatteryModel M(string name, params ushort[] pids) => new(0x36A7, pids, name, PeripheralKind.Mouse, Accept, Read, Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        M("WLMouse Sword X 8K", 0xA879, 0xA878),
        M("WLMouse Beast X 8K", 0xA884, 0xA883),
        M("WLMouse Beast G", 0xA861, 0xA860),
        M("WLMouse Beast X Mini Pro", 0xA869, 0xA868),
        M("WLMouse Beast X Pro", 0xA871, 0xA870),
        M("WLMouse Beast X Mini", 0xA886, 0xA885),
        M("WLMouse Beast X V2", 0xA856),
        M("WLMouse Beast MAX", 0xA880),
        M("WLMouse mouse", 0xA866, 0xA867, 0xA882),
    };
}
