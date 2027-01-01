using KosToolbox.Core.Peripherals.Hid;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.Peripherals.Ajazz;

/// <summary>The light KOS last wrote (the keyboard can't be asked): the effect number (<see cref="Ak820Driver.Modes"/>), brightness 1–4, speed 1–5.</summary>
public sealed record Ak820Light(int Mode, int Brightness, int Speed);

/// <summary>What <see cref="Ak820Driver.LastSetPath"/> holds.</summary>
public sealed class Ak820LastSet { public Ak820Light? Light { get; set; } }

/// <summary>
/// The wired, white-only AJAZZ AK820 with the Semico controller (1A2C:6E81; other AK820s use other controllers and protocols). Report 07 on
/// FF01:0001: the feature report answers the firmware version, the output report FF FF mode-1 brightness speed-1 00 00 sets the light. The
/// keyboard can't report its light, so <see cref="Light"/> is the last one KOS wrote. The light isn't a <see cref="PeripheralSetting"/>:
/// gamemode, which puts back what it read, never writes it. Not sent on purpose: brightness 0 (off or the lowest level, the sources
/// disagree), and the commands for keys, macros and factory reset.
/// Protocol facts from github.com/garrythedude/AK820 (MIT; its 1A2C:9605 twin) and github.com/muskycheese1/-AJAZZ-AK820-Driver (this id; no
/// license, facts only). Not checked on hardware.
/// </summary>
public sealed class Ak820Driver : PeripheralDriver
{
    public const byte ReportId = 0x07;
    public const int ReportLength = 8, MaxBrightness = 4, MaxSpeed = 5, StaticMode = 1;
    /// <summary>The effect numbers the vendor app offers (there is no 2).</summary>
    public static readonly IReadOnlyList<int> Modes = Enumerable.Range(1, 20).Where(m => m != 2).ToList();

    /// <summary>Where the last written light is kept. Tests point it elsewhere.</summary>
    // shortcut: one light for the model, so two of these keyboards on one PC show each other's; key it by device when someone has two.
    public static string? LastSetPath { get; set; }
    static string StorePath => LastSetPath ?? Path.Combine(AppPaths.DataRoot, "ak820-last-set.json");

    readonly HidCollection _collection;

    Ak820Driver(HidDevice device, HidCollection collection) : base(device, "AJAZZ AK820", "AJAZZ AK820", tested: false) => _collection = collection;

    public static Ak820Driver? Claim(HidDevice d) =>
        d.VendorId == 0x1A2C && d.ProductId == 0x6E81 && d.Collections.FirstOrDefault(c => c.Interface == 1 && c.UsagePage == 0xFF01 && c.Usage == 0x0001
            && c.OutputLength == ReportLength && c.FeatureLength == ReportLength) is { } c ? new Ak820Driver(d, c) : null;

    public override PeripheralKind Kind => PeripheralKind.Keyboard;
    public override PeripheralConnection? Connection => PeripheralConnection.Wired;
    public override PeripheralBattery? ReadBattery() => null; // a cable: nothing to ask

    /// <summary>The light KOS last wrote; null when it wrote none yet.</summary>
    public Ak820Light? Light { get; private set; }

    public override PeripheralState Read()
    {
        var state = new PeripheralState { Firmware = With(_collection, false, Firmware) };
        // The file is the user's: anything KOS wouldn't write reads as not set.
        Light = JsonFile.Load(StorePath, KosJson.Default.Ak820LastSet).Light is { } l && Valid(l) ? l : null;
        return state;
    }

    /// <summary>Sets the light, once, after the keyboard answered the version read. Nothing can be read back.</summary>
    public PeripheralState SetLight(Ak820Light light)
    {
        Require(Valid(light), Txt.Ak820LightInvalid);
        var firmware = With(_collection, true, t =>
        {
            var version = Firmware(t);
            t.Write(ReportId, new byte[] { 0xFF, 0xFF, (byte)(light.Mode - 1), (byte)light.Brightness, (byte)(light.Speed - 1), 0, 0 });
            return version;
        });
        Light = light;
        try { JsonFile.Save(StorePath, new Ak820LastSet { Light = light }, KosJson.Default.Ak820LastSet); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Peripherals: the AK820's light was sent, but keeping it for the next read failed: {ex.Message}"); // the keyboard has it: not a failed change
        }
        return new PeripheralState { Firmware = firmware };
    }

    static bool Valid(Ak820Light l) => Modes.Contains(l.Mode) && l.Brightness is >= 1 and <= MaxBrightness && l.Speed is >= 1 and <= MaxSpeed;

    /// <summary>07 01 16 .. = 1.16. Another answer is another keyboard: it is refused.</summary>
    static string Firmware(IHidTransport t) =>
        t.GetFeature(ReportId) is { Length: >= 3 } r && r[0] == ReportId && (r[1] | r[2]) != 0 ? $"{r[1]:X}.{r[2]:X2}" : throw new PeripheralException(Txt.Ak820NoAnswer);
}
