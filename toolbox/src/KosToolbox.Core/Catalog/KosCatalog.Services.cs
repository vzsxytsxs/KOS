using KosToolbox.Core.Settings;
using KosToolbox.Core.Text;
using KosToolbox.Core.Tweaks;
using static KosToolbox.Core.Tweaks.Tweak;

namespace KosToolbox.Core.Catalog;

/// <summary>
/// Services › Options: Windows services and drivers whose start type is a choice. The entries are in <c>data\tweaks\services.json</c> (the service name, a
/// friendly name, what it does; the Windows default comes from the Windows 11 26H2 image, offline SYSTEM hive) and <c>Generated\KosCatalog.Services.g.cs</c> is built
/// from them. Only the constants and the helper they call are here: static initializers across partial files have no guaranteed order.
/// </summary>
public static partial class KosCatalog
{
    const string Automatic = "auto", Manual = "manual", SystemStart = "system", BootStart = "boot", Disabled = "disabled";

    /// <summary>A service's start type as a choice among <paramref name="starts"/> (Start values 0 boot, 1 system, 2 automatic, 3 manual, 4 disabled).</summary>
    static Tweak ServiceChoice(string service, string friendly, string description, string group, string kosDefault, string windowsDefault, params string[] starts)
    {
        static string Label(string k) => k switch { Automatic => Txt.StartAutomatic, Manual => Txt.StartManual, SystemStart => Txt.StartSystem, BootStart => Txt.StartBoot, _ => Txt.Disabled };
        static string Value(string k) => k switch { BootStart => "0", SystemStart => "1", Automatic => "2", Manual => "3", _ => "4" };
        var t = Choice("svc-" + service.ToLowerInvariant(), $"{friendly} ({service})", description, Pages.Services, null, group,
            starts.Select(k => (k, Label(k) + (k == windowsDefault ? Txt.StartWindowsDefault : ""))).ToArray());
        var spec = new (string, Target)[starts.Length];
        for (var i = 0; i < starts.Length; i++) spec[i] = (starts[i], Target.Set(Value(starts[i])));
        t.Add(RegistrySetting.ServiceStart(service), spec);
        t.RequiresReboot = true;
        t.KosDefault = kosDefault;
        t.WindowsDefault = windowsDefault;
        t.Source = "Service " + service + " (Start)";
        return t;
    }
}
