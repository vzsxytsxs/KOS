using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Batteries;

/// <summary>
/// Two mice on one receiver id, Delux M800 Pro and first-generation Ninjutso Sora (the Sora's product string contains "sora"): feature report 0C on FF00:0001
/// (≥ 33 bytes). Request 0C 01 20 00 &lt;sequence&gt; (the receiver wants a new sequence number each time), 20 ms, get 0C. Reply [0] 0C,
/// [2] 20, [6] link, [18] level, [19] state (0 on battery, 1 charging, 2 full). A receiver whose first reply has link 0 is asked once more.
/// Full gives 100 % charging; otherwise only a level above 0 is a reading. Wire facts from Wireless Battery src/drivers/misc_mice.cpp
/// (PollDeluxM800) at 1f964ae12d515db57d58ed150707927ab30bf7b9.
/// </summary>
public static class DeluxM800Battery
{
    public const byte ReportId = 0x0C;
    static byte _sequence;

    public static byte[] Request(byte sequence) => new byte[] { 0x01, 0x20, 0x00, sequence };

    public static bool Answers(ReadOnlySpan<byte> r) => r.Length >= 20 && r[0] == ReportId && r[2] == 0x20;

    /// <summary>The battery in an accepted reply; null when the level is invalid or the mouse isn't linked and not charging.</summary>
    public static PeripheralBattery? Decode(ReadOnlySpan<byte> r)
    {
        int level = r[18];
        if (level > 100) return null;
        int? percent = level > 0 ? level : null; // a level of 0 is shown nowhere, linked or not
        return r[19] switch
        {
            2 => new PeripheralBattery(100, true),
            1 => new PeripheralBattery(percent, true),
            _ => percent is null ? null : new PeripheralBattery(percent, false),
        };
    }

    static PeripheralBattery? Read(IHidTransport t)
    {
        byte[]? Ask() => BatteryIo.Feature(t, ReportId, Request(++_sequence), 20, r => Answers(r));
        if (Ask() is not { } r) return null;
        if (t.Collection.ProductId == 0x5B2F && r[6] == 0 && Ask() is { } again) r = again;
        return Decode(r);
    }

    static bool Status(HidCollection c) => c.UsagePage == 0xFF00 && c.Usage == 0x0001 && c.FeatureLength >= 33;

    static bool IsSora(HidCollection c) => c.Product?.Contains("sora", StringComparison.OrdinalIgnoreCase) == true;

    public static readonly VendorBatteryModel[] Models =
    {
        new(0x248A, new ushort[] { 0x5B2F, 0x5B2E }, "Ninjutso Sora", PeripheralKind.Mouse, c => Status(c) && IsSora(c), Read, Tested: true),
        new(0x248A, new ushort[] { 0x5B2F, 0x5B2E }, "Delux M800 Pro", PeripheralKind.Mouse, c => Status(c) && !IsSora(c), Read, Tested: true),
    };
}
