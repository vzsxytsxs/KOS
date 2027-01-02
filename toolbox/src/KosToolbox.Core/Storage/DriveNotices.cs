using System.Buffers.Binary;
using System.Runtime.InteropServices;
using KosToolbox.Core.SystemInfo;
using Microsoft.Win32.SafeHandles;

namespace KosToolbox.Core.Storage;

/// <summary>A drive's temperature now and the warning limit it reports itself, in °C.</summary>
public sealed record DriveHeat(int Disk, string Model, int NowC, int LimitC)
{
    public bool IsHot => NowC >= LimitC;
}

/// <summary>
/// Two things worth telling about a drive, asked of Windows with a handle that has no access rights (no administrator, no COM, so KOS Engine can too):
/// whether a folder is on a hard disk (the seek penalty Windows itself goes by), and whether a drive is over its own warning temperature.
/// A drive that doesn't report a limit is never said to be hot: no number is made up for it.
/// </summary>
public static class DriveNotices
{
    const uint QueryProperty = 0x2D1400;
    const short NotReported = unchecked((short)0x8000); // STORAGE_TEMPERATURE_VALUE_NOT_REPORTED
    const int MaxDisks = 16;

    /// <summary>The folder's volume is on a disk with a seek penalty (a hard disk). False for an SSD, a share, or a drive that doesn't say.</summary>
    public static bool IsHardDisk(string? folder)
    {
        if (Volume(folder) is not { } volume) return false;
        if (Property(volume, 7, 12) is { } answer) return SeekPenalty(answer);
        // A volume of a dynamic disk doesn't answer for its disk: ask the disks it is on.
        return Ask(volume, 0x560000, [], 8 + MaxDisks * 24) is { } extents // IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS
            && Disks(extents).Any(n => Property($@"\\.\PhysicalDrive{n}", 7, 12) is { } disk && SeekPenalty(disk));
    }

    /// <summary>VOLUME_DISK_EXTENTS: NumberOfDiskExtents, padding, then 24 bytes each (DiskNumber, padding, StartingOffset, ExtentLength).</summary>
    internal static IReadOnlyList<int> Disks(byte[] d) => d.Length < 8 ? []
        : Enumerable.Range(0, Math.Clamp(BitConverter.ToInt32(d, 0), 0, (d.Length - 8) / 24)).Select(i => BitConverter.ToInt32(d, 8 + i * 24)).Distinct().ToList();

    /// <summary>"\\.\D:" for a folder on a drive letter; null for a share, a relative path or nothing.</summary>
    internal static string? Volume(string? folder) =>
        folder is { Length: >= 3 } && char.IsAsciiLetter(folder[0]) && folder[1] == ':' && folder[2] is '\\' or '/' ? $@"\\.\{folder![0]}:" : null;

    /// <summary>DEVICE_SEEK_PENALTY_DESCRIPTOR: Version, Size, IncursSeekPenalty.</summary>
    internal static bool SeekPenalty(ReadOnlySpan<byte> d) => d.Length >= 9 && d[8] != 0;

    /// <summary>The drives over their own warning limit now.</summary>
    public static IReadOnlyList<DriveHeat> Hot() => Enumerable.Range(0, MaxDisks).Select(Heat).OfType<DriveHeat>().Where(h => h.IsHot).ToList();

    /// <summary>Null when the drive doesn't exist, sleeps (it isn't woken for this, and it isn't hot), or reports no temperature or no limit.</summary>
    public static DriveHeat? Heat(int disk)
    {
        var path = $@"\\.\PhysicalDrive{disk}";
        if (!Awake(path)) return null;
        var read = Property(path, 52, 512) is { } d ? Temperature(d) : null; // StorageDeviceTemperatureProperty
        // Many NVMe drives answer only in their own protocol: the limit in Identify Controller, the temperature in the health log.
        read ??= Nvme(path, 1, 1, 4096) is { } identify && Nvme(path, 2, 2, 512) is { } log ? NvmeTemperature(identify, log) : null;
        return read is { } r ? new DriveHeat(disk, LiveMonitor.DiskInfo(disk).Model, r.Now, r.Limit) : null;
    }

    /// <summary>STORAGE_TEMPERATURE_DATA_DESCRIPTOR: Version, Size, CriticalTemperature, WarningTemperature, InfoCount, reserved (10 bytes), then the sensors
    /// (16 bytes each: Index, Temperature…). The first sensor is the drive's composite temperature.</summary>
    internal static (int Now, int Limit)? Temperature(ReadOnlySpan<byte> d)
    {
        if (d.Length < 40 || BinaryPrimitives.ReadUInt16LittleEndian(d[12..]) == 0) return null;
        short limit = BinaryPrimitives.ReadInt16LittleEndian(d[10..]), now = BinaryPrimitives.ReadInt16LittleEndian(d[26..]);
        return Known(limit) && Known(now) ? (now, limit) : null;

        static bool Known(short t) => t != NotReported && t is > 0 and < 150;
    }

    /// <summary>NVMe: WCTEMP (Identify Controller, bytes 266-267) and the composite temperature (health log, bytes 1-2), in kelvins; 0 = not reported.</summary>
    internal static (int Now, int Limit)? NvmeTemperature(ReadOnlySpan<byte> identify, ReadOnlySpan<byte> log)
    {
        int limit = BinaryPrimitives.ReadUInt16LittleEndian(identify[266..]), now = BinaryPrimitives.ReadUInt16LittleEndian(log[1..]);
        return limit is > 273 and < 423 && now is > 273 and < 423 ? (now - 273, limit - 273) : null;
    }

    /// <summary>Whether the disk spins (or has power), without waking it.</summary>
    internal static bool Awake(string path)
    {
        using var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        return !h.IsInvalid && GetDevicePowerState(h, out var on) && on;
    }

    static byte[]? Property(string path, int property, int size)
    {
        var query = new byte[12];
        BitConverter.GetBytes(property).CopyTo(query, 0);
        return Ask(path, QueryProperty, query, size);
    }

    static byte[]? Ask(string path, uint code, byte[] query, int size)
    {
        using var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); // no access, FILE_SHARE_READ|WRITE, OPEN_EXISTING
        if (h.IsInvalid) return null;
        var output = new byte[size];
        return DeviceIoControl(h, code, query, query.Length, output, size, out var returned, IntPtr.Zero) ? output[..Math.Min(returned, size)] : null;
    }

    /// <summary>One page through StorageDeviceProtocolSpecificProperty (as <see cref="DiskHealth"/> does): data type 1 = Identify, 2 = log page.</summary>
    static byte[]? Nvme(string path, int type, int page, int size)
    {
        using var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h.IsInvalid) return null;
        var buffer = new byte[48 + size];
        int[] head = [50, 0, 3, type, page, 0, 40, size]; // property, standard query, ProtocolTypeNvme, type, page, sub value, data offset, length
        for (var i = 0; i < head.Length; i++) BitConverter.GetBytes(head[i]).CopyTo(buffer, i * 4);
        if (!DeviceIoControl(h, QueryProperty, buffer, buffer.Length, buffer, buffer.Length, out _, IntPtr.Zero)) return null;
        int offset = BitConverter.ToInt32(buffer, 24), length = BitConverter.ToInt32(buffer, 28);
        return offset >= 40 && length >= size && 8 + (long)offset + size <= buffer.Length ? buffer[(8 + offset)..(8 + offset + size)] : null;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetDevicePowerState(SafeFileHandle h, out bool on);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);
}

/// <summary>During gamemode the drives are read once a minute; the first one over its limit gets one notice, and no other in that session.</summary>
public sealed class DriveHeatWatch
{
    internal const int IntervalMs = 60_000;
    long _last = long.MinValue / 2;
    bool _on, _said;

    /// <summary>Whether to read the drives now.</summary>
    public bool Due(bool gamemode, long nowMs)
    {
        if (gamemode != _on) (_on, _said, _last) = (gamemode, false, long.MinValue / 2); // a new session may say it again
        if (!_on || _said || nowMs - _last < IntervalMs) return false;
        _last = nowMs;
        return true;
    }

    /// <summary>Whether to show the notice for what was read; false when gamemode ended meanwhile or it was said already.</summary>
    public bool Say(IReadOnlyList<DriveHeat> hot)
    {
        if (!_on || _said || !hot.Any(h => h.IsHot)) return false;
        return _said = true;
    }
}
