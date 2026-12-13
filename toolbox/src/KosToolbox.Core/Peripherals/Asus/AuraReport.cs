using System.Text;
using KosToolbox.Core.Peripherals.Hid;

namespace KosToolbox.Core.Peripherals.Asus;

/// <summary>
/// The read-only Aura report (the probe a user runs on an ASUS board and pastes back): every HID device by VID:PID and name, the ASUS
/// collections' caps, and on each <see cref="AuraLink.IsCandidate"/> collection the raw replies to the two read requests with what they
/// seem to say. Nothing else is sent; no device path or serial is printed.
/// </summary>
public static class AuraReport
{
    public const string ExpectedFirmwarePrefix = "AULA3-";

    public static string Build(IReadOnlyList<HidDevice> devices, Func<HidCollection, IHidTransport> open, string board, IReadOnlyList<string> asusSoftware)
    {
        var body = new StringBuilder();
        void Say(string line = "") => body.AppendLine(line);
        var found = new List<string>();
        var problems = new List<string>();

        Say("== All HID devices (VID:PID, name)");
        foreach (var d in devices) Say($"  {d.VendorId:X4}:{d.ProductId:X4} {Printable(d.Product)}");

        var asus = devices.Where(d => d.VendorId == AuraLink.AsusVendorId).ToList();
        Say();
        Say($"== ASUS (0B05) devices: {asus.Count}");
        foreach (var d in asus)
        {
            Say($"-- {d.VendorId:X4}:{d.ProductId:X4} rev {d.Version:X4} '{Printable(d.Product)}'");
            foreach (var c in d.Collections)
                Say($"   MI {c.Interface,2} col {c.Collection,2} page {c.UsagePage:X4} usage {c.Usage:X4} in {c.InputLength} out {c.OutputLength} feature {c.FeatureLength}"
                    + (AuraLink.IsCandidate(c) ? "  <- Aura candidate" : ""));
        }

        foreach (var c in asus.SelectMany(d => d.Collections).Where(AuraLink.IsCandidate))
        {
            Say();
            Say($"== Reads on {c.VendorId:X4}:{c.ProductId:X4} MI {c.Interface} col {c.Collection} (sent: EC 82 and EC B0 only)");
            try
            {
                var transport = open(c);
                try
                {
                    var fw = AuraLink.Request(transport, AuraLink.FirmwareRequest);
                    Say($"  firmware reply: {(fw is null ? "no reply" : Hex(fw))}");
                    var name = fw is null ? null : AuraLink.Firmware(fw);
                    if (name is not null) Say($"  firmware name:  '{name}'");
                    var tb = AuraLink.Request(transport, AuraLink.ConfigRequest);
                    Say($"  table reply:    {(tb is null ? "no reply" : Hex(tb))}");
                    if (tb is not null && AuraLink.Table(tb) is { } table)
                    {
                        Say("  table (60 bytes from reply[4], offset: 6 bytes):");
                        for (var i = 0; i < AuraLink.TableLength; i += 6) Say($"    {i:X2}: {Hex(table.Bytes.AsSpan(i, 6))}");
                        Say($"  decoded (tentative): ARGB headers [02] = {table.ArgbHeaders}; mainboard LEDs [1B] = {table.MainboardLeds}, of which 12 V RGB headers [1D] = {table.RgbHeaders}"
                            + $" (raw {table.Bytes[0x1D]}), onboard = {table.MainboardLeds - table.RgbHeaders}");
                        Say("  per-header ARGB LED counts: not in the table (the controller doesn't report how many LEDs a fan has)");
                        found.Add($"{c.ProductId:X4} '{name}' ARGB {table.ArgbHeaders}, mainboard LEDs {table.MainboardLeds} (12 V headers {table.RgbHeaders})");
                    }
                    else if (name is not null) found.Add($"{c.ProductId:X4} '{name}' without a configuration table");
                    else problems.Add($"{c.ProductId:X4} MI {c.Interface} gave no reply");
                }
                finally { (transport as IDisposable)?.Dispose(); }
            }
            catch (Exception ex)
            {
                Say($"  failed: {ex.GetType().Name}: {ex.Message}");
                problems.Add($"{c.ProductId:X4} MI {c.Interface} failed ({ex.Message})");
            }
        }

        var aura = asus.Where(d => d.Collections.Any(AuraLink.IsAura)).Select(d => $"{d.VendorId:X4}:{d.ProductId:X4}").ToList();
        var head = new StringBuilder();
        head.AppendLine($"Board: {board}");
        head.AppendLine("ASUS software running: " + (asusSoftware.Count == 0 ? "none" : string.Join(", ", asusSoftware)));
        head.AppendLine("RESULT: " + Summary(found, problems, aura, asusSoftware.Count > 0));
        head.AppendLine();
        return head.Append(body).ToString();
    }

    /// <summary>
    /// The one line at the top: what was read and whether it is what the driver expects; else whether an Aura device is there at all
    /// (none: the lights may be on SMBus) or is there but didn't answer (then never "SMBus").
    /// </summary>
    public static string Summary(IReadOnlyList<string> found, IReadOnlyList<string> problems, IReadOnlyList<string> auraDevices, bool asusSoftware)
    {
        var busy = asusSoftware ? " ASUS lighting software is running: close it and run the probe again." : "";
        if (found.Count == 0 && auraDevices.Count == 0)
            return "NO Aura USB controller found. The board's lights may be on SMBus (not controllable without a kernel driver).";
        if (found.Count == 0)
            return $"Aura device {string.Join(", ", auraDevices)} FOUND but NOT READ: "
                + (problems.Count > 0 ? string.Join("; ", problems) : "no collection with the expected reports (see the caps below)") + "." + busy;
        return string.Join("; ", found)
            + (found.All(f => f.Contains($"'{ExpectedFirmwarePrefix}")) ? "" : $". UNEXPECTED firmware (not {ExpectedFirmwarePrefix}...)")
            + (problems.Count > 0 ? $". Also: {string.Join("; ", problems)}" : "");
    }

    /// <summary>Device text with control, format (bidi overrides) and line-separator characters shown as ? (a pasted report reads as printed).</summary>
    public static string Printable(string? s) => new((s ?? "").Select(ch => char.IsControl(ch) || char.GetUnicodeCategory(ch) is System.Globalization.UnicodeCategory.Format
        or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator ? '?' : ch).ToArray());

    static string Hex(ReadOnlySpan<byte> b) => string.Join(' ', b.ToArray().Select(x => x.ToString("X2")));
}
