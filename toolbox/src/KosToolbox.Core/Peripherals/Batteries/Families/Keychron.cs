using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Keychron mice (VID 3434), three read-only paths:
/// <list type="bullet">
/// <item>1K receiver (D030, D031) and the older mice on their cables: set feature 51 06 on the page-008C collection (1001-byte feature
/// report), then get feature 51 every 40 ms, up to 5 times, until 51 06: [2] 01 ok, [4..5] vendor 3434 (LE), [11] percent, [12] 01
/// charging.</item>
/// <item>Launcher "8k" on FFC1:0001 (numbered 64-byte reports): output report B5 03 lists the receiver's slots (at [3], [8], [13]: vid LE,
/// pid LE, status), then B3 06 returns the mouse's base info, [20] bit 7 charging, bits 0–6 percent; 600 ms each. Ultra-Link 8K, Link-KM
/// and TurboLink receivers need a slot with a device (not the Q6 Ultra 8K keyboard, 1260) and a percent 1–100; on Link-KM (D026) the
/// replies must be B6 / B4 and the slot a BM25 (D062) or M6 (D064) with status 1, and a power byte 0 is no reading. On a cable no slots
/// are asked.</item>
/// <item>Nape Pro on its cable (0440): unnumbered 32-byte raw HID on FF60:0061, A7 31 → A7 31 [percent][charging] within 600 ms.</item>
/// </list>
/// Wire facts from Wireless Battery src/drivers/keychron.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class KeychronBattery
{
    public const ushort VendorId = 0x3434, UltraKeyboard = 0x1260, Bm25 = 0xD062, M6 = 0xD064;
    public const byte LegacyReport = 0x51, LegacyStatus = 0x06, Slots = 0xB5, SlotsCommand = 0x03, BaseInfo = 0xB3, BaseInfoCommand = 0x06;
    public const int TimeoutMs = 600;

    public static readonly byte[] LegacyRequest = { LegacyStatus }, NapeRequest = { 0xA7, 0x31 };

    public static bool IsLegacyStatus(ReadOnlySpan<byte> r) => r.Length >= 13 && r[0] == LegacyReport && r[1] == LegacyStatus;

    public static PeripheralBattery? DecodeLegacy(ReadOnlySpan<byte> r) =>
        r[2] == 0x01 && (r[4] | r[5] << 8) == VendorId && r[11] <= 100 ? new PeripheralBattery(r[11], r[12] == 0x01) : null;

    /// <summary>A Launcher "8k" reply to <paramref name="command"/> (report id at [0]); <paramref name="replyId"/> 0 = any id.</summary>
    public static bool IsLauncherReply(ReadOnlySpan<byte> r, byte command, byte replyId) => r.Length >= 21 && r[1] == command && (replyId == 0 || r[0] == replyId);

    /// <summary>Whether a slot list holds a mouse: any device but the Ultra 8K keyboard, or (<paramref name="strict"/>) a BM25 / M6 with status 1.</summary>
    public static bool MouseInSlot(ReadOnlySpan<byte> r, bool strict)
    {
        foreach (var o in new[] { 3, 8, 13 })
        {
            int vid = r[o] | r[o + 1] << 8, pid = r[o + 2] | r[o + 3] << 8;
            if (strict ? vid == VendorId && pid is Bm25 or M6 && r[o + 4] == 1 : vid != 0 && r[o + 4] != 0 && pid != UltraKeyboard) return true;
        }
        return false;
    }

    /// <summary>The base info's power byte [20]: bit 7 charging, bits 0–6 percent (<paramref name="strict"/>: 0–100 with a non-zero byte, else 1–100).</summary>
    public static PeripheralBattery? DecodePower(byte power, bool strict) =>
        (strict ? power != 0 && (power & 0x7F) <= 100 : (power & 0x7F) is >= 1 and <= 100) ? new PeripheralBattery(power & 0x7F, (power & 0x80) != 0) : null;

    /// <summary>The Nape Pro's reply (report id 0 at [0]) A7 31 [percent ≤ 100][charging].</summary>
    public static PeripheralBattery? DecodeNape(ReadOnlySpan<byte> r) =>
        r.Length >= 5 && r[1] == 0xA7 && r[2] == 0x31 && r[3] <= 100 ? new PeripheralBattery(r[3], r[4] != 0) : null;

    static PeripheralBattery? Legacy(IHidTransport t)
    {
        t.SetFeature(LegacyReport, LegacyRequest);
        for (var read = 0; read < 5; read++)
        {
            PeripheralDriver.Delay(40);
            if (t.GetFeature(LegacyReport) is var r && IsLegacyStatus(r)) return DecodeLegacy(r);
        }
        return null;
    }

    static Func<IHidTransport, PeripheralBattery?> Launcher(bool slots, bool strict) => t =>
    {
        byte ReplyId(byte strictId) => strict ? strictId : (byte)0;
        if (slots && (BatteryIo.Ask(t, Slots, new[] { SlotsCommand }, TimeoutMs, r => IsLauncherReply(r, SlotsCommand, ReplyId(0xB6))) is not { } s
                      || !MouseInSlot(s, strict))) return null;
        return BatteryIo.Ask(t, BaseInfo, new[] { BaseInfoCommand }, TimeoutMs, r => IsLauncherReply(r, BaseInfoCommand, ReplyId(0xB4))) is { } b
            ? DecodePower(b[20], strict)
            : null;
    };

    static PeripheralBattery? Nape(IHidTransport t) =>
        BatteryIo.Ask(t, 0, NapeRequest, TimeoutMs, r => r.Length >= 5 && r[1] == 0xA7 && r[2] == 0x31) is { } r ? DecodeNape(r) : null;

    static bool LegacyChannel(HidCollection c) => c.UsagePage == 0x008C && c.FeatureLength >= 16;
    static bool LauncherChannel(HidCollection c) => c.UsagePage == 0xFFC1 && c.Usage == 0x0001 && c.OutputLength >= 21 && c.InputLength >= 21;
    static bool Bm25Channel(HidCollection c) => c.UsagePage == 0xFFC1 && c.Usage == 0x0001 && c.OutputLength == 64 && c.InputLength == 64;

    static VendorBatteryModel Mouse(string name, Func<HidCollection, bool> accept, Func<IHidTransport, PeripheralBattery?> read, params ushort[] pids) =>
        new(VendorId, pids, name, PeripheralKind.Mouse, accept, read, Tested: true);

    public static readonly VendorBatteryModel[] Models =
    {
        Mouse("Keychron mouse", LegacyChannel, Legacy, 0xD030, 0xD031),
        Mouse("Keychron M3", LegacyChannel, Legacy, 0xD032, 0xD033),
        Mouse("Keychron M1", LegacyChannel, Legacy, 0xD035),
        Mouse("Keychron M3 mini", LegacyChannel, Legacy, 0xD036, 0xD03E),
        Mouse("Keychron M2", LegacyChannel, Legacy, 0xD03B),
        Mouse("Keychron M2 mini", LegacyChannel, Legacy, 0xD03D),
        Mouse("Keychron M6", LegacyChannel, Legacy, 0xD03F),
        Mouse("Keychron M7", LegacyChannel, Legacy, 0xD044),
        Mouse("Keychron mouse", LauncherChannel, Launcher(slots: true, strict: false), 0xD028, 0xD029, 0xD05A),
        Mouse("Keychron M5", LauncherChannel, Launcher(slots: false, strict: false), 0xD048),
        Mouse("Keychron G6 HE 8K", LauncherChannel, Launcher(slots: false, strict: false), 0xD09D),
        Mouse("Keychron BM25", Bm25Channel, Launcher(slots: false, strict: true), Bm25),
        Mouse("Keychron BM25 / M6", Bm25Channel, Launcher(slots: true, strict: true), 0xD026),
        Mouse("Keychron Nape Pro", c => c.UsagePage == 0xFF60 && c.Usage == 0x0061 && c.OutputLength == 33, Nape, 0x0440),
    };
}
