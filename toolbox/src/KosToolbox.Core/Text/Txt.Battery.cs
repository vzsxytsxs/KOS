namespace KosToolbox.Core.Text;

/// <summary>Texts of the device battery notices added in phase 19 (the full-charge notice).</summary>
public static partial class Txt
{
    public static string EngBatteryChargedTitle => L("Battery charged", "Bateria carregada");
    public static string EngBatteryCharged(string name) => L($"{name} is fully charged.", $"{name} está com a carga completa.");
}
