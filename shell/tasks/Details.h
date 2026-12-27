#pragma once
// KOS Tasks' Details page without a window: one row a process, its columns, their changes between two readings, the order and the search.
#include <optional>
#include "TasksCore.h"

namespace KosTasks
{
    /// Kept in the settings by number: a new one goes last.
    enum class Field
    {
        Name, Pid, Status, User, Cpu, Memory, Description, Session, Parent, CpuTime, Cycles, WorkingSet, PeakWorkingSet, WorkingSetDelta, MemoryDelta, SharedMemory,
        Commit, Paged, Nonpaged, Virtual, PageFaults, PageFaultDelta, HardFaults, Priority, Handles, Threads, PeakThreads, Switches, SwitchDelta, Reads, Writes, Others,
        ReadBytes, WriteBytes, OtherBytes, ReadDelta, WriteDelta, Gpu, GpuMemory, Started, Architecture, Company, Services, Path, Disk, Network, Count
    };
    /// Whether a field is words, sorted as such and at the left of its column.
    bool IsWords(Field field);

    /// A whole number with its thousands apart: "1,234", or "1.234".
    std::wstring FormatWhole(int64_t value, bool comma);

    class DetailList
    {
    public:
        struct Item : Process
        {
            int64_t MemoryDelta = 0, WorkingSetDelta = 0, PageFaultDelta = 0, SwitchDelta = 0, ReadDelta = 0, WriteDelta = 0; // since the reading before
            bool Ended = false; // closed while the list held still
        };
        /// A new reading. frozen: as ProcessList::Update. early: a reading between two regular ones; the changes stay those of the last second.
        void Update(const std::vector<Process>& processes, bool frozen, bool early = false);
        void SetSort(Field field, bool descending);
        void SetFilter(const std::wstring& text);
        size_t Count() const { return _rows.size(); }
        const Item& At(size_t row) const { return _items[_rows[row]]; }
        int RowOf(const Key& id) const;
        const Item* Find(const Key& id) const;
        size_t Waiting() const { return _waiting; }
        size_t All() const { return _items.size(); }
        Field SortField() const { return _sort; }
        bool Descending() const { return _descending; }
        static double Value(const Item& item, Field field);
        /// A field's text without the window's words: a status, a priority and a time come as Value alone (empty here).
        static std::wstring Text(const Item& item, Field field, bool comma);
    private:
        void Build();
        std::vector<Item> _items;
        std::vector<size_t> _rows;
        std::map<Key, Process> _before; // the last regular reading
        std::wstring _filter;
        Field _sort = Field::Name;
        bool _descending = false;
        size_t _waiting = 0;
    };

    /// The process and everything it opened, itself first; a parent counts only when it is older than its child.
    std::vector<Key> Branch(const std::vector<Process>& processes, const Key& root);

    /// A logical processor as Windows describes it: how strong its core is (Class, higher is stronger), and which last-level cache it is on.
    struct LogicalCore { int Class = 0, Cache = 0; uint64_t L3 = 0; };
    /// What kind of core it is, where a processor has more than one kind or more than one cluster.
    struct CoreMark
    {
        enum class Kind { None, Performance, Efficient, LowPower, Ccd, Ccx } Is = Kind::None;
        int Number = 0;       // the CCD's, or the CCX's
        bool VCache = false;  // it is the CCD with the stacked cache
    };
    /// The same rules as KOS Governor's (Cpus.cs), so both call a core the same.
    std::vector<CoreMark> MarkCores(const std::vector<LogicalCore>& cores, bool amd);

    /// Why KOS Tasks leaves a process alone.
    enum class Leave { Nothing, Windows, AntiCheat, Game };
    /// name and path: of the process. gamesToo: the anti-cheat switch is on, so a game is only read.
    Leave WhyLeave(const Process& process, bool gamesToo);

    /// The program of a command line: a quoted path, or the shortest start of it that is a file ("C:\Program Files\A\a.exe -x"); a name alone
    /// is looked for in Windows' folders. exists: tells whether a path is a file. Empty: none.
    std::wstring ProgramOf(const std::wstring& command, const std::wstring& windows, bool (*exists)(const std::wstring&));
    /// Windows' own mark of a program that starts with it (StartupApproved, 12 bytes): an odd first byte is off. No bytes: on.
    bool StartsWithWindows(const std::vector<uint8_t>& mark);
}
