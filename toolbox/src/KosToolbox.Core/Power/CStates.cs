using KosToolbox.Core.SystemInfo;
using Microsoft.Win32;

namespace KosToolbox.Core.Power;

/// <summary>
/// The user's choice for the processor idle states (C-states), kept beside the plans because the plan only holds the result: "on", "off", or none =
/// automatic (the table in data\power-plans.json, by processor).
/// </summary>
public static class CStates
{
    public static readonly Guid Processor = new("54533251-82be-4824-96c1-47b60b740d00"), IdleDisable = new("5d76a2ca-e8c0-402f-a133-2158492d58ad");
    const string KeyPath = @"SOFTWARE\TheKOS", ValueName = "CStates";

    public static string? Saved()
    {
        using var key = Registry.LocalMachine.OpenSubKey(KeyPath);
        return key?.GetValue(ValueName) is "on" or "off" ? (string)key.GetValue(ValueName)! : null;
    }

    internal static void Save(string? choice)
    {
        using var key = Registry.LocalMachine.CreateSubKey(KeyPath);
        if (choice is null) key.DeleteValue(ValueName, throwOnMissingValue: false);
        else key.SetValue(ValueName, choice);
    }

    /// <summary>A catalog value as the choice to save. "0" and "1": the values of the backups and histories made when this was a plain plan setting.</summary>
    internal static string? Choice(string? value) => value switch { "auto" => null, "on" or "0" => "on", "off" or "1" => "off", _ => throw new ArgumentException($"Invalid C-states value: {value}") };

    /// <summary>"Processor idle disable": 1 = off.</summary>
    public static uint Value(string choice) => choice == "off" ? 1u : 0u;

    /// <summary>What automatic means with this plan active: the KOS plan's own value; with another plan, the one of the plan made for this PC; else on.</summary>
    internal static uint Automatic(Guid active, CpuType cpu, bool laptop) =>
        (KosPowerPlans.Find(active) ?? KosPowerPlans.For(cpu, laptop))?.Settings.FirstOrDefault(s => s.Setting == IdleDisable)?.AcFor(cpu) ?? 0;

    /// <summary>The option the plan's value shows: the saved choice while the plan still agrees with it, else automatic when it is that value, else what it is.</summary>
    internal static string Option(uint value, string? saved, uint automatic) =>
        saved is not null && Value(saved) == value ? saved : saved is null && value == automatic ? "auto" : value == 0 ? "on" : "off";
}
