#pragma once
// KOS Tasks' logic without a window: reading Windows' process list out of its buffer, the CPU and GPU arithmetic, which process
// belongs to which app, and the list on screen (groups or a tree, sorting, searching, and an order that holds still under the mouse).
// KosTasks.exe links it; KosTasksCore.dll (build.cmd) exports the C functions at the end so the xUnit tests can call them.
#include <cstdint>
#include <map>
#include <set>
#include <string>
#include <utility>
#include <vector>

namespace KosTasks
{
    /// A process, for good: Windows gives a closed process's number to a new one, so the number alone is never enough.
    struct Key
    {
        uint32_t Pid = 0;
        int64_t Created = 0;
        auto operator<=>(const Key&) const = default;
    };

    /// Lets six things through that come within two seconds of each other, then none until two seconds pass: any program can make
    /// windows without end, and they don't get a reading each.
    class Burst
    {
    public:
        bool Allow(uint64_t milliseconds);
    private:
        uint64_t _last = 0;
        int _count = 0;
    };

    /// One engine of a graphics card (3D, copy, video...) and how much of it a process uses.
    struct EngineUse
    {
        uint64_t Engine;
        double Percent;
    };

    struct Process
    {
        Key Id;
        uint32_t Parent = 0;
        std::wstring Name;     // the file's name, from the process list
        std::wstring Path;     // empty when Windows gives none (System, Registry, Memory Compression)
        std::wstring Title;    // the program's own name for itself (its version information); shown for an app and for what is in none
        std::wstring Services; // the services a svchost runs, separated by ", "
        std::wstring User;     // empty when only an administrator may read it
        int64_t CpuTime = 0;   // user and kernel time so far, in 100 ns
        double Cpu = 0;        // percent of the whole processor
        uint64_t Memory = 0;   // the private working set
        std::vector<EngineUse> Gpu;
        uint64_t GpuMemory = 0;
        uint32_t Threads = 0, Handles = 0;
        bool Window = false;   // has a window of its own on the desktop
        bool Suspended = false;
        // the Details page's, from the same table
        uint32_t Session = 0, PageFaults = 0, HardFaults = 0, PeakThreads = 0;
        int Priority = 0; // its base
        uint64_t Cycles = 0, WorkingSet = 0, PeakWorkingSet = 0, Virtual = 0, Commit = 0, Paged = 0, Nonpaged = 0, Switches = 0; // Switches: its threads' context switches
        uint64_t Reads = 0, Writes = 0, Others = 0, ReadBytes = 0, WriteBytes = 0, OtherBytes = 0;
        uint64_t DiskBytes = 0;                          // read and written on the disks so far, when Windows says (Sample::HasDisk)
        double Disk = 0, Network = 0;                    // bytes a second since the last reading
        std::wstring Description, Company, Architecture; // from its file
    };

    /// Reads SYSTEM_PROCESS_INFORMATION records (x64). Every offset is checked against the buffer's size, and a name against the
    /// buffer's place in memory. The idle "process" (0) is left out. False when the records don't add up (what was read stays).
    /// full: the longer records an administrator gets, with what each process read from and wrote to the disks.
    bool ParseProcesses(const uint8_t* data, size_t size, std::vector<Process>& out, bool full = false);

    /// The names of the last two readings: what the network says is of the time between them, so a program in it may have closed before the second.
    class LastSeen
    {
    public:
        void Remember(const std::vector<Process>& processes);
        /// The ones that did something on the network (bytes a second, by number) and aren't among the processes any more.
        std::vector<Process> Left(const std::vector<Process>& processes, const std::map<uint32_t, double>& rates) const;
    private:
        std::map<uint32_t, Process> _last, _before; // by number
    };

    /// One of Windows' network events: who and how many bytes. False when it is about something else than bytes sent or received.
    bool ReadTraffic(uint8_t opcode, const uint8_t* data, size_t size, uint32_t& pid, uint32_t& bytes);

    /// The CPU use of each process between two reads, as a share of every logical processor together, and its bytes on the disks a second.
    class CpuMeter
    {
    public:
        /// elapsed: 100 ns units since the last call; since: that call's time of day, as a process's Created (0: not known). A process
        /// born after it used all its time in between; one that was there before but is seen for the first time gets 0.
        void Apply(std::vector<Process>& processes, int64_t elapsed, unsigned processors, int64_t since = 0);
    private:
        std::map<Key, std::pair<int64_t, uint64_t>> _times; // and the bytes
    };

    /// "pid_123_luid_0x0_0xABC_phys_0_eng_3_engtype_3D": Windows' names for a process on a graphics engine, or (no eng_) its memory.
    struct GpuInstance
    {
        uint32_t Pid = 0;
        uint32_t Adapter = 0; // the low half of the card's LUID (the high half is 0 until billions of devices came and went)
        uint64_t Engine = 0;  // unique across cards
        bool HasPid = false, HasEngine = false;
    };
    bool ParseGpuInstance(const wchar_t* name, GpuInstance& out);
    using GpuBytes = std::map<std::wstring, uint64_t>; // by the counter's instance
    /// The card's memory each process holds, by its number: "Local Usage", what Windows' Task Manager shows. "Dedicated Usage" can grow past
    /// the card's own memory (dwm.exe with 4.2 GB on a card with 0.3 GB in use), but it's the limit: on a card without memory of its own, local is the PC's.
    std::map<uint32_t, uint64_t> GpuMemoryByProcess(const GpuBytes& local, const GpuBytes& dedicated);
    /// The use of several processes together: what each engine adds up to, and of those the busiest (a card with its 3D engine at
    /// 60% and its video engine at 50% is 60% busy, not 110%). Never over 100.
    double BusiestEngine(const std::vector<const std::vector<EngineUse>*>& uses);

    /// A kernel path ("\Device\HarddiskVolume3\Windows\x.exe") as a drive's; devices: { "\Device\HarddiskVolume3", "C:" }. Another
    /// PC's comes back as "\\server\share\..."; one that fits nothing stays as it is.
    std::wstring DosPath(const std::wstring& path, const std::vector<std::pair<std::wstring, std::wstring>>& devices);
    /// Whether it is a full path on a drive letter: the only files whose icon and version are read.
    bool IsDrivePath(const std::wstring& path);

    enum class Column { Name, Pid, Cpu, Memory, Gpu, GpuMemory, Threads, Handles, User, Path, Status, Disk, Network, Count }; // kept in the settings by number: a new one goes last
    enum class Group { Apps, Background, Windows, Count };
    enum class View { Grouped, Tree };

    /// A character that isn't seen or that turns the text around it (a file named "gpj.exe" shown as "exe.jpg").
    bool Unshowable(wchar_t c);
    /// A name or path as it is shown: such a character becomes a visible mark.
    std::wstring Shown(std::wstring text);

    std::wstring FormatPercent(double percent);
    std::wstring FormatBytes(uint64_t bytes);
    /// Always in MB, with one decimal, as a task manager's columns are read down: "1,234.5 MB", or "1.234,5 MB" with a decimal comma.
    std::wstring FormatMegabytes(uint64_t bytes, bool comma);
    /// How strong a number's cell is, 0 (nothing) to 4: any use at all is a step up from none, and only a program that takes a good part of
    /// the PC stands out.
    int Heat(Column column, double value);

    /// Who used the most of the PC in one second, kept after they close: what a click on a chart shows.
    enum class Use { Cpu, Memory, Gpu, Disk, Network, Count };
    struct User { std::wstring Name, Path; int Processes = 0; double Value = 0; }; // a program: its processes together
    struct Moment
    {
        int64_t When = 0;                                // a FILETIME
        bool Known = false, Disk = false, Network = false; // there was a list; it had disks and network
        std::vector<User> Most[static_cast<size_t>(Use::Count)];
    };
    /// One more second, the oldest given up after so many. Windows' network events come a second late: a moment's network is the one before's (and stays its own until
    /// the next comes).
    void Keep(std::vector<Moment>& moments, Moment moment, size_t seconds);
    /// left: programs that closed since the last reading; they count for the network alone.
    Moment MomentOf(const std::vector<Process>& processes, int64_t when, size_t most, const std::vector<Process>& left = {});

    /// The memory modules as the board's firmware lists them (its SMBIOS table, type 17). Every length in it is checked.
    struct MemoryModules { int Slots = 0, Used = 0, Speed = 0; /* MT/s; 0: not given */ std::wstring Type, Form; /* "DDR4", "DIMM"; empty: not known */ };
    MemoryModules ParseMemoryModules(const uint8_t* table, size_t size);

    struct Row
    {
        bool IsGroup = false;
        Group Of = Group::Apps;
        size_t Node = 0;       // the process (not for a group)
        int Depth = 0;
        size_t Count = 0;      // a group's rows, or the processes of an app or a branch, itself included
        bool HasChildren = false, Open = false;
        bool Total = false;    // the numbers are the app's processes together (it is closed)
    };

    class ProcessList
    {
    public:
        struct Node : Process
        {
            Group Of = Group::Background;
            int ParentNode = -1; // who opened it, when that one still runs
            int App = -1;        // the app it belongs to (itself, for the app's own process)
            size_t Rank = 0;     // its place in the order of the last sort
            bool Ended = false;  // closed while the list held still
        };

        /// Windows' folder ("C:\Windows"): where Windows' own processes are, and the shell, which isn't an app until a folder is open.
        void SetWindowsFolder(const std::wstring& folder) { _windows = folder; }

        /// A new reading. frozen (the mouse is over the rows): only the numbers change. A process that closed stays where it is,
        /// marked Ended, and new ones only count in Waiting(), until the next reading that isn't frozen.
        void Update(std::vector<Process> processes, bool frozen);
        void SetSort(Column column, bool descending);
        void SetView(View view);
        /// Name, number, path or service, any case.
        void SetFilter(const std::wstring& text);
        /// Opens or closes a row that has children. The rows that stay keep their order.
        void Toggle(size_t row);
        /// Opens the three groups (their apps stay as they are).
        void OpenGroups();
        /// Opens or closes every row that has something in it; the groups themselves only ever open.
        void ExpandAll(bool open);
        /// Only the apps, one row each, whatever the view and the search are.
        void SetSimple(bool simple);

        const std::vector<Row>& Rows() const { return _rows; }
        const std::vector<Node>& Nodes() const { return _nodes; }
        size_t Waiting() const { return _waiting; }
        Column SortColumn() const { return _sort; }
        bool Descending() const { return _descending; }
        KosTasks::View CurrentView() const { return _view; }
        /// The row's number in a column that has one (percent, bytes, a count).
        double Value(const Row& row, Column column) const;
        /// The row's text in a column; empty for a group's columns that don't add up.
        std::wstring Text(const Row& row, Column column) const;
        /// The process's name on screen: its program's own name, or the file's for a piece of an app.
        const std::wstring& Label(const Node& node, size_t index) const;
        /// Where a process's row is; -1 when it isn't on screen.
        int RowOf(const Key& id) const;
        int RowOf(Group group) const;

    private:
        std::vector<size_t> Members(const Row& row) const;
        double Sum(const std::vector<size_t>& nodes, Column column) const;
        bool IsShell(const Process& p) const;
        bool IsShellPiece(const Process& p) const;
        bool IsWindowsPart(const Process& p) const;
        bool InWindows(const std::wstring& path) const;
        bool Matches(size_t node) const;
        void Relate();
        void Sort();
        void Build();
        void BuildBranch(size_t node, int depth);

        std::vector<Node> _nodes;
        std::vector<std::vector<size_t>> _children; // by ParentNode, or by App in the grouped view; in Rank order
        std::vector<char> _shown;                   // a search: the process or something under it matches
        std::vector<Row> _rows;
        std::wstring _windows = L"C:\\Windows", _filter;
        Column _sort = Column::Cpu;
        bool _descending = true;
        KosTasks::View _view = View::Grouped;
        bool _groupOpen[static_cast<size_t>(Group::Count)] = { true, false, false };
        std::set<Key> _openApps, _closedBranches;
        bool _simple = false;
        size_t _waiting = 0;
    };
}

#ifdef KOS_TASKS_EXPORTS // the tests' functions: KosTasksCore.dll only, never KosTasks.exe (shell\build.cmd)
extern "C"
{
    /// Lines "pid|parent|created|name|cpuTime|memory|threads|handles|suspended|session|base priority|working set|commit|context switches|bytes written". Returns the length; -1 when out is too small, -2 when the records don't add up.
    __declspec(dllexport) int KosTasksParse(const unsigned char* data, int size, wchar_t* out, int outLength);
    /// The same for an administrator's longer records: lines "pid|name|bytes on the disks|context switches|suspended".
    __declspec(dllexport) int KosTasksParseFull(const unsigned char* data, int size, wchar_t* out, int outLength);
    __declspec(dllexport) void* KosTasksNew(const wchar_t* windowsFolder);
    __declspec(dllexport) void KosTasksFree(void* list);
    /// One process a line: "pid|parent|created|name|path|title|services|window|cpuTime|memory|gpuMemory|engine:percent engine:percent", and "|1" after it when it is suspended.
    /// elapsed, processors and since go to the list's CpuMeter.
    __declspec(dllexport) void KosTasksUpdate(void* list, const wchar_t* processes, long long elapsed, int processors, int frozen, long long since);
    __declspec(dllexport) void KosTasksSort(void* list, int column, int descending);
    __declspec(dllexport) void KosTasksView(void* list, int view);
    __declspec(dllexport) void KosTasksFilter(void* list, const wchar_t* text);
    __declspec(dllexport) void KosTasksToggle(void* list, int row);
    /// what: 0 opens the groups, 1 opens everything, 2 closes everything but the groups.
    __declspec(dllexport) void KosTasksExpand(void* list, int what);
    __declspec(dllexport) int KosTasksMegabytes(long long bytes, int comma, wchar_t* out, int outLength);
    __declspec(dllexport) int KosTasksWaiting(void* list);
    /// One row a line: depth spaces, "+" closed, "-" open or nothing, the name, " (count)", " x" when ended, then "|cpu|memory|gpu|gpu memory".
    __declspec(dllexport) int KosTasksRows(void* list, wchar_t* out, int outLength);
    /// info: pid, adapter, engine's low and high half, has a pid, has an engine.
    __declspec(dllexport) int KosTasksGpuInstance(const wchar_t* name, unsigned* info);
    __declspec(dllexport) unsigned long long KosTasksGpuMemory(const wchar_t* local, const wchar_t* dedicated, unsigned pid); // "instance=bytes;..."
    /// devices: "device=drive" separated by "|".
    __declspec(dllexport) int KosTasksDosPath(const wchar_t* path, const wchar_t* devices, wchar_t* out, int outLength);
    __declspec(dllexport) int KosTasksIsDrivePath(const wchar_t* path);
    __declspec(dllexport) int KosTasksHeat(int column, double value);
    /// "slots|used|speed|type|form".
    __declspec(dllexport) int KosTasksMemoryModules(const unsigned char* table, int size, wchar_t* out, int outLength);
    __declspec(dllexport) void KosTasksSimple(void* list, int simple);
    /// What a Burst answers to these times, one after another: a "1" or a "0" each.
    __declspec(dllexport) int KosTasksBurst(const long long* times, int count, wchar_t* out, int outLength);
    /// Registers (remove 0) or unregisters (1): the shortcut in this folder. Returns 1 when it worked.
    __declspec(dllexport) int KosTasksRegister(const wchar_t* exe, const wchar_t* programs, int remove);
    /// "pid|bytes", or empty for an event that isn't traffic.
    __declspec(dllexport) int KosTasksTraffic(int opcode, const unsigned char* data, int size, wchar_t* out, int outLength);
    /// The bytes a second on the disks CpuMeter gives to the first process.
    __declspec(dllexport) int KosTasksDiskRate(void* list);
    /// Two readings and the one now (processes as in KosTasksUpdate), and "number:bytes a second" separated by spaces: "number path bytes", one a line, of the ones that left.
    __declspec(dllexport) int KosTasksLeft(const wchar_t* before, const wchar_t* last, const wchar_t* now, const wchar_t* rates, wchar_t* out, int outLength);
    /// Seconds one after another, each what one program did on the network (-1: the window was minimized; -2: Windows doesn't say); what is kept of each, the same way.
    __declspec(dllexport) int KosTasksKeep(const int* seconds, int count, int most, wchar_t* out, int outLength);
    /// "start|stop|restart|anti-cheat", each 1 or 0.
    __declspec(dllexport) int KosTasksServiceCan(int state, int start, int acceptsStop, const wchar_t* path, wchar_t* out, int outLength);
    /// Whether how it starts may be changed: path of its process ("" when stopped), file it is registered with.
    __declspec(dllexport) int KosTasksServiceCanSetStart(const wchar_t* path, const wchar_t* file);
    __declspec(dllexport) int KosTasksServiceMayStartAs(const wchar_t* name, unsigned start);
    __declspec(dllexport) unsigned KosTasksSetServiceStart(const wchar_t* name, unsigned start, int delayed);
    /// For a service that has start and delayed: 1 when asking for the other two writes the delay, 2 when it already is so.
    __declspec(dllexport) int KosTasksServiceStartAs(unsigned start, int delayed, unsigned asked, int askedDelayed);
    __declspec(dllexport) int KosTasksRegisteredProgram(const wchar_t* command, wchar_t* out, int outLength);
    /// The "-k" group of a svchost's command line (Services.h).
    __declspec(dllexport) int KosTasksGroupOf(const wchar_t* command, wchar_t* out, int outLength);
    /// The processes as in KosTasksUpdate, with "|disk bytes a second|network bytes a second" after the suspended mark; a line for each use: "name (processes) value, ...".
    __declspec(dllexport) int KosTasksMoment(const wchar_t* processes, const wchar_t* left, int most, wchar_t* out, int outLength);
    /// As --unregister gives the task manager back, under this key of HKEY_CURRENT_USER instead of HKEY_LOCAL_MACHINE.
    __declspec(dllexport) int KosTasksRestoreTaskManager(const wchar_t* root, const wchar_t* exe);
    /// Whether Windows started this in place of its Task Manager (Register.h).
    __declspec(dllexport) int KosTasksInPlace(const wchar_t* commandLine);
    /// What a command line asks (Register.h).
    __declspec(dllexport) int KosTasksVerb(const wchar_t* commandLine);
}
#endif
