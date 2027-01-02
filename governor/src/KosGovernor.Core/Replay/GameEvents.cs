using System.Text.Json;

namespace KosGovernor.Core;

/// <summary>Something worth a clip: kills (0 = none) and a match won.</summary>
internal readonly record struct Play(int Kills, bool Win)
{
    public Play With(Play other) => new(Math.Max(Kills, other.Kills), Win || other.Win);
}

/// <summary>
/// The player's own plays in what CS2 posts (Game State Integration). Once dead, "player" is whoever is being watched: only a post whose
/// player is the provider (the account CS2 runs with) counts. Everything read here is untrusted: a missing or odd value is no play.
/// </summary>
internal sealed class Cs2Events
{
    string? _map, _team;
    int _kills = -1;  // the last own count; -1: none seen yet, so the first one is never a play
    bool _over = true; // the match's end was seen, or no match yet

    /// <summary>The play in this post, if any, and whether another match began with it.</summary>
    public (bool NewMatch, Play? Play) Read(JsonElement root, AutoClipGame wants)
    {
        if (Get(root, "map") is not { } map || Text(map, "name") is not { } name || Text(map, "phase") is not { } phase) { _map = null; return (false, null); } // the menu
        var newMatch = name != _map || _over && phase != "gameover";
        if (newMatch) (_map, _team, _kills, _over) = (name, null, -1, phase == "gameover");
        // No rounds in these: "kills in the round" only ever grows.
        if (Text(map, "mode") is null or "deathmatch" or "gungameprogressive" or "training") return (newMatch, null);

        var play = default(Play);
        if (Get(root, "player") is { } player && Text(player, "steamid") is { } id && id == (Get(root, "provider") is { } p ? Text(p, "steamid") : null))
        {
            _team = Text(player, "team") ?? _team;
            if (Get(player, "state") is { } state && Number(state, "round_kills") is { } kills)
            {
                if (_kills >= 0 && kills > _kills && wants.Kills > 0 && kills >= wants.Kills && phase != "warmup") play = play with { Kills = kills };
                _kills = kills;
            }
        }
        if (phase == "gameover" && !_over)
        {
            _over = true;
            var (ct, t) = (Score(map, "team_ct"), Score(map, "team_t"));
            if (wants.Win && (_team == "CT" && ct > t || _team == "T" && t > ct)) play = play with { Win = true };
        }
        return (newMatch, play == default ? null : play);
    }

    static int? Score(JsonElement map, string team) => Get(map, team) is { } side ? Number(side, "score") : null;

    internal static JsonElement? Get(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;
    internal static string? Text(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && String(v) is { Length: > 0 and <= 128 } s ? s : null;
    /// <summary>A string's text; null for anything else, and for one that isn't valid text (half of a surrogate pair: GetString throws).</summary>
    internal static string? String(JsonElement v)
    {
        try { return v.ValueKind == JsonValueKind.String ? v.GetString() : null; }
        catch (InvalidOperationException) { return null; }
    }
    internal static int? Number(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n is >= 0 and <= 1_000_000 ? n : null;
}

/// <summary>The player's own plays in LoL's event list (Live Client Data, /liveclientdata/eventdata): one of these per match.</summary>
internal sealed class LolEvents
{
    int _last = -1;
    bool _started;

    /// <summary>The plays since the last read, as one; events that were there at the first read are history, not plays.</summary>
    public Play? Read(JsonElement root, string? me, AutoClipGame wants)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Events", out var events) || events.ValueKind != JsonValueKind.Array) return null;
        var play = default(Play);
        var last = _last;
        foreach (var e in events.EnumerateArray())
        {
            if (Cs2Events.Number(e, "EventID") is not { } id || id <= _last) continue;
            last = Math.Max(last, id);
            if (!_started || string.IsNullOrWhiteSpace(me)) continue; // no player of our own: a spectator
            switch (Cs2Events.Text(e, "EventName"))
            {
                case "Multikill" when wants.Kills > 0 && Same(Cs2Events.Text(e, "KillerName"), me) && Cs2Events.Number(e, "KillStreak") is { } streak && streak >= wants.Kills:
                    play = play.With(new(streak, false));
                    break;
                case "GameEnd" when wants.Win && Cs2Events.Text(e, "Result") == "Win":
                    play = play.With(new(0, true));
                    break;
            }
        }
        (_last, _started) = (last, true);
        return play == default ? null : play;
    }

    /// <summary>The events name a player without the Riot ID's #tag, activeplayername gives it with it.</summary>
    static bool Same(string? killer, string me) => killer is not null && Name(killer).Equals(Name(me), StringComparison.OrdinalIgnoreCase);
    static string Name(string riotId) => riotId.Split('#')[0].Trim(); // shortcut: two players with one name and different tags look the same, when Riot puts the tag in the events
}
