namespace KosToolbox.Core.SystemInfo;

/// <summary>Laptop or not, by the SMBIOS enclosure types, with the list the image's DeviceProfile.cmd uses.</summary>
public static class Chassis
{
    public static bool IsLaptop() => IsLaptop(Smbios.Read());

    /// <summary>Enclosure (type 3), byte 5: the type, with a lock flag in the top bit.</summary>
    internal static bool IsLaptop(IEnumerable<SmbiosStructure> table) =>
        table.Any(s => s.Type == 3 && (s.Byte(5) & 0x7F) is 8 or 9 or 10 or 11 or 14 or 30 or 31 or 32);
}
