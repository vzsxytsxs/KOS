// Windows' services (Services.h).
#include "Services.h"
#include <algorithm>
#include <map>
#include "Actions.h"
#include "Details.h"

namespace KosTasks
{
    namespace
    {
        struct Handle
        {
            SC_HANDLE It = nullptr;
            explicit Handle(SC_HANDLE handle) : It(handle) {}
            Handle(const Handle&) = delete;
            Handle& operator=(const Handle&) = delete;
            ~Handle() { if (It) CloseServiceHandle(It); }
        };

        /// 0, or why how it starts couldn't be read.
        DWORD ReadFacts(SC_HANDLE manager, ServiceItem& item)
        {
            const Handle service(OpenServiceW(manager, item.Name.c_str(), SERVICE_QUERY_CONFIG));
            if (!service.It) return GetLastError();
            alignas(8) uint8_t buffer[8192]; // the most Windows gives
            DWORD needed = 0, error = ERROR_SUCCESS;
            if (const auto* config = reinterpret_cast<const QUERY_SERVICE_CONFIGW*>(buffer); QueryServiceConfigW(service.It, reinterpret_cast<QUERY_SERVICE_CONFIGW*>(buffer), sizeof buffer, &needed))
            {
                item.Start = config->dwStartType;
                if (config->lpBinaryPathName)
                {
                    item.Group = Shown(GroupOf(config->lpBinaryPathName));
                    item.File = RegisteredProgram(config->lpBinaryPathName);
                }
            }
            else error = GetLastError();
            if (const auto* about = reinterpret_cast<const SERVICE_DESCRIPTIONW*>(buffer); QueryServiceConfig2W(service.It, SERVICE_CONFIG_DESCRIPTION, buffer, sizeof buffer, &needed) && about->lpDescription) item.About = Shown(about->lpDescription);
            SERVICE_DELAYED_AUTO_START_INFO delayed{};
            if (QueryServiceConfig2W(service.It, SERVICE_CONFIG_DELAYED_AUTO_START_INFO, reinterpret_cast<BYTE*>(&delayed), sizeof delayed, &needed)) item.Delayed = delayed.fDelayedAutostart != FALSE;
            else if (!error && item.Start == SERVICE_AUTO_START) error = GetLastError();
            return error;
        }

        DWORD WaitFor(SC_HANDLE service, DWORD state, ULONGLONG until)
        {
            for (;; Sleep(100))
            {
                SERVICE_STATUS_PROCESS now{};
                DWORD needed = 0;
                if (!QueryServiceStatusEx(service, SC_STATUS_PROCESS_INFO, reinterpret_cast<BYTE*>(&now), sizeof now, &needed)) return GetLastError();
                if (now.dwCurrentState == state) return ERROR_SUCCESS;
                if (state == SERVICE_RUNNING && now.dwCurrentState == SERVICE_STOPPED) return now.dwWin32ExitCode ? now.dwWin32ExitCode : ERROR_SERVICE_NOT_ACTIVE; // it gave up
                if (GetTickCount64() > until) return ERROR_SERVICE_REQUEST_TIMEOUT;
            }
        }
    }

    bool OfAntiCheat(const ServiceItem& s, const std::wstring& path)
    {
        if (!s.Pid) return false;
        Process p;
        p.Id.Pid = s.Pid;
        p.Path = path;
        p.Name = path.substr(path.rfind(L'\\') + 1);
        return WhyLeave(p, false) == Leave::AntiCheat;
    }
    bool CanSetStart(const ServiceItem& s, const std::wstring& path)
    {
        ServiceItem registered = s;
        registered.Pid = 1; // stopped, it has no process: its file alone tells
        return !OfAntiCheat(s, path) && (s.File.empty() || !OfAntiCheat(registered, s.File));
    }
    bool MayStartAs(const std::wstring& name, DWORD start)
    {
        if (start != SERVICE_DISABLED) return start != SERVICE_DEMAND_START || _wcsicmp(name.c_str(), L"WinDefend") != 0; // by hand, Defender wouldn't load
        // shortcut: also where Defender was removed or KOS Firewall is off, unlike KOS Toolbox (DefenderMode, KosFirewall), which reads that; do it here too if someone needs it
        for (const wchar_t* kept : { L"BFE", L"WinDefend", L"WdNisSvc", L"Sense", L"wscsvc", L"SecurityHealthService", L"SgrmBroker", L"MDCoreSvc", L"webthreatdefsvc", L"webthreatdefusersvc", L"WTDS" })
            if (const size_t length = wcslen(kept); _wcsnicmp(name.c_str(), kept, length) == 0 && (name.size() == length || name[length] == L'_')) return false; // "_1a2b3": each user's own
        return true;
    }
    bool CanStart(const ServiceItem& s) { return s.State == SERVICE_STOPPED && s.Start != SERVICE_DISABLED; }
    bool CanStop(const ServiceItem& s, const std::wstring& path) { return s.State == SERVICE_RUNNING && s.CanStop && !OfAntiCheat(s, path); }
    bool CanRestart(const ServiceItem& s, const std::wstring& path) { return CanStop(s, path) && s.Start != SERVICE_DISABLED; }

    std::wstring GroupOf(const std::wstring& command)
    {
        const size_t at = command.find(L" -k ");
        if (at == std::wstring::npos) return L"";
        const size_t first = command.find_first_not_of(L' ', at + 4);
        return first == std::wstring::npos ? L"" : command.substr(first, command.find(L' ', first) - first);
    }

    std::vector<ServiceItem> ReadServices(const std::vector<ServiceItem>& known)
    {
        std::vector<ServiceItem> items;
        const Handle manager(OpenSCManagerW(nullptr, nullptr, SC_MANAGER_ENUMERATE_SERVICE));
        if (!manager.It) return items;
        std::map<std::wstring, const ServiceItem*> before;
        for (const ServiceItem& k : known) before.emplace(k.Name, &k);
        std::vector<uint8_t> buffer(256 * 1024);
        for (DWORD needed = 0, count = 0, resume = 0;;)
        {
            const BOOL ok = EnumServicesStatusExW(manager.It, SC_ENUM_PROCESS_INFO, SERVICE_WIN32, SERVICE_STATE_ALL, buffer.data(), static_cast<DWORD>(buffer.size()), &needed, &count, &resume, nullptr);
            if (!ok && GetLastError() != ERROR_MORE_DATA) break;
            const auto* services = reinterpret_cast<const ENUM_SERVICE_STATUS_PROCESSW*>(buffer.data());
            for (DWORD i = 0; i < count; i++)
            {
                ServiceItem item;
                if (const auto old = before.find(services[i].lpServiceName); old != before.end()) item = *old->second;
                else { item.Name = services[i].lpServiceName; item.Title = Shown(services[i].lpDisplayName); ReadFacts(manager.It, item); }
                const SERVICE_STATUS_PROCESS& now = services[i].ServiceStatusProcess;
                item.State = now.dwCurrentState; item.Pid = now.dwProcessId; item.CanStop = (now.dwControlsAccepted & SERVICE_ACCEPT_STOP) != 0;
                items.push_back(std::move(item));
            }
            if (ok) break;
        }
        return items;
    }

    DWORD ChangeService(const std::wstring& name, ServiceDo what)
    {
        const ULONGLONG until = GetTickCount64() + 30000;
        const Handle manager(OpenSCManagerW(nullptr, nullptr, SC_MANAGER_CONNECT));
        if (!manager.It) return GetLastError();
        const DWORD rights = SERVICE_QUERY_STATUS | (what != ServiceDo::Stop ? SERVICE_START : 0) | (what != ServiceDo::Start ? SERVICE_STOP : 0); // all of them before anything is stopped
        const Handle service(OpenServiceW(manager.It, name.c_str(), rights));
        if (!service.It) return GetLastError();
        if (what != ServiceDo::Start)
        {
            SERVICE_STATUS now{};
            if (!ControlService(service.It, SERVICE_CONTROL_STOP, &now) && GetLastError() != ERROR_SERVICE_NOT_ACTIVE) return GetLastError(); // others need it: Windows says so
            if (const DWORD error = WaitFor(service.It, SERVICE_STOPPED, until)) return error;
        }
        if (what == ServiceDo::Stop) return ERROR_SUCCESS;
        if (!StartServiceW(service.It, 0, nullptr) && GetLastError() != ERROR_SERVICE_ALREADY_RUNNING) return GetLastError();
        return WaitFor(service.It, SERVICE_RUNNING, until);
    }

    std::wstring RegisteredProgram(const std::wstring& command)
    {
        // a folder isn't the program: "C:\Program Files" is there too, in "C:\Program Files (x86)\..." without quotes
        const auto isFile = [](const std::wstring& path) { const DWORD a = GetFileAttributesW(path.c_str()); return a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY); };
        wchar_t windows[MAX_PATH], full[32768]; // the longest Windows expands to
        const DWORD size = ExpandEnvironmentStringsW(command.c_str(), full, ARRAYSIZE(full));
        if (!GetSystemWindowsDirectoryW(windows, MAX_PATH)) return {};
        std::wstring text = size && size <= ARRAYSIZE(full) ? full : command;
        // the forms the service manager takes too
        const size_t at = text.starts_with(L'"') ? 1 : 0;
        if (text.compare(at, 4, L"\\??\\") == 0 || text.compare(at, 4, L"\\\\?\\") == 0) text.erase(at, 4);
        if (_wcsnicmp(text.c_str() + at, L"\\SystemRoot\\", 12) == 0) text.replace(at, 11, windows);
        if (text.size() > at + 1 && text[at + 1] == L':') std::replace(text.begin(), text.end(), L'/', L'\\');
        return ProgramOf(text, windows, isFile);
    }

    bool MustSetDelay(const ServiceItem& before, DWORD start, bool delayed) { return start == SERVICE_AUTO_START && before.Delayed != delayed; }
    bool StartsAs(const ServiceItem& now, DWORD start, bool delayed) { return now.Start == start && (start != SERVICE_AUTO_START || now.Delayed == delayed); }

    DWORD SetServiceStart(const std::wstring& name, DWORD start, bool delayed)
    {
        const Handle manager(OpenSCManagerW(nullptr, nullptr, SC_MANAGER_CONNECT));
        if (!manager.It) return GetLastError();
        const Handle service(OpenServiceW(manager.It, name.c_str(), SERVICE_CHANGE_CONFIG));
        if (!service.It) return GetLastError();
        ServiceItem before, now;
        before.Name = now.Name = name;
        if (const DWORD error = ReadFacts(manager.It, before)) return error;
        if (!CanSetStart(before, L"") || !MayStartAs(name, start)) return ErrorCritical; // again, as it is now: the page's reading may be old
        if (!ChangeServiceConfigW(service.It, SERVICE_NO_CHANGE, start, SERVICE_NO_CHANGE, nullptr, nullptr, nullptr, nullptr, nullptr, nullptr, nullptr)) return GetLastError();
        SERVICE_DELAYED_AUTO_START_INFO late{ delayed };
        if (MustSetDelay(before, start, delayed) && !ChangeServiceConfig2W(service.It, SERVICE_CONFIG_DELAYED_AUTO_START_INFO, &late)) return GetLastError();
        if (const DWORD error = ReadFacts(manager.It, now)) return error;
        return StartsAs(now, start, delayed) ? ERROR_SUCCESS : ErrorNotKept;
    }
}
