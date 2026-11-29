using System.Security.Cryptography;
using System.Text;

namespace KosToolbox.Core.Update;

/// <summary>An ECDSA P-256 public key in Inno Setup's <c>.ispublickey</c> format; its id is the SHA-256 of X followed by Y.</summary>
public sealed record IssigPublicKey(string KeyId, byte[] X, byte[] Y)
{
    /// <summary>Parses the text of an <c>.ispublickey</c> file; throws <see cref="FormatException"/> when it is not one, or its key id is not the hash of its key.</summary>
    public static IssigPublicKey Parse(string text)
    {
        var f = IssigSignature.Fields(text);
        if (!f.TryGetValue("format", out var format) || format != "issig-public-key") throw new FormatException("Not an Inno Setup public key (format issig-public-key).");
        var id = IssigSignature.Hex(f, "key-id", 32);
        var x = IssigSignature.Hex(f, "public-x", 32);
        var y = IssigSignature.Hex(f, "public-y", 32);
        if (!Convert.ToHexString(SHA256.HashData([.. x, .. y])).Equals(Convert.ToHexString(id), StringComparison.OrdinalIgnoreCase)) throw new FormatException("The key id is not the SHA-256 of the key.");
        return new(Convert.ToHexString(id).ToLowerInvariant(), x, y);
    }
}

/// <summary>Why a signature was or was not accepted.</summary>
public enum IssigResult { Valid, BadFormat, WrongFile, KeyNotAllowed, ContentDiffers, BadSignature }

/// <summary>
/// Verifies an Inno Setup <c>.issig</c> signature (format issig-v2: ECDSA P-256 over SHA-256 of the file name, the tag, the size and the file's
/// SHA-256, as Inno's own ISSigFunc.pas builds it) against a list of allowed public keys. Used for the release manifest: only a manifest signed
/// with the KOS release key is believed. Pure computation: no I/O, no network.
/// </summary>
public static class IssigSignature
{
    const int MaxSignatureBytes = 2500; // as Inno's own loader

    internal static Dictionary<string, string> Fields(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            var space = line.IndexOf(' ');
            if (space <= 0) throw new FormatException("A line without a value.");
            var key = line[..space];
            if (!map.TryAdd(key, line[(space + 1)..])) throw new FormatException($"{key} appears twice.");
        }
        return map;
    }

    internal static byte[] Hex(Dictionary<string, string> f, string key, int bytes)
    {
        if (!f.TryGetValue(key, out var v) || v.Length != bytes * 2 || !v.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'))) throw new FormatException($"{key} is not {bytes * 2} lowercase hex digits.");
        return Convert.FromHexString(v);
    }

    static string Unquote(string v) => v.Length >= 2 && v[0] == '"' && v[^1] == '"' ? v[1..^1] : throw new FormatException("A value is not quoted.");

    /// <summary>The byte string Inno hashes and signs for issig-v2: UTF-8 name and tag with 32-bit length prefixes, the 64-bit size, the raw file hash (little-endian, no separators).</summary>
    internal static byte[] HashToSign(string name, string tag, long size, byte[] fileHash)
    {
        using var m = new MemoryStream();
        void Str(string s) { var b = Encoding.UTF8.GetBytes(s); m.Write(BitConverter.GetBytes((uint)b.Length)); m.Write(b); }
        Str(name);
        Str(tag);
        m.Write(BitConverter.GetBytes(size));
        m.Write(fileHash);
        return SHA256.HashData(m.ToArray());
    }

    /// <summary>
    /// Checks <paramref name="signatureText"/> (the content of <c>file.issig</c>) for <paramref name="content"/>, which must be the file called
    /// <paramref name="expectedName"/>: same name, size and SHA-256 as the signature states, signed by one of <paramref name="allowed"/>.
    /// </summary>
    public static IssigResult Verify(byte[] content, string expectedName, string signatureText, IReadOnlyList<IssigPublicKey> allowed)
    {
        try
        {
            if (Encoding.UTF8.GetByteCount(signatureText) > MaxSignatureBytes) return IssigResult.BadFormat;
            var f = Fields(signatureText);
            if (!f.TryGetValue("format", out var format) || format != "issig-v2") return IssigResult.BadFormat;
            var name = Unquote(f["file-name"]);
            var tag = Unquote(f["file-tag"]);
            if (!long.TryParse(f["file-size"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var size)) return IssigResult.BadFormat;
            var fileHash = Hex(f, "file-hash", 32);
            var keyId = Convert.ToHexString(Hex(f, "key-id", 32)).ToLowerInvariant();
            var sig = Hex(f, "sig-r", 32).Concat(Hex(f, "sig-s", 32)).ToArray();
            if (name != expectedName || tag.Length != 0) return IssigResult.WrongFile;
            var key = allowed.FirstOrDefault(k => k.KeyId == keyId);
            if (key is null) return IssigResult.KeyNotAllowed;
            if (content.LongLength != size || !SHA256.HashData(content).AsSpan().SequenceEqual(fileHash)) return IssigResult.ContentDiffers;
            using var ecdsa = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = key.X, Y = key.Y } });
            return ecdsa.VerifyHash(HashToSign(name, tag, size, fileHash), sig) ? IssigResult.Valid : IssigResult.BadSignature;
        }
        catch (Exception ex) when (ex is FormatException or KeyNotFoundException or CryptographicException or ArgumentException)
        {
            return IssigResult.BadFormat; // anything that does not parse is refused, never accepted
        }
    }
}
