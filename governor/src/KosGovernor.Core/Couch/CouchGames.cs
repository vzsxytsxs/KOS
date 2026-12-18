using System.Globalization;

namespace KosGovernor.Core;

/// <summary>One game as the couch app shows it. <see cref="LastPlayed"/> is unix seconds (0 = never).</summary>
public sealed record CouchGame(string Id, string Name, string Launcher, string Cover, string Exe, string Icon, long LastPlayed, int Minutes, string Profile);

/// <summary>The couch app's game list: the library, with when each game was last played and for how long from the gamemode history
/// (only Steam records a last-played time itself, so the history is what makes "continue" work for the other stores).</summary>
public static class CouchGames
{
    /// <summary>Newest played first, then by name; no cap on the count.</summary>
    public static List<CouchGame> Build(IReadOnlyList<LibraryGame> library, GameHistoryFile history, GovernorConfig config) =>
        library.Select(g =>
        {
            var sessions = GameHistory.For(history, g.Programs); // each history key once, with the history's own comparison
            var last = Math.Max(Unix(g.LastPlayed), sessions.Count > 0 ? Unix(sessions[0].Start) : 0);
            return new CouchGame(g.Id, g.Name, g.Launcher, g.Cover ?? "", g.Exe ?? "", g.Icon ?? "", last, sessions.Sum(s => s.Minutes),
                g.Programs.Select(p => config.AutoGamemode.SettingsFor(p)?.Profile).FirstOrDefault(p => p is not null) ?? "");
        }).OrderByDescending(g => g.LastPlayed).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();

    static long Unix(DateTime? utc) => utc is { } t ? new DateTimeOffset(DateTime.SpecifyKind(t, DateTimeKind.Utc)).ToUnixTimeSeconds() : 0;

    /// <summary>One line of the pipe protocol; every text field goes through <see cref="Field"/>, so no field can add a field or a line.</summary>
    public static string Line(CouchGame g) => string.Join('\t',
        "game", Field(g.Id, 300), Field(g.Name, 260), Field(g.Launcher, 40), Field(g.Cover, 260), Field(g.Exe, 260), Field(g.Icon, 260),
        g.LastPlayed.ToString(CultureInfo.InvariantCulture), g.Minutes.ToString(CultureInfo.InvariantCulture), Field(g.Profile, 80));

    /// <summary>Tabs, CR, LF and every other control character (and the Unicode line/paragraph separators) become a space; then trimmed
    /// and cut to <paramref name="max"/> characters, never in the middle of a surrogate pair. Null is "".</summary>
    internal static string Field(string? text, int max)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var s = string.Create(text.Length, text, (span, t) =>
        {
            for (var i = 0; i < t.Length; i++) span[i] = char.IsControl(t[i]) || t[i] is (char)0x2028 or (char)0x2029 ? ' ' : t[i];
        }).Trim();
        if (s.Length <= max) return s;
        return s[..(char.IsHighSurrogate(s[max - 1]) ? max - 1 : max)];
    }
}
