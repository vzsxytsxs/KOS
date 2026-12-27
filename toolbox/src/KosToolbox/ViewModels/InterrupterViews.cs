using KosGovernor.Core;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;

namespace KosToolbox.ViewModels;

/// <summary>One program that interrupted the game, and what to do with it during games. Nothing is chosen for the user.</summary>
public sealed class InterrupterRow : ObservableObject
{
    readonly Func<InterrupterChoice, string?> _save;
    Choice<InterrupterChoice> _selected;

    /// <param name="save">Null when saved, else why not.</param>
    internal InterrupterRow(Interrupter i, double seconds, InterrupterChoice now, string? blocked, bool efficiency, Func<InterrupterChoice, string?> save)
    {
        (Exe, _save) = (i.Exe, save);
        Name = i.Title.Length > 0 ? i.Title : i.Exe;
        What = i.Title.Length > 0 ? $"{i.Exe} · {Txt.InterrupterWhat(i.Kind)}" : Txt.InterrupterWhat(i.Kind);
        Amount = Txt.InterrupterAmount(i.Ms / Math.Max(1, seconds), i.Times / Math.Max(1, seconds));
        List<Choice<InterrupterChoice>> choices = [new(Txt.InterrupterNothing, InterrupterChoice.Nothing)];
        if (Interrupter.MayThrottle(i.Kind) && (efficiency || now == InterrupterChoice.Efficiency)) choices.Add(new(Txt.InterrupterEfficiency, InterrupterChoice.Efficiency));
        if (Interrupter.MaySuspend(i.Kind)) choices.Add(new(Txt.InterrupterSuspend, InterrupterChoice.Suspend));
        Choices = choices;
        CanChoose = blocked is null && choices.Count > 1;
        Why = choices.Count > 1 && blocked is not null ? blocked : "";
        _selected = choices.FirstOrDefault(c => c.Value == now) ?? choices[0];
    }

    public string Exe { get; }
    public string Name { get; }
    public string What { get; }
    public string Amount { get; }
    public IReadOnlyList<Choice<InterrupterChoice>> Choices { get; }
    public bool CanChoose { get; }
    /// <summary>Why there is no choice for a program that could have one; empty otherwise.</summary>
    public string Why { get; }
    public Choice<InterrupterChoice> Selected
    {
        get => _selected;
        set
        {
            if (value is null || value == _selected) return;
            if (_save(value.Value) is { } problem) { Toasts.Show(problem, ToastKind.Error); Raise(nameof(Selected)); return; }
            Set(ref _selected, value);
            Toasts.Show(Txt.InterrupterSaved(Exe, value.Label), ToastKind.Success);
        }
    }
}

/// <summary>A session's interruptions on the Stability page.</summary>
public sealed class InterruptersView
{
    /// <param name="config">The Governor's config; null when it can't be read (then nothing can be chosen).</param>
    /// <param name="efficiency">Whether Windows can put a program in efficiency mode on this PC (<see cref="ProcessControl.EfficiencyWorks"/>).</param>
    internal InterruptersView(GamemodeSession session, GovernorConfig? config, bool efficiency, Func<Action<GovernorConfig>, string?> mutate)
    {
        var s = session.Interrupters!;
        var profile = config is null ? null : InterrupterRules.ProfileOf(config, session.Profile);
        Rows = s.List.Select(i => new InterrupterRow(i, s.Seconds, profile is null ? InterrupterChoice.Nothing : InterrupterRules.Of(profile, i.Exe),
            profile is null ? Txt.InterrupterNoConfig : InterrupterRules.HasOwnRule(profile, i.Exe) ? Txt.InterrupterOwnRule : null, efficiency,
            choice => mutate(c => InterrupterRules.Choose(c, session.Profile, i.Exe, choice)))).ToList();
        Summary = Rows.Count == 0 ? Txt.InterrupterNobody : "";
        Note = Txt.InterrupterLooked(s.Samples, s.Seconds) + (efficiency || !s.List.Any(i => Interrupter.MayThrottle(i.Kind)) ? "" : " " + Txt.InterrupterEfficiencyOff);
    }

    public IReadOnlyList<InterrupterRow> Rows { get; }
    public string Summary { get; }
    public string Note { get; }
}
