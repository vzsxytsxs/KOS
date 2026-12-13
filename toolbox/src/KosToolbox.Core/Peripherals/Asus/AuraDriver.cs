using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Peripherals.Asus;

/// <summary>What KOS last wrote to one Aura channel (the controller can't be asked).</summary>
public sealed record AuraLastSet(LightingEffect Effect, int? Color);

/// <summary>
/// One channel of the ASUS Aura USB mainboard controller, a device of its own on the page: the mainboard (its onboard LEDs and the 12 V
/// RGB headers, which the controller drives with one effect) or one ARGB 5 V header. The channels come from the configuration table the
/// controller sends, never from a list per model. A write sends the effect, the color for the channel's LEDs (with the mainboard, the
/// same again as the effect while the PC is off) and the save command, so it stays without power and without anything running. The
/// controller has no command that reads the effect back: <see cref="Read"/> shows what KOS last wrote, marked as such.
/// Protocol facts from the OpenRGB project's ASUS Aura USB notes and controller (GPL-2.0; facts only, this code is written from them).
/// </summary>
public sealed class AuraDriver : PeripheralDriver
{
    public const byte EffectCommand = 0x35, ColorCommand = 0x36, SaveCommand = 0x3F, SaveKey = 0x55;
    const int MaskBits = 16; // the color mask is two bytes

    /// <summary>Where the last written effects are kept, by controller firmware and channel. Tests point it elsewhere.</summary>
    public static string LastSetPath { get; set; } = Path.Combine(AppPaths.DataRoot, "aura-last-set.json");

    readonly HidCollection _collection;

    AuraDriver(HidDevice device, HidCollection collection, string firmware, bool mainboard, int header, byte effectChannel, int firstLed, int ledCount)
        : base(device with { Key = $"{device.Key}#aura{effectChannel}" }, "ASUS Aura", Txt.AuraChannel(mainboard, header), tested: false)
    {
        _collection = collection;
        Firmware = firmware;
        IsMainboard = mainboard;
        EffectChannel = effectChannel;
        FirstLed = firstLed;
        LedCount = ledCount;
    }

    public string Firmware { get; }
    public bool IsMainboard { get; }
    public byte EffectChannel { get; }
    public int FirstLed { get; }
    public int LedCount { get; }

    public override PeripheralKind Kind => PeripheralKind.Other;
    public override IReadOnlySet<PeripheralSetting> Writable => new HashSet<PeripheralSetting> { PeripheralSetting.Lighting };
    public override bool StoredOnly => true;

    /// <summary>
    /// The controller's channels, or none when the device isn't an Aura mainboard controller (another ASUS device, an older
    /// addressable-only controller) or doesn't answer the two reads. Only reads are sent here.
    /// </summary>
    public static IReadOnlyList<PeripheralDriver> Channels(HidDevice device)
    {
        if (device.Collections.FirstOrDefault(c => AuraLink.IsCandidate(c) && AuraLink.MainboardPids.Contains(c.ProductId)) is not { } c) return [];
        try
        {
            var (fw, tb) = With(c, true, t => (AuraLink.Request(t, AuraLink.FirmwareRequest), AuraLink.Request(t, AuraLink.ConfigRequest)));
            if (fw is null || tb is null || AuraLink.Table(tb) is not { } table)
            {
                Log.Warn($"Peripherals: the ASUS Aura controller {c.ProductId:X4} didn't answer the firmware or configuration table read.");
                return [];
            }
            return Layout(device, c, AuraLink.Firmware(fw), table);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or TimeoutException)
        {
            Log.Warn($"Peripherals: reading the ASUS Aura controller failed: {ex.Message}");
            return [];
        }
    }

    /// <summary>
    /// The channels a configuration table describes: the mainboard (when it has LEDs), then each ARGB header. Effect channels: firmware
    /// AULA3-AR32 numbers the ARGB headers from 0 and puts the mainboard after them; the others put the mainboard at 0 and the headers
    /// after it. LEDs: the mainboard's first, then one per ARGB header (its color slot).
    /// </summary>
    public static IReadOnlyList<PeripheralDriver> Layout(HidDevice device, HidCollection collection, string firmware, AuraTable table)
    {
        var argbFirst = firmware.StartsWith("AULA3-AR32", StringComparison.Ordinal);
        var list = new List<PeripheralDriver>();
        var channel = 0;
        if (table.MainboardLeds > 0)
        {
            list.Add(new AuraDriver(device, collection, firmware, true, 0, (byte)(argbFirst ? table.ArgbHeaders : channel), 0, table.MainboardLeds));
            if (!argbFirst) channel++;
        }
        for (var i = 0; i < table.ArgbHeaders; i++, channel++)
            list.Add(new AuraDriver(device, collection, firmware, false, i + 1, (byte)channel, table.MainboardLeds + i, 1));
        return list.Where(d => ((AuraDriver)d).FirstLed + ((AuraDriver)d).LedCount <= MaskBits).ToList(); // a table beyond the mask is refused
    }

    public override PeripheralState Read() => new()
    {
        Firmware = Firmware,
        Lighting = Saved().TryGetValue(SaveKeyName, out var last)
            ? new PeripheralLighting(last.Effect, last.Color, LastSetByKos: true)
            : new PeripheralLighting(LightingEffect.Other, null, LastSetByKos: true),
    };

    public override PeripheralState SetLighting(LightingEffect effect, int color)
    {
        var mode = effect switch
        {
            LightingEffect.Off => (byte)0, LightingEffect.Static => (byte)1, LightingEffect.Breathing => (byte)2, LightingEffect.Spectrum => (byte)4,
            _ => throw Unsupported(),
        };
        Require(color is >= 0 and <= 0xFFFFFF, Txt.PeripheralColorInvalid);
        var rgb = effect is LightingEffect.Static or LightingEffect.Breathing ? color : 0;
        With(_collection, true, t =>
        {
            foreach (var report in Reports(mode, rgb)) t.Write(AuraLink.ReportId, report);
            return 0;
        });
        var saved = Saved();
        saved[SaveKeyName] = new AuraLastSet(effect, effect is LightingEffect.Static or LightingEffect.Breathing ? color : null);
        JsonFile.Save(LastSetPath, saved);
        return Read();
    }

    /// <summary>
    /// Puts the ARGB headers in Gen1 mode (the controller can be left in Gen2, its LED-count detection mode, by Armoury Crate; Gen1 fans
    /// then show wrong colors: the friend's fans set to white lit red, in Armoury Crate too). OpenRGB sends it the same way since 2025-09.
    /// </summary>
    public static readonly byte[] Gen1 = { 0x52, 0x53, 0x00, 0x01 };

    /// <summary>The reports a write sends, in order, after the report id: Gen1, effect, color, (mainboard: both again for the PC off), save.</summary>
    public IReadOnlyList<byte[]> Reports(byte mode, int rgb)
    {
        var list = new List<byte[]> { Gen1, Effect(mode, shutdown: false), Color(rgb, shutdown: false) };
        if (IsMainboard) list.AddRange(new[] { Effect(mode, shutdown: true), Color(rgb, shutdown: true) });
        list.Add(new[] { SaveCommand, SaveKey });
        return list;
    }

    byte[] Effect(byte mode, bool shutdown) => new byte[] { EffectCommand, EffectChannel, 0x00, (byte)(shutdown ? 1 : 0), mode };

    byte[] Color(int rgb, bool shutdown)
    {
        var mask = ((1 << LedCount) - 1) << FirstLed;
        var report = new byte[AuraLink.ReportLength - 1];
        report[0] = ColorCommand;
        report[1] = (byte)(mask >> 8);
        report[2] = (byte)mask;
        report[3] = (byte)(shutdown ? 1 : 0);
        for (var led = FirstLed; led < FirstLed + LedCount; led++)
        {
            report[4 + 3 * led] = (byte)(rgb >> 16);
            report[5 + 3 * led] = (byte)(rgb >> 8);
            report[6 + 3 * led] = (byte)rgb;
        }
        return report;
    }

    string SaveKeyName => $"{Firmware}#{EffectChannel}#{FirstLed}";

    static Dictionary<string, AuraLastSet> Saved() => JsonFile.Load<Dictionary<string, AuraLastSet>>(LastSetPath); // unreadable: empty
}
