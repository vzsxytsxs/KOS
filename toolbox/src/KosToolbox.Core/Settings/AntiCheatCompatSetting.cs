using KosToolbox.Core.SystemInfo;
using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>
/// The anti-cheat compatibility switch for the catalog: reads the EFFECTIVE option ("2" automatic, "1" on, "0" off) as KOS programs read it (<see cref="AntiCheatCompat.ModeOf"/>:
/// absent follows the security profile, a DWORD 0 is off, 2 automatic, any other value that is present is on), so the card shows the option that is really in force instead of
/// "not configured" when the registry value is absent. Writing writes the explicit DWORD (or deletes the value for a restore to absent). Same registry value and key
/// as a plain <see cref="RegistrySetting"/>.
/// </summary>
public sealed class AntiCheatCompatSetting : ISetting
{
    readonly RegistrySetting _registry = new(Hive.LocalMachine, AntiCheatCompat.KeyPath, AntiCheatCompat.ValueName, RegistryValueKind.DWord);
    readonly Func<object?> _read;
    readonly Func<KosProfile?> _profile;
    readonly Action<string?> _write;

    public AntiCheatCompatSetting()
    {
        _read = AntiCheatCompat.ReadValue;
        _profile = () => KosProfiles.Current;
        _write = _registry.Write;
    }

    /// <summary>The value, the profile and the write are supplied, so a test never touches the registry.</summary>
    internal AntiCheatCompatSetting(Func<object?> read, Func<KosProfile?> profile, Action<string?> write) => (_read, _profile, _write) = (read, profile, write);

    public string Key => _registry.Key;
    public string Display => _registry.Display;
    public bool MachineWide => true;
    public string? Unavailable() => null;

    /// <summary>Throws when the registry can't be read (the caller shows "Unknown"); the profile unreadable counts as Basic, as the engine reads it.</summary>
    public string? Read() => ((int)AntiCheatCompat.ModeOf(_read(), _profile())).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public void Write(string? value) => _write(value);
    public bool ValueEquals(string? a, string? b) => _registry.ValueEquals(a, b);
    public bool AcceptsSavedValue(string? value) => _registry.AcceptsSavedValue(value);
}
