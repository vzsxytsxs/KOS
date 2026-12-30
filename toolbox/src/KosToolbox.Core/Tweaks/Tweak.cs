using KosToolbox.Core.Execution;
using KosToolbox.Core.Settings;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Tweaks;

/// <summary>Target value of a setting for an option.</summary>
public readonly record struct Target(bool Ignore, string? Value, bool AbsentAlsoMatches = false)
{
    public static Target Set(string value) => new(false, value);
    /// <summary>Writes <paramref name="value"/>, but also recognizes the absent value as this option (implicit Windows default).</summary>
    public static Target SetOrAbsent(string value) => new(false, value, true);
    public static readonly Target Delete = new(false, null);
    public static readonly Target Any = new(true, null);

    public bool Matches(Settings.ISetting s, string? current) =>
        s.ValueEquals(current, Value) || (AbsentAlsoMatches && current is null);
}

public sealed record TweakOption(string Key, string Label);

/// <summary>How much a change can hurt. High entries confirm before applying their risky option.</summary>
public enum TweakRisk { Normal, High }

/// <summary>How well a tweak's effect is backed by measurements (measure → apply → measure, <see cref="Latency.AbTest"/>).</summary>
public enum Evidence { NotMeasured, Placebo, Marginal, Proven }

public sealed class SettingSpec
{
    public required ISetting Setting { get; init; }
    public required IReadOnlyDictionary<string, Target> Targets { get; init; }
    /// <summary>If the setting doesn't exist on this installation (e.g. removed service), it is ignored instead of making the tweak unavailable.</summary>
    public bool Optional { get; init; }
}

public enum TweakKind { Toggle, Choice }

/// <summary>
/// Definition of a tweak. Enabled/Disabled always refer to the feature named in <see cref="Name"/>.
/// The state is always computed by reading <see cref="Specs"/>; scripts, when present, apply and the specs verify.
/// </summary>
public sealed class Tweak
{
    public const string On = "on", Off = "off";

    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Page { get; init; }
    public string? Tab { get; init; }
    public string? Group { get; init; }
    public TweakKind Kind { get; init; } = TweakKind.Toggle;
    public required IReadOnlyList<TweakOption> Options { get; init; }
    public List<SettingSpec> Specs { get; } = new();

    /// <summary>Script per option. When present, it applies in place of writing the specs directly.</summary>
    public Dictionary<string, ScriptRef> Scripts { get; } = new();

    public bool RequiresReboot { get; set; }
    public bool RestartExplorer { get; set; }
    /// <summary>Warning shown (in a notification) after applying the option that reduces security protections.</summary>
    public string? SecurityNote { get; set; }
    /// <summary>Option considered less secure (warns with <see cref="SecurityNote"/>).</summary>
    public string? LessSecureOption { get; set; }
    /// <summary>Read when the <see cref="SecurityNote"/> warning shows: what applies to this PC (anti-cheats installed), or null.</summary>
    public Func<string?>? SecurityDetail { get; set; }
    /// <summary>Read with the state: something that keeps the chosen option from working now (a shortcut another program has), or null.</summary>
    public Func<string?>? Warning { get; set; }
    /// <summary>
    /// High: applying the risky option (<see cref="LessSecureOption"/> and <see cref="RiskAlsoOptions"/>) asks for confirmation first,
    /// stating <see cref="RiskNote"/>. Every other change is applied directly, with a warning toast afterwards where one exists.
    /// </summary>
    public TweakRisk Risk { get; set; } = TweakRisk.Normal;
    public string? RiskNote { get; set; }
    /// <summary>Options that ask for confirmation besides <see cref="LessSecureOption"/> (for example "paused" for Windows Update, which has no less-secure option).</summary>
    public IReadOnlyList<string> RiskAlsoOptions { get; set; } = Array.Empty<string>();
    /// <summary>Option with an irreversible effect, even without reducing protection (warns with <see cref="ConfirmationNote"/>).</summary>
    public string? ConfirmationOption { get; set; }
    public string? ConfirmationNote { get; set; }
    /// <summary>KOS default option, when verified in the project files.</summary>
    public string? KosDefault { get; set; }
    /// <summary>KOS defaults that change with the security profile (null = no default in that profile). When set,
    /// it applies in place of <see cref="KosDefault"/>.</summary>
    public (string? Basic, string? Advanced)? ProfileDefaults { get; set; }
    /// <summary>KOS default in the given profile. With an unknown profile, tweaks that depend on it have no default.</summary>
    public string? DefaultFor(KosProfile? profile) => ProfileDefaults is not { } p ? KosDefault
        : profile switch { KosProfile.Basic => p.Basic, KosProfile.Advanced => p.Advanced, _ => null };
    /// <summary>Windows default option, only when documented.</summary>
    public string? WindowsDefault { get; set; }
    /// <summary>When false, "restore previous state" isn't reliable (e.g. script with effects outside the specs).</summary>
    public bool Restorable { get; set; } = true;
    /// <summary>KOS project files this tweak was derived from.</summary>
    public string Source { get; set; } = "";
    /// <summary>What A/B measurements showed (the catalog's "evidence"); <see cref="EvidenceNote"/> says what was measured, on what.</summary>
    public Evidence Evidence { get; set; }
    public string EvidenceNote { get; set; } = "";
    /// <summary>Can change performance or latency (CPU scheduling, timers, interrupts/DPC, GPU presentation, power states): offered by
    /// Latency › A/B (the catalog's "measurable"). Set in data\tweaks or, for the GPU entries, in C#.</summary>
    public bool Measurable { get; set; }
    /// <summary>Additional compatibility check; returns the reason it is unavailable, or null.</summary>
    public Func<string?>? Compatibility { get; set; }
    /// <summary>
    /// Why this option (null: values that match no option, a custom restore) can't be applied right now, read from the system;
    /// null = allowed. <see cref="TweakEngine"/> checks it and the elevated process checks it again.
    /// </summary>
    public Func<string?, string?>? Refuse { get; set; }
    /// <summary>
    /// Runs right before an option is applied, on the side that applies it (the elevated process when the toolbox isn't elevated), and
    /// returns why the option can't be applied (null = ready). For work the option needs first, such as putting a pinned file in place.
    /// </summary>
    public Func<string, string?>? Prepare { get; set; }
    /// <summary>A question to confirm before an option, whatever the risk level: only by a user decision (Open-Shell's download; dark Open and Save windows
    /// in other programs while anti-cheat compatibility is on); null = no question.</summary>
    public Func<string, string?>? Ask { get; set; }
    /// <summary>The title and the button of <see cref="Ask"/>'s dialog.</summary>
    public (string Title, string Apply) AskTexts { get; set; }

    public bool NeedsAdmin => Specs.Any(s => s.Setting.MachineWide) || Scripts.Values.Any(s => s.RequiresAdmin);
    public string SearchText => $"{Name} {Description} {Tab} {Group}";

    // ---------- fluent construction used by the catalog ----------

    public static Tweak Toggle(string id, string name, string description, string page, string? tab = null, string? group = null) => new()
    {
        Id = id, Name = name, Description = description, Page = page, Tab = tab, Group = group,
        Options = new[] { new TweakOption(Off, Txt.Disabled), new TweakOption(On, Txt.Enabled) },
    };

    public static Tweak Choice(string id, string name, string description, string page, string? tab, string? group,
        params (string key, string label)[] options) => new()
    {
        Id = id, Name = name, Description = description, Page = page, Tab = tab, Group = group, Kind = TweakKind.Choice,
        Options = options.Select(o => new TweakOption(o.key, o.label)).ToArray(),
    };

    /// <summary>Spec for toggles: <paramref name="on"/>/<paramref name="off"/> = value, null = delete the value.</summary>
    public Tweak Reg(Hive hive, string path, string name, RegistryValueKind kind, string? on, string? off)
        => Add(new RegistrySetting(hive, path, name, kind), (On, T(on)), (Off, T(off)));

    /// <summary>Service Start value for toggles (2 automatic, 3 manual, 4 disabled), as in the scripts.</summary>
    public Tweak Svc(string name, string on, string off, bool optional = false)
        => AddSpec(RegistrySetting.ServiceStart(name), optional, (On, T(on)), (Off, T(off)));

    public Tweak Add(ISetting setting, params (string option, Target target)[] targets) => AddSpec(setting, false, targets);

    public Tweak AddSpec(ISetting setting, bool optional, params (string option, Target target)[] targets)
    {
        foreach (var (o, _) in targets)
            if (Options.All(x => x.Key != o)) throw new ArgumentException($"{Id}: unknown option '{o}'");
        if (Specs.Any(s => s.Setting.Key.Equals(setting.Key, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"{Id}: duplicate setting {setting.Key}");
        Specs.Add(new SettingSpec { Setting = setting, Optional = optional, Targets = targets.ToDictionary(t => t.option, t => t.target) });
        return this;
    }

    public Tweak Script(string option, ScriptRef script) { Scripts[option] = script; return this; }

    /// <summary>
    /// Marks the entry <see cref="TweakRisk.High"/>: applying <see cref="LessSecureOption"/> (and <paramref name="alsoOptions"/>) first shows one
    /// confirmation that states <paramref name="consequence"/>.
    /// </summary>
    public Tweak HighRisk(string consequence, params string[] alsoOptions)
    {
        Risk = TweakRisk.High;
        RiskNote = consequence;
        RiskAlsoOptions = alsoOptions;
        return this;
    }

    /// <summary>
    /// The consequence to confirm before applying <paramref name="option"/>, or null when it needs no confirmation (a Normal entry,
    /// or the option that restores or keeps the protection).
    /// </summary>
    public string? ConfirmationFor(string option) =>
        Risk == TweakRisk.High && (option == LessSecureOption || RiskAlsoOptions.Contains(option)) ? RiskNote : Ask?.Invoke(option);

    /// <summary>
    /// The consequence to confirm before putting a saved state back: the risky option it re-applies, or, for a custom state (no option),
    /// anything on a High entry (the saved values may be the risky ones).
    /// </summary>
    public string? ConfirmationForSaved(string? option) =>
        option is not null ? ConfirmationFor(option) : Risk == TweakRisk.High ? RiskNote : null;

    /// <summary>Every option that asks for confirmation (empty for a Normal entry).</summary>
    public IEnumerable<string> RiskyOptions => Options.Select(o => o.Key).Where(k => Risk == TweakRisk.High && ConfirmationFor(k) is not null);

    static Target T(string? v) => v is null ? Target.Delete : Target.Set(v);
}
