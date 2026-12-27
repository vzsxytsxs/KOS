// KOS Tasks' readings (Sampler.h says from where).
#include <winsock2.h> // before windows.h, for iphlpapi's types only: no socket is opened and ws2_32 isn't linked
#include <algorithm>
#include "Sampler.h"
#include "Traffic.h"
#include <ws2ipdef.h>
#include <iphlpapi.h>
#include <winternl.h>
#include <d3dkmthk.h>
#include <dxgi.h>
#include <dwmapi.h>
#include <pdh.h>
#include <pdhmsg.h>
#include <psapi.h>
#include <sddl.h>
#include <winioctl.h>
#include <wrl/client.h>
#include <wtsapi32.h>
#include <ip2string.h>
#include <intrin.h>
#include <atomic>
#include <cwchar>
#include <mutex>
#include <set>
#include <thread>

using Microsoft::WRL::ComPtr;

namespace KosTasks
{
    namespace
    {
        using QuerySystem = NTSTATUS(NTAPI*)(ULONG, void*, ULONG, ULONG*);
        constexpr NTSTATUS LengthMismatch = static_cast<NTSTATUS>(0xC0000004);
        constexpr ULONG ProcessTable = 5, FullProcessTable = 148, ImagePathByPid = 88; // the full one, with the disks: only for an administrator
        const QuerySystem g_query = reinterpret_cast<QuerySystem>(reinterpret_cast<void*>(GetProcAddress(GetModuleHandleW(L"ntdll.dll"), "NtQuerySystemInformation")));

        int64_t Now() // 100 ns
        {
            ULONGLONG time;
            QueryInterruptTimePrecise(&time);
            return static_cast<int64_t>(time);
        }

        /// The path Windows keeps for a process, asked by its number: no handle to the process is opened.
        std::wstring KernelPath(uint32_t pid)
        {
            struct { void* Pid; UNICODE_STRING Name; } ask{};
            std::vector<wchar_t> text(512);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                ask.Pid = reinterpret_cast<void*>(static_cast<uintptr_t>(pid));
                ask.Name = { 0, static_cast<USHORT>((std::min)(text.size() * 2, size_t{ 65534 })), text.data() };
                const NTSTATUS status = g_query(ImagePathByPid, &ask, sizeof ask, nullptr);
                if (status == LengthMismatch && ask.Name.MaximumLength > text.size() * 2) { text.resize(ask.Name.MaximumLength / 2 + 1); continue; }
                return status >= 0 && ask.Name.Buffer ? std::wstring(text.data(), ask.Name.Length / 2) : L"";
            }
            return L"";
        }

        std::vector<std::pair<std::wstring, std::wstring>> Drives()
        {
            std::vector<std::pair<std::wstring, std::wstring>> drives;
            for (wchar_t letter = L'A'; letter <= L'Z'; letter++)
            {
                const wchar_t drive[] = { letter, L':', 0 };
                wchar_t device[512];
                if (QueryDosDeviceW(drive, device, ARRAYSIZE(device))) { drives.emplace_back(device, drive); continue; }
                // a token with few rights isn't told the names: the drive's own folder says where it is
                const wchar_t root[] = { letter, L':', L'\\', 0 };
                if (GetDriveTypeW(root) != DRIVE_FIXED) continue;
                const HANDLE folder = CreateFileW(root, 0, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, nullptr);
                if (folder == INVALID_HANDLE_VALUE) continue;
                const DWORD length = GetFinalPathNameByHandleW(folder, device, ARRAYSIZE(device), VOLUME_NAME_NT);
                CloseHandle(folder);
                if (length > 1 && length < ARRAYSIZE(device)) { device[length - 1] = 0; drives.emplace_back(device, drive); } // without its last backslash
            }
            return drives;
        }

        BOOL CALLBACK AddWindow(HWND window, LPARAM lParam)
        {
            // a window of an app: on screen, named, nobody's tool or owned dialog, and not one Windows keeps hidden (cloaked)
            DWORD cloaked = 0, pid = 0;
            const LONG_PTR style = GetWindowLongPtrW(window, GWL_EXSTYLE);
            if (!IsWindowVisible(window) || (style & WS_EX_TOOLWINDOW) || (GetWindow(window, GW_OWNER) && !(style & WS_EX_APPWINDOW)) || GetWindowTextLengthW(window) == 0) return TRUE;
            if (SUCCEEDED(DwmGetWindowAttribute(window, DWMWA_CLOAKED, &cloaked, sizeof cloaked)) && cloaked) return TRUE;
            auto& pids = *reinterpret_cast<std::set<uint32_t>*>(lParam);
            GetWindowThreadProcessId(window, &pid);
            wchar_t name[64] = L"";
            GetClassNameW(window, name, ARRAYSIZE(name));
            if (wcscmp(name, L"Progman") == 0) return TRUE; // the desktop itself
            if (wcscmp(name, L"ApplicationFrameWindow") != 0) { pids.insert(pid); return TRUE; }
            // a Store app's frame belongs to Windows; the app's own window is inside it
            for (HWND inside = nullptr; (inside = FindWindowExW(window, inside, nullptr, nullptr)) != nullptr;)
            {
                DWORD owner = 0;
                GetWindowThreadProcessId(inside, &owner);
                if (owner != pid) pids.insert(owner);
            }
            return TRUE;
        }

        std::map<uint32_t, std::wstring> Services()
        {
            std::map<uint32_t, std::wstring> byPid;
            const SC_HANDLE manager = OpenSCManagerW(nullptr, nullptr, SC_MANAGER_ENUMERATE_SERVICE);
            if (!manager) return byPid;
            std::vector<uint8_t> buffer(256 * 1024);
            for (DWORD needed = 0, count = 0, resume = 0;;)
            {
                const BOOL ok = EnumServicesStatusExW(manager, SC_ENUM_PROCESS_INFO, SERVICE_WIN32, SERVICE_ACTIVE, buffer.data(), static_cast<DWORD>(buffer.size()), &needed, &count, &resume, nullptr);
                if (!ok && GetLastError() != ERROR_MORE_DATA) break;
                const auto* services = reinterpret_cast<const ENUM_SERVICE_STATUS_PROCESSW*>(buffer.data());
                for (DWORD i = 0; i < count; i++)
                {
                    std::wstring& names = byPid[services[i].ServiceStatusProcess.dwProcessId];
                    names += (names.empty() ? L"" : L", ") + std::wstring(services[i].lpServiceName);
                }
                if (ok) break;
            }
            CloseServiceHandle(manager);
            return byPid;
        }

        std::wstring Trimmed(const char* text) { std::wstring out; for (; text && *text; text++) out += static_cast<wchar_t>(static_cast<unsigned char>(*text)); while (!out.empty() && out.back() == L' ') out.pop_back(); return out; }

        /// The disk's own name for itself. Asked without any right on the disk (no reading, no writing).
        void DiskFacts(int number, Disk& to)
        {
            const HANDLE disk = CreateFileW((L"\\\\.\\PhysicalDrive" + std::to_wstring(number)).c_str(), 0, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, 0, nullptr);
            if (disk == INVALID_HANDLE_VALUE) return;
            STORAGE_PROPERTY_QUERY query{ StorageDeviceProperty, PropertyStandardQuery, {} };
            std::vector<uint8_t> answer(1024);
            DWORD size = 0;
            if (DeviceIoControl(disk, IOCTL_STORAGE_QUERY_PROPERTY, &query, sizeof query, answer.data(), static_cast<DWORD>(answer.size() - 1), &size, nullptr) && size >= sizeof(STORAGE_DEVICE_DESCRIPTOR))
            {
                const DWORD offset = reinterpret_cast<const STORAGE_DEVICE_DESCRIPTOR*>(answer.data())->ProductIdOffset;
                if (offset && offset < size) to.Model = Shown(Trimmed(reinterpret_cast<const char*>(answer.data()) + offset)); // the device's word
            }
            DEVICE_SEEK_PENALTY_DESCRIPTOR seek{};
            query.PropertyId = StorageDeviceSeekPenaltyProperty;
            if (DeviceIoControl(disk, IOCTL_STORAGE_QUERY_PROPERTY, &query, sizeof query, &seek, sizeof seek, &size, nullptr) && size >= sizeof seek) to.Type = seek.IncursSeekPenalty ? L"HDD" : L"SSD";
            std::vector<uint8_t> geometry(1024);
            if (DeviceIoControl(disk, IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, nullptr, 0, geometry.data(), static_cast<DWORD>(geometry.size()), &size, nullptr) && size >= offsetof(DISK_GEOMETRY_EX, Data))
                to.Capacity = static_cast<uint64_t>(reinterpret_cast<const DISK_GEOMETRY_EX*>(geometry.data())->DiskSize.QuadPart);
            CloseHandle(disk);
        }

        /// Windows says the processor has no virtualization to give when it is itself running over its hypervisor, which uses it.
        bool HypervisorRuns() { int r[4]; __cpuid(r, 1); return (r[2] & (1u << 31)) != 0; }

        bool IsAmd() { int r[4]; __cpuid(r, 0); return r[1] == 0x68747541 && r[3] == 0x69746E65 && r[2] == 0x444D4163; } // "AuthenticAMD"

        /// Each logical processor's kind of core, from the CPU sets Windows describes.
        std::vector<CoreMark> ReadMarks(const std::vector<uint8_t>& relations)
        {
            ULONG length = 0;
            GetSystemCpuSetInformation(nullptr, 0, &length, GetCurrentProcess(), 0);
            std::vector<uint8_t> buffer(length);
            if (!length || !GetSystemCpuSetInformation(reinterpret_cast<SYSTEM_CPU_SET_INFORMATION*>(buffer.data()), length, &length, GetCurrentProcess(), 0)) return {};
            std::map<std::pair<int, int>, LogicalCore> cores; // by group and number
            for (ULONG at = 0; at + sizeof(SYSTEM_CPU_SET_INFORMATION) <= length;)
            {
                const auto* one = reinterpret_cast<const SYSTEM_CPU_SET_INFORMATION*>(buffer.data() + at);
                if (one->Size == 0) break;
                if (one->Type == CpuSetInformation) cores[{ one->CpuSet.Group, one->CpuSet.LogicalProcessorIndex }] = { one->CpuSet.EfficiencyClass, one->CpuSet.Group << 8 | one->CpuSet.LastLevelCacheIndex, 0 };
                at += one->Size;
            }
            for (size_t at = 0; at < relations.size();)
            {
                const auto* one = reinterpret_cast<const SYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX*>(relations.data() + at);
                if (one->Relationship == RelationCache && one->Cache.Level == 3)
                    for (auto& [where, core] : cores) if (where.first == one->Cache.GroupMask.Group && (one->Cache.GroupMask.Mask >> where.second & 1)) core.L3 = one->Cache.CacheSize;
                at += one->Size;
            }
            std::vector<LogicalCore> all;
            for (const auto& [where, core] : cores) all.push_back(core);
            return MarkCores(all, IsAmd());
        }

        Machine ReadMachine()
        {
            Machine pc;
            DWORD mhz = 0, size = sizeof mhz;
            if (RegGetValueW(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0", L"~MHz", RRF_RT_REG_DWORD, nullptr, &mhz, &size) == ERROR_SUCCESS) pc.BaseMhz = mhz;
            pc.Logical = static_cast<int>(GetActiveProcessorCount(ALL_PROCESSOR_GROUPS));
            pc.Virtualization = IsProcessorFeaturePresent(PF_VIRT_FIRMWARE_ENABLED) || HypervisorRuns();
            DWORD length = 0;
            GetLogicalProcessorInformationEx(RelationAll, nullptr, &length);
            std::vector<uint8_t> buffer(length);
            if (length && GetLogicalProcessorInformationEx(RelationAll, reinterpret_cast<SYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX*>(buffer.data()), &length))
                for (DWORD at = 0; at < length;)
                {
                    const auto* one = reinterpret_cast<const SYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX*>(buffer.data() + at);
                    if (one->Relationship == RelationProcessorCore) pc.Cores++;
                    else if (one->Relationship == RelationProcessorPackage) pc.Sockets++;
                    else if (one->Relationship == RelationCache && one->Cache.Level >= 1 && one->Cache.Level <= 3) pc.Cache[one->Cache.Level - 1] += one->Cache.CacheSize;
                    at += one->Size;
                }
            buffer.resize(length);
            pc.Marks = ReadMarks(buffer);
            ULONGLONG kilobytes = 0;
            if (GetPhysicallyInstalledSystemMemory(&kilobytes)) pc.Installed = kilobytes * 1024;
            constexpr DWORD Smbios = 0x52534D42; // 'RSMB'
            std::vector<uint8_t> firmware(GetSystemFirmwareTable(Smbios, 0, nullptr, 0));
            constexpr size_t Header = 8; // of Windows' own, before the table
            if (firmware.size() > Header && GetSystemFirmwareTable(Smbios, 0, firmware.data(), static_cast<DWORD>(firmware.size())) == firmware.size())
                pc.Modules = ParseMemoryModules(firmware.data() + Header, firmware.size() - Header);
            return pc;
        }

        /// The IP addresses of each adapter, by its LUID: IPv4 and IPv6.
        std::map<uint64_t, std::pair<std::wstring, std::wstring>> Addresses()
        {
            std::map<uint64_t, std::pair<std::wstring, std::wstring>> out;
            ULONG size = 32768;
            std::vector<uint8_t> buffer;
            ULONG result;
            int attempt = 0;
            do
            {
                buffer.resize(size);
                result = GetAdaptersAddresses(AF_UNSPEC, GAA_FLAG_SKIP_ANYCAST | GAA_FLAG_SKIP_MULTICAST | GAA_FLAG_SKIP_DNS_SERVER, nullptr, reinterpret_cast<IP_ADAPTER_ADDRESSES*>(buffer.data()), &size);
            } while (result == ERROR_BUFFER_OVERFLOW && ++attempt < 3);
            if (result != NO_ERROR) return out;
            for (const auto* a = reinterpret_cast<const IP_ADAPTER_ADDRESSES*>(buffer.data()); a; a = a->Next)
                for (const auto* one = a->FirstUnicastAddress; one; one = one->Next)
                {
                    const sockaddr* address = one->Address.lpSockaddr;
                    wchar_t text[64] = L"";
                    auto& [v4, v6] = out[a->Luid.Value];
                    if (address->sa_family == AF_INET && v4.empty()) { RtlIpv4AddressToStringW(&reinterpret_cast<const sockaddr_in*>(address)->sin_addr, text); v4 = text; }
                    if (address->sa_family == AF_INET6 && (v6.empty() || v6.starts_with(L"fe80"))) { RtlIpv6AddressToStringW(&reinterpret_cast<const sockaddr_in6*>(address)->sin6_addr, text); v6 = text; }
                }
            return out;
        }
    }

    std::wstring PathOf(uint32_t pid) { return DosPath(KernelPath(pid), Drives()); }

    bool SameProgram(uint32_t pid)
    {
        const std::wstring path = KernelPath(pid);
        return !path.empty() && path == KernelPath(GetCurrentProcessId());
    }

    struct Sampler::State
    {
        std::vector<uint8_t> Buffer = std::vector<uint8_t>(1 << 20);
        CpuMeter Meter;
        Traffic Net;
        std::map<Key, std::pair<std::wstring, std::wstring>> Names; // of the last reading, for one that closed after it
        bool Full = true; // until Windows refuses it
        int64_t LastTime = 0, LastDay = 0;
        uint64_t LastIdle = 0, LastBusy = 0;
        struct Known { std::wstring Path, User; };
        std::map<Key, Known> Seen; // what never changes while a process lives
        std::map<uint32_t, std::wstring> ServiceNames;
        ULONGLONG ServicesAt = 0;
        std::map<std::wstring, std::wstring> Users; // by SID
        std::wstring CpuName;

        PDH_HQUERY Query = nullptr;
        PDH_HCOUNTER GpuUse = nullptr, GpuMemory = nullptr, CardMemory = nullptr, DiskIdle = nullptr, DiskRead = nullptr, DiskWrite = nullptr, DiskTime = nullptr, Frequency = nullptr, Turbo = nullptr, Modified = nullptr, Free = nullptr;
        bool Collected = false;
        std::vector<uint8_t> Counters;
        std::vector<GpuCard> Cards;
        std::map<uint32_t, D3DKMT_HANDLE> Adapters;
        std::map<int, Disk> Facts;  // what doesn't change while a disk is there
        std::map<uint64_t, std::pair<std::wstring, std::wstring>> Ip;
        ULONGLONG IpAt = 0;
        Machine Pc;
        struct Octets { uint64_t In, Out; };
        std::map<uint64_t, Octets> LastOctets;
        int64_t LastNetwork = 0;

        HWND Window = nullptr;
        UINT Message = 0;
        std::mutex Lock;
        std::unique_ptr<Sample> Newest; // under Lock
        std::thread Thread;
        std::atomic<bool> Minimized = false;
        HANDLE Stop = CreateEventW(nullptr, TRUE, FALSE, nullptr), Kick = CreateEventW(nullptr, FALSE, FALSE, nullptr);

        void ReadUsers(const std::set<uint32_t>& pids, std::map<uint32_t, std::wstring>& out)
        {
            WTS_PROCESS_INFOW* list = nullptr;
            DWORD count = 0;
            if (!WTSEnumerateProcessesW(WTS_CURRENT_SERVER_HANDLE, 0, 1, &list, &count)) return;
            for (DWORD i = 0; i < count; i++)
            {
                LPWSTR sid = nullptr;
                if (!pids.contains(list[i].ProcessId) || !list[i].pUserSid || !ConvertSidToStringSidW(list[i].pUserSid, &sid)) continue;
                const auto [user, added] = Users.try_emplace(sid);
                if (added)
                {
                    wchar_t name[256] = L"", domain[256] = L"";
                    DWORD nameSize = ARRAYSIZE(name), domainSize = ARRAYSIZE(domain);
                    SID_NAME_USE use;
                    user->second = LookupAccountSidW(nullptr, list[i].pUserSid, name, &nameSize, domain, &domainSize, &use) ? name : sid;
                }
                out[list[i].ProcessId] = user->second;
                LocalFree(sid);
            }
            WTSFreeMemory(list);
        }

        void ReadProcesses(Sample& sample, bool users)
        {
            NTSTATUS status;
            ULONG needed = 0;
            const auto read = [&](ULONG table)
            {
                while ((status = g_query(table, Buffer.data(), static_cast<ULONG>(Buffer.size()), &needed)) == LengthMismatch && Buffer.size() < (256u << 20))
                    Buffer.resize((std::max)(static_cast<size_t>(needed) + 65536, Buffer.size() * 2));
                return status >= 0;
            };
            Full = Full && read(FullProcessTable);
            if (!Full) read(ProcessTable);
            const int64_t now = Now();
            FILETIME day;
            GetSystemTimePreciseAsFileTime(&day);
            if (status < 0) { sample.Error = status; return; }
            ParseProcesses(Buffer.data(), Buffer.size(), sample.Processes, Full);
            sample.HasDisk = Full;
            sample.When = static_cast<int64_t>(day.dwHighDateTime) << 32 | day.dwLowDateTime;
            Listening = users && Net.Listen(true); // not for the first frame
            if (const auto rates = Net.Take())
            {
                sample.HasNetwork = true;
                for (Process& p : sample.Processes) if (const auto own = rates->find(p.Id.Pid); own != rates->end()) p.Network = own->second;
                std::set<uint32_t> here;
                for (const Process& p : sample.Processes) here.insert(p.Id.Pid);
                for (const auto& [id, names] : Names)
                    if (const auto own = rates->find(id.Pid); own != rates->end() && !here.contains(id.Pid))
                    {
                        Process& p = sample.Left.emplace_back();
                        p.Id = id; p.Name = names.first; p.Path = names.second; p.Network = own->second;
                    }
            }
            Meter.Apply(sample.Processes, LastTime ? now - LastTime : 0, GetActiveProcessorCount(ALL_PROCESSOR_GROUPS), LastDay);
            LastDay = sample.When;
            LastTime = now;

            std::set<uint32_t> windows, fresh;
            EnumWindows(AddWindow, reinterpret_cast<LPARAM>(&windows));
            std::map<Key, Known> seen;
            std::vector<std::pair<std::wstring, std::wstring>> drives;
            bool changed = Seen.size() != sample.Processes.size();
            for (Process& p : sample.Processes)
            {
                const auto known = Seen.find(p.Id);
                if (known != Seen.end()) { seen.insert(Seen.extract(known)); continue; }
                changed = true;
                if (drives.empty()) drives = Drives();
                seen.emplace(p.Id, Known{ DosPath(KernelPath(p.Id.Pid), drives), L"" });
                fresh.insert(p.Id.Pid);
            }
            const bool ask = users && (!fresh.empty() || !UsersRead);
            if (ask && !UsersRead) for (const Process& p : sample.Processes) fresh.insert(p.Id.Pid); // the first frame didn't wait for them
            std::map<uint32_t, std::wstring> names;
            if (ask) { ReadUsers(fresh, names); UsersRead = true; }
            const ULONGLONG tick = GetTickCount64();
            if (changed || tick - ServicesAt > 10000) { ServiceNames = Services(); ServicesAt = tick; } // a svchost may take in a service without a new process
            for (Process& p : sample.Processes)
            {
                Known& known = seen[p.Id];
                if (const auto user = names.find(p.Id.Pid); user != names.end()) known.User = user->second;
                p.Path = known.Path; p.User = known.User;
                p.Window = windows.contains(p.Id.Pid);
                if (const auto service = ServiceNames.find(p.Id.Pid); service != ServiceNames.end()) p.Services = service->second;
            }
            Seen = std::move(seen);
            Names.clear();
            for (const Process& p : sample.Processes) Names.emplace(p.Id, std::pair{ p.Name, p.Path });
        }
        bool UsersRead = false, Listening = false;

        /// Every instance of a counter and its value. Windows leaves out the ones that closed meanwhile.
        template <typename F> void Each(PDH_HCOUNTER counter, F use)
        {
            DWORD size = static_cast<DWORD>(Counters.size()), count = 0;
            PDH_STATUS status;
            for (int attempt = 0;; attempt++)
            {
                status = counter ? PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, &size, &count, Counters.empty() ? nullptr : reinterpret_cast<PDH_FMT_COUNTERVALUE_ITEM_W*>(Counters.data())) : PDH_INVALID_HANDLE;
                if (status != static_cast<PDH_STATUS>(PDH_MORE_DATA) || attempt == 3) break;
                Counters.resize(size + 16384);
                size = static_cast<DWORD>(Counters.size());
            }
            if (status != ERROR_SUCCESS) return;
            const auto* items = reinterpret_cast<const PDH_FMT_COUNTERVALUE_ITEM_W*>(Counters.data());
            for (DWORD i = 0; i < count; i++)
                if (items[i].FmtValue.CStatus == PDH_CSTATUS_VALID_DATA || items[i].FmtValue.CStatus == PDH_CSTATUS_NEW_DATA) use(items[i].szName, items[i].FmtValue.doubleValue);
        }

        void OpenCounters()
        {
            if (PdhOpenQueryW(nullptr, 0, &Query) != ERROR_SUCCESS) { Query = nullptr; return; }
            const std::pair<const wchar_t*, PDH_HCOUNTER*> counters[] = {
                { L"\\GPU Engine(*)\\Utilization Percentage", &GpuUse }, { L"\\GPU Process Memory(*)\\Dedicated Usage", &GpuMemory }, { L"\\GPU Adapter Memory(*)\\Dedicated Usage", &CardMemory },
                { L"\\PhysicalDisk(*)\\% Idle Time", &DiskIdle }, { L"\\PhysicalDisk(*)\\Disk Read Bytes/sec", &DiskRead }, { L"\\PhysicalDisk(*)\\Disk Write Bytes/sec", &DiskWrite },
                { L"\\PhysicalDisk(*)\\Avg. Disk sec/Transfer", &DiskTime }, { L"\\Processor Information(_Total)\\Processor Frequency", &Frequency },
                { L"\\Processor Information(_Total)\\% Processor Performance", &Turbo },
                { L"\\Memory\\Modified Page List Bytes", &Modified }, { L"\\Memory\\Free & Zero Page List Bytes", &Free } };
            for (const auto& [path, counter] : counters) if (PdhAddEnglishCounterW(Query, path, 0, counter) != ERROR_SUCCESS) *counter = nullptr;

            ComPtr<IDXGIFactory1> factory;
            if (FAILED(CreateDXGIFactory1(IID_PPV_ARGS(&factory)))) return;
            ComPtr<IDXGIAdapter1> adapter;
            for (UINT i = 0; factory->EnumAdapters1(i, adapter.ReleaseAndGetAddressOf()) == S_OK; i++)
            {
                DXGI_ADAPTER_DESC1 d{};
                if (FAILED(adapter->GetDesc1(&d)) || (d.Flags & DXGI_ADAPTER_FLAG_SOFTWARE)) continue;
                if (std::any_of(Cards.begin(), Cards.end(), [&](const GpuCard& c) { return c.Luid == d.AdapterLuid.LowPart; })) continue;
                GpuCard card;
                card.Luid = d.AdapterLuid.LowPart; card.Name = d.Description; card.Memory = d.DedicatedVideoMemory;
                Cards.push_back(card);
                D3DKMT_OPENADAPTERFROMLUID open{};
                open.AdapterLuid = d.AdapterLuid;
                if (D3DKMTOpenAdapterFromLuid(&open) >= 0) Adapters[card.Luid] = open.hAdapter;
            }
        }

        void ReadCounters(Sample& sample)
        {
            sample.Cards = Cards;
            if (!Query || PdhCollectQueryData(Query) != ERROR_SUCCESS) return;
            std::map<uint32_t, Process*> byPid;
            for (Process& p : sample.Processes) byPid[p.Id.Pid] = &p;
            const auto card = [&](uint32_t luid) -> GpuCard* { for (GpuCard& c : sample.Cards) if (c.Luid == luid) return &c; return nullptr; };
            GpuInstance g;
            Each(GpuMemory, [&](const wchar_t* name, double value)
            {
                if (!ParseGpuInstance(name, g) || !card(g.Adapter)) return;
                if (const auto p = byPid.find(g.Pid); p != byPid.end()) p->second->GpuMemory += static_cast<uint64_t>(value);
            });
            Each(CardMemory, [&](const wchar_t* name, double value) { if (ParseGpuInstance(name, g)) if (GpuCard* c = card(g.Adapter)) c->Used += static_cast<uint64_t>(value); });
            const auto one = [](PDH_HCOUNTER counter) { PDH_FMT_COUNTERVALUE v{}; return counter && PdhGetFormattedCounterValue(counter, PDH_FMT_LARGE, nullptr, &v) == ERROR_SUCCESS ? static_cast<uint64_t>(v.largeValue) : 0; };
            sample.Modified = one(Modified); sample.Free = one(Free);
            const bool rates = Collected; // a rate needs two collections
            Collected = true;
            if (!rates) return;
            sample.Counted = true;
            std::map<uint64_t, double> engines;
            Each(GpuUse, [&](const wchar_t* name, double value)
            {
                if (value <= 0 || !ParseGpuInstance(name, g) || !g.HasEngine) return;
                engines[g.Engine] += value;
                if (const auto p = byPid.find(g.Pid); p != byPid.end()) p->second->Gpu.push_back({ g.Engine, value });
            });
            for (const auto& [engine, use] : engines) if (GpuCard* c = card(static_cast<uint32_t>(engine >> 32))) c->Use = (std::min)(100.0, (std::max)(c->Use, use));
            std::map<int, Disk> disks; // "0 C: D:"
            const auto disk = [&](const wchar_t* name) -> Disk*
            {
                if (*name < L'0' || *name > L'9') return nullptr; // _Total
                wchar_t* rest = nullptr;
                const int number = static_cast<int>(wcstol(name, &rest, 10));
                Disk& d = disks[number];
                d.Number = number;
                d.Letters = *rest == L' ' ? rest + 1 : rest;
                return &d;
            };
            Each(DiskIdle, [&](const wchar_t* name, double value) { if (Disk* d = disk(name)) d->Active = std::clamp(100 - value, 0.0, 100.0); });
            Each(DiskRead, [&](const wchar_t* name, double value) { if (Disk* d = disk(name)) d->Read = value; });
            Each(DiskWrite, [&](const wchar_t* name, double value) { if (Disk* d = disk(name)) d->Write = value; });
            Each(DiskTime, [&](const wchar_t* name, double value) { if (Disk* d = disk(name)) d->Response = value * 1000; });
            for (auto& [number, d] : disks)
            {
                const auto [facts, added] = Facts.try_emplace(number);
                Disk& f = facts->second;
                if (added || f.Letters != d.Letters)
                {
                    f = {};
                    f.Letters = d.Letters;
                    DiskFacts(number, f);
                    wchar_t windows[MAX_PATH] = L"";
                    GetWindowsDirectoryW(windows, ARRAYSIZE(windows));
                    for (size_t i = 0; i + 1 < d.Letters.size(); i++)
                    {
                        if (d.Letters[i + 1] != L':') continue;
                        ULARGE_INTEGER total{};
                        const wchar_t root[] = { d.Letters[i], L':', L'\\', 0 };
                        if (GetDiskFreeSpaceExW(root, nullptr, &total, nullptr)) f.Formatted += total.QuadPart;
                        f.System = f.System || towupper(d.Letters[i]) == towupper(windows[0]);
                    }
                }
                d.Model = f.Model; d.Type = f.Type; d.Capacity = f.Capacity; d.Formatted = f.Formatted; d.System = f.System;
                sample.Disks.push_back(d);
            }
            double base = 0, percent = 100;
            Each(Frequency, [&](const wchar_t*, double value) { base = value; });
            Each(Turbo, [&](const wchar_t*, double value) { percent = value; });
            sample.Mhz = base * percent / 100;
        }

        /// What each logical processor did since the last reading, a group of 64 at a time.
        struct Times { int64_t Idle, Kernel, User, Dpc, Interrupt; uint32_t Interrupts, Unused; };
        std::vector<Times> LastTimes;
        void ReadCores(Sample& sample)
        {
            using Query = NTSTATUS(NTAPI*)(ULONG, void*, ULONG, void*, ULONG, ULONG*);
            static const Query query = reinterpret_cast<Query>(reinterpret_cast<void*>(GetProcAddress(GetModuleHandleW(L"ntdll.dll"), "NtQuerySystemInformationEx")));
            constexpr ULONG ProcessorTimes = 8;
            std::vector<Times> now;
            for (USHORT group = 0; query && group < GetActiveProcessorGroupCount(); group++)
            {
                std::vector<Times> part(GetActiveProcessorCount(group));
                ULONG needed = 0;
                if (query(ProcessorTimes, &group, sizeof group, part.data(), static_cast<ULONG>(part.size() * sizeof(Times)), &needed) < 0) return;
                now.insert(now.end(), part.begin(), part.end());
            }
            if (now.size() == LastTimes.size())
                for (size_t i = 0; i < now.size(); i++)
                {
                    const int64_t all = now[i].Kernel + now[i].User - LastTimes[i].Kernel - LastTimes[i].User, idle = now[i].Idle - LastTimes[i].Idle; // the kernel's time counts the idle one
                    sample.CoreUse.push_back(all > 0 ? std::clamp(100.0 * (1 - static_cast<double>(idle) / static_cast<double>(all)), 0.0, 100.0) : 0);
                }
            LastTimes = std::move(now);
        }

        void ReadTotals(Sample& sample)
        {
            ReadCores(sample);
            FILETIME idle, kernel, user;
            if (GetSystemTimes(&idle, &kernel, &user))
            {
                const auto of = [](FILETIME t) { return static_cast<uint64_t>(t.dwHighDateTime) << 32 | t.dwLowDateTime; };
                const uint64_t idleNow = of(idle), all = of(kernel) + of(user); // the kernel's time counts the idle one
                if (LastBusy && all > LastBusy) { sample.Cpu = std::clamp(100.0 * (1 - static_cast<double>(idleNow - LastIdle) / static_cast<double>(all - LastBusy)), 0.0, 100.0); sample.Measured = true; }
                LastIdle = idleNow; LastBusy = all;
            }
            MEMORYSTATUSEX memory{ sizeof memory };
            if (GlobalMemoryStatusEx(&memory)) { sample.MemoryTotal = memory.ullTotalPhys; sample.MemoryAvailable = memory.ullAvailPhys; }
            PERFORMANCE_INFORMATION p{ sizeof p };
            if (GetPerformanceInfo(&p, sizeof p)) { sample.Threads = p.ThreadCount; sample.Count = p.ProcessCount - 1; /* without the idle one */ sample.Committed = static_cast<uint64_t>(p.CommitTotal) * p.PageSize; sample.CommitLimit = static_cast<uint64_t>(p.CommitLimit) * p.PageSize; sample.Cached = static_cast<uint64_t>(p.SystemCache) * p.PageSize; sample.Paged = static_cast<uint64_t>(p.KernelPaged) * p.PageSize; sample.Nonpaged = static_cast<uint64_t>(p.KernelNonpaged) * p.PageSize; sample.Handles = p.HandleCount; }
            if (CpuName.empty())
            {
                wchar_t name[128] = L"";
                DWORD size = sizeof name;
                RegGetValueW(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0", L"ProcessorNameString", RRF_RT_REG_SZ, nullptr, name, &size);
                CpuName = name;
                while (!CpuName.empty() && CpuName.back() == L' ') CpuName.pop_back();
            }
            sample.CpuName = CpuName;
            sample.Pc = Pc;
        }

        void ReadRest(Sample& sample)
        {
            for (GpuCard& c : sample.Cards)
                if (const auto adapter = Adapters.find(c.Luid); adapter != Adapters.end())
                {
                    D3DKMT_ADAPTER_PERFDATA data{};
                    D3DKMT_QUERYADAPTERINFO ask{};
                    ask.hAdapter = adapter->second; ask.Type = KMTQAITYPE_ADAPTERPERFDATA;
                    ask.pPrivateDriverData = &data; ask.PrivateDriverDataSize = sizeof data;
                    if (D3DKMTQueryAdapterInfo(&ask) >= 0 && data.Temperature > 0 && data.Temperature < 1500) c.Celsius = data.Temperature / 10.0; // tenths of a degree
                }

            MIB_IF_TABLE2* table = nullptr;
            if (GetIfTable2(&table) != NO_ERROR) return;
            const int64_t now = Now();
            const double seconds = LastNetwork ? static_cast<double>(now - LastNetwork) / 1e7 : 0;
            LastNetwork = now;
            std::map<uint64_t, Octets> octets;
            if (const ULONGLONG tick = GetTickCount64(); !IpAt || tick - IpAt > 10000) { Ip = Addresses(); IpAt = tick; }
            for (ULONG i = 0; i < table->NumEntries; i++)
            {
                const MIB_IF_ROW2& row = table->Table[i];
                // the real adapters that are connected: a VPN's traffic goes through one of them and would count twice
                if (!row.InterfaceAndOperStatusFlags.HardwareInterface || row.InterfaceAndOperStatusFlags.FilterInterface || row.OperStatus != IfOperStatusUp) continue;
                Network n;
                n.Luid = row.InterfaceLuid.Value; n.Name = row.Alias; n.Adapter = row.Description;
                n.Type = row.Type == IF_TYPE_IEEE80211 ? L"Wi-Fi" : row.Type == IF_TYPE_ETHERNET_CSMACD ? L"Ethernet" : L"";
                if (const auto ip = Ip.find(n.Luid); ip != Ip.end()) { n.V4 = ip->second.first; n.V6 = ip->second.second; }
                n.Link = static_cast<double>((std::max)(row.ReceiveLinkSpeed, row.TransmitLinkSpeed));
                if (const auto last = LastOctets.find(n.Luid); last != LastOctets.end() && seconds > 0 && row.InOctets >= last->second.In && row.OutOctets >= last->second.Out)
                {
                    n.Receive = static_cast<double>(row.InOctets - last->second.In) * 8 / seconds;
                    n.Send = static_cast<double>(row.OutOctets - last->second.Out) * 8 / seconds;
                }
                octets[n.Luid] = { row.InOctets, row.OutOctets };
                sample.Networks.push_back(std::move(n));
            }
            LastOctets = std::move(octets);
            FreeMibTable(table);
        }

        void Loop()
        {
            CoInitializeEx(nullptr, COINIT_MULTITHREADED);
            constexpr int64_t Millisecond = 10000;
            const HANDLE wake[] = { Stop, Kick };
            int64_t next = Now() + 300 * Millisecond, last = Now(); // the first numbers come soon after the first frame
            bool opened = false;
            for (;;)
            {
                const DWORD woken = WaitForMultipleObjects(2, wake, FALSE, static_cast<DWORD>((std::max)(next - Now(), int64_t{ 0 }) / Millisecond));
                if (woken == WAIT_OBJECT_0) break;
                // a reading right after another would say little about the processor: a quarter of a second between two
                if (WaitForSingleObject(Stop, static_cast<DWORD>((std::max)(last + 250 * Millisecond - Now(), int64_t{ 0 }) / Millisecond)) == WAIT_OBJECT_0) break;
                const int64_t started = last = Now();
                auto sample = std::make_unique<Sample>();
                sample->Early = woken == WAIT_OBJECT_0 + 1 && started < next;
                const bool early = sample->Early;
                sample->Light = Minimized;
                if (!sample->Light) ReadProcesses(*sample, opened);
                else if (Listening) { Net.Listen(false); Listening = false; } // nobody sees them
                ReadTotals(*sample);
                if (opened)
                {
                    ReadCounters(*sample);
                    ReadRest(*sample);
                }
                {
                    const std::scoped_lock lock(Lock);
                    Newest = std::move(sample);
                }
                PostMessageW(Window, Message, 0, 0);
                if (!opened) { Pc = ReadMachine(); OpenCounters(); opened = true; } // the slow part, once the first CPU numbers are on their way
                if (!early) next = (std::max)(started + 1000 * Millisecond, Now() + 200 * Millisecond);
            }
        }
    };

    Sampler::Sampler() : _state(std::make_unique<State>()) {}

    std::unique_ptr<Sample> Sampler::Take()
    {
        const std::scoped_lock lock(_state->Lock);
        return std::move(_state->Newest);
    }

    Sampler::~Sampler()
    {
        SetEvent(_state->Stop);
        if (_state->Thread.joinable()) _state->Thread.join();
        for (const auto& [luid, adapter] : _state->Adapters) { D3DKMT_CLOSEADAPTER close{ adapter }; D3DKMTCloseAdapter(&close); }
        if (_state->Query) PdhCloseQuery(_state->Query);
        CloseHandle(_state->Stop);
        CloseHandle(_state->Kick);
    }

    std::unique_ptr<Sample> Sampler::First()
    {
        auto sample = std::make_unique<Sample>();
        _state->ReadProcesses(*sample, false);
        _state->ReadTotals(*sample);
        return sample;
    }

    void Sampler::Start(HWND window, UINT message)
    {
        _state->Window = window;
        _state->Message = message;
        _state->Thread = std::thread([state = _state.get()] { state->Loop(); });
    }

    void Sampler::Soon() { SetEvent(_state->Kick); }

    void Sampler::Light(bool light)
    {
        if (_state->Minimized.exchange(light) && !light) Soon(); // back on screen: the list at once
    }
}
