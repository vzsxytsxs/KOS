// KOS Tasks' Details page, and what decides an action, without a window (Details.h).
#include "Details.h"
#include <windows.h>
#include <algorithm>
#include <cwchar>
#include <numeric>

namespace KosTasks
{
    namespace
    {
        bool Same(const std::wstring& a, const std::wstring& b) { return CompareStringOrdinal(a.c_str(), -1, b.c_str(), -1, TRUE) == CSTR_EQUAL; }
        bool Begins(const std::wstring& text, const wchar_t* with) { const size_t n = wcslen(with); return text.size() >= n && CompareStringOrdinal(text.c_str(), static_cast<int>(n), with, static_cast<int>(n), TRUE) == CSTR_EQUAL; }
        bool Has(const std::wstring& text, const std::wstring& part) { return FindStringOrdinal(FIND_FROMSTART, text.c_str(), static_cast<int>(text.size()), part.c_str(), static_cast<int>(part.size()), TRUE) >= 0; }
    }

    bool IsWords(Field f) { return f == Field::Name || f == Field::User || f == Field::Description || f == Field::Architecture || f == Field::Company || f == Field::Services || f == Field::Path || f == Field::Status || f == Field::Priority; }

    std::wstring FormatWhole(int64_t value, bool comma)
    {
        std::wstring text = std::to_wstring(value);
        for (int at = static_cast<int>(text.size()) - 3; at > (value < 0 ? 1 : 0); at -= 3) text.insert(static_cast<size_t>(at), 1, comma ? L'.' : L',');
        return text;
    }

    double DetailList::Value(const Item& i, Field field)
    {
        const auto n = [](auto v) { return static_cast<double>(v); };
        switch (field)
        {
            case Field::Pid: return n(i.Id.Pid);
            case Field::Status: return n(i.Suspended);
            case Field::Cpu: return i.Cpu;
            case Field::Memory: return n(i.Memory);
            case Field::Session: return n(i.Session);
            case Field::Parent: return n(i.Parent);
            case Field::CpuTime: return n(i.CpuTime);
            case Field::Cycles: return n(i.Cycles);
            case Field::WorkingSet: return n(i.WorkingSet);
            case Field::PeakWorkingSet: return n(i.PeakWorkingSet);
            case Field::WorkingSetDelta: return n(i.WorkingSetDelta);
            case Field::MemoryDelta: return n(i.MemoryDelta);
            case Field::SharedMemory: return n(i.WorkingSet > i.Memory ? i.WorkingSet - i.Memory : 0);
            case Field::Commit: return n(i.Commit);
            case Field::Paged: return n(i.Paged);
            case Field::Nonpaged: return n(i.Nonpaged);
            case Field::Virtual: return n(i.Virtual);
            case Field::PageFaults: return n(i.PageFaults);
            case Field::PageFaultDelta: return n(i.PageFaultDelta);
            case Field::HardFaults: return n(i.HardFaults);
            case Field::Priority: return n(i.Priority);
            case Field::Handles: return n(i.Handles);
            case Field::Threads: return n(i.Threads);
            case Field::PeakThreads: return n(i.PeakThreads);
            case Field::Switches: return n(i.Switches);
            case Field::SwitchDelta: return n(i.SwitchDelta);
            case Field::Reads: return n(i.Reads);
            case Field::Writes: return n(i.Writes);
            case Field::Others: return n(i.Others);
            case Field::ReadBytes: return n(i.ReadBytes);
            case Field::WriteBytes: return n(i.WriteBytes);
            case Field::OtherBytes: return n(i.OtherBytes);
            case Field::ReadDelta: return n(i.ReadDelta);
            case Field::WriteDelta: return n(i.WriteDelta);
            case Field::Gpu: return BusiestEngine({ &i.Gpu });
            case Field::GpuMemory: return n(i.GpuMemory);
            case Field::Disk: return i.Disk;
            case Field::Network: return i.Network;
            case Field::Started: return n(i.Id.Created);
            default: return 0;
        }
    }

    std::wstring DetailList::Text(const Item& i, Field field, bool comma)
    {
        switch (field)
        {
            case Field::Name: return i.Name;
            case Field::User: return i.User;
            case Field::Description: return i.Description.empty() ? i.Name : i.Description;
            case Field::Architecture: return i.Architecture;
            case Field::Company: return i.Company;
            case Field::Services: return i.Services;
            case Field::Path: return Shown(i.Path);
            case Field::Status: case Field::Priority: case Field::Started: case Field::Disk: case Field::Network: return L"";
            case Field::Pid: case Field::Parent: case Field::Session: return std::to_wstring(static_cast<int64_t>(Value(i, field))); // a number that is a name has no thousands
            case Field::Cpu: case Field::Gpu:
            {
                const int whole = static_cast<int>(Value(i, field) + 0.5);
                return (whole < 10 ? L"0" : L"") + std::to_wstring(whole);
            }
            case Field::CpuTime:
            {
                const int64_t s = i.CpuTime / 10'000'000;
                wchar_t text[40];
                swprintf_s(text, L"%lld:%02lld:%02lld", s / 3600, s / 60 % 60, s % 60);
                return text;
            }
            case Field::Memory: case Field::WorkingSet: case Field::PeakWorkingSet: case Field::WorkingSetDelta: case Field::MemoryDelta: case Field::SharedMemory: case Field::Commit: case Field::Paged: case Field::Nonpaged:
            case Field::Virtual: case Field::GpuMemory: return FormatWhole(static_cast<int64_t>(Value(i, field)) / 1024, comma) + L" K";
            default: return FormatWhole(static_cast<int64_t>(Value(i, field)), comma);
        }
    }

    void DetailList::Update(const std::vector<Process>& processes, bool frozen, bool early)
    {
        std::map<Key, Item> now;
        for (const Process& p : processes)
        {
            Item item;
            static_cast<Process&>(item) = p;
            if (early) { if (const Item* old = Find(p.Id)) { item.MemoryDelta = old->MemoryDelta; item.WorkingSetDelta = old->WorkingSetDelta; item.PageFaultDelta = old->PageFaultDelta; item.SwitchDelta = old->SwitchDelta; item.ReadDelta = old->ReadDelta; item.WriteDelta = old->WriteDelta; } }
            else if (const auto b = _before.find(p.Id); b != _before.end())
            {
                const Process& o = b->second;
                const auto change = [](uint64_t a, uint64_t from) { return static_cast<int64_t>(a - from); };
                item.MemoryDelta = change(p.Memory, o.Memory);
                item.WorkingSetDelta = change(p.WorkingSet, o.WorkingSet);
                item.PageFaultDelta = static_cast<uint32_t>(p.PageFaults - o.PageFaults); // it goes around
                item.SwitchDelta = (std::max)(int64_t{ 0 }, change(p.Switches, o.Switches)); // a thread that ended takes its count with it
                item.ReadDelta = change(p.ReadBytes, o.ReadBytes);
                item.WriteDelta = change(p.WriteBytes, o.WriteBytes);
            }
            now.emplace(p.Id, std::move(item));
        }
        if (!early) { _before.clear(); for (const Process& p : processes) _before.emplace(p.Id, p); }
        if (frozen && !_items.empty())
        {
            for (Item& item : _items)
            {
                const auto found = now.find(item.Id);
                if (found == now.end()) { item.Ended = true; item.Cpu = item.Disk = item.Network = 0; item.Gpu.clear(); continue; }
                item = std::move(found->second);
                now.erase(found);
            }
            _waiting = now.size();
            return;
        }
        _waiting = 0;
        _items.clear();
        for (auto& [key, item] : now) _items.push_back(std::move(item));
        Build();
    }

    void DetailList::SetSort(Field field, bool descending) { _sort = field; _descending = descending; Build(); }
    void DetailList::SetFilter(const std::wstring& text)
    {
        const size_t first = text.find_first_not_of(L' ');
        _filter = first == std::wstring::npos ? L"" : text.substr(first, text.find_last_not_of(L' ') - first + 1);
        Build();
    }

    void DetailList::Build()
    {
        _rows.clear();
        for (size_t i = 0; i < _items.size(); i++)
        {
            const Item& p = _items[i];
            if (_filter.empty() || Has(p.Name, _filter) || Has(p.Description, _filter) || Has(p.Path, _filter) || Has(p.Services, _filter) || Has(std::to_wstring(p.Id.Pid), _filter)) _rows.push_back(i);
        }
        const bool words = IsWords(_sort) && _sort != Field::Status && _sort != Field::Priority;
        std::vector<std::wstring> texts(words ? _items.size() : 0);
        std::vector<double> values(words ? 0 : _items.size());
        for (const size_t i : _rows) if (words) texts[i] = Text(_items[i], _sort, false); else values[i] = Value(_items[i], _sort);
        const auto compare = [](const std::wstring& a, const std::wstring& b) { return CompareStringOrdinal(a.c_str(), -1, b.c_str(), -1, TRUE) - CSTR_EQUAL; };
        std::sort(_rows.begin(), _rows.end(), [&](size_t a, size_t b)
        {
            if (words) { if (const int c = compare(texts[a], texts[b])) return _descending ? c > 0 : c < 0; }
            else if (values[a] != values[b]) return _descending ? values[a] > values[b] : values[a] < values[b];
            if (const int c = compare(_items[a].Name, _items[b].Name)) return c < 0;
            return _items[a].Id < _items[b].Id;
        });
    }

    int DetailList::RowOf(const Key& id) const
    {
        for (size_t i = 0; i < _rows.size(); i++) if (_items[_rows[i]].Id == id) return static_cast<int>(i);
        return -1;
    }
    const DetailList::Item* DetailList::Find(const Key& id) const
    {
        for (const Item& item : _items) if (item.Id == id) return &item;
        return nullptr;
    }

    std::vector<Key> Branch(const std::vector<Process>& processes, const Key& root)
    {
        std::vector<Key> branch{ root };
        for (size_t at = 0; at < branch.size(); at++)
        {
            const Key parent = branch[at];
            for (const Process& p : processes)
                if (p.Parent == parent.Pid && p.Id.Pid != parent.Pid && p.Id.Created >= parent.Created && std::find(branch.begin(), branch.end(), p.Id) == branch.end()) branch.push_back(p.Id);
        }
        return branch;
    }

    std::vector<CoreMark> MarkCores(const std::vector<LogicalCore>& cores, bool amd)
    {
        using Kind = CoreMark::Kind;
        std::vector<CoreMark> marks(cores.size());
        if (cores.empty()) return marks;
        const auto weaker = [](const LogicalCore& a, const LogicalCore& b) { return a.Class < b.Class; };
        const int top = std::max_element(cores.begin(), cores.end(), weaker)->Class, least = std::min_element(cores.begin(), cores.end(), weaker)->Class;
        if (top != least)
        {
            for (size_t i = 0; i < cores.size(); i++)
            {
                // an efficient core away from the performance ones' cache is a low-power one
                const bool beside = std::any_of(cores.begin(), cores.end(), [&](const LogicalCore& c) { return c.Class == top && c.Cache == cores[i].Cache; });
                marks[i].Is = cores[i].Class == top ? Kind::Performance : beside ? Kind::Efficient : Kind::LowPower;
            }
            return marks;
        }
        std::vector<int> caches; // in the order of the processors
        for (const LogicalCore& c : cores) if (std::find(caches.begin(), caches.end(), c.Cache) == caches.end()) caches.push_back(c.Cache);
        if (!amd || caches.size() < 2) return marks;
        constexpr uint64_t Mb = 1024 * 1024;
        const bool whole = std::all_of(cores.begin(), cores.end(), [](const LogicalCore& c) { return c.L3 >= 32 * Mb; }); // a CCD has one cache of 32 MB or more; with less, each CCD (or the only one) has two
        for (size_t i = 0; i < cores.size(); i++)
            marks[i] = { whole ? Kind::Ccd : Kind::Ccx, static_cast<int>(std::find(caches.begin(), caches.end(), cores[i].Cache) - caches.begin()), cores[i].L3 >= 64 * Mb };
        return marks;
    }

    Leave WhyLeave(const Process& p, bool gamesToo)
    {
        if (p.Id.Pid == 0 || p.Id.Pid == 4 || p.Path.find(L'\\') == std::wstring::npos) return Leave::Windows; // the kernel's own
        // KOS Governor's list (GamemodeSystem.IsAntiCheat): the beginnings of their files' names
        for (const wchar_t* name : { L"easyanticheat", L"eaanticheat", L"eac_", L"beservice", L"battleye", L"vgc", L"vgtray", L"vgk", L"faceit", L"gameguard", L"gamemon", L"pnkbstr", L"xigncode", L"sguard", L"acesvc", L"ace-", L"ucldr",
                                     L"zakynthos", L"xhunter", L"nprotect", L"atvi-", L"randgrid" })
            if (Begins(p.Name, name) && !Has(p.Path, L"\\Users\\")) return Leave::AntiCheat; // they are installed for the whole PC: a name alone, in a user's own folder, hides nothing
        // a game: what runs from where the stores put them
        if (gamesToo) for (const wchar_t* folder : { L"\\steamapps\\common\\", L"\\Epic Games\\", L"\\Riot Games\\", L"\\XboxGames\\", L"\\EA Games\\", L"\\Ubisoft Game Launcher\\games\\", L"\\GOG Games\\", L"\\Battlestate Games\\" })
            if (Has(p.Path, folder)) return Leave::Game;
        return Leave::Nothing;
    }

    std::wstring ProgramOf(const std::wstring& command, const std::wstring& windows, bool (*exists)(const std::wstring&))
    {
        const size_t first = command.find_first_not_of(L' ');
        if (first == std::wstring::npos) return L"";
        const std::wstring text = command.substr(first, command.find_last_not_of(L' ') - first + 1);
        const auto slash = [](wchar_t c) { return c == L'\\' || c == L'/'; };
        if (text.size() > 1 && slash(text[0]) && slash(text[1])) return text.substr(0, text.find(L' ')); // another PC's: not asked
        std::wstring program;
        if (text[0] == L'"') program = text.substr(1, text.find(L'"', 1) - 1);
        else
            for (size_t end = text.find(L' ');; end = text.find(L' ', end + 1))
            {
                const std::wstring start = text.substr(0, end);
                if (exists(start)) { program = start; break; }
                if (exists(start + L".exe")) { program = start + L".exe"; break; }
                if (end == std::wstring::npos) { program = text.substr(0, text.find(L' ')); break; }
            }
        while (!program.empty() && program.back() == L',') program.pop_back(); // "rundll32.exe, ..."
        if (program.empty() || program.starts_with(L"\\\\") || IsDrivePath(program)) return program;
        for (const std::wstring& folder : { windows + L"\\System32\\", windows + L"\\" })
            for (const wchar_t* tail : { L"", L".exe" }) if (exists(folder + program + tail)) return folder + program + tail;
        return L"";
    }

    bool StartsWithWindows(const std::vector<uint8_t>& mark) { return mark.empty() || (mark[0] & 1) == 0; }
}

#ifdef KOS_TASKS_EXPORTS
#include <memory>
namespace KosTasks { std::vector<Process> TestProcesses(const wchar_t* text); } // TasksCore.cpp
namespace
{
    int Give(const std::wstring& text, wchar_t* out, int length)
    {
        if (static_cast<int>(text.size()) >= length) return -1;
        wcscpy_s(out, static_cast<size_t>(length), text.c_str());
        return static_cast<int>(text.size());
    }
    bool IsFile(const std::wstring& path) { const DWORD a = GetFileAttributesW(path.c_str()); return a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY); }
}
extern "C"
{
    __declspec(dllexport) void* KosDetailsNew() { return new KosTasks::DetailList(); }
    __declspec(dllexport) void KosDetailsFree(void* list) { delete static_cast<KosTasks::DetailList*>(list); }
    /// The processes as KosTasksUpdate's; "cpuTime" also stands for the context switches and "memory" for the working set.
    __declspec(dllexport) void KosDetailsUpdate(void* list, const wchar_t* processes, int frozen, int early)
    {
        auto all = KosTasks::TestProcesses(processes);
        for (auto& p : all) { p.Switches = static_cast<uint64_t>(p.CpuTime); p.WorkingSet = p.Memory * 2; p.Description = p.Title; }
        static_cast<KosTasks::DetailList*>(list)->Update(all, frozen != 0, early != 0);
    }
    __declspec(dllexport) void KosDetailsSort(void* list, int field, int descending) { static_cast<KosTasks::DetailList*>(list)->SetSort(static_cast<KosTasks::Field>(field), descending != 0); }
    __declspec(dllexport) void KosDetailsFilter(void* list, const wchar_t* text) { static_cast<KosTasks::DetailList*>(list)->SetFilter(text); }
    /// One row a line: the fields asked for, separated by "|"; " x" after one that ended.
    __declspec(dllexport) int KosDetailsRows(void* list, const int* fields, int count, wchar_t* out, int outLength)
    {
        const auto& l = *static_cast<KosTasks::DetailList*>(list);
        std::wstring text;
        for (size_t row = 0; row < l.Count(); row++)
        {
            for (int i = 0; i < count; i++) text += (i ? L"|" : L"") + KosTasks::DetailList::Text(l.At(row), static_cast<KosTasks::Field>(fields[i]), false);
            text += l.At(row).Ended ? L" x\n" : L"\n";
        }
        return Give(text, out, outLength);
    }
    /// The numbers of the branch, in order, separated by spaces.
    __declspec(dllexport) int KosTasksBranch(const wchar_t* processes, unsigned pid, long long created, wchar_t* out, int outLength)
    {
        std::wstring text;
        for (const auto& key : KosTasks::Branch(KosTasks::TestProcesses(processes), { pid, created })) text += (text.empty() ? L"" : L" ") + std::to_wstring(key.Pid);
        return Give(text, out, outLength);
    }
    /// cores: class, cache and L3 in MB, three numbers each. One mark a core: "P", "E", "L", "D0", "D1V", "X0" or "-", separated by spaces.
    __declspec(dllexport) int KosTasksMarkCores(const int* cores, int count, int amd, wchar_t* out, int outLength)
    {
        std::vector<KosTasks::LogicalCore> all;
        for (int i = 0; i < count; i++) all.push_back({ cores[i * 3], cores[i * 3 + 1], static_cast<uint64_t>(cores[i * 3 + 2]) << 20 });
        std::wstring text;
        for (const KosTasks::CoreMark& m : KosTasks::MarkCores(all, amd != 0))
        {
            text += (text.empty() ? L"" : L" ") + std::wstring(1, L"-PELDX"[static_cast<int>(m.Is)]);
            if (m.Is >= KosTasks::CoreMark::Kind::Ccd) text += std::to_wstring(m.Number) + (m.VCache ? L"V" : L"");
        }
        return Give(text, out, outLength);
    }
    __declspec(dllexport) int KosTasksWhyLeave(const wchar_t* process, int gamesToo) { return static_cast<int>(KosTasks::WhyLeave(KosTasks::TestProcesses(process).at(0), gamesToo != 0)); }
    __declspec(dllexport) int KosTasksProgramOf(const wchar_t* command, const wchar_t* windows, wchar_t* out, int outLength) { return Give(KosTasks::ProgramOf(command, windows, IsFile), out, outLength); }
    __declspec(dllexport) int KosTasksStartsWithWindows(const unsigned char* mark, int size) { return KosTasks::StartsWithWindows({ mark, mark + size }); }
}
#endif
