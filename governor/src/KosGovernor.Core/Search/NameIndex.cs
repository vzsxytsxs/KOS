using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace KosGovernor.Core;

/// <summary>
/// The file and folder names of one NTFS volume, in memory: every name in one block of bytes, and beside it four numbers per name
/// (where it starts, its folder's MFT record, its own record, the record's next name: a file with hard links has several).
/// A path is never stored: it is put together from the folders above, so a renamed folder moves everything in it at once.
/// The memory is Windows' own (reserved once, committed as it grows): nothing to copy when it grows, nothing for the garbage collector
/// to walk, and all of it back at once on <see cref="Dispose"/>. Not thread-safe: <see cref="FileIndex"/> locks around it.
/// </summary>
/// <remarks>
/// A name's bytes: UTF-8 (a surrogate on its own three bytes, so that any NTFS name comes back exactly), then, when it isn't plain ASCII,
/// 1 and its folded form (lower case, no accents), then 0. Neither 0 nor 1 can be in a name or in a searched text.
/// </remarks>
internal sealed unsafe class NameIndex : IDisposable
{
    public const int Root = 5, FirstUserRecord = 24;
    const uint FolderBit = 0x8000_0000;
    const int Slack = 4096; // committed past the last name: the search loads 32 bytes at a time, at an offset of up to a needle's length
    internal const int MaxNeedle = 255 * 3;

    readonly Block _names, _start, _parent, _record, _next, _head, _hits;
    readonly long _maxBytes;
    int _bytes, _slots, _records, _dead;
    byte[] _needle = [];
    int _hitCount, _searched; // how many slots the last search found, and how many there were then
    bool _narrow;

    int* Start => (int*)_start.P;
    uint* Parent => (uint*)_parent.P;
    int* Record => (int*)_record.P;
    int* Chain => (int*)_next.P;
    int* Head => (int*)_head.P; // by record number: its first slot, or -1
    ulong* Hits => (ulong*)_hits.P; // a bit for each slot the last search found

    /// <summary>More than <paramref name="maxBytes"/> is an OutOfMemoryException: a drive (a made-up one too) never takes the PC's memory.</summary>
    public NameIndex(long maxBytes = 1L << 30)
    {
        _maxBytes = maxBytes;
        Block New(long size) => new(this, size);
        (_names, _start, _parent, _record, _next, _head, _hits) = (New(int.MaxValue), New(1L << 30), New(1L << 30), New(1L << 30), New(1L << 30), New(1L << 32), New(1L << 26));
    }

    /// <summary>Names held now.</summary>
    public int Count => _slots - _dead;
    /// <summary>Committed memory.</summary>
    public long Bytes => _names.Committed + _start.Committed + _parent.Committed + _record.Committed + _next.Committed + _head.Committed + _hits.Committed;
    internal (IntPtr Names, int Bytes, IntPtr Start, int Slots) Raw => ((IntPtr)_names.P, _bytes, (IntPtr)_start.P, _slots);

    // ---------- changing it ----------

    /// <summary>Adds one more name of a record. False for a name no Windows program can open, or that would make its path lead somewhere else (a made-up disk can hold "..").</summary>
    public bool Add(int record, int parent, ReadOnlySpan<char> name, bool folder)
    {
        if (name.IsEmpty || record < 0 || parent < 0 || name.IndexOfAny('\\', '/', ':') >= 0 || name is "." or "..") return false;
        _names.Commit(_bytes + (long)name.Length * 6 + 2 + Slack);
        var p = _names.P + _bytes;
        var n = Encode(name, p, fold: false, out var ascii);
        if (n < 0) return false;
        if (!ascii)
        {
            p[n++] = 1;
            n += Encode(name, p + n, fold: true, out _);
        }
        p[n++] = 0;
        foreach (var b in (ReadOnlySpan<Block>)[_start, _parent, _record, _next]) b.Commit((_slots + 1L) * 4);
        if (record >= _records)
        {
            _head.Commit((record + 1L) * 4);
            new Span<int>(Head + _records, record + 1 - _records).Fill(-1);
            _records = record + 1;
        }
        Start[_slots] = _bytes;
        Parent[_slots] = (uint)parent | (folder ? FolderBit : 0);
        Record[_slots] = record;
        Chain[_slots] = Head[record];
        Head[record] = _slots++;
        _bytes += n;
        return true;
    }

    /// <summary>What a record's names are now (none: it was deleted). Nothing is written when they are the ones held already.</summary>
    public void Set(int record, List<(int Parent, string Name, bool Folder)> names)
    {
        if (Same(record, names)) return;
        if (record < _records)
        {
            for (var s = Head[record]; s >= 0; s = Chain[s])
            {
                new Span<byte>(_names.P + Start[s], End(s) - Start[s]).Clear(); // zeros match no text
                Record[s] = -1;
                _dead++;
            }
            Head[record] = -1;
        }
        foreach (var (parent, name, folder) in names) Add(record, parent, name, folder);
        if (_dead > 50_000 && _dead > _slots / 4) Compact();
    }

    bool Same(int record, List<(int Parent, string Name, bool Folder)> names)
    {
        ICollection<(int, string, bool)> now = names.Count > 8 ? names.ToHashSet() : names; // a file may have a thousand links
        var held = 0;
        for (var s = record < _records ? Head[record] : -1; s >= 0; s = Chain[s], held++)
        {
            if (!now.Contains(((int)(Parent[s] & ~FolderBit), NameOf(s), IsFolder(s)))) return false;
        }
        return held == names.Count;
    }

    /// <summary>Closes the holes deleted names left. The slots change number, so the next search starts over.</summary>
    internal void Compact()
    {
        int to = 0, at = 0;
        for (var s = 0; s < _slots; s++)
        {
            if (Record[s] < 0) continue;
            int from = Start[s], length = End(s) - from; // read before Start[to] is written: to <= s
            Buffer.MemoryCopy(_names.P + from, _names.P + at, length, length);
            (Start[to], Parent[to], Record[to]) = (at, Parent[s], Record[s]);
            at += length;
            to++;
        }
        new Span<byte>(_names.P + at, _bytes - at).Clear();
        (_slots, _bytes, _dead, _narrow) = (to, at, 0, false);
        new Span<int>(Head, _records).Fill(-1);
        for (var s = 0; s < _slots; s++) (Chain[s], Head[Record[s]]) = (Head[Record[s]], s);
    }

    // ---------- reading it ----------

    int End(int slot) => slot + 1 < _slots ? Start[slot + 1] : _bytes;

    string NameOf(int slot)
    {
        var chars = stackalloc char[256];
        var n = 0;
        for (var p = _names.P + Start[slot]; *p > 1 && n < 256;)
            chars[n++] = *p < 0x80 ? (char)*p++
                : *p < 0xE0 ? (char)((*p++ & 0x1F) << 6 | *p++ & 0x3F)
                : (char)((*p++ & 0x0F) << 12 | (*p++ & 0x3F) << 6 | *p++ & 0x3F);
        return new string(chars, 0, n);
    }

    public bool IsFolder(int slot) => (Parent[slot] & FolderBit) != 0;

    /// <summary>shortcut: a file under more folders than this isn't found; raise it if anyone really has one. A made-up loop of folders ends here.</summary>
    internal const int MaxDepth = 1024;

    /// <summary>The path inside the volume ("\Users\…"), or null when a folder above isn't known (NTFS' own files, or one deleted meanwhile).</summary>
    public string? PathOf(int slot)
    {
        var parts = new List<string>();
        for (var length = 0; length < 32_767 && parts.Count < MaxDepth;) // the longest path Windows takes; a longer one is a loop
        {
            parts.Add(NameOf(slot));
            length += parts[^1].Length + 1;
            var parent = (int)(Parent[slot] & ~FolderBit);
            if (parent == Root)
            {
                parts.Add("");
                parts.Reverse();
                return string.Join('\\', parts);
            }
            if (parent >= _records || (slot = Head[parent]) < 0) return null;
        }
        return null;
    }

    // ---------- searching ----------

    /// <summary>
    /// Looks for the names that contain a text, whatever its case and accents, and says how many do; <see cref="Next"/> goes through them.
    /// A text that continues the last one only looks at what that one found, and at the names added since; not after a text that found much
    /// (a letter or two): one more pass over the whole block is several times faster than going to so many names one by one.
    /// </summary>
    public int Search(string text)
    {
        var needle = Needle(text);
        if (needle.Length == 0) { EndSearch(); return 0; }
        _hits.Commit((_slots / 64 + 1L) * 8);
        var from = 0;
        if (_narrow && _hitCount < _searched / 32 && needle.AsSpan().IndexOf(_needle) >= 0) // whatever contains the new text contains the last one
        {
            for (var s = Next(0); s >= 0; s = Next(s + 1))
                if (!Contains(new(_names.P + Start[s], End(s) - Start[s]), needle)) { Hits[s >> 6] &= ~(1UL << s); _hitCount--; }
            from = _searched;
            for (var word = (from + 63) / 64; word <= _slots / 64; word++) Hits[word] = 0;
        }
        else
        {
            new Span<ulong>(Hits, _slots / 64 + 1).Clear();
            _hitCount = 0;
        }
        _hitCount += ScanAll(needle, from);
        (_needle, _searched, _narrow) = (needle, _slots, true);
        return _hitCount;
    }

    /// <summary>The first name the last search found at or after a slot (oldest first), or -1. Right until the index changes.</summary>
    public int Next(int slot)
    {
        if (_hitCount == 0 || slot >= _slots) return -1;
        var word = slot >> 6;
        var bits = Hits[word] & ulong.MaxValue << slot;
        while (bits == 0)
        {
            if (++word > (_slots - 1) >> 6) return -1;
            bits = Hits[word];
        }
        return (word << 6) + System.Numerics.BitOperations.TrailingZeroCount(bits);
    }

    /// <summary>Forgets the last search and gives its memory back.</summary>
    public void EndSearch()
    {
        (_narrow, _hitCount) = (false, 0);
        _hits.Decommit();
    }

    /// <summary>The text as the index compares it; empty when nothing can match it.</summary>
    internal static byte[] Needle(string text)
    {
        if (text.Length is 0 or > 255) return [];
        var buffer = stackalloc byte[MaxNeedle];
        var n = Encode(text, buffer, fold: true, out _);
        return n <= 0 ? [] : new ReadOnlySpan<byte>(buffer, n).ToArray();
    }

    static bool Contains(ReadOnlySpan<byte> name, ReadOnlySpan<byte> needle)
    {
        fixed (byte* p = name, n = needle)
            for (var i = 0; i <= name.Length - needle.Length; i++)
                if (Lower(p[i]) == n[0] && Matches(p + i, n, needle.Length)) return true;
        return false;
    }

    /// <summary>Every name from a slot on, in one pass over the block; a long one is shared by a few threads. How many were found.</summary>
    int ScanAll(byte[] needle, int from)
    {
        var slots = _slots - from;
        if (slots <= 0) return 0;
        var threads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        if (slots < 100_000 || threads == 1) return Scan(needle, from, _slots);
        // Small parts: a thread that starts late or loses its core doesn't hold the others up. Each begins at a whole word of the hits.
        var parts = threads * 4;
        int Edge(int part) => part == 0 ? from : part == parts ? _slots : from + (int)((long)slots * part / parts) & ~63;
        var found = 0;
        Parallel.For(0, parts, new ParallelOptions { MaxDegreeOfParallelism = threads }, i => Interlocked.Add(ref found, Scan(needle, Edge(i), Edge(i + 1))));
        return found;
    }

    /// <summary>Marks the slots from one up to another whose name holds the needle, and says how many: the places with its first and last byte, then the whole of it.</summary>
    int Scan(byte[] needle, int slot, int toSlot)
    {
        var found = 0;
        fixed (byte* n = needle)
        {
            var names = _names.P;
            var length = needle.Length;
            // |0x20 lowers a letter; the few other bytes it changes are sorted out by Matches.
            byte first = (byte)(n[0] | 0x20), last = (byte)(n[length - 1] | 0x20);
            var done = Start[slot]; // everything before it is decided
            var end = End(toSlot - 1);
            for (var at = done; at < end; at += 32)
            {
                var mask = NextPlaces(names, ref at, end, length - 1, first, last);
                while (mask != 0)
                {
                    var place = at + System.Numerics.BitOperations.TrailingZeroCount(mask);
                    mask &= mask - 1;
                    if (place >= end) break;
                    if (place < done || !Matches(names + place, n, length)) continue; // a needle has no 0 or 1, so a match never runs into the next name
                    slot = SlotAt(slot, place);
                    Hits[slot >> 6] |= 1UL << slot;
                    found++;
                    done = End(slot);
                }
            }
        }
        return found;
    }

    /// <summary>
    /// Goes on from a place, 32 at a time, to the first ones with <paramref name="first"/> there and <paramref name="last"/> a distance
    /// further (both |0x20): a bit for each. Zero at the end.
    /// </summary>
    static uint NextPlaces(byte* names, ref int from, int end, int distance, byte first, byte last)
    {
        var at = from;
        uint mask = 0;
        // Avx2 itself, not Vector256.IsHardwareAccelerated: Native AOT decides that one when it compiles, for the oldest processor.
        if (Avx2.IsSupported)
        {
            Vector256<byte> low = Vector256.Create((byte)0x20), a = Vector256.Create(first), b = Vector256.Create(last);
            for (; at < end; at += 32)
            {
                mask = (uint)Avx2.MoveMask(Avx2.And(Avx2.CompareEqual(Avx2.Or(Avx.LoadVector256(names + at), low), a), Avx2.CompareEqual(Avx2.Or(Avx.LoadVector256(names + at + distance), low), b)));
                if (mask != 0) break;
            }
        }
        else
        {
            Vector128<byte> low = Vector128.Create((byte)0x20), a = Vector128.Create(first), b = Vector128.Create(last);
            for (; at < end; at += 32)
            {
                mask = Half(names + at) | Half(names + at + 16) << 16;
                if (mask != 0) break;
            }
            uint Half(byte* p) => (Vector128.Equals(Vector128.Load(p) | low, a) & Vector128.Equals(Vector128.Load(p + distance) | low, b)).ExtractMostSignificantBits();
        }
        from = at;
        return mask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static byte Lower(byte b) => (uint)(b - 'A') <= 'Z' - 'A' ? (byte)(b | 0x20) : b;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static bool Matches(byte* p, byte* needle, int length)
    {
        for (var i = 0; i < length; i++) if (Lower(p[i]) != needle[i]) return false;
        return true;
    }

    /// <summary>The slot that holds a byte, at or after another one: growing steps, then halves.</summary>
    int SlotAt(int slot, int place)
    {
        var step = 1;
        while (slot + step < _slots && Start[slot + step] <= place) { slot += step; step <<= 1; }
        for (; step > 0; step >>= 1)
            if (slot + step < _slots && Start[slot + step] <= place) slot += step;
        return slot;
    }

    // ---------- text ----------

    /// <summary>Bytes written, or -1 for a control character. Folding never makes a name longer than its characters times three.</summary>
    static int Encode(ReadOnlySpan<char> text, byte* to, bool fold, out bool ascii)
    {
        ascii = true;
        var n = 0;
        foreach (var raw in text)
        {
            if (raw < 0x20) return -1;
            var c = fold ? Fold(raw) : raw;
            if (c == 0) continue;
            if (c < 0x80) { to[n++] = (byte)c; continue; }
            ascii = false;
            if (c < 0x800) { to[n++] = (byte)(0xC0 | c >> 6); to[n++] = (byte)(0x80 | c & 0x3F); continue; }
            to[n++] = (byte)(0xE0 | c >> 12);
            to[n++] = (byte)(0x80 | c >> 6 & 0x3F);
            to[n++] = (byte)(0x80 | c & 0x3F);
        }
        return n;
    }

    static readonly char[] Latin = LatinTable();

    /// <summary>Lower case and without accents ("Relatório" and "RELATORIO" are "relatorio"); 0 for an accent written as its own character.</summary>
    internal static char Fold(char c) => c switch
    {
        < (char)0x80 => (uint)(c - 'A') <= 'Z' - 'A' ? (char)(c | 0x20) : c,
        < (char)0x250 => Latin[c - 0x80],
        >= (char)0x300 and < (char)0x370 => '\0',
        >= (char)0x1E00 and < (char)0x1F00 => Latin[c - 0x1E00 + 0x1D0],
        _ => char.ToLowerInvariant(c),
    };

    /// <summary>Latin letters without their accents, asked of Windows once: the engine carries no ICU, so .NET's Normalize changes nothing there.</summary>
    static char[] LatinTable()
    {
        var table = new char[0x1D0 + 0x100];
        var parts = stackalloc char[8];
        for (var i = 0; i < table.Length; i++)
        {
            var c = (char)(i < 0x1D0 ? 0x80 + i : 0x1E00 + i - 0x1D0);
            table[i] = char.ToLowerInvariant(FoldString(0x40 /* MAP_COMPOSITE */, &c, 1, parts, 8) > 1 && parts[1] is >= (char)0x300 and < (char)0x370 ? parts[0] : c);
        }
        return table;
    }

    [DllImport("kernel32.dll", EntryPoint = "FoldStringW")] static extern int FoldString(uint flags, char* text, int length, char* to, int size);

    // ---------- memory ----------

    public void Dispose()
    {
        foreach (var b in (ReadOnlySpan<Block>)[_names, _start, _parent, _record, _next, _head, _hits]) b.Dispose();
        (_bytes, _slots, _records, _dead, _hitCount, _narrow) = (0, 0, 0, 0, 0, false);
    }

    /// <summary>Address space reserved once and committed as it is needed: it never moves.</summary>
    sealed class Block : IDisposable
    {
        const long Step = 256 * 1024;
        readonly NameIndex _owner;
        readonly long _size;
        public byte* P { get; private set; }
        public long Committed { get; private set; }

        public Block(NameIndex owner, long size)
        {
            _owner = owner;
            _size = size;
            P = VirtualAlloc(null, (nuint)size, 0x2000 /* MEM_RESERVE */, 1 /* PAGE_NOACCESS */);
            if (P is null) throw new OutOfMemoryException();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Commit(long bytes) { if (bytes > Committed) Grow(bytes); }

        void Grow(long bytes)
        {
            ObjectDisposedException.ThrowIf(P is null, this);
            var to = Math.Min(_size, (bytes + Step - 1) / Step * Step);
            if (bytes > to || this != _owner._hits /* a bit per name: a full drive can still be searched */ && _owner.Bytes + to - Committed > _owner._maxBytes || VirtualAlloc(P + Committed, (nuint)(to - Committed), 0x1000 /* MEM_COMMIT */, 4 /* PAGE_READWRITE */) is null) throw new OutOfMemoryException();
            Committed = to;
        }

        public void Decommit()
        {
            if (Committed > 0) VirtualFree(P, (nuint)Committed, 0x4000 /* MEM_DECOMMIT */);
            Committed = 0;
        }

        public void Dispose()
        {
            if (P is not null) VirtualFree(P, 0, 0x8000 /* MEM_RELEASE */);
            P = null;
            Committed = 0;
            GC.SuppressFinalize(this);
        }

        ~Block() => Dispose(); // an index dropped after an exception

        [DllImport("kernel32.dll")] static extern byte* VirtualAlloc(void* address, nuint size, uint type, uint protect);
        [DllImport("kernel32.dll")] static extern bool VirtualFree(void* address, nuint size, uint type);
    }
}
