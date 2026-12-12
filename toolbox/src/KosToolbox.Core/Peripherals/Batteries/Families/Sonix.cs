using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// SONiX keyboards on their 2.4 GHz dongle: unnumbered 33-byte reports on FF60:0061 (the interface the dongle's row names). Request
/// 20 01 00 .. with [31] = byte sum of [0..30] (0x21); reply echoes 20 01 00 and carries the level at payload [3] (KOS [4]): 1–100 is the
/// level, 0 or above 100 means the keyboard is off, out of range or not in 2.4 GHz mode. The 0C45 dongles that answer no level are asked
/// with AJAZZ's GET_DEVICE_INFO instead: AA 10 18 addr_lo addr_hi 00 last (addr 0 then 24, last 0 then 1), reply 55 10 18 addr_lo
/// addr_hi with 24 data bytes at payload [8]; in the 48 joined bytes [16] work mode (≤ 3), [17] level, [18] charging. Every request is a
/// read; one deadline of 1.5 s covers the retry and both info packets. Wire facts from Wireless Battery src/drivers/sonix.cpp at
/// 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class SonixBattery
{
    public const int PayloadLength = 32;

    public static byte[] LevelRequest()
    {
        var p = new byte[PayloadLength];
        p[0] = 0x20;
        p[1] = 0x01;
        p[31] = BatteryIo.Sum(p.AsSpan(0, 31));
        return p;
    }

    /// <summary>The level byte of a reply to <see cref="LevelRequest"/> (report id 0 at [0]), or null when it isn't one.</summary>
    public static byte? Level(ReadOnlySpan<byte> r) => r.Length >= 5 && r[1] == 0x20 && r[2] == 0x01 && r[3] == 0x00 ? r[4] : null;

    /// <summary>1–100 is a level; anything else is the dongle saying the keyboard isn't there.</summary>
    public static PeripheralBattery DecodeLevel(byte level) =>
        level is >= 1 and <= 100 ? new PeripheralBattery(level, null) : new PeripheralBattery(null, null, Asleep: true);

    public static byte[] InfoRequest(int address, bool last)
    {
        var p = new byte[PayloadLength];
        p[0] = 0xAA;
        p[1] = 0x10;
        p[2] = 24;
        p[3] = (byte)address;
        p[4] = (byte)(address >> 8);
        p[6] = (byte)(last ? 1 : 0);
        return p;
    }

    /// <summary>Whether a report answers the info packet at <paramref name="address"/>; its 24 data bytes are at [9..33).</summary>
    public static bool IsInfo(ReadOnlySpan<byte> r, int address) =>
        r.Length >= 33 && r[1] == 0x55 && r[2] == 0x10 && r[3] == 24 && r[4] == (byte)address && r[5] == (byte)(address >> 8);

    /// <summary>The level in the 48 joined info bytes, or null when the work mode or the level is out of range.</summary>
    public static PeripheralBattery? DecodeInfo(ReadOnlySpan<byte> info) =>
        info[16] <= 3 && info[17] is >= 1 and <= 100 ? new PeripheralBattery(info[17], info[18] != 0) : null;

    static PeripheralBattery? Read(IHidTransport t, bool deviceInfo)
    {
        var end = BatteryIo.Now() + BatteryIo.MaxSilentMs;
        byte[]? Ask(byte[] payload, Func<byte[], bool> accept)
        {
            var left = (int)Math.Min(500, end - BatteryIo.Now());
            return left > 0 ? BatteryIo.Ask(t, 0, payload, left, accept) : null;
        }
        byte? level = null;
        for (var attempt = 0; attempt < 2 && level is null; attempt++) // the first request after idle can go unanswered
            level = Ask(LevelRequest(), r => Level(r) is not null) is { } r ? Level(r) : null;
        if (deviceInfo && level is null or 0)
        {
            var info = new byte[48];
            if (Ask(InfoRequest(0, false), r => IsInfo(r, 0)) is { } a && Ask(InfoRequest(24, true), r => IsInfo(r, 24)) is { } b)
            {
                a.AsSpan(9, 24).CopyTo(info);
                b.AsSpan(9, 24).CopyTo(info.AsSpan(24));
                if (DecodeInfo(info) is { } battery) return battery;
            }
        }
        return level is { } l ? DecodeLevel(l) : null;
    }

    static VendorBatteryModel Dongle(ushort vid, ushort pid, int iface, string name) =>
        new(vid, new[] { pid }, name, PeripheralKind.Keyboard,
            c => (iface < 0 || c.Interface == iface) && c.UsagePage == 0xFF60 && c.Usage == 0x0061
                 && c.OutputLength == PayloadLength + 1 && c.InputLength == PayloadLength + 1,
            t => Read(t, deviceInfo: vid == 0x0C45), Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        Dongle(0x05AC, 0x024F, 3, "AJAZZ AK820 MAX / AULA F108 Pro"),
        Dongle(0x0C45, 0xFEFE, 3, "AJAZZ AK980 V2 / AK820 Max Plus"),
        Dongle(0x0C45, 0xFDFD, 3, "AJAZZ AK820 Pro"),
        Dongle(0x342D, 0xE479, -1, "EPOMAKER P75"),
        Dongle(0x342D, 0xE411, 1, "RSQ 20055 keyboard"),
        Dongle(0x342D, 0xE489, 2, "EPOMAKER Galaxy100"),
        Dongle(0x342D, 0xE485, -1, "Royal Kludge R75"),
        Dongle(0x342D, 0xE4BC, -1, "Redragon Arlokks K742B"),
        Dongle(0x342D, 0xE4C2, -1, "M1 V5 VIA"),
        Dongle(0x342D, 0xE407, -1, "Lucky65 V2"),
        Dongle(0x388D, 0x0003, -1, "Lofree Flow2"),
        Dongle(0x0DB0, 0x0CA0, -1, "MSI FORGE TKL W Frieren Edition"),
        Dongle(0x36B0, 0x30BD, -1, "Essential75"),
        Dongle(0x342D, 0xE51A, -1, "NUT65"),
        Dongle(0x342D, 0xE487, -1, "Royal Kludge 2.4G dongle"),
        Dongle(0x342D, 0xE537, -1, "WEIKAV MAX102"),
        Dongle(0x19F5, 0x3245, -1, "NuPhy Air75 V2"),
        Dongle(0x362D, 0xD028, -1, "SKN Qinglong"),
        Dongle(0x362D, 0xD030, -1, "Lemokey Link"),
        Dongle(0x362D, 0xD101, -1, "Wireless Link keyboard"),
        Dongle(0x342D, 0xE49F, -1, "Spade65"),
        Dongle(0x0DB0, 0x8A8F, -1, "MSI FORGE GK600 TKL Wireless"),
        Dongle(0x373B, 0x111F, -1, "ATK A87 Pro"),
        Dongle(0x55D4, 0x0664, -1, "W-SOFLE"),
        Dongle(0xFFFE, 0x003D, -1, "CM81 Zeno"),
        Dongle(0xFFFE, 0x0047, -1, "Vortex NS75"),
        Dongle(0x373B, 0x1053, -1, "MAD60"),
        Dongle(0x6D66, 0x8888, -1, "Zoom 75"),
        Dongle(0x373B, 0x1151, -1, "ATK A98 Pro"),
        Dongle(0x373B, 0x1193, -1, "REKT Hiro 60"),
        Dongle(0x373B, 0x11FF, -1, "ATK YOGO 75 Pro"),
        Dongle(0x6D66, 0x8572, -1, "Meletrix Zoom64"),
        Dongle(0x36B0, 0x3122, -1, "CIDOO QK104 Pro"),
        Dongle(0x342D, 0xE4C5, -1, "M1 V5 VIA 2.4G"),
        Dongle(0x342D, 0xE471, -1, "EPOMAKER TIDE 75"),
        Dongle(0x19F5, 0x32F5, -1, "NuPhy Halo75 V2"),
        Dongle(0x36B0, 0x3035, -1, "CIDOO QK61"),
        Dongle(0x36B0, 0x3005, -1, "Linky87"),
        Dongle(0x342D, 0xEA80, -1, "IO Custom 68"),
        Dongle(0x36B0, 0x2003, -1, "Wireless 2.4G keyboard dongle"),
        Dongle(0x362D, 0xD107, -1, "JZM5"),
    };
}
