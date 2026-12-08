using Microsoft.Win32;

namespace KosToolbox.Core.Text;

/// <summary>
/// The language of every KOS window: English, or Portuguese (Brazil) when the user chose it. One choice for the whole user, in HKCU\Software\TheKOS → Language
/// ("pt-BR"; absent or anything else = English, never the Windows display language). KOS Toolbox, KOS Governor, KOS Engine, KOS Builder and KOS Start (C++) read the same value.
/// A WPF app reads it once, when a text is first needed (changing it needs the app reopened); KOS Engine reads it again with <see cref="Reload"/> before it builds a window or menu.
/// No reflection, no lookup: every text is a pair written in place (<see cref="Pick"/>), so this is safe for the Native AOT engine.
/// </summary>
public static class UiLanguage
{
    public const string KeyPath = @"Software\TheKOS", ValueName = "Language", PortugueseCode = "pt-BR";

    static volatile bool _portuguese = ReadSaved();
    static readonly AsyncLocal<bool?> Scoped = new();

    /// <summary>The texts of this process (or of the current test's flow, see <see cref="Use"/>) are in Portuguese.</summary>
    public static bool IsPortuguese => Scoped.Value ?? _portuguese;

    /// <summary>The text of the current language.</summary>
    public static string Pick(string english, string portuguese) => IsPortuguese ? portuguese : english;

    /// <summary>The saved choice (what the app shows after it is reopened).</summary>
    public static bool ReadSaved() => ReadSaved(KeyPath);

    internal static bool ReadSaved(string keyPath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath);
            return key?.GetValue(ValueName) as string == PortugueseCode;
        }
        catch (Exception) { return false; } // unreadable key: English, the default
    }

    /// <summary>Saves the choice for every KOS app of this user. English removes the value (absent = English). The running process keeps its language.</summary>
    public static void Save(bool portuguese) => Save(portuguese, KeyPath);

    internal static void Save(bool portuguese, string keyPath)
    {
        if (portuguese)
        {
            using var key = Registry.CurrentUser.CreateSubKey(keyPath);
            key.SetValue(ValueName, PortugueseCode, RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }

    /// <summary>Takes the saved choice again (KOS Engine, before a window or menu: it is never reopened).</summary>
    public static void Reload() => Reload(KeyPath);

    internal static void Reload(string keyPath) => _portuguese = ReadSaved(keyPath);

    /// <summary>Sets this process's language without saving it (tests keep English whatever this PC chose).</summary>
    public static void SetForProcess(bool portuguese) => _portuguese = portuguese;

    /// <summary>
    /// For the current flow only, until disposed: other threads keep the process's language. Tests use it, and so does code that needs
    /// a text in a given language (FirewallRules reads a preset's name in both); dispose it in the same synchronous block.
    /// </summary>
    public static IDisposable Use(bool portuguese)
    {
        var before = Scoped.Value;
        Scoped.Value = portuguese;
        return new Restore(() => Scoped.Value = before);
    }

    sealed class Restore(Action undo) : IDisposable { public void Dispose() => undo(); }
}
