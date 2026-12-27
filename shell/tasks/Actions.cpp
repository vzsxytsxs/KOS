// KOS Tasks' actions (Actions.h).
#include "Actions.h"
#include <shellapi.h>
#include <exdisp.h>
#include <shlobj.h>
#include <shlguid.h>
#include <shlwapi.h>
#include <wrl/client.h>
#include <winternl.h>

namespace KosTasks
{
    namespace
    {
        struct Handle
        {
            HANDLE It = nullptr;
            ~Handle() { if (It) CloseHandle(It); }
        };

        /// Opens the process of this number if it is still the one that started then.
        DWORD Open(const Key& id, DWORD rights, Handle& to)
        {
            to.It = OpenProcess(rights | PROCESS_QUERY_LIMITED_INFORMATION, FALSE, id.Pid);
            if (!to.It) return GetLastError() == ERROR_INVALID_PARAMETER ? ErrorGone : GetLastError();
            FILETIME created, exited, kernel, user;
            if (!GetProcessTimes(to.It, &created, &exited, &kernel, &user)) return GetLastError();
            return (static_cast<int64_t>(created.dwHighDateTime) << 32 | created.dwLowDateTime) == id.Created ? ERROR_SUCCESS : ErrorGone;
        }

        /// Refused when Windows stops without it, and when Windows won't say.
        DWORD Harmless(HANDLE process)
        {
            BOOL critical = TRUE;
            return !IsProcessCritical(process, &critical) || critical ? ErrorCritical : ERROR_SUCCESS;
        }

        using NtProcess = NTSTATUS(NTAPI*)(HANDLE);
        /// Has Explorer start a file, with Explorer's rights. False when it can't: never tried any other way.
        bool ByExplorer(const wchar_t* file, const wchar_t* arguments)
        {
            using Microsoft::WRL::ComPtr;
            ComPtr<IShellWindows> windows;
            ComPtr<IDispatch> desktop, background, application;
            ComPtr<IShellBrowser> browser;
            ComPtr<IShellView> view;
            ComPtr<IShellFolderViewDual> folder;
            ComPtr<IShellDispatch2> shell;
            VARIANT empty{}, args{}, show{};
            long window = 0;
            if (FAILED(CoCreateInstance(CLSID_ShellWindows, nullptr, CLSCTX_LOCAL_SERVER, IID_PPV_ARGS(&windows))) || windows->FindWindowSW(&empty, &empty, SWC_DESKTOP, &window, SWFO_NEEDDISPATCH, &desktop) != S_OK ||
                FAILED(IUnknown_QueryService(desktop.Get(), SID_STopLevelBrowser, IID_PPV_ARGS(&browser))) || FAILED(browser->QueryActiveShellView(&view)) || FAILED(view->GetItemObject(SVGIO_BACKGROUND, IID_PPV_ARGS(&background))) ||
                FAILED(background.As(&folder)) || FAILED(folder->get_Application(&application)) || FAILED(application.As(&shell))) return false;
            const BSTR path = SysAllocString(file);
            args.vt = VT_BSTR; args.bstrVal = SysAllocString(arguments);
            show.vt = VT_I4; show.lVal = SW_SHOWNORMAL;
            const HRESULT started = shell->ShellExecute(path, args, empty, empty, show);
            VariantClear(&args);
            SysFreeString(path);
            return started == S_OK;
        }

        template <typename F> F Nt(const char* name) { return reinterpret_cast<F>(reinterpret_cast<void*>(GetProcAddress(GetModuleHandleW(L"ntdll.dll"), name))); }
    }

    std::vector<Process> ProcessesNow()
    {
        std::vector<uint8_t> buffer(1 << 20);
        std::vector<Process> processes;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            ULONG needed = 0;
            const NTSTATUS status = NtQuerySystemInformation(SystemProcessInformation, buffer.data(), static_cast<ULONG>(buffer.size()), &needed);
            if (status == static_cast<NTSTATUS>(0xC0000004)) { buffer.resize(needed + 65536ull); continue; }
            if (status >= 0) ParseProcesses(buffer.data(), buffer.size(), processes);
            break;
        }
        return processes;
    }

    DWORD MayEnd(const Key& id)
    {
        Handle process;
        const DWORD error = Open(id, PROCESS_TERMINATE, process); // the right it would need, not used
        return error ? error : Harmless(process.It);
    }

    DWORD End(const Key& id)
    {
        Handle process;
        if (const DWORD error = Open(id, PROCESS_TERMINATE, process)) return error;
        if (const DWORD error = Harmless(process.It)) return error;
        return TerminateProcess(process.It, 1) ? ERROR_SUCCESS : GetLastError();
    }

    DWORD Suspend(const Key& id, bool suspend)
    {
        Handle process;
        if (id.Pid == GetCurrentProcessId()) return ErrorCritical; // nobody would be left to resume it
        if (const DWORD error = Open(id, PROCESS_SUSPEND_RESUME, process)) return error;
        if (suspend) if (const DWORD error = Harmless(process.It)) return error;
        const auto act = Nt<NtProcess>(suspend ? "NtSuspendProcess" : "NtResumeProcess");
        return act ? RtlNtStatusToDosError(act(process.It)) : ERROR_NOT_SUPPORTED;
    }

    DWORD Read(const Key& id, Now& now)
    {
        Handle process;
        if (const DWORD error = Open(id, 0, process)) return error;
        now.Priority = GetPriorityClass(process.It);
        GetProcessAffinityMask(process.It, &now.Affinity, &now.System);
        PROCESS_POWER_THROTTLING_STATE power{ PROCESS_POWER_THROTTLING_CURRENT_VERSION };
        now.Efficient = GetProcessInformation(process.It, ProcessPowerThrottling, &power, sizeof power) && (power.StateMask & PROCESS_POWER_THROTTLING_EXECUTION_SPEED);
        return now.Priority ? ERROR_SUCCESS : GetLastError();
    }

    DWORD SetPriority(const Key& id, DWORD priority, DWORD& now)
    {
        Handle process;
        if (const DWORD error = Open(id, PROCESS_SET_INFORMATION, process)) return error;
        if (!SetPriorityClass(process.It, priority)) return GetLastError();
        now = GetPriorityClass(process.It);
        return now == priority ? ERROR_SUCCESS : ErrorNotKept; // without administrator rights, Realtime becomes High
    }

    DWORD SetAffinity(const Key& id, DWORD_PTR mask)
    {
        Handle process;
        DWORD_PTR now = 0, all = 0;
        if (const DWORD error = Open(id, PROCESS_SET_INFORMATION, process)) return error;
        if (!SetProcessAffinityMask(process.It, mask) || !GetProcessAffinityMask(process.It, &now, &all)) return GetLastError();
        return now == mask ? ERROR_SUCCESS : ErrorNotKept;
    }

    DWORD SetEfficient(const Key& id, bool on)
    {
        // as Windows' own: a slower, cheaper core speed and the lowest priority; off gives both back to Windows
        Handle process;
        if (const DWORD error = Open(id, PROCESS_SET_INFORMATION, process)) return error;
        PROCESS_POWER_THROTTLING_STATE power{ PROCESS_POWER_THROTTLING_CURRENT_VERSION, on ? PROCESS_POWER_THROTTLING_EXECUTION_SPEED : 0ul, on ? PROCESS_POWER_THROTTLING_EXECUTION_SPEED : 0ul };
        if (!SetProcessInformation(process.It, ProcessPowerThrottling, &power, sizeof power)) return GetLastError() == ERROR_INVALID_FUNCTION ? ErrorThrottlingOff : GetLastError(); // what Windows says with PowerThrottlingOff set
        if (!SetPriorityClass(process.It, on ? IDLE_PRIORITY_CLASS : NORMAL_PRIORITY_CLASS)) return GetLastError();
        Now now;
        const DWORD error = Read(id, now);
        return error ? error : now.Efficient == on ? ERROR_SUCCESS : ErrorNotKept;
    }

    bool OpenAddress(const std::wstring& address)
    {
        if (IsElevated()) return ByExplorer(address.c_str(), L"");
        return reinterpret_cast<INT_PTR>(ShellExecuteW(nullptr, nullptr, address.c_str(), nullptr, nullptr, SW_SHOWNORMAL)) > 32;
    }

    bool OpenFolderOf(const std::wstring& path)
    {
        if (IsElevated()) return path.find(L'"') == std::wstring::npos && ByExplorer(L"explorer.exe", (L"/select,\"" + path + L"\"").c_str());
        PIDLIST_ABSOLUTE item = nullptr;
        if (FAILED(SHParseDisplayName(path.c_str(), nullptr, &item, 0, nullptr))) return false;
        const HRESULT result = SHOpenFolderAndSelectItems(item, 0, nullptr, 0);
        CoTaskMemFree(item);
        return SUCCEEDED(result);
    }

    void ShowProperties(HWND window, const std::wstring& path) { SHObjectProperties(window, SHOP_FILEPATH, path.c_str(), nullptr); }

    bool OpenWindowsTaskManager()
    {
        wchar_t system[MAX_PATH] = L"";
        if (!GetSystemDirectoryW(system, ARRAYSIZE(system))) return false;
        const std::wstring exe = std::wstring(system) + L"\\taskmgr.exe";
        // Windows doesn't redirect a program that is started by a debugger, so this is one for a moment. Without an administrator, it opens
        // without one too: any other way of asking for it would be redirected, back to here.
        const bool plain = !IsElevated();
        if (plain) SetEnvironmentVariableW(L"__COMPAT_LAYER", L"RunAsInvoker");
        STARTUPINFOW start{ sizeof start };
        PROCESS_INFORMATION made{};
        const bool ok = CreateProcessW(exe.c_str(), nullptr, nullptr, nullptr, FALSE, DEBUG_ONLY_THIS_PROCESS, nullptr, system, &start, &made) != FALSE;
        if (plain) SetEnvironmentVariableW(L"__COMPAT_LAYER", nullptr);
        if (!ok) return false;
        DebugSetProcessKillOnExit(FALSE);
        DebugActiveProcessStop(made.dwProcessId);
        AllowSetForegroundWindow(made.dwProcessId);
        CloseHandle(made.hThread);
        CloseHandle(made.hProcess);
        return true;
    }

    void RunNewTask(HWND window)
    {
        // shell32's own box, by number since Windows 95: the one Win+R opens. What is typed is looked for from Windows' folder, never from another program's
        wchar_t system[MAX_PATH] = L"";
        if (!GetSystemDirectoryW(system, ARRAYSIZE(system))) return;
        using RunBox = void(WINAPI*)(HWND, HICON, const wchar_t*, const wchar_t*, const wchar_t*, UINT);
        if (const auto box = reinterpret_cast<RunBox>(reinterpret_cast<void*>(GetProcAddress(GetModuleHandleW(L"shell32.dll"), MAKEINTRESOURCEA(61))))) box(window, nullptr, system, nullptr, nullptr, 0);
    }

    void OpenServices(HWND window)
    {
        wchar_t system[MAX_PATH] = L"";
        if (!GetSystemDirectoryW(system, ARRAYSIZE(system))) return;
        const std::wstring mmc = std::wstring(system) + L"\\mmc.exe", what = L"\"" + mmc + L"\" \"" + system + L"\\services.msc\"";
        std::wstring line = what;
        STARTUPINFOW start{ sizeof start };
        PROCESS_INFORMATION made{};
        if (CreateProcessW(mmc.c_str(), line.data(), nullptr, nullptr, FALSE, 0, nullptr, system, &start, &made)) { CloseHandle(made.hThread); CloseHandle(made.hProcess); }
        else if (GetLastError() == ERROR_ELEVATION_REQUIRED) ShellExecuteW(window, nullptr, mmc.c_str(), (L"\"" + std::wstring(system) + L"\\services.msc\"").c_str(), system, SW_SHOWNORMAL);
    }

    bool IsElevated() { return IsUserAnAdmin() != FALSE; }

    bool StartElevated(HWND window, const wchar_t* arguments)
    {
        wchar_t exe[MAX_PATH * 2] = L"";
        const DWORD length = GetModuleFileNameW(nullptr, exe, ARRAYSIZE(exe));
        SHELLEXECUTEINFOW start{ sizeof start };
        start.hwnd = window; start.lpVerb = L"runas"; start.lpFile = exe; start.lpParameters = arguments; start.nShow = SW_SHOWNORMAL;
        return length > 0 && length < ARRAYSIZE(exe) && ShellExecuteExW(&start);
    }
}
