using Microsoft.Win32;

namespace KosToolbox.Core.Settings;

/// <summary>
/// One part of the taskbar widget (KOS Bar, shell\bar; BarCore.h's Parts): one bit of <c>HKCU\Software\TheKOS\Bar</c> → <c>Parts</c>, read the
/// way KOS Engine and KosBar.exe read it (absent, not a DWORD or outside 0 to 63 = the default parts). "1" = shown, "0" = not; a write
/// changes that part's bit only, starting from what the value means now.
/// </summary>
public sealed class BarPartSetting : ISetting
{
    public const string Path = @"Software\TheKOS\Bar", Value = "Parts";
    public const int AllParts = 63, DefaultParts = 1 | 2 | 4 | 32; // now playing, CPU, memory, batteries

    readonly int _part;

    /// <param name="part">The part's bit as the catalog writes it: "1" now playing, "2" CPU, "4" memory, "8" GPU, "16" temperatures, "32" batteries.</param>
    public BarPartSetting(string part) =>
        _part = part is "1" or "2" or "4" or "8" or "16" or "32" ? int.Parse(part) : throw new ArgumentException($"Not a part of KOS Bar: {part}");

    public string Key => "kosbar:part:" + _part;
    public string Display => $@"HKCU\{Path} → {Value} (bit {_part})";
    public bool MachineWide => false;
    public string? Unavailable() => null;

    public string? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Path);
        return ReadFrom(key, _part);
    }

    public void Write(string? value)
    {
        if (value is not ("0" or "1")) throw new ArgumentException($"Invalid KOS Bar part state: {value}");
        using var key = Registry.CurrentUser.CreateSubKey(Path, writable: true);
        WriteTo(key, _part, value == "1");
    }

    /// <summary>The read and the write on the widget's key (the tests use a key of their own).</summary>
    internal static string ReadFrom(RegistryKey? key, int part) => (Parts(key?.GetValue(Value)) & part) != 0 ? "1" : "0";

    internal static void WriteTo(RegistryKey key, int part, bool shown) => key.SetValue(Value, With(key.GetValue(Value), part, shown), RegistryValueKind.DWord);

    public bool AcceptsSavedValue(string? value) => value is "0" or "1";

    /// <summary>The parts a registry value means, as BarCore.cpp's ReadSettings does.</summary>
    public static int Parts(object? value) => value is int i && i is >= 0 and <= AllParts ? i : DefaultParts;

    /// <summary>The value to write so that <paramref name="part"/> is shown or not and every other part stays as it is.</summary>
    internal static int With(object? value, int part, bool shown) => shown ? Parts(value) | part : Parts(value) & ~part;
}
