using KosGovernor.Core;

namespace KosGovernor.ViewModels;

/// <summary>One game of the replay page's Automatic clips card: its switch, which plays count, and whether KOS receives its data.</summary>
public sealed class AutoClipRow(Func<GovernorConfig> config, Func<Action<GovernorConfig>, string?, bool> mutate, bool cs2) : ObservableObject
{
    public string Name => cs2 ? Txt.AutoClipCs2 : Txt.AutoClipLol;
    public string KillsName => Txt.AutoClipKillsName(Name);
    public string WinName => Txt.AutoClipWinName(Name);
    AutoClipGame Of(GovernorConfig c) => cs2 ? c.Replay.AutoClips.Cs2 : c.Replay.AutoClips.Lol;
    AutoClipGame Now => Of(config());

    public bool IsOn { get => Now.On; set { if (value != Now.On) mutate(c => Of(c).On = value, Txt.AutoClipSwitched(Name, value)); } }
    public IReadOnlyList<string> KillChoices => [Txt.AutoClipKillsNever, .. Enumerable.Range(AutoClipGame.MinKills, AutoClipGame.MaxKills - AutoClipGame.MinKills + 1).Select(Say)];
    string Say(int kills) => kills == 0 ? Txt.AutoClipKillsNever : cs2 ? Txt.AutoClipKillsInRound(kills) : Txt.AutoClipKillsInRow(kills);
    public string Kills
    {
        get => Say(Now.Kills);
        set
        {
            var i = KillChoices.ToList().IndexOf(value);
            var kills = i <= 0 ? 0 : i + AutoClipGame.MinKills - 1;
            if (i >= 0 && kills != Now.Kills) mutate(c => Of(c).Kills = kills, null);
        }
    }
    public bool Win { get => Now.Win; set { if (value != Now.Win) mutate(c => Of(c).Win = value, null); } }

    /// <summary>Riot asks every product that uses its data to show this.</summary>
    public string? Notice => cs2 ? null : Txt.AutoClipRiotNotice;
    public bool HasNotice => !cs2 && IsOn;

    string _state = "";
    public string State { get => _state; private set => Set(ref _state, value); }
    /// <summary>Reads the state again (the page's timer).</summary>
    internal void Follow(bool engine, AutoClipStatus? status) => State = AutoClipStatus.Text(config().Replay, cs2, engine, status);
    internal void Refresh() { foreach (var n in new[] { nameof(IsOn), nameof(Kills), nameof(Win), nameof(HasNotice) }) Raise(n); }
}
