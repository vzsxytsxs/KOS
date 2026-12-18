using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>What opens the couch when the logo button can't be read: View + Menu, both sticks pressed, or nothing.</summary>
public enum CouchCombo { ViewMenu = 0, Sticks = 1, Off = 2 }

/// <summary>
/// The couch mode's switches, as the toolbox writes them to <c>HKCU\Software\TheKOS\Couch</c>: off by default, the logo button's hold
/// time (only one of <see cref="HoldChoices"/>) and the fallback combination.
/// </summary>
public sealed record CouchSettings(bool Enabled, int HoldMs, CouchCombo Combo)
{
    public const string Path = @"Software\TheKOS\Couch";
    public const int DefaultHoldMs = 500;
    public static readonly int[] HoldChoices = [300, 500, 750, 1000];

    /// <summary>Pure: anything the toolbox wouldn't write (absent, another number) reads as the default.</summary>
    public static CouchSettings From(int? enabled, int? holdMs, int? combo) =>
        new(enabled == 1,
            holdMs is { } h && HoldChoices.Contains(h) ? h : DefaultHoldMs,
            combo is >= 0 and <= 2 ? (CouchCombo)combo.Value : CouchCombo.ViewMenu);

    /// <summary>A missing key, or a value of another type, is "absent"; never throws (the engine reads it at every change).</summary>
    public static CouchSettings Read()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Path);
            return From(key?.GetValue("Enabled") as int?, key?.GetValue("HoldMs") as int?, key?.GetValue("Combo") as int?);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return From(null, null, null);
        }
    }
}
