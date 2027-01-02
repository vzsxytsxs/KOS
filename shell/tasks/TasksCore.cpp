// KOS Tasks' logic without a window (TasksCore.h says what is here).
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <algorithm>
#include <cstring>
#include <cwchar>
#include <iterator>
#include <numeric>
#include "Services.h"
#include "TasksCore.h"

namespace
{
    using namespace KosTasks;

    template <typename T> T At(const uint8_t* p, size_t offset)
    {
        T value;
        memcpy(&value, p + offset, sizeof value);
        return value;
    }

    bool SameText(const std::wstring& a, const std::wstring& b)
    {
        return CompareStringOrdinal(a.c_str(), static_cast<int>(a.size()), b.c_str(), static_cast<int>(b.size()), TRUE) == CSTR_EQUAL;
    }

    /// Whether a path is inside a folder (given without its last backslash), any case.
    bool Inside(const std::wstring& path, const std::wstring& folder)
    {
        return !folder.empty() && path.size() > folder.size() && path[folder.size()] == L'\\' && SameText(path.substr(0, folder.size()), folder);
    }

    size_t Find(const std::wstring& text, const std::wstring& part)
    {
        const int at = part.empty() ? 0 : FindStringOrdinal(FIND_FROMSTART, text.c_str(), static_cast<int>(text.size()), part.c_str(), static_cast<int>(part.size()), TRUE);
        return at < 0 ? std::wstring::npos : static_cast<size_t>(at);
    }

    /// Where Steam puts games: a game there is not a piece of Steam, though its folder is inside Steam's.
    const wchar_t* const SteamGames = L"\\steamapps\\common\\";

    /// Whether one program is a piece of another (a helper in its folder or under it), so its window is the other's.
    bool PieceOf(const std::wstring& path, const std::wstring& owner)
    {
        const size_t slash = owner.find_last_of(L'\\');
        if (path.empty() || slash == std::wstring::npos || !Inside(path, owner.substr(0, slash))) return false;
        return Find(path, SteamGames) == std::wstring::npos || Find(owner, SteamGames) != std::wstring::npos;
    }
}

namespace KosTasks
{
    // ---------- Windows' list ----------

    bool ReadTraffic(uint8_t opcode, const uint8_t* data, size_t size, uint32_t& pid, uint32_t& bytes)
    {
        // sent and received: TCP (10, 11) and UDP (42, 43: games, QUIC), the same number for both IPs
        if ((opcode != 10 && opcode != 11 && opcode != 42 && opcode != 43) || !data || size < 8) return false;
        pid = At<uint32_t>(data, 0);
        bytes = At<uint32_t>(data, 4);
        return true;
    }

    bool ParseProcesses(const uint8_t* data, size_t size, std::vector<Process>& out, bool full)
    {
        // SYSTEM_PROCESS_INFORMATION (256 bytes) and SYSTEM_THREAD_INFORMATION (80 bytes) on x64, as KOS Governor's Snapshot.cs reads them
        constexpr size_t Next = 0, ThreadCount = 4, PrivateSet = 8, Created = 32, User = 40, Kernel = 48, NameLength = 56, NamePointer = 64, Pid = 80, Parent = 88, HandleCount = 96, Header = 256;
        // full: SYSTEM_EXTENDED_THREAD_INFORMATION (136 bytes, the same start), then SYSTEM_PROCESS_INFORMATION_EXTENSION, which begins with the bytes read and written
        constexpr size_t ThreadState = 68, ThreadWait = 72;
        const size_t ThreadSize = full ? 136 : 80;
        const uint64_t base = reinterpret_cast<uint64_t>(data);
        for (size_t at = 0;;)
        {
            if (size < Header || at > size - Header) return false;
            const uint8_t* p = data + at;
            const uint32_t next = At<uint32_t>(p, Next), threads = At<uint32_t>(p, ThreadCount);
            if (threads > (size - at - Header) / ThreadSize) return false;
            const auto pid = static_cast<uint32_t>(At<uint64_t>(p, Pid));
            if (pid != 0)
            {
                Process process;
                process.Id = { pid, At<int64_t>(p, Created) };
                process.Parent = static_cast<uint32_t>(At<uint64_t>(p, Parent));
                const size_t length = At<uint16_t>(p, NameLength);
                const uint64_t name = At<uint64_t>(p, NamePointer);
                if (length > 0 && name >= base && length <= size && name - base <= size - length)
                {
                    process.Name.resize(length / sizeof(wchar_t));
                    memcpy(process.Name.data(), data + (name - base), process.Name.size() * sizeof(wchar_t));
                }
                if (full) process.Name.erase(0, process.Name.rfind(L'\\') + 1); // the whole path comes there
                process.Name = Shown(std::move(process.Name));
                process.CpuTime = At<int64_t>(p, User) + At<int64_t>(p, Kernel);
                process.Memory = At<uint64_t>(p, PrivateSet);
                process.Threads = threads;
                process.Handles = At<uint32_t>(p, HandleCount);
                process.HardFaults = At<uint32_t>(p, 16); process.PeakThreads = At<uint32_t>(p, 20); process.Cycles = At<uint64_t>(p, 24);
                process.Priority = At<int32_t>(p, 72); process.Session = At<uint32_t>(p, 100); process.Virtual = At<uint64_t>(p, 120); process.PageFaults = At<uint32_t>(p, 128);
                process.PeakWorkingSet = At<uint64_t>(p, 136); process.WorkingSet = At<uint64_t>(p, 144); process.Paged = At<uint64_t>(p, 160); process.Nonpaged = At<uint64_t>(p, 176); process.Commit = At<uint64_t>(p, 184);
                process.Reads = At<uint64_t>(p, 208); process.Writes = At<uint64_t>(p, 216); process.Others = At<uint64_t>(p, 224); process.ReadBytes = At<uint64_t>(p, 232); process.WriteBytes = At<uint64_t>(p, 240); process.OtherBytes = At<uint64_t>(p, 248);
                if (const size_t after = at + Header + threads * ThreadSize; full && size - after >= 16) process.DiskBytes = At<uint64_t>(data, after) + At<uint64_t>(data, after + 8);
                for (uint32_t t = 0; t < threads; t++) process.Switches += At<uint32_t>(p, Header + t * ThreadSize + 64);
                process.Suspended = threads > 0;
                for (uint32_t t = 0; t < threads && process.Suspended; t++) // waiting (5) because it was suspended (5): every thread
                    process.Suspended = At<uint32_t>(p, Header + t * ThreadSize + ThreadState) == 5 && At<uint32_t>(p, Header + t * ThreadSize + ThreadWait) == 5;
                out.push_back(std::move(process));
            }
            if (next == 0) return true;
            if (next < Header || next > size - at) return false;
            at += next;
        }
    }

    bool Burst::Allow(uint64_t milliseconds)
    {
        if (milliseconds - _last > 2000) _count = 0;
        if (_count == 6) return false;
        _count++;
        _last = milliseconds;
        return true;
    }

    void CpuMeter::Apply(std::vector<Process>& processes, int64_t elapsed, unsigned processors, int64_t since)
    {
        std::map<Key, std::pair<int64_t, uint64_t>> now;
        for (Process& p : processes)
        {
            const auto before = _times.find(p.Id);
            const bool born = before == _times.end() && since > 0 && p.Id.Created >= since;
            p.Cpu = (before == _times.end() && !born) || elapsed <= 0 ? 0
                  : std::clamp(100.0 * static_cast<double>(p.CpuTime - (born ? 0 : before->second.first)) / (static_cast<double>(elapsed) * (std::max)(1u, processors)), 0.0, 100.0);
            const uint64_t disk = born ? 0 : before == _times.end() ? p.DiskBytes : before->second.second;
            p.Disk = elapsed > 0 && p.DiskBytes > disk ? static_cast<double>(p.DiskBytes - disk) * 1e7 / static_cast<double>(elapsed) : 0;
            now.emplace(p.Id, std::pair{ p.CpuTime, p.DiskBytes });
        }
        _times = std::move(now);
    }

    // ---------- the graphics card ----------

    bool ParseGpuInstance(const wchar_t* name, GpuInstance& out)
    {
        out = {};
        if (!name) return false;
        if (wcsncmp(name, L"pid_", 4) == 0) { out.Pid = wcstoul(name + 4, nullptr, 10); out.HasPid = true; }
        const wchar_t* luid = wcsstr(name, L"luid_0x");
        const wchar_t* low = luid ? wcsstr(luid + 7, L"_0x") : nullptr;
        const wchar_t* phys = low ? wcsstr(low, L"_phys_") : nullptr;
        if (!phys) return false;
        out.Adapter = wcstoul(low + 3, nullptr, 16);
        out.Engine = static_cast<uint64_t>(out.Adapter) << 32 | (wcstoul(phys + 6, nullptr, 10) & 0xFFFF) << 16;
        if (const wchar_t* engine = wcsstr(phys, L"_eng_")) { out.Engine |= wcstoul(engine + 5, nullptr, 10) & 0xFFFF; out.HasEngine = true; }
        return true;
    }

    std::map<uint32_t, uint64_t> GpuMemoryByProcess(const GpuBytes& local, const GpuBytes& dedicated)
    {
        std::map<uint32_t, uint64_t> out;
        GpuInstance g;
        for (const auto& [name, bytes] : local)
        {
            if (!ParseGpuInstance(name.c_str(), g) || !g.HasPid) continue;
            const auto limit = dedicated.find(name);
            out[g.Pid] += limit == dedicated.end() ? bytes : (std::min)(bytes, limit->second);
        }
        return out;
    }

    double BusiestEngine(const std::vector<const std::vector<EngineUse>*>& uses)
    {
        std::map<uint64_t, double> engines;
        double most = 0;
        for (const auto* use : uses)
            for (const EngineUse& e : *use) most = (std::max)(most, engines[e.Engine] += e.Percent);
        return (std::min)(most, 100.0);
    }

    // ---------- paths ----------

    std::wstring DosPath(const std::wstring& path, const std::vector<std::pair<std::wstring, std::wstring>>& devices)
    {
        for (const auto& [device, drive] : devices)
            if (Inside(path, device)) return drive + path.substr(device.size());
        const std::wstring network = L"\\Device\\Mup";
        return Inside(path, network) ? L"\\" + path.substr(network.size()) : path;
    }

    bool IsDrivePath(const std::wstring& path)
    {
        return path.size() > 3 && ((path[0] >= L'A' && path[0] <= L'Z') || (path[0] >= L'a' && path[0] <= L'z')) && path[1] == L':' && path[2] == L'\\';
    }

    bool Unshowable(wchar_t c) { return c < 32 || (c >= 127 && c < 0xA0) || c == 0xAD || c == 0x61C || (c >= 0x200B && c <= 0x200F) || (c >= 0x202A && c <= 0x202E) || (c >= 0x2060 && c <= 0x206F) || c == 0xFEFF; }

    std::wstring Shown(std::wstring text)
    {
        std::replace_if(text.begin(), text.end(), Unshowable, L'\uFFFD');
        return text;
    }

    // ---------- numbers as text ----------

    std::wstring FormatPercent(double percent)
    {
        if (percent < 0.05) return L"0%";
        wchar_t text[32];
        swprintf_s(text, L"%.1f%%", percent);
        return text;
    }

    std::wstring FormatBytes(uint64_t bytes)
    {
        const double mb = static_cast<double>(bytes) / (1024 * 1024);
        wchar_t text[32];
        if (mb >= 1000) swprintf_s(text, L"%.1f GB", mb / 1024);
        else swprintf_s(text, mb >= 0.05 && mb < 10 ? L"%.1f MB" : L"%.0f MB", mb);
        return text;
    }

    std::wstring FormatMegabytes(uint64_t bytes, bool comma)
    {
        wchar_t text[40];
        swprintf_s(text, L"%.1f", static_cast<double>(bytes) / (1024 * 1024));
        std::wstring number = text;
        const size_t point = number.find(L'.');
        if (comma) number[point] = L',';
        for (size_t at = point; at > 3; at -= 3) number.insert(at - 3, 1, comma ? L'.' : L',');
        return number + L" MB";
    }

    int Heat(Column column, double value)
    {
        static const double percent[] = { 0.05, 15, 19, 50 }, memory[] = { 0, 1000, 3000, 6000 }, video[] = { 0.05, 500, 2000, 4000 }, disk[] = { 0.05, 5, 20, 80 }, network[] = { 0.0125, 1, 4, 12 }; // bytes in MB
        const double* steps = column == Column::Cpu || column == Column::Gpu ? percent : column == Column::Memory ? memory : column == Column::GpuMemory ? video : column == Column::Disk ? disk : column == Column::Network ? network : nullptr;
        if (!steps) return 0;
        if (steps != percent) value /= 1024 * 1024;
        return static_cast<int>(std::count_if(steps, steps + 4, [value](double step) { return value >= step; }));
    }

    MemoryModules ParseMemoryModules(const uint8_t* table, size_t size)
    {
        MemoryModules found;
        for (size_t at = 0; at + 4 <= size;)
        {
            const uint8_t* s = table + at;
            const size_t length = s[1];
            if (length < 4 || at + length > size) break;
            const auto word = [&](size_t offset) { return offset + 2 <= length ? s[offset] | s[offset + 1] << 8 : 0; };
            if (s[0] == 17)
            {
                found.Slots++;
                if (word(0x0C)) // its size; 0: an empty slot
                {
                    found.Used++;
                    const int set = word(0x20), speed = set ? set : word(0x15); // what it runs at, or what it can
                    if (speed != 0xFFFF) found.Speed = (std::max)(found.Speed, speed);
                    const int form = length > 0x0E ? s[0x0E] : 0, type = length > 0x12 ? s[0x12] : 0;
                    found.Form = form == 0x09 ? L"DIMM" : form == 0x0D ? L"SODIMM" : form == 0x0B ? L"Row of chips" : found.Form;
                    found.Type = type == 0x18 ? L"DDR3" : type == 0x1A ? L"DDR4" : type == 0x1E ? L"LPDDR4" : type == 0x22 ? L"DDR5" : type == 0x23 ? L"LPDDR5" : found.Type;
                }
            }
            if (s[0] == 127) break; // the end of the table
            // its texts follow it, and two zeros end them
            at += length;
            while (at + 1 < size && (table[at] || table[at + 1])) at++;
            at += 2;
        }
        return found;
    }

    // ---------- who used the most ----------

    Moment MomentOf(const std::vector<Process>& processes, int64_t when, size_t most, const std::vector<Process>& left)
    {
        Moment moment;
        moment.When = when;
        moment.Known = true;
        std::map<std::wstring, std::vector<const Process*>> programs; // by path, or the name when there is none
        for (const Process& p : processes) programs[p.Path.empty() ? p.Name : p.Path].push_back(&p);
        for (int use = 0; use < static_cast<int>(Use::Count); use++)
        {
            std::vector<User>& list = moment.Most[use];
            for (const auto& [program, own] : programs)
            {
                User user{ own.front()->Name, own.front()->Path, static_cast<int>(own.size()) };
                std::vector<const std::vector<EngineUse>*> engines;
                for (const Process* p : own)
                {
                    engines.push_back(&p->Gpu);
                    user.Value += static_cast<Use>(use) == Use::Cpu ? p->Cpu : static_cast<Use>(use) == Use::Memory ? static_cast<double>(p->Memory) : static_cast<Use>(use) == Use::Disk ? p->Disk : static_cast<Use>(use) == Use::Network ? p->Network : 0;
                }
                if (static_cast<Use>(use) == Use::Gpu) user.Value = BusiestEngine(engines);
                if (user.Value > 0) list.push_back(std::move(user));
            }
            std::stable_sort(list.begin(), list.end(), [](const User& a, const User& b) { return a.Value > b.Value; });
            if (list.size() > most) list.resize(most);
        }
        if (!left.empty())
        {
            std::vector<Process> all = processes;
            all.insert(all.end(), left.begin(), left.end());
            constexpr size_t network = static_cast<size_t>(Use::Network);
            moment.Most[network] = MomentOf(all, when, most).Most[network];
        }
        return moment;
    }

    void LastSeen::Remember(const std::vector<Process>& processes)
    {
        _before = std::move(_last);
        _last.clear();
        for (const Process& p : processes)
        {
            Process& kept = _last[p.Id.Pid];
            kept.Id = p.Id; kept.Name = p.Name; kept.Path = p.Path;
        }
    }

    std::vector<Process> LastSeen::Left(const std::vector<Process>& processes, const std::map<uint32_t, double>& rates) const
    {
        std::set<uint32_t> here;
        for (const Process& p : processes) here.insert(p.Id.Pid);
        std::vector<Process> left;
        for (const auto& [pid, rate] : rates)
        {
            if (here.contains(pid)) continue;
            for (const auto* names : { &_last, &_before })
                if (const auto known = names->find(pid); known != names->end()) { left.push_back(known->second); left.back().Network = rate; break; }
        }
        return left;
    }

    void Keep(std::vector<Moment>& moments, Moment moment, size_t seconds)
    {
        if (moment.Network && !moments.empty())
        {
            moments.back().Network = true;
            moments.back().Most[static_cast<size_t>(Use::Network)] = moment.Most[static_cast<size_t>(Use::Network)];
        }
        moments.push_back(std::move(moment));
        if (moments.size() > seconds) moments.erase(moments.begin());
    }

    // ---------- the list ----------

    /// What runs from Windows' folder is Windows' own, except from the parts of it any user can write to.
    bool ProcessList::InWindows(const std::wstring& path) const
    {
        if (!Inside(path, _windows)) return false;
        for (const wchar_t* open : { L"\\Temp", L"\\Tasks", L"\\Tracing", L"\\Registration\\CRMLog", L"\\System32\\Tasks", L"\\SysWOW64\\Tasks", L"\\System32\\FxsTmp", L"\\SysWOW64\\FxsTmp",
                                     L"\\System32\\Com\\dmp", L"\\SysWOW64\\Com\\dmp", L"\\System32\\Microsoft\\Crypto\\RSA\\MachineKeys", L"\\System32\\Microsoft\\Crypto\\DSS\\MachineKeys", L"\\debug\\WIA", L"\\System32\\spool\\PRINTERS",
                                     L"\\System32\\spool\\SERVERS", L"\\System32\\spool\\drivers\\color" })
            if (Inside(path, _windows + open)) return false;
        return true;
    }
    bool ProcessList::IsShell(const Process& p) const { return SameText(p.Path, _windows + L"\\explorer.exe"); }

    /// The parts of Windows a task manager calls Windows' own: what the PC stops without, and what makes the desktop. The rest of what
    /// comes in Windows' folder (a driver's service, conhost, a COM server) is a background process as any other program's.
    bool ProcessList::IsWindowsPart(const Process& p) const
    {
        if (p.Path.find(L'\\') == std::wstring::npos || IsShell(p)) return true; // no file at all (System), or a name instead of one (Registry): the kernel's own
        for (const wchar_t* name : { L"smss", L"csrss", L"wininit", L"winlogon", L"services", L"lsass", L"lsaiso", L"svchost", L"dwm", L"sihost" })
            if (SameText(p.Path, _windows + L"\\System32\\" + name + L".exe")) return true;
        return false;
    }

    /// The desktop's own pieces have windows (the start menu, the quick settings) and are nobody's apps.
    bool ProcessList::IsShellPiece(const Process& p) const
    {
        if (!InWindows(p.Path)) return false;
        for (const wchar_t* name : { L"sihost", L"ShellHost", L"ShellExperienceHost", L"StartMenuExperienceHost", L"SearchHost", L"SearchApp", L"TextInputHost", L"LockApp", L"ApplicationFrameHost" })
            if (SameText(p.Name, std::wstring(name) + L".exe")) return true;
        return false;
    }

    void ProcessList::Update(std::vector<Process> processes, bool frozen)
    {
        if (frozen && !_nodes.empty())
        {
            std::map<Key, Process*> now;
            for (Process& p : processes) now.emplace(p.Id, &p);
            for (Node& node : _nodes)
            {
                const auto found = now.find(node.Id);
                if (found == now.end())
                {
                    node.Ended = true;
                    node.Cpu = node.Disk = node.Network = 0; node.Memory = node.GpuMemory = 0; node.Threads = node.Handles = 0;
                    node.Gpu.clear();
                    continue;
                }
                Process& p = *found->second;
                node.Disk = p.Disk; node.Network = p.Network;
                node.Cpu = p.Cpu; node.CpuTime = p.CpuTime; node.Memory = p.Memory; node.GpuMemory = p.GpuMemory; node.Threads = p.Threads; node.Handles = p.Handles; node.Suspended = p.Suspended;
                node.Gpu = std::move(p.Gpu);
                now.erase(found);
            }
            _waiting = now.size();
            return;
        }
        _waiting = 0;
        _nodes.clear();
        _nodes.reserve(processes.size());
        std::set<Key> alive;
        for (Process& p : processes)
        {
            alive.insert(p.Id);
            static_cast<Process&>(_nodes.emplace_back()) = std::move(p);
        }
        std::erase_if(_openApps, [&](const Key& k) { return !alive.contains(k); });
        std::erase_if(_closedBranches, [&](const Key& k) { return !alive.contains(k); });
        Relate();
        Sort();
        Build();
    }

    /// Who opened whom, and which app and group each process belongs to.
    void ProcessList::Relate()
    {
        std::map<uint32_t, int> byPid;
        for (size_t i = 0; i < _nodes.size(); i++) byPid[_nodes[i].Id.Pid] = static_cast<int>(i);
        for (Node& node : _nodes)
        {
            const auto found = byPid.find(node.Parent);
            if (found == byPid.end() || node.Id.Pid == 4) continue;
            // A parent that closed may have left its number to a newer process: whoever opened this one is older than it. (System, 4,
            // is always itself.) The strict order also means that no process is ever its own ancestor.
            const Key& parent = _nodes[found->second].Id;
            if (parent.Pid == 4 || parent.Created < node.Id.Created || (parent.Created == node.Id.Created && parent.Pid < node.Id.Pid)) node.ParentNode = found->second;
        }

        // An app is a process with a window. When the window belongs to a helper of a bigger program (its file is in that program's
        // folder), the app is the bigger program. The shell opens nearly everything, so it is nobody's app.
        std::vector<int> climbs(_nodes.size(), -1);
        for (size_t i = 0; i < _nodes.size(); i++)
        {
            if (!_nodes[i].Window || IsShellPiece(_nodes[i])) continue;
            int top = static_cast<int>(i);
            for (int p = _nodes[i].ParentNode; p >= 0 && !IsShell(_nodes[p]) && !InWindows(_nodes[p].Path) && PieceOf(_nodes[i].Path, _nodes[p].Path); p = _nodes[p].ParentNode) top = p;
            climbs[i] = top;
            if (climbs[top] < 0) climbs[top] = top;
        }
        const auto top = [&](int i) { while (climbs[i] != i) i = climbs[i]; return i; };
        for (size_t i = 0; i < _nodes.size(); i++)
        {
            Node& node = _nodes[i];
            for (int p = static_cast<int>(i); p >= 0 && !IsShell(_nodes[p]); p = _nodes[p].ParentNode) // the shell itself isn't one either
                if (climbs[p] >= 0) { node.App = top(p); break; }
            if (node.Window && IsShell(node)) node.App = static_cast<int>(i); // File Explorer with a folder open is an app, alone
            node.Of = node.App >= 0 ? Group::Apps : IsWindowsPart(node) ? Group::Windows : Group::Background;
        }
    }

    double ProcessList::Sum(const std::vector<size_t>& nodes, Column column) const
    {
        if (column == Column::Gpu)
        {
            std::vector<const std::vector<EngineUse>*> uses;
            for (const size_t i : nodes) if (!_nodes[i].Gpu.empty()) uses.push_back(&_nodes[i].Gpu);
            return BusiestEngine(uses);
        }
        double sum = 0;
        for (const size_t i : nodes)
        {
            const Node& n = _nodes[i];
            sum += column == Column::Cpu ? n.Cpu : column == Column::Memory ? static_cast<double>(n.Memory) : column == Column::GpuMemory ? static_cast<double>(n.GpuMemory)
                 : column == Column::Threads ? n.Threads : column == Column::Handles ? n.Handles : column == Column::Pid ? n.Id.Pid : column == Column::Status ? n.Suspended : column == Column::Disk ? n.Disk : column == Column::Network ? n.Network : 0;
        }
        return sum;
    }

    const std::wstring& ProcessList::Label(const Node& node, size_t index) const
    {
        return (node.App == static_cast<int>(index) || node.App < 0) && !node.Title.empty() ? node.Title : node.Name;
    }

    /// Gives every process its rank, and every process its children in that order.
    void ProcessList::Sort()
    {
        const size_t count = _nodes.size();
        _children.assign(count, {});
        const auto over = [&](size_t i) // the row this one is under in this view, -1 at the top
        {
            const Node& n = _nodes[i];
            return _view == KosTasks::View::Tree ? n.ParentNode : n.App >= 0 && n.App != static_cast<int>(i) ? n.App : -1;
        };
        for (size_t i = 0; i < count; i++) if (over(i) >= 0) _children[over(i)].push_back(i);

        const bool text = _sort == Column::Name || _sort == Column::User || _sort == Column::Path;
        std::vector<double> values(count);
        if (!text)
            for (size_t i = 0; i < count; i++)
            {
                std::vector<size_t> own{ i };
                if (_view == KosTasks::View::Grouped && _sort != Column::Pid) own.insert(own.end(), _children[i].begin(), _children[i].end()); // an app counts with everything in it
                values[i] = Sum(own, _sort);
            }
        const auto words = [&](size_t i) -> const std::wstring& { return _sort == Column::User ? _nodes[i].User : _sort == Column::Path ? _nodes[i].Path : Label(_nodes[i], i); };
        const auto compare = [](const std::wstring& a, const std::wstring& b) { return CompareStringOrdinal(a.c_str(), -1, b.c_str(), -1, TRUE) - CSTR_EQUAL; };
        std::vector<size_t> order(count);
        std::iota(order.begin(), order.end(), size_t{ 0 });
        std::sort(order.begin(), order.end(), [&](size_t a, size_t b)
        {
            if (text) { if (const int c = compare(words(a), words(b))) return _descending ? c > 0 : c < 0; }
            else if (values[a] != values[b]) return _descending ? values[a] > values[b] : values[a] < values[b];
            if (const int c = compare(Label(_nodes[a], a), Label(_nodes[b], b))) return c < 0; // equal: by name, then by number, so rows at 0% don't dance
            return _nodes[a].Id < _nodes[b].Id;
        });
        for (size_t rank = 0; rank < count; rank++) _nodes[order[rank]].Rank = rank;
        for (auto& children : _children) std::sort(children.begin(), children.end(), [&](size_t a, size_t b) { return _nodes[a].Rank < _nodes[b].Rank; });
    }

    bool ProcessList::Matches(size_t i) const
    {
        const Node& n = _nodes[i];
        for (const std::wstring* text : { &n.Name, &n.Title, &n.Path, &n.Services }) if (Find(*text, _filter) != std::wstring::npos) return true;
        return Find(std::to_wstring(n.Id.Pid), _filter) != std::wstring::npos;
    }

    void ProcessList::BuildBranch(size_t i, int depth)
    {
        const Node& n = _nodes[i];
        const bool searching = !_filter.empty();
        Row row;
        row.Of = n.Of; row.Node = i; row.Depth = depth;
        row.HasChildren = std::any_of(_children[i].begin(), _children[i].end(), [&](size_t c) { return !searching || _shown[c]; });
        // a search opens everything on the way to what it found
        row.Open = row.HasChildren && (searching || (_view == KosTasks::View::Tree ? !_closedBranches.contains(n.Id) : _openApps.contains(n.Id)));
        row.Total = _view == KosTasks::View::Grouped && row.HasChildren && !row.Open;
        row.Count = _children[i].size() + 1;
        _rows.push_back(row);
        if (!row.Open) return;
        for (const size_t child : _children[i]) if (!searching || _shown[child]) BuildBranch(child, depth + 1);
    }

    void ProcessList::Build()
    {
        _rows.clear();
        const size_t count = _nodes.size();
        std::vector<size_t> tops(count);
        for (size_t i = 0; i < count; i++) tops[_nodes[i].Rank] = i;
        const auto over = [&](size_t i) { const Node& n = _nodes[i]; return _view == KosTasks::View::Tree ? n.ParentNode : n.App >= 0 && n.App != static_cast<int>(i) ? n.App : -1; };
        _shown.assign(count, 0);
        if (_simple)
        {
            for (const size_t i : tops)
            {
                if (_nodes[i].App != static_cast<int>(i)) continue;
                Row row;
                row.Node = i;
                _rows.push_back(row);
            }
            return;
        }
        if (!_filter.empty())
            for (size_t i = 0; i < count; i++)
                if (Matches(i)) for (int up = static_cast<int>(i); up >= 0 && !_shown[up]; up = over(up)) _shown[up] = 1;
        std::erase_if(tops, [&](size_t i) { return over(i) >= 0 || (!_filter.empty() && !_shown[i]); });
        if (_view == KosTasks::View::Tree)
        {
            for (const size_t i : tops) BuildBranch(i, 0);
            return;
        }
        for (int g = 0; g < static_cast<int>(Group::Count); g++)
        {
            Row header;
            header.IsGroup = true; header.Of = static_cast<Group>(g);
            header.Count = static_cast<size_t>(std::count_if(tops.begin(), tops.end(), [&](size_t i) { return _nodes[i].Of == header.Of; }));
            header.HasChildren = header.Count > 0;
            header.Open = header.HasChildren && (_groupOpen[g] || !_filter.empty());
            if (!header.HasChildren && !_filter.empty()) continue;
            _rows.push_back(header);
            if (header.Open) for (const size_t i : tops) if (_nodes[i].Of == header.Of) BuildBranch(i, 0);
        }
    }

    void ProcessList::SetSort(Column column, bool descending)
    {
        _sort = column; _descending = descending;
        Sort();
        Build();
    }

    void ProcessList::SetView(KosTasks::View view)
    {
        _view = view;
        Sort();
        Build();
    }

    void ProcessList::SetFilter(const std::wstring& text)
    {
        const size_t first = text.find_first_not_of(L' ');
        _filter = first == std::wstring::npos ? L"" : text.substr(first, text.find_last_not_of(L' ') - first + 1);
        Build();
    }

    void ProcessList::Toggle(size_t index)
    {
        if (index >= _rows.size() || !_rows[index].HasChildren || !_filter.empty()) return;
        const Row row = _rows[index];
        if (row.IsGroup) _groupOpen[static_cast<size_t>(row.Of)] = !row.Open;
        else
        {
            auto& set = _view == KosTasks::View::Tree ? _closedBranches : _openApps;
            const Key id = _nodes[row.Node].Id;
            if (!set.erase(id)) set.insert(id);
        }
        Build(); // the ranks stay: opening a row never sorts the others
    }

    void ProcessList::OpenGroups()
    {
        for (bool& open : _groupOpen) open = true;
        Build();
    }

    void ProcessList::ExpandAll(bool open)
    {
        _openApps.clear();
        _closedBranches.clear();
        for (size_t i = 0; i < _nodes.size(); i++)
        {
            if (_children[i].empty()) continue;
            if (_view == KosTasks::View::Grouped && open) _openApps.insert(_nodes[i].Id);
            if (_view == KosTasks::View::Tree && !open) _closedBranches.insert(_nodes[i].Id);
        }
        OpenGroups();
    }

    void ProcessList::SetSimple(bool simple) { _simple = simple; Build(); }

    std::vector<size_t> ProcessList::Members(const Row& row) const
    {
        std::vector<size_t> members;
        if (row.IsGroup) { for (size_t i = 0; i < _nodes.size(); i++) if (_nodes[i].Of == row.Of && (_filter.empty() || _shown[i])) members.push_back(i); }
        else
        {
            members.push_back(row.Node);
            if (row.Total) members.insert(members.end(), _children[row.Node].begin(), _children[row.Node].end());
        }
        return members;
    }

    double ProcessList::Value(const Row& row, Column column) const { return Sum(Members(row), column); }

    std::wstring ProcessList::Text(const Row& row, Column column) const
    {
        const auto number = [&] { return Value(row, column); };
        switch (column)
        {
            case Column::Cpu: case Column::Gpu: return FormatPercent(number());
            case Column::Memory: case Column::GpuMemory: return FormatBytes(static_cast<uint64_t>(number()));
            case Column::Threads: case Column::Handles: return std::to_wstring(static_cast<uint64_t>(number()));
            default: break;
        }
        if (row.IsGroup) return L"";
        const Node& n = _nodes[row.Node];
        switch (column)
        {
            case Column::Name: return Label(n, row.Node);
            case Column::Pid: return std::to_wstring(n.Id.Pid);
            case Column::User: return n.User;
            case Column::Path: return Shown(n.Path);
            default: return L"";
        }
    }

    int ProcessList::RowOf(const Key& id) const
    {
        for (size_t i = 0; i < _rows.size(); i++) if (!_rows[i].IsGroup && _nodes[_rows[i].Node].Id == id) return static_cast<int>(i);
        return -1;
    }

    int ProcessList::RowOf(Group group) const
    {
        for (size_t i = 0; i < _rows.size(); i++) if (_rows[i].IsGroup && _rows[i].Of == group) return static_cast<int>(i);
        return -1;
    }
}

#ifdef KOS_TASKS_EXPORTS // the tests' functions: KosTasksCore.dll only, never KosTasks.exe (shell\build.cmd)
namespace
{
    struct TestList { ProcessList List; CpuMeter Meter; };

    int Give(const std::wstring& text, wchar_t* out, int length)
    {
        if (!out || static_cast<int>(text.size()) >= length) return -1;
        wmemcpy(out, text.c_str(), text.size() + 1);
        return static_cast<int>(text.size());
    }

    std::vector<std::wstring> Split(const std::wstring& text, wchar_t by)
    {
        std::vector<std::wstring> parts;
        for (size_t at = 0;;)
        {
            const size_t end = text.find(by, at);
            parts.push_back(text.substr(at, end == std::wstring::npos ? end : end - at));
            if (end == std::wstring::npos) return parts;
            at = end + 1;
        }
    }
}

namespace KosTasks
{
    /// "pid|parent|created|...", one a line, as KosTasksUpdate says.
    std::vector<Process> TestProcesses(const wchar_t* text)
    {
        std::vector<Process> processes;
        for (const std::wstring& line : Split(text, L'\n'))
        {
            const auto f = Split(line, L'|');
            if (f.size() < 12) continue;
            Process p;
            p.Id = { static_cast<uint32_t>(std::stoul(f[0])), std::stoll(f[2]) };
            p.Parent = static_cast<uint32_t>(std::stoul(f[1]));
            p.Name = f[3]; p.Path = f[4]; p.Title = f[5]; p.Services = f[6]; p.Window = f[7] == L"1";
            p.CpuTime = std::stoll(f[8]); p.Memory = std::stoull(f[9]); p.GpuMemory = std::stoull(f[10]);
            for (const std::wstring& use : Split(f[11], L' '))
                if (const auto e = Split(use, L':'); e.size() == 2) p.Gpu.push_back({ std::stoull(e[0]), static_cast<double>(std::stoul(e[1])) });
            p.Suspended = f.size() > 12 && f[12] == L"1";
            if (f.size() > 14) { p.DiskBytes = std::stoull(f[13]); p.Disk = std::stod(f[13]); p.Network = std::stod(f[14]); }
            processes.push_back(std::move(p));
        }
        return processes;
    }
}

extern "C"
{
    int KosTasksParse(const unsigned char* data, int size, wchar_t* out, int outLength)
    {
        std::vector<Process> processes;
        if (!ParseProcesses(data, static_cast<size_t>(size), processes)) return -2;
        std::wstring text;
        for (const Process& p : processes)
            text += std::to_wstring(p.Id.Pid) + L"|" + std::to_wstring(p.Parent) + L"|" + std::to_wstring(p.Id.Created) + L"|" + p.Name + L"|" + std::to_wstring(p.CpuTime) + L"|" +
                    std::to_wstring(p.Memory) + L"|" + std::to_wstring(p.Threads) + L"|" + std::to_wstring(p.Handles) + L"|" + (p.Suspended ? L"1|" : L"0|") +
                    std::to_wstring(p.Session) + L"|" + std::to_wstring(p.Priority) + L"|" + std::to_wstring(p.WorkingSet) + L"|" + std::to_wstring(p.Commit) + L"|" + std::to_wstring(p.Switches) + L"|" + std::to_wstring(p.WriteBytes) + L"\n";
        return Give(text, out, outLength);
    }

    int KosTasksParseFull(const unsigned char* data, int size, wchar_t* out, int outLength)
    {
        std::vector<Process> processes;
        if (!ParseProcesses(data, static_cast<size_t>(size), processes, true)) return -2;
        std::wstring text;
        for (const Process& p : processes) text += std::to_wstring(p.Id.Pid) + L"|" + p.Name + L"|" + std::to_wstring(p.DiskBytes) + L"|" + std::to_wstring(p.Switches) + (p.Suspended ? L"|1\n" : L"|0\n");
        return Give(text, out, outLength);
    }

    void* KosTasksNew(const wchar_t* windowsFolder)
    {
        auto* test = new TestList();
        test->List.SetWindowsFolder(windowsFolder);
        return test;
    }

    void KosTasksFree(void* list) { delete static_cast<TestList*>(list); }

    void KosTasksUpdate(void* list, const wchar_t* text, long long elapsed, int processors, int frozen, long long since)
    {
        auto* test = static_cast<TestList*>(list);
        std::vector<Process> processes = TestProcesses(text);
        test->Meter.Apply(processes, elapsed, static_cast<unsigned>(processors), since);
        test->List.Update(std::move(processes), frozen != 0);
    }

    void KosTasksSort(void* list, int column, int descending) { static_cast<TestList*>(list)->List.SetSort(static_cast<Column>(column), descending != 0); }
    void KosTasksView(void* list, int view) { static_cast<TestList*>(list)->List.SetView(static_cast<KosTasks::View>(view)); }
    void KosTasksFilter(void* list, const wchar_t* text) { static_cast<TestList*>(list)->List.SetFilter(text); }
    void KosTasksToggle(void* list, int row) { static_cast<TestList*>(list)->List.Toggle(static_cast<size_t>(row)); }
    void KosTasksExpand(void* list, int what)
    {
        ProcessList& l = static_cast<TestList*>(list)->List;
        if (what == 0) l.OpenGroups(); else l.ExpandAll(what == 1);
    }
    int KosTasksMegabytes(long long bytes, int comma, wchar_t* out, int outLength) { return Give(FormatMegabytes(static_cast<uint64_t>(bytes), comma != 0), out, outLength); }
    int KosTasksWaiting(void* list) { return static_cast<int>(static_cast<TestList*>(list)->List.Waiting()); }

    int KosTasksRows(void* list, wchar_t* out, int outLength)
    {
        const ProcessList& l = static_cast<TestList*>(list)->List;
        const wchar_t* const groups[] = { L"[Apps]", L"[Background]", L"[Windows]" };
        std::wstring text;
        for (const Row& row : l.Rows())
        {
            text += std::wstring(static_cast<size_t>(row.Depth), L' ') + (!row.HasChildren ? L"" : row.Open ? L"-" : L"+") + (row.IsGroup ? groups[static_cast<int>(row.Of)] : l.Text(row, Column::Name));
            if (row.IsGroup || row.HasChildren) text += L" (" + std::to_wstring(row.Count) + L")";
            if (!row.IsGroup && l.Nodes()[row.Node].Ended) text += L" x";
            for (const Column c : { Column::Cpu, Column::Memory, Column::Gpu, Column::GpuMemory }) text += L"|" + l.Text(row, c);
            text += L"\n";
        }
        return Give(text, out, outLength);
    }

    int KosTasksTraffic(int opcode, const unsigned char* data, int size, wchar_t* out, int outLength)
    {
        uint32_t pid = 0, bytes = 0;
        return Give(ReadTraffic(static_cast<uint8_t>(opcode), data, static_cast<size_t>(size), pid, bytes) ? std::to_wstring(pid) + L"|" + std::to_wstring(bytes) : L"", out, outLength);
    }

    int KosTasksMoment(const wchar_t* text, const wchar_t* left, int most, wchar_t* out, int outLength)
    {
        std::vector<Process> processes = TestProcesses(text);
        for (Process& p : processes) p.Cpu = static_cast<double>(p.CpuTime);
        const Moment moment = MomentOf(processes, 1, static_cast<size_t>(most), TestProcesses(left));
        std::wstring lines;
        for (const auto& list : moment.Most)
        {
            std::wstring line;
            for (const User& u : list) line += (line.empty() ? L"" : L", ") + u.Name + L" (" + std::to_wstring(u.Processes) + L") " + std::to_wstring(static_cast<int64_t>(u.Value));
            lines += line + L"\n";
        }
        return Give(lines, out, outLength);
    }

    int KosTasksLeft(const wchar_t* before, const wchar_t* last, const wchar_t* now, const wchar_t* rates, wchar_t* out, int outLength)
    {
        LastSeen seen;
        seen.Remember(TestProcesses(before));
        seen.Remember(TestProcesses(last));
        std::map<uint32_t, double> by;
        for (const std::wstring& rate : Split(rates, L' ')) if (const auto r = Split(rate, L':'); r.size() == 2) by[static_cast<uint32_t>(std::stoul(r[0]))] = std::stod(r[1]);
        std::wstring text;
        for (const Process& p : seen.Left(TestProcesses(now), by)) text += std::to_wstring(p.Id.Pid) + L" " + p.Path + L" " + std::to_wstring(static_cast<int64_t>(p.Network)) + L"\n";
        return Give(text, out, outLength);
    }
    int KosTasksKeep(const int* seconds, int count, int most, wchar_t* out, int outLength)
    {
        std::vector<Moment> moments;
        for (int i = 0; i < count; i++)
        {
            Moment m;
            m.Known = seconds[i] != -1; m.Network = seconds[i] >= 0;
            if (m.Network) m.Most[static_cast<size_t>(Use::Network)].push_back({ L"a", L"", 1, static_cast<double>(seconds[i]) });
            Keep(moments, std::move(m), static_cast<size_t>(most));
        }
        std::wstring text;
        for (const Moment& m : moments) text += (text.empty() ? L"" : L" ") + (!m.Known ? L"-1" : !m.Network ? L"-2" : std::to_wstring(static_cast<int>(m.Most[static_cast<size_t>(Use::Network)][0].Value)));
        return Give(text, out, outLength);
    }
    int KosTasksServiceCan(int state, int start, int acceptsStop, const wchar_t* path, wchar_t* out, int outLength)
    {
        ServiceItem s;
        s.State = static_cast<DWORD>(state); s.Start = static_cast<DWORD>(start); s.CanStop = acceptsStop != 0; s.Pid = state == SERVICE_STOPPED ? 0 : 77;
        std::wstring text;
        for (const bool can : { CanStart(s), CanStop(s, path), CanRestart(s, path), OfAntiCheat(s, path) }) text += (text.empty() ? L"" : L"|") + std::wstring(can ? L"1" : L"0");
        return Give(text, out, outLength);
    }
    int KosTasksServiceCanSetStart(const wchar_t* path, const wchar_t* file)
    {
        ServiceItem s;
        s.Pid = *path ? 77 : 0; s.File = file;
        return CanSetStart(s, path) ? 1 : 0;
    }
    int KosTasksServiceMayStartAs(const wchar_t* name, unsigned start) { return MayStartAs(name, start) ? 1 : 0; }
    unsigned KosTasksSetServiceStart(const wchar_t* name, unsigned start, int delayed) { return SetServiceStart(name, start, delayed != 0); }
    int KosTasksServiceStartAs(unsigned start, int delayed, unsigned asked, int askedDelayed)
    {
        ServiceItem s;
        s.Start = start; s.Delayed = delayed != 0;
        return (MustSetDelay(s, asked, askedDelayed != 0) ? 1 : 0) | (StartsAs(s, asked, askedDelayed != 0) ? 2 : 0);
    }
    int KosTasksRegisteredProgram(const wchar_t* command, wchar_t* out, int outLength) { return Give(RegisteredProgram(command), out, outLength); }
    int KosTasksGroupOf(const wchar_t* command, wchar_t* out, int outLength) { return Give(GroupOf(command), out, outLength); }
    int KosTasksDiskRate(void* list) { const auto& nodes = static_cast<TestList*>(list)->List.Nodes(); return nodes.empty() ? -1 : static_cast<int>(nodes[0].Disk); }

    int KosTasksBurst(const long long* times, int count, wchar_t* out, int outLength)
    {
        Burst burst;
        std::wstring text;
        for (int i = 0; i < count; i++) text += burst.Allow(static_cast<uint64_t>(times[i])) ? L"1" : L"0";
        return Give(text, out, outLength);
    }

    int KosTasksGpuInstance(const wchar_t* name, unsigned* info)
    {
        GpuInstance i;
        const bool ok = ParseGpuInstance(name, i);
        info[0] = i.Pid; info[1] = i.Adapter; info[2] = static_cast<unsigned>(i.Engine); info[3] = static_cast<unsigned>(i.Engine >> 32); info[4] = i.HasPid; info[5] = i.HasEngine;
        return ok ? 1 : 0;
    }

    unsigned long long KosTasksGpuMemory(const wchar_t* local, const wchar_t* dedicated, unsigned pid)
    {
        const auto read = [](const wchar_t* text)
        {
            GpuBytes out;
            for (const std::wstring& pair : Split(text, L';')) if (const auto d = Split(pair, L'='); d.size() == 2) out[d[0]] = std::stoull(d[1]);
            return out;
        };
        const auto all = GpuMemoryByProcess(read(local), read(dedicated));
        const auto found = all.find(pid);
        return found == all.end() ? 0 : found->second;
    }

    int KosTasksDosPath(const wchar_t* path, const wchar_t* devices, wchar_t* out, int outLength)
    {
        std::vector<std::pair<std::wstring, std::wstring>> list;
        for (const std::wstring& pair : Split(devices, L'|')) if (const auto d = Split(pair, L'='); d.size() == 2) list.emplace_back(d[0], d[1]);
        return Give(DosPath(path, list), out, outLength);
    }

    int KosTasksIsDrivePath(const wchar_t* path) { return IsDrivePath(path) ? 1 : 0; }
    int KosTasksHeat(int column, double value) { return Heat(static_cast<Column>(column), value); }
    int KosTasksMemoryModules(const unsigned char* table, int size, wchar_t* out, int outLength)
    {
        const MemoryModules m = ParseMemoryModules(table, static_cast<size_t>(size));
        return Give(std::to_wstring(m.Slots) + L"|" + std::to_wstring(m.Used) + L"|" + std::to_wstring(m.Speed) + L"|" + m.Type + L"|" + m.Form, out, outLength);
    }
    void KosTasksSimple(void* list, int simple) { static_cast<TestList*>(list)->List.SetSimple(simple != 0); }
}
#endif
