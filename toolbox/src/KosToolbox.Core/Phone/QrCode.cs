using System.Text;

namespace KosToolbox.Core.Phone;

/// <summary>
/// A QR code (ISO/IEC 18004) for the phone API's pairing link: byte mode, error correction level M, versions 1 to 10 (up to 213 bytes),
/// the mask with the lowest penalty. No package: the repository ships no third-party runtime code. <see cref="Modules"/>[y, x] true = dark.
/// The phone app's tests decode <c>phone/app/src/test/resources/qr-golden.txt</c>, written by this encoder, with ZXing.
/// </summary>
public sealed class QrCode
{
    // Level M, index = version (ISO/IEC 18004 table 9).
    static readonly int[] EccPerBlock = [0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26];
    static readonly int[] Blocks = [0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5];
    const int MaxVersion = 10, FormatLevelM = 0;

    public int Version { get; }
    public int Size { get; }
    public int Mask { get; }
    public bool[,] Modules { get; }
    readonly bool[,] _function;

    QrCode(int version, byte[] codewords, int mask)
    {
        Version = version;
        Size = version * 4 + 17;
        Modules = new bool[Size, Size];
        _function = new bool[Size, Size];
        DrawFunctionPatterns();
        DrawCodewords(codewords);
        if (mask < 0)
        {
            var best = int.MaxValue;
            for (var m = 0; m < 8; m++)
            {
                ApplyMask(m);
                DrawFormatBits(m);
                var penalty = Penalty();
                if (penalty < best) (best, mask) = (penalty, m);
                ApplyMask(m); // XOR again: undone
            }
        }
        Mask = mask;
        ApplyMask(mask);
        DrawFormatBits(mask);
    }

    /// <summary>The smallest version that holds <paramref name="text"/> (UTF-8); <paramref name="mask"/> 0-7 forces one (tests), -1 picks the best.</summary>
    public static QrCode Encode(string text, int mask = -1)
    {
        var data = Encoding.UTF8.GetBytes(text);
        for (var version = 1; version <= MaxVersion; version++)
        {
            var capacity = DataCodewords(version) * 8;
            var countBits = version <= 9 ? 8 : 16;
            if (4 + countBits + data.Length * 8 > capacity) continue;
            var bits = new List<bool>(capacity);
            Append(bits, 0b0100, 4); // byte mode
            Append(bits, data.Length, countBits);
            foreach (var b in data) Append(bits, b, 8);
            Append(bits, 0, Math.Min(4, capacity - bits.Count)); // terminator
            Append(bits, 0, (8 - bits.Count % 8) % 8);
            for (var pad = 0xEC; bits.Count < capacity; pad ^= 0xEC ^ 0x11) Append(bits, pad, 8);
            var bytes = new byte[bits.Count / 8];
            for (var i = 0; i < bits.Count; i++) if (bits[i]) bytes[i >> 3] |= (byte)(0x80 >> (i & 7));
            return new QrCode(version, Interleave(version, bytes), mask);
        }
        throw new ArgumentException($"The text is too long for a QR code of version {MaxVersion} (level M).", nameof(text));
    }

    static void Append(List<bool> bits, int value, int count)
    {
        for (var i = count - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0);
    }

    static int RawCodewords(int version)
    {
        var bits = (16 * version + 128) * version + 64;
        if (version >= 2)
        {
            var align = version / 7 + 2;
            bits -= (25 * align - 10) * align - 55;
            if (version >= 7) bits -= 36;
        }
        return bits / 8;
    }

    static int DataCodewords(int version) => RawCodewords(version) - EccPerBlock[version] * Blocks[version];

    /// <summary>Splits the data into blocks, adds each block's Reed-Solomon codewords and interleaves them (short blocks first).</summary>
    static byte[] Interleave(int version, byte[] data)
    {
        int blocks = Blocks[version], ecc = EccPerBlock[version], raw = RawCodewords(version);
        int shortBlocks = blocks - raw % blocks, shortLength = raw / blocks;
        var divisor = Divisor(ecc);
        var list = new List<byte[]>();
        for (int i = 0, k = 0; i < blocks; i++)
        {
            var length = shortLength - ecc + (i < shortBlocks ? 0 : 1);
            var dat = data[k..(k + length)];
            k += length;
            var block = new byte[shortLength + 1];
            dat.CopyTo(block, 0);
            Remainder(dat, divisor).CopyTo(block, block.Length - ecc); // a short block keeps one unused byte before its ECC
            list.Add(block);
        }
        var result = new byte[raw];
        for (int i = 0, k = 0; i < shortLength + 1; i++)
            for (var j = 0; j < blocks; j++)
                if (i != shortLength - ecc || j >= shortBlocks) result[k++] = list[j][i];
        return result;
    }

    static byte[] Divisor(int degree)
    {
        var result = new byte[degree];
        result[degree - 1] = 1;
        var root = 1;
        for (var i = 0; i < degree; i++)
        {
            for (var j = 0; j < degree; j++)
            {
                result[j] = Multiply(result[j], root);
                if (j + 1 < degree) result[j] ^= result[j + 1];
            }
            root = Multiply(root, 2);
        }
        return result;
    }

    static byte[] Remainder(byte[] data, byte[] divisor)
    {
        var result = new byte[divisor.Length];
        foreach (var b in data)
        {
            var factor = b ^ result[0];
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;
            for (var i = 0; i < result.Length; i++) result[i] ^= Multiply(divisor[i], factor);
        }
        return result;
    }

    /// <summary>Multiplication in GF(2^8) modulo x^8 + x^4 + x^3 + x^2 + 1.</summary>
    static byte Multiply(int x, int y)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return (byte)z;
    }

    // ---------- the matrix ----------

    void Set(int x, int y, bool dark)
    {
        Modules[y, x] = dark;
        _function[y, x] = true;
    }

    void DrawFunctionPatterns()
    {
        for (var i = 0; i < Size; i++)
        {
            Set(6, i, i % 2 == 0);
            Set(i, 6, i % 2 == 0);
        }
        Finder(3, 3);
        Finder(Size - 4, 3);
        Finder(3, Size - 4);
        var align = AlignmentPositions();
        for (var i = 0; i < align.Length; i++)
            for (var j = 0; j < align.Length; j++)
                if (!(i == 0 && j == 0 || i == 0 && j == align.Length - 1 || i == align.Length - 1 && j == 0)) Alignment(align[i], align[j]);
        DrawFormatBits(0); // reserves the area; drawn for real after the mask
        if (Version < 7) return;
        var rem = Version;
        for (var i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
        var bits = Version << 12 | rem;
        for (var i = 0; i < 18; i++)
        {
            var dark = ((bits >> i) & 1) != 0;
            int a = Size - 11 + i % 3, b = i / 3;
            Set(a, b, dark);
            Set(b, a, dark);
        }
    }

    void Finder(int x, int y)
    {
        for (var dy = -4; dy <= 4; dy++)
            for (var dx = -4; dx <= 4; dx++)
            {
                int xx = x + dx, yy = y + dy, distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                if (xx >= 0 && xx < Size && yy >= 0 && yy < Size) Set(xx, yy, distance != 2 && distance != 4);
            }
    }

    void Alignment(int x, int y)
    {
        for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
                Set(x + dx, y + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
    }

    int[] AlignmentPositions()
    {
        if (Version == 1) return [];
        var count = Version / 7 + 2;
        var step = (Version * 4 + count * 2 + 1) / (count * 2 - 2) * 2;
        var result = new int[count];
        result[0] = 6;
        for (int i = count - 1, pos = Size - 7; i >= 1; i--, pos -= step) result[i] = pos;
        return result;
    }

    void DrawFormatBits(int mask)
    {
        var data = FormatLevelM << 3 | mask;
        var rem = data;
        for (var i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        var bits = (data << 10 | rem) ^ 0x5412;
        bool Bit(int i) => ((bits >> i) & 1) != 0;
        for (var i = 0; i <= 5; i++) Set(8, i, Bit(i));
        Set(8, 7, Bit(6));
        Set(8, 8, Bit(7));
        Set(7, 8, Bit(8));
        for (var i = 9; i < 15; i++) Set(14 - i, 8, Bit(i));
        for (var i = 0; i < 8; i++) Set(Size - 1 - i, 8, Bit(i));
        for (var i = 8; i < 15; i++) Set(8, Size - 15 + i, Bit(i));
        Set(8, Size - 8, true); // the dark module
    }

    void DrawCodewords(byte[] data)
    {
        var i = 0;
        for (var right = Size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5; // the vertical timing pattern
            for (var vert = 0; vert < Size; vert++)
                for (var j = 0; j < 2; j++)
                {
                    var x = right - j;
                    var y = ((right + 1) & 2) == 0 ? Size - 1 - vert : vert;
                    if (_function[y, x] || i >= data.Length * 8) continue;
                    Modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                    i++;
                }
        }
    }

    void ApplyMask(int mask)
    {
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
            {
                if (_function[y, x]) continue;
                var invert = mask switch
                {
                    0 => (x + y) % 2 == 0,
                    1 => y % 2 == 0,
                    2 => x % 3 == 0,
                    3 => (x + y) % 3 == 0,
                    4 => (x / 3 + y / 2) % 2 == 0,
                    5 => x * y % 2 + x * y % 3 == 0,
                    6 => (x * y % 2 + x * y % 3) % 2 == 0,
                    _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
                };
                if (invert) Modules[y, x] = !Modules[y, x];
            }
    }

    /// <summary>The four penalty rules of ISO/IEC 18004 7.8.3: runs of one color, 2x2 blocks, finder-like patterns, dark/light balance.</summary>
    int Penalty()
    {
        var penalty = 0;
        bool At(int a, int b, bool rows) => rows ? Modules[a, b] : Modules[b, a];
        foreach (var rows in new[] { true, false })
            for (var a = 0; a < Size; a++)
            {
                var run = 1;
                for (var b = 1; b <= Size; b++)
                {
                    if (b < Size && At(a, b, rows) == At(a, b - 1, rows)) { run++; continue; }
                    if (run >= 5) penalty += run - 2;
                    run = 1;
                }
                for (var b = 0; b + 11 <= Size; b++)
                {
                    bool Is(string pattern) { for (var k = 0; k < 11; k++) if (At(a, b + k, rows) != (pattern[k] == '1')) return false; return true; }
                    if (Is("10111010000") || Is("00001011101")) penalty += 40;
                }
            }
        for (var y = 0; y + 1 < Size; y++)
            for (var x = 0; x + 1 < Size; x++)
                if (Modules[y, x] == Modules[y, x + 1] && Modules[y, x] == Modules[y + 1, x] && Modules[y, x] == Modules[y + 1, x + 1]) penalty += 3;
        var dark = 0;
        foreach (var m in Modules) if (m) dark++;
        var total = Size * Size;
        penalty += (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1 is var k && k > 0 ? k * 10 : 0;
        return penalty;
    }

    /// <summary>One line per row, '#' dark and '.' light (the golden file the phone app's tests decode).</summary>
    public override string ToString()
    {
        var text = new StringBuilder();
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++) text.Append(Modules[y, x] ? '#' : '.');
            text.Append('\n');
        }
        return text.ToString();
    }
}
