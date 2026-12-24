using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>What opens the couch when the logo button can't be read: View + Menu, both sticks pressed, or nothing.</summary>
public enum CouchCombo { ViewMenu = 0, Sticks = 1, Off = 2 }

/// <summary>
/// The couch mode's switches, as the toolbox writes them to <c>HKCU\Software\TheKOS\Couch</c>: off by default (<c>Enabled</c> 1: on;
/// 2: on only while a controller is connected, <see cref="PadOnly"/>), the logo button's hold time (only one of
/// <see cref="HoldChoices"/>) and the fallback combination. The couch app keeps its own in that key too (<c>Sounds</c>, its menu's
/// sounds, <c>OpenSound</c>, which of its two opening sounds, and <c>DimMinutes</c>, when its window darkens), which the engine never
/// reads. Phase 26d's: <c>Capture</c> (1: the PlayStation controllers' capture button takes a screenshot or saves the clip; off by
/// default) and <c>TvAtStart</c> (1: couch mode opens in TV mode). TV mode's screen, sound output and HDR are <see cref="CouchTvChoice"/>.
/// </summary>
public sealed record CouchSettings(bool Enabled, int HoldMs, CouchCombo Combo, bool Capture = false, bool TvAtStart = false)
{
    public const string Path = @"Software\TheKOS\Couch";
    public const int DefaultHoldMs = 500;
    public static readonly int[] HoldChoices = [300, 500, 750, 1000];

    /// <summary>On, with KosCouch.exe running only while a controller is connected (<see cref="CouchPresence"/>). Set from the same
    /// number as <see cref="Enabled"/>, so it is never true with couch mode off.</summary>
    public bool PadOnly { get; init; }

    /// <summary>Pure: anything the toolbox wouldn't write (absent, another number) reads as the default.</summary>
    public static CouchSettings From(int? enabled, int? holdMs, int? combo, int? capture = null, int? tvAtStart = null) =>
        new(enabled is 1 or 2,
            holdMs is { } h && HoldChoices.Contains(h) ? h : DefaultHoldMs,
            combo is >= 0 and <= 2 ? (CouchCombo)combo.Value : CouchCombo.ViewMenu,
            capture == 1, tvAtStart == 1) { PadOnly = enabled == 2 };

    /// <summary>A missing key, or a value of another type, is "absent"; never throws (the engine reads it at every change).</summary>
    public static CouchSettings Read()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Path);
            return From(key?.GetValue("Enabled") as int?, key?.GetValue("HoldMs") as int?, key?.GetValue("Combo") as int?,
                key?.GetValue("Capture") as int?, key?.GetValue("TvAtStart") as int?);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return From(null, null, null);
        }
    }

    /// <summary>How old the shortcut's request (<see cref="TakeOpenAsked"/>) may be and still be meant.</summary>
    public const int AskedMs = 10_000;

    /// <summary>
    /// The Start menu shortcut's request to open couch mode, for when it is on only with a controller connected and KosCouch.exe is
    /// closed (no window of it to ask): <c>OpenAsked</c> in that key, a QWORD with the time of asking as Windows counts it (a
    /// FILETIME), written by KosCouch.exe as the user. The value is removed whatever it holds, so one request opens couch mode once;
    /// true only for a time no older than <see cref="AskedMs"/>, so a request left while nobody looked isn't answered later.
    /// <paramref name="path"/> is another key only in the tests.
    /// </summary>
    public static bool TakeOpenAsked(DateTime utcNow, string path = Path)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(path, writable: true);
            if (key?.GetValue("OpenAsked") is not { } asked) return false;
            key.DeleteValue("OpenAsked", throwOnMissingValue: false);
            return asked is long time && Recent(time, utcNow.ToFileTimeUtc());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    /// <summary>Pure: asked at most <see cref="AskedMs"/> ago and not in the future, both in FILETIME's 100 ns. A time so far in
    /// the past that the difference wraps around comes out negative: not recent either.</summary>
    public static bool Recent(long askedTime, long nowTime) => nowTime - askedTime is >= 0 and <= AskedMs * 10_000L;

    /// <summary>
    /// The engine's own mark in that key (<c>SteamNoticed</c> = 1; the toolbox never writes it): the notice that Steam answers the logo
    /// button too was shown. It only keeps that notice from showing twice, so a value it can't read or write just lets it show again.
    /// <paramref name="path"/> is another key only in the tests.
    /// </summary>
    public static bool SteamNoticed(string path = Path)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            return key?.GetValue("SteamNoticed") is 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    /// <summary>Sets that mark. Nothing takes it back: the notice is said once ever.</summary>
    public static void MarkSteamNoticed(string path = Path)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(path);
            key.SetValue("SteamNoticed", 1, RegistryValueKind.DWord);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Warn($"Couch mode: the Steam notice's mark wasn't saved ({ex.Message}).");
        }
    }
}
