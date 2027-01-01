using KosToolbox.Core.Power;
using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Settings;

/// <summary>Processor idle states (C-states) in the active power plan, plugged in: "auto" (by processor, <see cref="CStates"/>), "on" or "off".</summary>
public sealed class CStatesSetting : ISetting
{
    public string Key => $"power:active\\{CStates.Processor}\\{CStates.IdleDisable}";
    public string Display => "Active plan → Processor idle disable (AC)";
    public bool MachineWide => true;
    public string? Unavailable() => null;

    public string? Read()
    {
        var active = PowerPlans.ActiveScheme();
        return CStates.Option(PowerPlans.ReadValue(active, CStates.Processor, CStates.IdleDisable, ac: true), CStates.Saved(), Automatic(active));
    }

    public void Write(string? value)
    {
        // "0" and "1": the values of the backups and histories made when this was a plain plan setting
        var choice = value switch { "auto" => null, "on" or "0" => "on", "off" or "1" => "off", _ => throw new ArgumentException($"Invalid C-states value: {value}") };
        var active = PowerPlans.ActiveScheme();
        PowerPlans.Apply([new PowerWrite { Scheme = active, Subgroup = CStates.Processor, Setting = CStates.IdleDisable, Ac = true, Value = choice is null ? Automatic(active) : CStates.Value(choice) }]);
        CStates.Save(choice);
    }

    static uint Automatic(Guid active) => CStates.Automatic(active, CpuType.Current(), Chassis.IsLaptop());
}
