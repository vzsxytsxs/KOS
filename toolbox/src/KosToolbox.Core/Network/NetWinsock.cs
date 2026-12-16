using System.Globalization;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.Network;

/// <summary>
/// Winsock's kernel driver (AFD) settings: REG_DWORDs under Services\AFD\Parameters, read when Windows starts. Only the ones Microsoft
/// documents (Windows Server 2003 TCP/IP Implementation Details, appendix C) that this Windows' afd.sys still names. Rows are
/// <see cref="NetGlobal"/>s keyed "afd:Name"; the value is "" when none is saved, which is the Windows default (Apply deletes the value).
/// </summary>
public static class NetWinsock
{
    const string KeyPath = @"SYSTEM\CurrentControlSet\Services\AFD\Parameters";

    /// <summary>Value name, label, range; <see cref="Only"/> lists the only accepted values when there are a few.</summary>
    internal readonly record struct Known(string Name, string Label, int Min, int Max, int[]? Only = null);

    internal static readonly Known[] Rows =
    {
        new("DefaultReceiveWindow", "Default Receive Window", 4096, 16_777_216),
        new("DefaultSendWindow", "Default Send Window", 4096, 16_777_216),
        new("FastSendDatagramThreshold", "Fast Send Datagram Threshold", 0, 65_536),
        new("IgnorePushBitOnReceives", "Ignore Push Bit On Receives", 0, 1, new[] { 0, 1 }),
        new("TransmitWorker", "Transmit Worker", 16, 32, new[] { 16, 32 }),
        new("PriorityBoost", "Priority Boost", 0, 16),
        new("SmallBufferSize", "Small Buffer Size", 64, 65_536),
        new("MediumBufferSize", "Medium Buffer Size", 64, 65_536),
        new("LargeBufferSize", "Large Buffer Size", 64, 65_536),
    };

    static RegistryKey Hklm => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

    public static List<NetGlobal> Read()
    {
        using var hklm = Hklm;
        using var key = hklm.OpenSubKey(KeyPath);
        return Read(key);
    }

    /// <summary>The rows as <paramref name="parameters"/> has them (null = no key: every row at the Windows default).</summary>
    internal static List<NetGlobal> Read(RegistryKey? parameters) =>
        Rows.Select(r => new NetGlobal($"afd:{r.Name}", r.Label, "afd", Array.Empty<string>(), r.Min, r.Max, Current(parameters, r.Name))
        {
            Note = Txt.NetAfdNote(r.Name),
            Default = "",
        }).ToList();

    /// <summary>"" when there is no value; a DWORD as unsigned; anything else as text (any change then replaces it).</summary>
    static string Current(RegistryKey? k, string name) =>
        k?.GetValue(name) switch { null => "", int i => ((uint)i).ToString(CultureInfo.InvariantCulture), var o => o.ToString() ?? "" };

    static Known? Find(string key) =>
        key.StartsWith("afd:", StringComparison.Ordinal) && Rows.FirstOrDefault(r => r.Name == key[4..]) is { Name: not null } r ? r : null;

    public static bool IsKey(string key) => Find(key) is not null;

    /// <summary>Null if accepted ("" = the Windows default); otherwise the reason.</summary>
    public static string? Problem(string key, string value)
    {
        if (Find(key) is not { } r) return Txt.NetGlobalUnknown(key);
        if (value.Length == 0) return null;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < r.Min || n > r.Max) return Txt.NetGlobalRange(r.Min, r.Max);
        return r.Only is { } only && !only.Contains(n) ? Txt.NetValueOneOf(string.Join(" / ", only)) : null;
    }

    /// <summary>Writes the value ("" deletes it) as administrator and reads it back.</summary>
    public static void Set(string key, string value)
    {
        if (Problem(key, value) is { } problem) throw new ArgumentException(problem);
        if (!Elevation.IsAdmin) throw new InvalidOperationException(Txt.NetGlobalNeedsAdmin);
        using var hklm = Hklm;
        using var parameters = hklm.CreateSubKey(KeyPath, writable: true);
        Write(parameters, key, value);
    }

    /// <summary>The write and its read-back, on any key (the tests use one under HKCU).</summary>
    internal static void Write(RegistryKey parameters, string key, string value)
    {
        var r = Find(key) ?? throw new ArgumentException(Txt.NetGlobalUnknown(key));
        if (value.Length == 0) parameters.DeleteValue(r.Name, throwOnMissingValue: false);
        else parameters.SetValue(r.Name, int.Parse(value, CultureInfo.InvariantCulture), RegistryValueKind.DWord);
        var read = Current(parameters, r.Name);
        if (read != value) throw new InvalidOperationException(Txt.NetGlobalStillReports(r.Label, read.Length == 0 ? Txt.NetWindowsDefault : read, value.Length == 0 ? Txt.NetWindowsDefault : value));
        Log.Info($"AFD\\Parameters {r.Name} = {(value.Length == 0 ? "(deleted)" : value)}");
    }
}
