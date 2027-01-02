using System.Diagnostics;
using KosToolbox.Core.Storage;

namespace KosGovernor.Core;

/// <summary>One drive of the file index: its names, read once from the MFT, then kept right by the change journal.</summary>
internal sealed class IndexedVolume : IDisposable
{
    /// <summary>The first catch-up starts this far back in the journal: the raw table on the disk may lag a few seconds behind what Windows
    /// already did, and asking again about a file that is right costs nothing.</summary>
    const long Lookback = 4 << 20;

    public char Letter { get; }
    readonly NameIndex _names;
    readonly object _following = new(); // one catch-up at a time; taken before _names' own lock
    readonly byte[] _buffer = new byte[64 * 1024];
    readonly HashSet<int> _changed = new();
    long _serial, _next;
    ulong _journal;
    volatile bool _disposed;
    /// <summary>Names a search may pass over (no path, or not for who asks) before it gives what it has: a made-up disk can hold a million of them.</summary>
    const int MaxPassed = 1000;
    /// <summary>A table that leaves out more records than this isn't read one by one.</summary>
    const int MaxLeftOut = 10_000_000;

    /// <summary>The volume keeps a change journal; without one only a new full read sees changes.</summary>
    public bool Followed { get; private set; }
    /// <summary>The names no longer follow the disk (the journal was deleted, made again or went round): read it all again; they are searched until then.</summary>
    public bool Stale { get; private set; }
    /// <summary>The disk can't be asked any more, or it is another one: its names aren't found.</summary>
    public bool Lost => _lost;
    volatile bool _lost;
    public long ReadAt { get; } = Environment.TickCount64;

    IndexedVolume(char letter, long maxBytes) => (Letter, _names) = (letter, new(maxBytes));

    /// <summary>Reads a whole drive. Throws when it can't be read, or takes more than <paramref name="maxBytes"/>.</summary>
    public static IndexedVolume Read(char letter, CancellationToken ct = default, long maxBytes = 1L << 30)
    {
        var v = new IndexedVolume(letter, maxBytes);
        try
        {
            using var volume = new NtfsVolume(letter);
            (v._serial, var records) = volume.Identity();
            // A journal is read from the start of one of its 4 KB pages (or of a record): anywhere else is refused.
            if (volume.QueryJournal() is { } j) (v.Followed, v._journal, v._next) = (true, j.Id, Math.Max(j.First, j.Next - Lookback & ~0xFFFL));
            var owner = 0;
            NtfsVolume.NameVisitor add = (parent, name, folder) => v._names.Add(owner, parent, name, folder);
            void Take(int n, Span<byte> data)
            {
                if (data.IsEmpty || (data[0x16] & 1) == 0) return; // not in use
                owner = BitConverter.ToInt32(data[0x20..]) is > 0 and var file ? file : n; // an extension record's names are its file's
                if (owner >= NameIndex.FirstUserRecord && owner <= records + 1_000_000) /* not NTFS' own files; not a number the table can't have (it may grow meanwhile) */ NtfsVolume.Names(data, add, null);
            }
            var (read, total) = MftScanner.VisitRecords(letter, 1 << 20, (n, data) => { if (n >= NameIndex.FirstUserRecord && MftScanner.ApplyFixups(data, 512)) Take(n, data); }, ct);
            if (total - read > MaxLeftOut) throw new IOException($"only {read} of its table's {total} records can be found");
            for (var n = (int)Math.Max(read, NameIndex.FirstUserRecord); n < total; n++) // the last pieces of a very fragmented table
            {
                if (n % 1024 == 0) ct.ThrowIfCancellationRequested();
                Take(n, volume.RecordOf(n));
            }
            v.CatchUp(Timeout.Infinite, ct);
            if (v.Stale || v.Lost) throw new IOException("its change journal can't be read");
            return v;
        }
        catch { v.Dispose(); throw; }
    }

    /// <summary>
    /// Takes in what changed since the last time, for at most <paramref name="budgetMs"/> (the rest waits for the next call). Never throws for
    /// the disk: one that is gone or answers with an error is <see cref="Lost"/>.
    /// </summary>
    public void CatchUp(int budgetMs, CancellationToken ct = default)
    {
        if (Stale || Lost || !Monitor.TryEnter(_following, budgetMs)) return; // another thread is at it: search what there is
        try
        {
            if (_disposed) return;
            var clock = Stopwatch.StartNew();
            using var volume = new NtfsVolume(Letter);
            if (volume.Identity().Serial != _serial) { _lost = true; return; }
            if (!Followed) return;
            if (volume.QueryJournal() is not { } j || j.Id != _journal) { Stale = true; return; }
            bool Spent() => budgetMs != Timeout.Infinite && clock.ElapsedMilliseconds >= budgetMs;
            while (_next < j.Next)
            {
                ct.ThrowIfCancellationRequested();
                _changed.Clear();
                if (volume.ReadJournal(_journal, _next, _buffer, _changed) is not { } next) { Stale = true; return; }
                foreach (var record in _changed)
                {
                    if (Spent()) return; // the same changes come again next time: a record is asked what it is now, so twice is as good as once
                    ct.ThrowIfCancellationRequested();
                    if (_disposed) return;
                    if (record < NameIndex.FirstUserRecord || volume.NamesOf(record) is not { } names) continue;
                    lock (_names) _names.Set(record, names);
                }
                if (next <= _next) break;
                _next = next;
                if (Spent()) break;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { _lost = true; } // whatever a broken disk says ends with this drive
        finally { Monitor.Exit(_following); }
    }

    /// <summary>The first <paramref name="max"/> full paths whose name contains a text, of those <paramref name="visible"/> lets through.</summary>
    public List<string> Search(string text, int max, Func<string, bool> visible)
    {
        lock (_names)
        {
            var found = new List<string>();
            if (_disposed || Lost) return found;
            _names.Search(text);
            var passed = 0;
            for (var slot = _names.Next(0); slot >= 0 && found.Count < max && passed < MaxPassed; slot = _names.Next(slot + 1))
                if (_names.PathOf(slot) is { } path && visible($"{Letter}:{path}")) found.Add($"{Letter}:{path}");
                else passed++;
            return found;
        }
    }

    public void EndSearch() { lock (_names) if (!_disposed) _names.EndSearch(); }

    /// <summary>Plain numbers, read without waiting for a search or a disk.</summary>
    public (int Names, long Bytes) Size => (_names.Count, _names.Bytes);
    internal NameIndex Names => _names;

    public void Dispose()
    {
        _disposed = true; // a catch-up that waits for its disk stops at its next record
        lock (_following)
            lock (_names)
                _names.Dispose();
    }
}
