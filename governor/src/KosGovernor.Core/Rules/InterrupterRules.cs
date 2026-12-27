namespace KosGovernor.Core;

public enum InterrupterChoice { Nothing, Efficiency, Suspend }

/// <summary>
/// What the user chose for a program that interrupts games: a gamemode rule of the profile that is undone after the game
/// (<see cref="ProcessRule.UndoAtEnd"/>), so it shows with the others in KOS Governor › Gamemode.
/// </summary>
public static class InterrupterRules
{
    /// <summary>The profile the session ran with; the active one when it was renamed or deleted.</summary>
    public static Profile ProfileOf(GovernorConfig config, string name) => config.Profiles.FirstOrDefault(p => p.Name == name) ?? config.Active;

    static ProcessRule? Rule(Profile profile, string exe) => profile.OnEnable.Rules.FirstOrDefault(r => r.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase));

    public static InterrupterChoice Of(Profile profile, string exe) => Rule(profile, exe) is not { UndoAtEnd: true } r ? InterrupterChoice.Nothing
        : r.Action == RuleAction.Suspend ? InterrupterChoice.Suspend : InterrupterChoice.Efficiency;

    /// <summary>The user wrote a gamemode rule for it in KOS Governor: that one stays as it is, and is changed there.</summary>
    public static bool HasOwnRule(Profile profile, string exe) => Rule(profile, exe) is { UndoAtEnd: false };

    public static void Choose(GovernorConfig config, string profileName, string exe, InterrupterChoice choice)
    {
        var profile = ProfileOf(config, profileName);
        if (HasOwnRule(profile, exe)) throw new InvalidOperationException(KosToolbox.Core.Text.Txt.InterrupterOwnRule);
        profile.OnEnable.Rules.RemoveAll(r => r.UndoAtEnd && r.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase));
        if (choice == InterrupterChoice.Nothing) return;
        profile.OnEnable.Rules.Add(choice == InterrupterChoice.Suspend ? new ProcessRule { Exe = exe, UndoAtEnd = true, Action = RuleAction.Suspend }
            : new ProcessRule { Exe = exe, UndoAtEnd = true, Efficiency = Efficiency.On });
    }
}
