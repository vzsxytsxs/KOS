using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>What the light bar of a DualSense or DualShock 4 shows in couch mode: left as the controller has it (the default), off
/// (sent black), one colour, the battery's colour, or the colour of the game that runs. The numbers are what the registry keeps:
/// Off came last and takes the last one (it is shown second).</summary>
public enum LightMode { Own, Fixed, Battery, Game, Off }

/// <summary>
/// The light bar option of couch mode (phase 26d). Kept in <c>HKCU\Software\TheKOS\Couch</c> as <c>LightBar</c> (a
/// <see cref="LightMode"/>) and <c>LightBarColor</c> (a place in <see cref="Colors"/>): the engine writes them when the person
/// chooses in couch mode, the toolbox's controller card writes them too. The engine is the only one that sends the colour, and only
/// while couch mode is on (it reads the controllers then).
/// </summary>
public sealed record CouchLight(LightMode Mode, int Color)
{
    /// <summary>The colours to choose from: blue, red, green, yellow, pink, cyan, orange, white.</summary>
    public static readonly int[] Colors = [0x0040FF, 0xFF0000, 0x00FF00, 0xFFC000, 0xFF00C0, 0x00FFFF, 0xFF6000, 0xFFFFFF];
    public const int Green = 0x00FF00, Yellow = 0xFFC000, Red = 0xFF0000;
    /// <summary>The battery's bands: red at the percentage the low battery notice is given at, yellow up to half.</summary>
    public const int RedUpTo = 15, YellowUpTo = 50;
    /// <summary>What a controller was last sent, beside a colour: nothing since it was connected (it shows its own light), or its
    /// own light given back.</summary>
    public const int Untouched = -2, Own = -1;

    /// <summary>Pure: any other number reads as the controller's own light, and as the first colour.</summary>
    public static CouchLight From(int? mode, int? color) =>
        new(mode is >= 0 and <= (int)LightMode.Off ? (LightMode)mode.Value : LightMode.Own, color is >= 0 && color < Colors.Length ? color.Value : 0);

    /// <summary>The colour a controller should show (0xRRGGBB), or null: its own light. <paramref name="percent"/>: its battery
    /// (-1 not known yet: nothing is sent until it is). <paramref name="game"/>: the colour of the game that runs, when it has one.</summary>
    public int? Wanted(int percent, int? game) => Mode switch
    {
        LightMode.Off => 0,
        LightMode.Fixed => Colors[Color],
        LightMode.Battery => percent < 0 ? null : percent <= RedUpTo ? Red : percent <= YellowUpTo ? Yellow : Green,
        LightMode.Game => game & 0xFFFFFF,
        _ => null,
    };

    /// <summary>Whether a report is to be sent: only when what is wanted differs from what the controller was last sent (a
    /// DualSense blinks at every setup), and never to give back a light the controller still has.</summary>
    public static bool Changes(int sent, int? wanted) => (wanted ?? Own) != sent && !(sent == Untouched && wanted is null);

    public static CouchLight Read(string path = CouchSettings.Path)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            return From(key?.GetValue("LightBar") as int?, key?.GetValue("LightBarColor") as int?);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return From(null, null); }
    }

    /// <summary>Saves the choice; false when it couldn't be written.</summary>
    public bool Save(string path = CouchSettings.Path)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(path);
            key.SetValue("LightBar", (int)Mode, RegistryValueKind.DWord);
            key.SetValue("LightBarColor", Color, RegistryValueKind.DWord);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Warn($"Couch mode: the light bar's choice wasn't saved ({ex.Message}).");
            return false;
        }
    }
}
