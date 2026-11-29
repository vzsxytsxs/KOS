using System.Reflection;
using System.Security.Cryptography;

namespace KosToolbox.Core.Gpu;

/// <summary>
/// The KOS driver profiles (NVIDIA Profile Inspector .nip files). They are the owner's own files, embedded in the Toolbox instead of being
/// downloaded from a branch: a profile is only used when its bytes have the SHA-256 pinned here, so what the driver is told to set is
/// exactly what was reviewed. Changing a profile means changing the file and its pin together (a test fails otherwise).
/// </summary>
public static class NipProfiles
{
    /// <summary>Profile id (the part of the file name before ".nip") and the SHA-256 of its bytes.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Pins = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["basic"] = "6A5F7064DDF4FEEB8864A81871AB18451B41E13C9A8F00113F769FEDA5FC33F2",
        ["latency"] = "BF7B9FDDB88C04E78629215FD78639DEEDAB4C4089C83829A1185312FEA81F0D",
        ["fps"] = "979FCC5C0B6CB8C2A6FE772A1371685A1AD35C8F61B0D7E47C425D8AAE490F3F",
    };

    public static IEnumerable<string> Names => Pins.Keys;

    /// <summary>Where the bytes come from: the embedded resource. Tests replace it with tampered bytes; nothing in the product does.</summary>
    internal static Func<string, byte[]> Load { get; set; } = name =>
    {
        using var stream = typeof(NipProfiles).Assembly.GetManifestResourceStream($"Nip.{name}.nip")
            ?? throw new InvalidOperationException($"The profile {name}.nip is not embedded in this build.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    };

    /// <summary>The bytes of the embedded profile <paramref name="name"/>, after checking them against the pin.</summary>
    public static byte[] Read(string name)
    {
        if (!Pins.ContainsKey(name)) throw new ArgumentException($"Unknown driver profile: {name}");
        var bytes = Load(name);
        Verify(name, bytes);
        return bytes;
    }

    /// <summary>Throws unless <paramref name="bytes"/> are exactly the pinned profile <paramref name="name"/>.</summary>
    internal static void Verify(string name, byte[] bytes)
    {
        if (!Pins.TryGetValue(name, out var pin)) throw new ArgumentException($"Unknown driver profile: {name}");
        var actual = Convert.ToHexString(SHA256.HashData(bytes));
        if (!actual.Equals(pin, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"The driver profile {name}.nip does not match its pinned SHA-256 ({actual[..12]}…); it was not imported.");
    }
}
