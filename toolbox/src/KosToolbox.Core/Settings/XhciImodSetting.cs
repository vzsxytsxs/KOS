using KosToolbox.Core.Devices;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Tools;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>
/// The opt-in flag of "USB interrupt moderation off" (<c>HKLM\SOFTWARE\TheKOS\XhciImod</c>: 1 = on, 0 = off). An image from before RW left it
/// has no flag, a <c>bin\3\rw\Rw.exe</c> and a sign-in script that treats a missing flag as ON, so there a missing flag reads as on: the
/// option shows what is really happening and turning it off writes the 0 that the old script honours.
/// </summary>
public sealed class XhciImodSetting : ISetting
{
    /// <summary>What it reads when Rw.exe is on disk but the option is not on (a turn-on that failed halfway, a file that couldn't be deleted): matches no option, so turning it off can clean up.</summary>
    public const string Leftover = "leftover";

    readonly RegistrySetting _flag = new(Hive.LocalMachine, @"SOFTWARE\TheKOS", "XhciImod", RegistryValueKind.DWord);

    public string Key => _flag.Key;
    public string Display => _flag.Display;
    public bool MachineWide => true;
    public string? Unavailable() => _flag.Unavailable();

    public string? Read()
    {
        var flag = _flag.Read();
        if (flag == "1") return flag;
        if (flag is null && LegacyRwPresent()) return "1";
        return File.Exists(RwPackage.InstalledPath) ? Leftover : flag;
    }

    public void Write(string? value) => _flag.Write(value);
    public bool ValueEquals(string? a, string? b) => _flag.ValueEquals(a, b);

    /// <summary>Where the old images carried Rw.exe.</summary>
    public static string LegacyRwExe => Path.Combine(AppPaths.TheKosRoot, "bin", "3", "rw", "Rw.exe");

    /// <summary>Tests replace the owner check; nothing in the product does.</summary>
    internal static Func<string, string?> OwnerCheck { get; set; } = ToolDiscovery.OwnerProblem;

    /// <summary>
    /// The old Rw.exe is there and belongs to the system: a standard user who can create files under bin\3 must not be able to make the
    /// option read on (or point a cleanup at a file of theirs) by dropping a file of that name.
    /// </summary>
    internal static bool LegacyRwPresent() => File.Exists(LegacyRwExe) && OwnerCheck(LegacyRwExe) is null;
}
