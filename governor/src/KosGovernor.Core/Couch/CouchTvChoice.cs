using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>
/// TV mode's choices (phase 26d): the screen that is the TV (by <see cref="ScreenKey"/>), the sound output (its id, null: leave it),
/// HDR (-1 as it is, 0 off, 1 on). Kept in <c>HKCU\Software\TheKOS\Couch</c> as <c>TvScreen</c>, <c>TvOutput</c> and <c>TvHdr</c>: the
/// engine writes the first two when the person chooses in couch mode, and the toolbox's TV HDR entry writes the third too.
/// </summary>
public sealed record CouchTvChoice(string Screen, string? Output, int Hdr)
{
    public const int MaxText = 200;

    /// <summary>A TV was chosen: the first press of TV mode asks first when not.</summary>
    public bool Configured => Screen.Length > 0;

    /// <summary>What finds a screen again after a restart: its EDID product and name (the adapter's numbers change).</summary>
    public static string ScreenKey(string product, string name) => $"{product}|{name}";

    /// <summary>Pure: a text too long or with control characters, or another HDR number, reads as not chosen.</summary>
    public static CouchTvChoice From(string? screen, string? output, int? hdr) =>
        new(Fits(screen) ? screen! : "", Fits(output) ? output : null, hdr is 0 or 1 ? hdr.Value : -1);

    static bool Fits(string? text) => text is { Length: > 0 and <= MaxText } && !text.Any(char.IsControl);

    public static CouchTvChoice Read(string path = CouchSettings.Path)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            return From(key?.GetValue("TvScreen") as string, key?.GetValue("TvOutput") as string, key?.GetValue("TvHdr") as int?);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return From(null, null, null); }
    }

    /// <summary>Saves a choice made in couch mode; false when it couldn't be written. HDR -1 removes the value (as it is).</summary>
    public bool Save(string path = CouchSettings.Path)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(path);
            key.SetValue("TvScreen", Screen, RegistryValueKind.String);
            if (Output is null) key.DeleteValue("TvOutput", false); else key.SetValue("TvOutput", Output, RegistryValueKind.String);
            if (Hdr < 0) key.DeleteValue("TvHdr", false); else key.SetValue("TvHdr", Hdr, RegistryValueKind.DWord);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Warn($"Couch mode: TV mode's choice wasn't saved ({ex.Message}).");
            return false;
        }
    }
}
