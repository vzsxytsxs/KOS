using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Asus;

/// <summary>The controller's configuration table, as the 60 bytes it sends; the counts are read from it, never from a model list.</summary>
public sealed record AuraTable(byte[] Bytes)
{
    /// <summary>Addressable (ARGB 5 V) headers.</summary>
    public int ArgbHeaders => Bytes[0x02];
    /// <summary>Mainboard LEDs: the onboard ones and the 12 V RGB headers together.</summary>
    public int MainboardLeds => Bytes[0x1B];
    /// <summary>12 V RGB headers among <see cref="MainboardLeds"/>; 0 when the table says more headers than LEDs.</summary>
    public int RgbHeaders => Bytes[0x1D] <= Bytes[0x1B] ? Bytes[0x1D] : 0;
}

/// <summary>
/// The ASUS Aura USB mainboard controller (VID 0B05, "AURA LED Controller"): 65-byte output and input reports numbered EC, the command in
/// byte 1. Only the two read requests exist here: the firmware name (82, answered 02) and the configuration table (B0, answered 30).
/// Protocol facts from the OpenRGB project's ASUS Aura USB notes and controller (GPL-2.0; facts only, this code is written from them).
/// </summary>
public static class AuraLink
{
    public const ushort AsusVendorId = 0x0B05;
    public const byte ReportId = 0xEC, FirmwareRequest = 0x82, ConfigRequest = 0xB0;
    public const int ReportLength = 65, TableOffset = 4, TableLength = 60, FirmwareLength = 16;

    /// <summary>The mainboard controllers' PIDs (X570 generation onward), then the older addressable-only ones.</summary>
    public static readonly ushort[] MainboardPids = { 0x18F3, 0x1939, 0x19AF, 0x1AA6, 0x1BED };
    public static readonly ushort[] AddressablePids = { 0x1867, 0x1872, 0x18A3, 0x18A5 };

    /// <summary>A known Aura PID, or an ASUS device whose name has AURA in it.</summary>
    public static bool IsAura(HidCollection c) => c.VendorId == AsusVendorId
        && (MainboardPids.Contains(c.ProductId) || AddressablePids.Contains(c.ProductId) || c.Product?.Contains("AURA", StringComparison.OrdinalIgnoreCase) == true);

    /// <summary>
    /// A collection that may be the controller: <see cref="IsAura"/>, a vendor usage page, and output and input reports that hold the
    /// 65-byte one (Windows gives the longest report of the collection; exactly 65 when only the name says AURA). Every other ASUS device
    /// (keyboards, mice, headsets) is never sent anything.
    /// </summary>
    public static bool IsCandidate(HidCollection c) => IsAura(c) && c.UsagePage >= 0xFF00
        && (MainboardPids.Contains(c.ProductId) || AddressablePids.Contains(c.ProductId)
            ? c.OutputLength >= ReportLength && c.InputLength >= ReportLength
            : c.OutputLength == ReportLength && c.InputLength == ReportLength);

    static byte ReplyOf(byte request) => request switch
    {
        FirmwareRequest => 0x02,
        ConfigRequest => 0x30,
        _ => throw new ArgumentOutOfRangeException(nameof(request), "Only the firmware (82) and configuration table (B0) requests are built."),
    };

    /// <summary>The report sent for a read request, after the report id: the command, then zeros.</summary>
    public static byte[] Payload(byte request)
    {
        ReplyOf(request);
        return new[] { request };
    }

    /// <summary>
    /// Sends a read request and returns the whole reply (EC at [0]), or null when none came. Replies to anything else are skipped (another
    /// program may talk to the controller at the same time); one retry.
    /// </summary>
    public static byte[]? Request(IHidTransport transport, byte request, int timeoutMs = 300)
    {
        var reply = ReplyOf(request);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            transport.FlushQueue();
            transport.Write(ReportId, Payload(request), timeoutMs);
            var end = Environment.TickCount64 + timeoutMs;
            while (Environment.TickCount64 < end)
            {
                if (transport.Read((int)Math.Max(1, end - Environment.TickCount64)) is not { } r) break;
                if (r.Length >= 2 && r[0] == ReportId && r[1] == reply) return r;
            }
        }
        return null;
    }

    /// <summary>The firmware name in a firmware reply: ASCII from [2], at most 16 bytes, up to the first zero.</summary>
    public static string Firmware(byte[] reply)
    {
        var text = reply.AsSpan(2, Math.Min(FirmwareLength, reply.Length - 2));
        var end = text.IndexOf((byte)0);
        return AuraReport.Printable(System.Text.Encoding.ASCII.GetString(end >= 0 ? text[..end] : text)).Trim();
    }

    /// <summary>The configuration table in a table reply, or null when the reply is too short to hold it.</summary>
    public static AuraTable? Table(byte[] reply) =>
        reply.Length >= TableOffset + TableLength ? new AuraTable(reply[TableOffset..(TableOffset + TableLength)]) : null;
}
