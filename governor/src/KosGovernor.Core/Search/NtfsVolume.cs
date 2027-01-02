using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace KosGovernor.Core;

/// <summary>
/// What the file index asks of an NTFS volume beyond its raw table: the change journal and one MFT record at a time. Read only (needs
/// administrator). Opened for each use and closed: a handle kept open would keep a drive from being ejected.
/// </summary>
internal sealed class NtfsVolume : IDisposable
{
    internal const int JournalNotActive = 1179, JournalDeleteInProgress = 1178, JournalEntryDeleted = 1181, InvalidParameter = 87;
    /// <summary>Created, deleted, renamed (the new name), a hard link added or removed.</summary>
    const uint NameChanges = 0x100 | 0x200 | 0x2000 | 0x10000;

    readonly SafeFileHandle _handle;
    readonly byte[] _record = new byte[12 + 4096];

    public NtfsVolume(char letter)
    {
        _handle = CreateFile($@"\\.\{letter}:", 0x80000000 /* GENERIC_READ */, 3 /* share read and write */, IntPtr.Zero, 3 /* OPEN_EXISTING */, 0, IntPtr.Zero);
        if (_handle.IsInvalid) throw new Win32Exception();
    }

    public void Dispose() => _handle.Dispose();

    /// <summary>The volume's serial number (another disk under the same letter has another one) and how many records its MFT has.</summary>
    public (long Serial, long Records) Identity()
    {
        var data = new byte[96];
        if (Control(0x00090064 /* FSCTL_GET_NTFS_VOLUME_DATA */, [], data) < 0x40) throw new Win32Exception();
        return (BitConverter.ToInt64(data), BitConverter.ToInt64(data, 0x38) / Math.Max(512, BitConverter.ToInt32(data, 0x30)));
    }

    // ---------- the change journal ----------

    public readonly record struct Journal(ulong Id, long First, long Next);

    /// <summary>The change journal, or null when the volume keeps none (it is never created here: it is the user's disk).</summary>
    public Journal? QueryJournal()
    {
        var data = new byte[80];
        if (Control(0x000900F4 /* FSCTL_QUERY_USN_JOURNAL */, [], data) >= 24)
            return new(BitConverter.ToUInt64(data), BitConverter.ToInt64(data, 8), BitConverter.ToInt64(data, 16));
        var error = Marshal.GetLastWin32Error();
        return error is JournalNotActive or JournalDeleteInProgress ? null : throw new Win32Exception(error);
    }

    /// <summary>
    /// The records whose name changed since a place in the journal, one buffer's worth, added to <paramref name="changed"/>. Returns the
    /// place to go on from, or null when the journal no longer holds it (deleted, made again, or it went round): only a full read helps.
    /// </summary>
    public long? ReadJournal(ulong id, long from, byte[] buffer, HashSet<int> changed)
    {
        var ask = new byte[40]; // READ_USN_JOURNAL_DATA_V0: version 2 records
        BitConverter.TryWriteBytes(ask.AsSpan(0), from);
        BitConverter.TryWriteBytes(ask.AsSpan(8), NameChanges);
        BitConverter.TryWriteBytes(ask.AsSpan(32), id);
        var got = Control(0x000900BB /* FSCTL_READ_USN_JOURNAL */, ask, buffer);
        if (got < 8)
        {
            var error = Marshal.GetLastWin32Error();
            return error is JournalNotActive or JournalDeleteInProgress or JournalEntryDeleted or InvalidParameter ? null : throw new Win32Exception(error);
        }
        for (var at = 8; at + 60 <= got;)
        {
            var length = BitConverter.ToInt32(buffer, at);
            if (length < 60 || length > got - at) break;
            changed.Add((int)(BitConverter.ToInt64(buffer, at + 8) & 0x7FFFFFFF));
            at += length;
        }
        return BitConverter.ToInt64(buffer);
    }

    // ---------- one record ----------

    /// <summary>
    /// The names a record has now, asked of the file system (so it is right even before the table is written to the disk). Empty: the
    /// record is free. Null: they can't be known (a file whose names lie in other records that can't be found, and that can't be asked either).
    /// </summary>
    public List<(int Parent, string Name, bool Folder)>? NamesOf(int record)
    {
        var names = new List<(int, string, bool)>();
        var data = RecordOf(record);
        if (data.IsEmpty) return names;
        var others = new List<int>();
        void Add(int parent, ReadOnlySpan<char> name, bool folder) => names.Add((parent, name.ToString(), folder));
        var (sequence, folder) = (BitConverter.ToUInt16(data[0x10..]), (data[0x16] & 2) != 0);
        if (!Names(data, Add, others)) return LinksOf((long)sequence << 48 | (uint)record, folder);
        foreach (var other in others)
            if (RecordOf(other) is { IsEmpty: false } more) Names(more, Add, null);
        return names;
    }

    /// <summary>
    /// The names of a file with so many links (or in so many pieces) that even the list of its records lies outside its record: asked of
    /// the file itself, opened for its attributes only. Null when it can't be opened.
    /// </summary>
    List<(int Parent, string Name, bool Folder)>? LinksOf(long id, bool folder)
    {
        var which = new FileId { Size = 24, Id = id };
        using var file = OpenFileById(_handle, ref which, 0x80 /* FILE_READ_ATTRIBUTES */, 7 /* share everything */, IntPtr.Zero, 0x02200000 /* BACKUP_SEMANTICS | OPEN_REPARSE_POINT */);
        if (file.IsInvalid) return null;
        var data = new byte[1 << 20]; // 1024 links, the most NTFS allows, at 255 characters each: about half of this
        if (NtQueryInformationFile(file, new long[2], data, data.Length, 46 /* FileHardLinkInformation */) != 0) return null;
        var names = new List<(int, string, bool)>();
        var count = BitConverter.ToInt32(data, 4);
        for (var at = 8; names.Count < count && at + 20 <= data.Length;)
        {
            var bytes = BitConverter.ToInt32(data, at + 16) * 2;
            if (bytes < 0 || bytes > data.Length - at - 20) return null;
            names.Add((BitConverter.ToInt32(data, at + 8), new string(MemoryMarshal.Cast<byte, char>(data.AsSpan(at + 20, bytes))), folder));
            var next = BitConverter.ToInt32(data, at);
            if (next <= 0) break;
            at += next;
        }
        return names.Count == count ? names : null;
    }

    /// <summary>One MFT record as the file system has it now, its fixups applied; empty when it is free. Valid until the next call.</summary>
    public Span<byte> RecordOf(int record)
    {
        if (Control(0x00090068 /* FSCTL_GET_NTFS_FILE_RECORD */, BitConverter.GetBytes((long)record), _record) < 12 + 512) return default;
        // A free record is answered with the nearest one in use before it.
        if ((BitConverter.ToInt64(_record) & 0xFFFFFFFFFFFF) != record) return default;
        return _record.AsSpan(12, Math.Min(BitConverter.ToInt32(_record, 8), _record.Length - 12));
    }

    public delegate void NameVisitor(int parent, ReadOnlySpan<char> name, bool folder);

    /// <summary>
    /// Hands over the long names in one MFT record whose fixups are applied, and the numbers of the other records that hold names of the same file.
    /// False when there may be more that aren't listed here.
    /// </summary>
    internal static bool Names(ReadOnlySpan<byte> record, NameVisitor visit, List<int>? others)
    {
        var complete = true;
        var self = record.Length >= 0x30 ? BitConverter.ToInt32(record[0x2C..]) : 0;
        for (var at = record.Length >= 0x30 ? BitConverter.ToUInt16(record[0x14..]) : record.Length; at + 24 <= record.Length;)
        {
            var type = BitConverter.ToUInt32(record[at..]);
            var length = BitConverter.ToInt32(record[(at + 4)..]);
            if (type == 0xFFFFFFFF || length < 24 || length > record.Length - at) break;
            var attribute = record.Slice(at, length);
            at += length;
            if (type == 0x20 && others is not null) // $ATTRIBUTE_LIST
            {
                if (attribute[8] != 0) { complete = false; continue; }
                for (var e = (int)BitConverter.ToUInt16(attribute[0x14..]); e + 26 <= attribute.Length;)
                {
                    var size = BitConverter.ToUInt16(attribute[(e + 4)..]);
                    if (size < 26) break;
                    var where = BitConverter.ToInt32(attribute[(e + 16)..]);
                    if (BitConverter.ToUInt32(attribute[e..]) == 0x30 && where != self && !others.Contains(where)) others.Add(where);
                    e += size;
                }
            }
            if (type != 0x30 || attribute[8] != 0) continue; // $FILE_NAME
            var c = BitConverter.ToUInt16(attribute[0x14..]);
            if (c + 0x42 > length) continue;
            var bytes = attribute[c + 0x40] * 2;
            if (attribute[c + 0x41] == 2 || c + 0x42 + bytes > length) continue; // 2: the short 8.3 name
            visit(BitConverter.ToInt32(attribute[c..]), MemoryMarshal.Cast<byte, char>(attribute.Slice(c + 0x42, bytes)),
                (BitConverter.ToUInt32(attribute[(c + 0x38)..]) & 0x10000000) != 0);
        }
        return complete;
    }

    // ---------- Win32 ----------

    [StructLayout(LayoutKind.Sequential)]
    struct FileId { public int Size, Type; public long Id, High; } // FILE_ID_DESCRIPTOR, type 0: an NTFS file reference

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern SafeFileHandle OpenFileById(SafeFileHandle volume, ref FileId id, uint access, uint share, IntPtr security, uint flags);

    [DllImport("ntdll.dll")]
    static extern int NtQueryInformationFile(SafeFileHandle file, [Out] long[] status, [Out] byte[] data, int size, int what);

    /// <summary>Bytes answered; -1 on an error (Marshal.GetLastWin32Error).</summary>
    int Control(uint code, byte[] input, byte[] output) =>
        DeviceIoControl(_handle, code, input, input.Length, output, output.Length, out var returned, IntPtr.Zero) ? returned : -1;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);
}
