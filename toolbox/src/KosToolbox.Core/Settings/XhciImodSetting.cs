using KosToolbox.Core.Persistence;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>
/// The opt-in flag of "USB interrupt moderation off" (<c>HKLM\SOFTWARE\TheKOS\XhciImod</c>: 1 = on, 0 = off). An image from before RW left it
/// has no flag, a <c>bin\3\rw\Rw.exe</c> and a sign-in script that treats a missing flag as ON, so there a missing flag reads as on: the
/// option shows what is really happening and turning it off writes the 0 that the old script honours.
/// </summary>
public sealed class XhciImodSetting : ISetting
{
    readonly RegistrySetting _flag = new(Hive.LocalMachine, @"SOFTWARE\TheKOS", "XhciImod", RegistryValueKind.DWord);

    public string Key => _flag.Key;
    public string Display => _flag.Display;
    public bool MachineWide => true;
    public string? Unavailable() => _flag.Unavailable();
    public string? Read() => _flag.Read() ?? (LegacyRwPresent() ? "1" : null);
    public void Write(string? value) => _flag.Write(value);
    public bool ValueEquals(string? a, string? b) => _flag.ValueEquals(a, b);

    /// <summary>Where the old images carried Rw.exe.</summary>
    public static string LegacyRwExe => Path.Combine(AppPaths.TheKosRoot, "bin", "3", "rw", "Rw.exe");

    internal static bool LegacyRwPresent() => File.Exists(LegacyRwExe);
}
