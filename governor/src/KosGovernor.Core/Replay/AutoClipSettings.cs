using System.Text.Json;
using System.Text.RegularExpressions;
using KosToolbox.Core.Text;

namespace KosGovernor.Core;

/// <summary>The clips the replay saves by itself in one game: off by default, and which plays count.</summary>
public sealed class AutoClipGame
{
    public const int MinKills = 2, MaxKills = 5;
    public bool On { get; set; }
    /// <summary>Kills in one round (CS2) or in a row (LoL) from which a clip is saved; 0 = kills never do.</summary>
    public int Kills { get; set; } = 3;
    /// <summary>A match won saves a clip.</summary>
    public bool Win { get; set; } = true;
}

/// <summary>Automatic clips (governor/README.md, Automatic clips): the instant replay saves by itself what the game itself reports.</summary>
public sealed class AutoClipSettings
{
    public AutoClipGame Cs2 { get; set; } = new();
    public AutoClipGame Lol { get; set; } = new();
    /// <summary>The "Clip saved" notice for automatic clips (the ones asked for always have it).</summary>
    public bool Notice { get; set; } = true;

    /// <summary>The settings of the game a program is (a name with or without .exe); null when KOS has no source for it.</summary>
    public AutoClipGame? For(string? program) => program is null ? null : GameList.Key(program).ToLowerInvariant() switch
    {
        "cs2" => Cs2,
        "league of legends" => Lol,
        _ => null,
    };

    internal static void Migrate(ReplaySettings r)
    {
        r.AutoClips ??= new();
        r.AutoClips.Cs2 ??= new();
        r.AutoClips.Lol ??= new();
    }

    internal static IEnumerable<string> Problems(ReplaySettings r)
    {
        if (r.AutoClips is not { Cs2: { } cs2, Lol: { } lol }) { yield return Txt.EngRsMissing; yield break; }
        foreach (var g in new[] { cs2, lol })
        {
            if (g.Kills is not 0 and (< AutoClipGame.MinKills or > AutoClipGame.MaxKills)) yield return Txt.AutoClipKillsRange(AutoClipGame.MinKills, AutoClipGame.MaxKills);
            if (g is { On: true, Kills: 0, Win: false }) yield return Txt.AutoClipChoosePlay;
        }
    }
}

/// <summary>A clip's name: "KOS Replay 2026-12-25 21-32-05.mp4", an automatic one with the game and the play before ".mp4"
/// ("... CS2 3 kills.mp4"). KosReplay.exe has the same rule (ReplayCore.cpp, IsClipName): only these names are ever deleted.</summary>
public static partial class AutoClipName
{
    internal const string Pattern = " (?:CS2|LoL)(?: [0-9]{1,2} (?:kills|abates)(?: (?:win|vitória))?| (?:win|vitória))";

    [GeneratedRegex(@"^KOS Replay [0-9-]{10} [0-9-]{8}" + Pattern + @"(?: \([0-9]{1,4}\))?\.mp4$", RegexOptions.CultureInvariant)]
    private static partial Regex Auto();

    public static bool IsAuto(string file) => Auto().IsMatch(file);

    internal static string Label(string game, Play play) =>
        game + (play.Kills > 0 ? $" {Math.Min(play.Kills, 99)} {Txt.AutoClipKillsWord}" : "") + (play.Win ? $" {Txt.AutoClipWinWord}" : "");
}

public enum AutoClipState { Off, WaitingForReplay, WaitingForGame, WaitingForData, Receiving, Problem }

/// <summary>What automatic clips do now, from KOS Engine to KOS Governor and the Toolbox (one way, a file in the engine's admin folder).</summary>
public sealed class AutoClipStatus
{
    public AutoClipState Cs2 { get; set; }
    public AutoClipState Lol { get; set; }
    /// <summary>Why CS2's configuration file or KOS's port couldn't be used.</summary>
    public string? Cs2Problem { get; set; }

    public static string FilePath => Path.Combine(ConfigStore.Directory, "auto-clips.json");

    internal static void Publish(AutoClipStatus s)
    {
        ConfigStore.PrepareDirectory();
        DirectorChannel.Write(FilePath, JsonSerializer.Serialize(s, GovernorJson.Default.AutoClipStatus));
    }

    /// <summary>The engine's last word; null when there is none or it can't be read.</summary>
    public static AutoClipStatus? Read(string? path = null)
    {
        try { return JsonSerializer.Deserialize(File.ReadAllText(path ?? FilePath), GovernorJson.Default.AutoClipStatus); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>The line under a game's switch: whether KOS receives its data, and what to do when it doesn't.</summary>
    public static string Text(ReplaySettings r, bool cs2, bool engineRunning, AutoClipStatus? now)
    {
        if (!(cs2 ? r.AutoClips.Cs2 : r.AutoClips.Lol).On) return Txt.Off;
        if (!engineRunning) return Txt.AutoClipNoEngine;
        return (cs2 ? now?.Cs2 : now?.Lol) switch
        {
            AutoClipState.Receiving => Txt.AutoClipReceiving,
            AutoClipState.WaitingForData => cs2 ? Txt.AutoClipNoDataCs2 : Txt.AutoClipNoDataLol,
            AutoClipState.WaitingForGame => Txt.AutoClipWaitsGame,
            AutoClipState.Problem => now?.Cs2Problem ?? Txt.AutoClipNoDataCs2,
            _ => r.Enabled ? Txt.AutoClipWaitsReplay : Txt.AutoClipReplayOff,
        };
    }
}
