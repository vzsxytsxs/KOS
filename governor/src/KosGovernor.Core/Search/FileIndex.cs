using System.Runtime.InteropServices;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosGovernor.Core;

/// <summary>
/// The instant file search's index: the name of every file and folder of this PC's own NTFS drives, in the engine's memory. Names only:
/// no file's content is ever read, no index file is written (Windows may page this memory out like any other), nothing leaves the PC. Off unless HKCU\Software\TheKOS\Search → Instant is 1.
/// <list type="bullet">
/// <item>One thread reads each drive's table once, some seconds after the engine starts, with Windows' background priority (processor and
/// disk), then sleeps. Changes come from each drive's change journal: at every search, and once a minute so the journal never gets far ahead.</item>
/// <item>In gamemode it does nothing by itself: no drive is read, and the changes wait in the journal until gamemode ends or something is searched.</item>
/// <item>Turned off, the thread ends and all of its memory goes back at once.</item>
/// </list>
/// It knows the names of every user's files, so <see cref="Search"/> asks its caller about each path before it counts as a result, and never says how
/// many names matched: that number alone would tell one user, letter by letter, what another one's files are called. How long the answer takes still
/// depends on what was left out, and a search reads the disk: whoever lets others ask must serve only the engine's own user, and not wait on the engine's loop.
/// </summary>
internal sealed class FileIndex : IDisposable
{
    const string KeyPath = @"Software\TheKOS\Search", ValueName = "Instant";
    static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(15), Interval = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan RetryWait = TimeSpan.FromMinutes(10);
    /// <summary>What the drives may take when one is read: about twenty million names. One that doesn't fit isn't indexed. Later changes may take a drive up to what was left when it was read.</summary>
    const long MaxBytes = 1L << 30;
    /// <summary>A drive with no change journal is read again this often.</summary>
    internal static readonly TimeSpan Reread = TimeSpan.FromMinutes(30);
    /// <summary>What a search may spend on each drive's changes; more than that waits for the thread.</summary>
    const int SearchBudgetMs = 15;

    readonly Func<bool> _gamemode;
    readonly Func<IEnumerable<char>> _drives;
    readonly object _lock = new(); // the fields below; never held while a disk is read
    readonly Dictionary<char, IndexedVolume> _volumes = new();
    CancellationTokenSource? _running;
    Thread? _thread;
    AutoResetEvent _wake = new(false);
    bool _reading;

    public FileIndex(Func<bool> gamemode, Func<IEnumerable<char>>? drives = null) => (_gamemode, _drives) = (gamemode, drives ?? FixedNtfs);

    /// <summary>The user turned it on: only the DWORD 1.</summary>
    internal static bool Wanted(string keyPath = KeyPath)
    {
        try { using var key = Registry.CurrentUser.OpenSubKey(keyPath); return key?.GetValue(ValueName) is 1; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    /// <summary>Every engine tick: follows the switch.</summary>
    public void Sync(bool? wanted = null, TimeSpan? firstWait = null)
    {
        var on = wanted ?? Wanted();
        lock (_lock)
        {
            if (on == _running is not null) return;
            if (!on) { Stop(); return; }
            var stop = _running = new CancellationTokenSource();
            var wake = _wake = new AutoResetEvent(false);
            _thread = new Thread(() => Run(stop.Token, wake, firstWait ?? FirstWait)) { IsBackground = true, Name = "KOS file index" };
            _thread.Start();
        }
    }

    /// <summary>Gamemode changed: what waited for its end is done now.</summary>
    public void Poke() { lock (_lock) _wake.Set(); }

    void Run(CancellationToken stop, AutoResetEvent wake, TimeSpan wait)
    {
        var handles = new[] { stop.WaitHandle, wake };
        var failed = new Dictionary<char, long>(); // when a drive couldn't be read: not tried again at once
        try
        {
            if (stop.WaitHandle.WaitOne(wait)) return;
            do
            {
                using (TaskMeter.Measure(EngineTask.Search)) Update(failed, stop);
            } while (WaitHandle.WaitAny(handles, Interval) != 0);
        }
        catch (OperationCanceledException) { } // turned off while a drive was read
        catch (Exception ex) { Log.Error("The file index stopped", ex); }
    }

    /// <summary>One round of the thread: drives that came, went or lost their journal, then everyone's changes.</summary>
    void Update(Dictionary<char, long> failed, CancellationToken stop)
    {
        if (_gamemode()) return;
        var drives = _drives().ToHashSet();
        List<IndexedVolume> held;
        lock (_lock) held = _volumes.Values.ToList();
        foreach (var v in held)
        {
            if (!drives.Contains(v.Letter)) { Replace(v.Letter, null, stop); failed.Remove(v.Letter); continue; }
            v.CatchUp(Timeout.Infinite, stop);
            if (v.Lost)
            {
                if (Environment.TickCount64 - v.ReadAt < RetryWait.TotalMilliseconds) failed[v.Letter] = Environment.TickCount64; // reads well, then fails: not in full every minute
                Replace(v.Letter, null, stop);
            }
            else v.EndSearch();
        }
        foreach (var letter in drives.Order())
        {
            IndexedVolume? now;
            lock (_lock) now = _volumes.GetValueOrDefault(letter);
            if (!Due(now, Environment.TickCount64)) continue;
            if (failed.TryGetValue(letter, out var at) && Environment.TickCount64 - at < RetryWait.TotalMilliseconds) continue;
            if (_gamemode()) return; // it began while another drive was read
            Read(letter, failed, stop);
        }
    }

    /// <summary>A drive to read. Not twice within <see cref="RetryWait"/>, even with a journal that goes round every minute.</summary>
    internal static bool Due(IndexedVolume? v, long now) => v is null || v.Stale && now - v.ReadAt >= RetryWait.TotalMilliseconds || !v.Followed && now - v.ReadAt >= Reread.TotalMilliseconds;

    void Read(char letter, Dictionary<char, long> failed, CancellationToken stop)
    {
        // THREAD_MODE_BACKGROUND_BEGIN: the lowest processor and disk priority, so a login or a program starting never waits for it.
        var background = SetThreadPriority(GetCurrentThread(), 0x00010000);
        _reading = true;
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long others;
            lock (_lock) others = _volumes.Values.Where(x => x.Letter != letter).Sum(x => x.Size.Bytes);
            var v = IndexedVolume.Read(letter, stop, MaxBytes - others);
            Replace(letter, v, stop);
            failed.Remove(letter);
            Log.Info($"File index: {letter}: {v.Size.Names:N0} names in {clock.ElapsedMilliseconds:N0} ms, {v.Size.Bytes / 1048576} MB{(v.Followed ? "" : "; it keeps no change journal, so it is read again every half hour")}.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException) // whatever a broken disk says ends with this drive
        {
            if (!failed.ContainsKey(letter)) Log.Warn($"File index: {letter}: can't be read, its files aren't found: {ex.Message}");
            failed[letter] = Environment.TickCount64;
        }
        finally
        {
            _reading = false;
            if (background) SetThreadPriority(GetCurrentThread(), 0x00020000 /* THREAD_MODE_BACKGROUND_END */);
        }
    }

    /// <summary>Puts a drive's new names in the place of the old ones (null: the drive is gone).</summary>
    void Replace(char letter, IndexedVolume? now, CancellationToken stop)
    {
        IndexedVolume? old;
        lock (_lock)
        {
            if (stop.IsCancellationRequested) { now?.Dispose(); stop.ThrowIfCancellationRequested(); }
            _volumes.Remove(letter, out old);
            if (now is not null) _volumes[letter] = now;
        }
        old?.Dispose();
    }

    /// <summary>On, but some drive isn't read yet: a search may miss files.</summary>
    public bool Reading => _reading;

    /// <summary>
    /// The first <paramref name="max"/> paths of each drive whose name contains a text, with the changes up to now.
    /// <paramref name="visible"/> says whether the user who asks may see a path; when in doubt, no.
    /// </summary>
    public List<string> Search(string text, int max, Func<string, bool> visible)
    {
        List<IndexedVolume> volumes;
        lock (_lock) volumes = _volumes.Values.OrderBy(v => v.Letter).ToList();
        var paths = new List<string>();
        foreach (var v in volumes)
        {
            v.CatchUp(SearchBudgetMs);
            paths.AddRange(v.Search(text, max, visible));
        }
        return paths;
    }

    /// <summary>The status window's line: null when it is off.</summary>
    public string? State
    {
        get
        {
            lock (_lock)
                return _running is null ? null : _reading || _volumes.Count == 0 ? Txt.EngStSearchReading : Txt.EngStSearchNames(_volumes.Values.Sum(v => v.Size.Names));
        }
    }

    /// <summary>This PC's own drives with a letter and NTFS (no USB sticks, no network, no other file system).</summary>
    internal static IEnumerable<char> FixedNtfs()
    {
        foreach (var d in DriveInfo.GetDrives())
        {
            bool ntfs;
            try { ntfs = Indexed(d.DriveType, () => d.DriveFormat); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; } // locked by BitLocker, or it went away just now
            if (ntfs) yield return d.Name[0];
        }
    }

    internal static bool Indexed(DriveType type, Func<string> format) => type == DriveType.Fixed && format() == "NTFS";

    /// <summary>With <see cref="_lock"/> held. Each drive is let go on a thread of its own: one that doesn't answer may hold its last request for a while, and the engine's loop calls this.</summary>
    void Stop()
    {
        _running?.Cancel();
        _running = null;
        var volumes = _volumes.Values.ToList();
        _volumes.Clear();
        foreach (var v in volumes) ThreadPool.QueueUserWorkItem(_ => v.Dispose());
    }

    public void Dispose() { lock (_lock) Stop(); }

    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetThreadPriority(IntPtr thread, int priority);
}
