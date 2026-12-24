namespace KosToolbox.Core.Settings;

/// <summary>
/// A system setting that can be read and written as text.
/// A <c>null</c> value means "absent" (nonexistent registry value).
/// </summary>
public interface ISetting
{
    /// <summary>Stable key, used in backups and in validating elevated jobs.</summary>
    string Key { get; }

    /// <summary>Readable description, used in logs and tooltips.</summary>
    string Display { get; }

    /// <summary>True when writing requires administrator (HKLM, services).</summary>
    bool MachineWide { get; }

    /// <summary>Null when available; otherwise the reason it isn't.</summary>
    string? Unavailable();

    /// <summary>Reads the current value. Throws if the read fails (the caller shows "Unknown").</summary>
    string? Read();

    void Write(string? value);

    /// <summary>Compares values in this setting's normalized form.</summary>
    bool ValueEquals(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a value saved from this very setting (the state before a change: absent, or whatever it held) may be written back by "restore": absent (the value is deleted)
    /// or a well-formed value of the right kind. The saved values come from files that unelevated programs can edit, so a setting only says yes to what it can write safely
    /// (a number for a DWORD, a single token for a BCD element); the default is no, and then only a value one of the tweak's own options writes comes back.
    /// </summary>
    bool AcceptsSavedValue(string? value) => false;

    /// <summary>True for a setting every option sets the same way to fix something broken (a missing system file): its state from before is not saved, so a restore leaves it fixed.</summary>
    bool OnlyRepairs => false;
}
