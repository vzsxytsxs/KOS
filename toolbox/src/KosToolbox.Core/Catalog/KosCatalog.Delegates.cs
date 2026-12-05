using KosToolbox.Core.Settings;
using KosToolbox.Core.Tweaks;
using static KosToolbox.Core.Tweaks.Tweak;

namespace KosToolbox.Core.Catalog;

/// <summary>
/// The code behind the catalog entries that are more than data: what an entry runs to say it is unavailable, to refuse an option, to prepare it, or to describe what applies to this PC.
/// A data entry (<c>data/tweaks/*.json</c>) names one of these (or a method of another class) by name; <c>CatalogDelegateTests</c> checks, entry by entry, which one it is and what it does.
/// Only methods here: static initializers across the partial files have no guaranteed order.
/// </summary>
public static partial class KosCatalog
{
    /// <summary>USB interrupt moderation (XHCI IMOD) on: the central check (blocklist, Smart App Control, VBS, HVCI, unreadable) decides; the elevated process asks it again.</summary>
    internal static string? XhciRefuse(string? option) => option == On ? Devices.RwDriver.Blocked() : null;

    /// <summary>Runs right before the option is applied: On puts the pinned Rw.exe in place, Off removes the task and Rw.exe first.</summary>
    internal static string? XhciPrepare(string option) => option == On ? Devices.RwPackage.Prepare() : Devices.RwPackage.Remove();

    /// <summary>Runs before the start-menu script: KOS Start chosen or not (the engine starts or closes it); KOS Start and Open-Shell must be installed.</summary>
    internal static string? StartMenuPrepare(string option) => StartMenus.Prepare(option);

    /// <summary>Defender off while Tamper Protection is on: Windows would revert it.</summary>
    internal static string? DefenderRefuse(string? option) => option == Off ? DefenderMode.RefuseOff() : null;

    /// <summary>KOS Firewall needs the Base Filtering Engine running; only the options are applied, so a custom restore cannot combine KOS Firewall on with BFE disabled.</summary>
    internal static string? KosFirewallRefuse(string? option) => option == KosFirewallOption ? Firewall.KosFirewall.BfeProblem() : null;

    /// <summary>What applies to this PC when VBS is turned off: the anti-cheats installed.</summary>
    internal static string? VbsSecurityDetail() => SystemInfo.AntiCheats.Note(SystemInfo.AntiCheats.Installed(), memoryIntegrity: false);

    /// <summary>What applies to this PC when memory integrity is turned off: the anti-cheats installed.</summary>
    internal static string? HvciSecurityDetail() => SystemInfo.AntiCheats.Note(SystemInfo.AntiCheats.Installed(), memoryIntegrity: true);
}
