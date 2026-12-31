using System.ComponentModel;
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
    readonly NameIndex _names = new();
    readonly object _following = new(); // one catch-up at a time; taken before _names' own lock
    readonly byte[] _buffer = new byte[64 * 1024];
    readonly HashSet<int> _changed = new();
    long _serial, _next;
    ulong _journal;
    bool _disposed;

    /// <summary>The volume keeps a change journal; without one only a new full read sees changes.</summary>
    public bool Followed { get; private set; }
    /// <summary>The names no longer follow the disk (the journal was deleted, made again or went round, or it is another disk): read it all again.</summary>
    public bool Stale { get; private set; }
    public long ReadAt { get; } = Environment.TickCount64;

    IndexedVolume(char letter) => Letter = letter;

    /// <summary>Reads a whole drive. Throws when it can't be read (IOException, Win32Exception, or OperationCanceledException).</summary>
    public static IndexedVolume Read(char letter, CancellationToken ct = default)
    {
        var v = new IndexedVolume(letter);
        try
        {
            using var volume = new NtfsVolume(letter);
            v._serial = volume.Serial();
            // A journal is read from the start of one of its 4 KB pages (or of a record): anywhere else is refused.
            if (volume.QueryJournal() is { } j) (v.Followed, v._journal, v._next) = (true, j.Id, Math.Max(j.First, j.Next - Lookback & ~0xFFFL));
            var owner = 0;
            NtfsVolume.NameVisitor add = (parent, name, folder) => v._names.Add(owner, parent, name, folder);
            void Take(int n, Span<byte> data)
            {
                if (data.IsEmpty || (data[0x16] & 1) == 0) return; // not in use
                owner = BitConverter.ToInt32(data[0x20..]) is > 0 and var file ? file : n; // an extension record's names are its file's
                if (owner >= NameIndex.FirstUserRecord) /* not NTFS' own files */ NtfsVolume.Names(data, add, null);
            }
            var (read, total) = MftScanner.VisitRecords(letter, 1 << 20, (n, data) => { if (n >= NameIndex.FirstUserRecord && MftScanner.ApplyFixups(data, 512)) Take(n, data); }, ct);
            for (var n = (int)Math.Max(read, NameIndex.FirstUserRecord); n < total; n++) // the last pieces of a very fragmented table
            {
                if (n % 1024 == 0) ct.ThrowIfCancellationRequested();
                Take(n, volume.RecordOf(n));
            }
            v.CatchUp(Timeout.Infinite, ct);
            if (v.Stale) throw new IOException("its change journal can't be read");
            return v;
        }
        catch { v.Dispose(); throw; }
    }

    /// <summary>
    /// Takes in what changed since the last time, for at most <paramref name="budgetMs"/> (the rest waits for the next call). Never throws for
    /// the disk: one that is gone or answers with an error becomes <see cref="Stale"/>.
    /// </summary>
    public void CatchUp(int budgetMs, CancellationToken ct = default)
    {
        if (!Followed || Stale || !Monitor.TryEnter(_following, budgetMs)) return; // another thread is at it: search what there is
        try
        {
            if (_disposed) return;
            var clock = Stopwatch.StartNew();
            using var volume = new NtfsVolume(Letter);
            if (volume.QueryJournal() is not { } j || j.Id != _journal || _next < j.First || _next > j.Next || volume.Serial() != _serial) { Stale = true; return; }
            while (_next < j.Next)
            {
                ct.ThrowIfCancellationRequested();
                _changed.Clear();
                if (volume.ReadJournal(_journal, _next, _buffer, _changed) is not { } next) { Stale = true; return; }
                foreach (var record in _changed)
                {
                    if (record < NameIndex.FirstUserRecord || volume.NamesOf(record) is not { } names) continue;
                    lock (_names) _names.Set(record, names);
                }
                if (next <= _next) break;
                _next = next;
                if (budgetMs != Timeout.Infinite && clock.ElapsedMilliseconds >= budgetMs) break;
            }
        }
        catch (Exception ex) when (ex is Win32Exception or OutOfMemoryException) { Stale = true; }
        finally { Monitor.Exit(_following); }
    }

    /// <summary>The first <paramref name="max"/> full paths whose name contains a text, and how many names do.</summary>
    public (List<string> Paths, int Total) Search(string text, int max)
    {
        lock (_names)
        {
            var found = new List<string>();
            if (_disposed) return (found, 0);
            var total = _names.Search(text);
            for (var slot = _names.Next(0); slot >= 0 && found.Count < max; slot = _names.Next(slot + 1))
                if (_names.PathOf(slot) is { } path) found.Add($"{Letter}:{path}");
            return (found, total);
        }
    }

    public void EndSearch() { lock (_names) if (!_disposed) _names.EndSearch(); }

    public (int Names, long Bytes) Size { get { lock (_names) return (_names.Count, _names.Bytes); } }
    internal NameIndex Names => _names;

    public void Dispose()
    {
        lock (_following)
            lock (_names)
            {
                _disposed = true;
                _names.Dispose();
            }
    }
}
