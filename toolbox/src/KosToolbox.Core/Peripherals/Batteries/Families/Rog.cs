using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// ASUS ROG wireless keyboards and mice (and ASUS TUF / TX mice), directly or on their own receivers: output report rid 12 sub on a vendor
/// collection (page ≥ FF00, output ≥ 12 bytes), rid per model (0 = unnumbered; 02 on a keyboard's col02, 03 on a mouse's col03). Keyboard
/// sub 01: [offset] percent (6, Falchion 11), [9] = 1 charging. Mouse sub 07: [offset] level × scale (older 0–4 gauges × 25), [10] ≠ 0
/// charging; 0 = not available. FF AA at [1..2] = the device behind the receiver didn't answer. Offsets count the report id (0 included).
/// Wire facts from Wireless Battery src/drivers/rog.cpp at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class RogBattery
{
    public const byte Command = 0x12, KeyboardSub = 0x01, MouseSub = 0x07;

    public static byte[] Request(bool keyboard) => new[] { Command, keyboard ? KeyboardSub : MouseSub };

    public static bool NoAnswer(ReadOnlySpan<byte> r) => r.Length >= 12 && r[1] == 0xFF && r[2] == 0xAA;

    public static bool Answers(ReadOnlySpan<byte> r, bool keyboard) => r.Length >= 12 && r[1] == Command && r[2] == (keyboard ? KeyboardSub : MouseSub);

    public static PeripheralBattery DecodeKeyboard(ReadOnlySpan<byte> r, int offset) => new(r[offset] <= 100 ? r[offset] : null, r[9] == 1);

    public static PeripheralBattery? DecodeMouse(ReadOnlySpan<byte> r, int offset, int scale) =>
        r[offset] * scale is var level and > 0 and <= 100 ? new PeripheralBattery(level, r[10] != 0) : null;

    static Func<IHidTransport, PeripheralBattery?> Reader(bool keyboard, byte rid, int offset, int scale) => t =>
    {
        if (BatteryIo.Ask(t, rid, Request(keyboard), 500, r => NoAnswer(r) || Answers(r, keyboard)) is not { } r) return null;
        var battery = NoAnswer(r) ? null : keyboard ? DecodeKeyboard(r, offset) : DecodeMouse(r, offset, scale);
        // A receiver channel (rid ≠ 0) gives the same "no answer" when nothing is paired, so only a direct one is shown asleep.
        return battery ?? (rid == 0 ? new PeripheralBattery(null, null, Asleep: true) : null);
    };

    static bool Fits(HidCollection c, int iface, int col) =>
        c.OutputLength >= 12 && c.UsagePage >= 0xFF00 && (iface < 0 || c.Interface == iface) && (col < 0 || c.Collection == col);

    static VendorBatteryModel Keyboard(string name, byte rid, int iface, int col, int offset, params ushort[] pids) =>
        new(0x0B05, pids, name, PeripheralKind.Keyboard, c => Fits(c, iface, col), Reader(true, rid, offset, 1), Tested: true);

    static VendorBatteryModel Mouse(string name, byte rid, int iface, int col, int offset, int scale, params ushort[] pids) =>
        new(0x0B05, pids, name, PeripheralKind.Mouse, c => Fits(c, iface, col), Reader(false, rid, offset, scale), Tested: true);

    // Source order: where one PID has a receiver-channel row (col02 / col03) and a plain one, the channel row comes first.
    public static readonly VendorBatteryModel[] Models =
    {
        Keyboard("ROG Azoth", 2, 2, 2, 6, 0x1A85),
        Keyboard("ROG Azoth", 0, 1, -1, 6, 0x1A85, 0x1A83),
        Keyboard("ROG Azoth 96 HE", 0, 1, -1, 6, 0x1C10),
        Keyboard("ROG Azoth Extreme", 2, 2, 2, 6, 0x1B42),
        Keyboard("ROG Azoth Extreme", 0, 1, -1, 6, 0x1B3F),
        Keyboard("ROG Azoth Extreme SE", 2, 2, 2, 6, 0x1CF1),
        Keyboard("ROG Azoth Extreme SE", 0, 1, -1, 6, 0x1CEF),
        Keyboard("ROG Azoth X", 0, 1, -1, 6, 0x1C25, 0x1C24),
        Keyboard("ROG Falchion", 0, 1, -1, 11, 0x193E, 0x193C),
        Keyboard("ROG Falchion RX", 0, -1, -1, 11, 0x1B04),
        Keyboard("ROG Falchion RX Low Profile", 2, 2, 2, 11, 0x1B06),
        Keyboard("ROG Strix Scope II 96", 2, 2, 2, 6, 0x1AB0),
        Keyboard("ROG Strix Scope II 96", 0, 1, -1, 6, 0x1AAE),
        Keyboard("ROG Strix Scope II 96 RX", 2, 2, 2, 6, 0x1B7A),
        Keyboard("ROG Strix Scope II 96 RX", 0, 1, -1, 6, 0x1B78),
        Keyboard("ROG Strix Scope RX TKL", 0, -1, -1, 6, 0x1A07),
        Mouse("ROG Chakram", 0, 0, -1, 5, 25, 0x18E5, 0x18E3),
        Mouse("ROG Chakram X", 0, 0, -1, 5, 1, 0x1A1A, 0x1A18),
        Mouse("ROG Gladius II Wireless", 0, 2, -1, 5, 25, 0x18A0),
        Mouse("ROG Gladius III Wireless", 0, 0, -1, 5, 1, 0x197F, 0x197D),
        Mouse("ROG Gladius III Aimpoint", 3, 2, 3, 5, 1, 0x1A72),
        Mouse("ROG Gladius III Aimpoint", 0, 0, -1, 5, 1, 0x1A72, 0x1A70),
        Mouse("ROG Gladius III Aimpoint EVA-02", 0, 0, -1, 5, 1, 0x1B0C, 0x1B0A),
        Mouse("ROG Harpe Ace Aim Lab Edition", 3, 2, 3, 5, 1, 0x1A94),
        Mouse("ROG Harpe Ace Aim Lab Edition", 0, 0, -1, 5, 1, 0x1A94, 0x1A92),
        Mouse("ROG Harpe Ace Extreme", 3, 2, 3, 5, 1, 0x1B68, 0x1B69),
        Mouse("ROG Harpe Ace Extreme", 0, 0, -1, 5, 1, 0x1B67),
        Mouse("ROG Harpe Ace Mini", 3, 2, 3, 5, 1, 0x1B65),
        Mouse("ROG Harpe Ace Mini", 0, 0, -1, 5, 1, 0x1B63),
        Mouse("ROG Harpe II Ace", 3, 2, 3, 5, 1, 0x1AD0),
        Mouse("ROG Harpe II Ace", 0, 0, -1, 5, 1, 0x1C69),
        Mouse("ROG Keris Wireless", 0, 0, -1, 5, 25, 0x1960, 0x195E),
        Mouse("ROG Keris Wireless EVA Edition", 0, 0, -1, 5, 25, 0x1A59, 0x1A57),
        Mouse("ROG Keris Wireless Aimpoint", 3, 2, 3, 5, 1, 0x1A68, 0x1A6A),
        Mouse("ROG Keris Wireless Aimpoint", 0, 0, -1, 5, 1, 0x1A68, 0x1A66),
        Mouse("ROG Keris II Ace", 3, 2, 3, 5, 1, 0x1B1A, 0x1B18),
        Mouse("ROG Keris II Ace", 0, 0, -1, 5, 1, 0x1B16),
        Mouse("ROG Keris II Origin", 3, 2, 3, 5, 1, 0x1C0E),
        Mouse("ROG Keris II Origin", 0, 0, -1, 5, 1, 0x1C0C),
        Mouse("ROG Keris II Origin KJP", 3, 2, 3, 5, 1, 0x1D4E),
        Mouse("ROG Keris II Origin KJP", 0, 0, -1, 5, 1, 0x1D4C),
        Mouse("ROG Pugio II", 0, 0, -1, 5, 25, 0x1908, 0x1906),
        Mouse("ROG Spatha X", 0, 0, -1, 5, 1, 0x1979, 0x1977),
        Mouse("ROG Strix Carry", 0, 1, -1, 7, 25, 0x18B4),
        Mouse("ROG Strix Impact II Wireless", 0, 0, -1, 5, 25, 0x1949, 0x1947),
        Mouse("ROG Strix Impact III Wireless", 3, 2, 3, 5, 1, 0x1AD7),
        Mouse("ASUS TUF Gaming M4 Wireless", 0, 0, -1, 5, 1, 0x19F4),
        Mouse("ASUS TX Gaming Mouse", 0, 0, -1, 5, 1, 0x1A8D),
        Mouse("ASUS TX Gaming Mouse Mini", 0, 0, -1, 5, 1, 0x1AF5, 0x1AF3),
        Mouse("ASUS TUF Gaming Mini Miku Edition", 0, 0, -1, 5, 1, 0x1C57, 0x1C56),
    };
}
